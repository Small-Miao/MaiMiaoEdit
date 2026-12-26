#if !ANDROID
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MaiEditor.Updates;

internal sealed record DesktopPlatform(string SystemName, string Arch)
{
    public string Executable => SystemName == "Windows" ? "MaiEditor.exe" : "MaiEditor";
    public string ZipPrefix => SystemName == "Linux" ? $"MaiEditor-linux-{Arch}/" : "";
    public string Package(Version version) => $"MaiEditor-{SystemName}-{Arch}-v{version.ToString(3)}.zip";

    public static DesktopPlatform Current()
    {
        string os = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsLinux() ? "Linux" :
            throw new PlatformNotSupportedException(Ui.Tr("自动更新仅支持 Windows 和 Linux 桌面版"));
        string arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            _ => throw new PlatformNotSupportedException(Ui.Tr("暂不支持该处理器架构"))
        };
        return new(os, arch);
    }
}

internal sealed record UpdateAsset(Version Version, DesktopPlatform Platform, long Size, string Sha256)
{
    public string FileName => Platform.Package(Version);
    public Uri Url => new($"https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v{Version.ToString(3)}/{FileName}");
}

// 只接受项目正式发布的三段版本号和当前运行架构。下载地址始终从固定仓库和验证过的名称构造。
internal sealed class ReleaseClient(HttpClient client, DesktopPlatform platform)
{
    internal const string Latest = "https://api.github.com/repos/Small-Miao/MaiMiaoEdit/releases/latest";
    const int metadataLimit = 1024 * 1024;
    public const long MaxPackageSize = 768L * 1024 * 1024;

    public static HttpClient CreateClient() => new(new HttpClientHandler
    {
        MaxAutomaticRedirections = 5,
        UseCookies = false
    }) { Timeout = Timeout.InfiniteTimeSpan };

    static HttpRequestMessage Request(Uri uri, bool api)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("MaiEditor-Desktop-Updater/1.0");
        request.Headers.Accept.ParseAdd(api ? "application/vnd.github+json" : "application/octet-stream");
        return request;
    }

    public async Task<UpdateAsset?> CheckAsync(Version current, CancellationToken cancel)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        using var request = Request(new Uri(Latest), true);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new HttpRequestException(Ui.Tr("GitHub 暂时限制了请求，请稍后再试"));
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(metadataLimit, deadline.Token);
        using var metadata = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(deadline.Token));
        var release = metadata.RootElement;
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean())
            return null;
        var tag = release.GetProperty("tag_name").GetString();
        if (tag == null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            version.Build < 0 || version.Revision >= 0 || tag != "v" + version)
            throw new InvalidDataException(Ui.Tr("GitHub 发布版本号格式不正确"));
        if (version <= new Version(current.Major, current.Minor, current.Build)) return null;
        string name = platform.Package(version);
        var matches = release.GetProperty("assets").EnumerateArray().Where(item =>
            item.GetProperty("name").GetString() == name && item.GetProperty("state").GetString() == "uploaded").ToArray();
        if (matches.Length != 1) throw new InvalidDataException(Ui.F($"未找到适用的官方更新包 {name}"));
        long size = matches[0].GetProperty("size").GetInt64();
        if (size is <= 0 or > MaxPackageSize) throw new InvalidDataException(Ui.Tr("更新包大小无效"));
        string? digest = matches[0].TryGetProperty("digest", out var field) ? field.GetString() : null;
        if (digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            !digest[7..].All(char.IsAsciiHexDigit))
            throw new InvalidDataException(Ui.Tr("GitHub 未提供有效的 SHA-256 校验值，已停止更新"));
        return new(version, platform, size, digest[7..].ToUpperInvariant());
    }

    public async Task DownloadAsync(UpdateAsset asset, string destination, IProgress<double>? progress, CancellationToken cancel)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromMinutes(30));
        using var request = Request(asset.Url, false);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is { } expected && expected != asset.Size)
            throw new InvalidDataException(Ui.Tr("更新包长度与发布记录不符"));
        await using var data = await response.Content.ReadAsStreamAsync(deadline.Token);
        string partial = destination + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
            {
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                byte[] block = new byte[128 * 1024];
                long total = 0, last = 0;
                int size;
                while ((size = await data.ReadAsync(block, deadline.Token)) != 0)
                {
                    total += size;
                    if (total > asset.Size) throw new InvalidDataException(Ui.Tr("收到的更新包超出预期长度"));
                    sha.AppendData(block, 0, size);
                    await output.WriteAsync(block.AsMemory(0, size), deadline.Token);
                    if (total - last >= 1024 * 1024)
                    {
                        last = total;
                        progress?.Report((double)total / asset.Size);
                    }
                }
                if (total != asset.Size || Convert.ToHexString(sha.GetHashAndReset()) != asset.Sha256)
                    throw new InvalidDataException(Ui.Tr("更新包 SHA-256 校验失败，请重新下载"));
            }
            deadline.Token.ThrowIfCancellationRequested();
            File.Move(partial, destination);
            progress?.Report(1);
        }
        finally { File.Delete(partial); }
    }
}
#endif
