#requires -Version 7.0
# 仅维护固定版本时执行。普通构建直接使用随库分发的源码与运行资源。
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Archive,
    [string] $Output = (Join-Path -Path "$PSScriptRoot" -ChildPath "../MaiEditor.Framework/osu.Framework-2026.1117.0.sources.zip")
)

$ErrorActionPreference = "Stop"
$revision = "932a5529e34eb8a0f993d51f3c3d501faf921055"
$expected = "B14A4AECE0C0681813F2B3301A080F4CDEABD2A3E73FBC9B2117D131720F2B87"
if ((Get-FileHash -LiteralPath "$Archive" -Algorithm SHA256).Hash -cne $expected) {
    throw "源码包校验失败。请检查 https://codeload.github.com/ppy/osu-framework/zip/$revision 的原始文件和版本。"
}
if (Test-Path -LiteralPath "$Output") { throw "目标已存在。请指定新的 -Output 路径用于复核。" }

$prefix = "osu-framework-$revision/osu.Framework/"
$source = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath "$Archive").Path)
try {
    $target = [IO.Compression.ZipFile]::Open([IO.Path]::GetFullPath($Output), [IO.Compression.ZipArchiveMode]::Create)
    try {
        $count = 0
        foreach ($entry in $source.Entries) {
            if (!$entry.Name -or !$entry.FullName.StartsWith($prefix, [StringComparison]::Ordinal)) { continue }
            $name = $entry.FullName.Substring($prefix.Length)
            if ($name -match '(^|/)\.\.?(/|$)|^/|[\\:]') { throw "异常条目 $name" }
            # SDL 宿主的改动单独保存在 Platform 目录，便于检查输入设备注册。
            if ($name -eq "Platform/SDLGameHost.cs" -or $name -like "Input/Handlers/Tablet/*") { continue }
            if ($name -notlike "*.cs" -and $name -notlike "Resources/*") { continue }

            $result = $target.CreateEntry($name, [IO.Compression.CompressionLevel]::Optimal)
            $result.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $inputStream = $entry.Open()
            try {
                $outputStream = $result.Open()
                try {
                    # 还原上游发布 Windows 程序集时的文本行尾，保持所有 64 项内嵌资源的字节一致。
                    if ($name -match '^Resources/.*\.(fs|vs|h|bmfc|txt)$') {
                        $buffer = [IO.MemoryStream]::new()
                        try {
                            $inputStream.CopyTo($buffer)
                            $text = [Text.Encoding]::UTF8.GetString($buffer.ToArray())
                            $crlf = [string][char]13 + [char]10
                            $outputStream.Write([Text.Encoding]::UTF8.GetBytes($text.ReplaceLineEndings($crlf)))
                        }
                        finally { $buffer.Dispose() }
                    }
                    else { $inputStream.CopyTo($outputStream) }
                }
                finally { $outputStream.Dispose() }
            }
            finally { $inputStream.Dispose() }
            $count++
        }
        if ($count -ne 1066) { throw "固定版本的文件数异常，当前为 $count" }
    }
    finally { $target.Dispose() }
}
finally { $source.Dispose() }
Get-FileHash -LiteralPath "$Output" -Algorithm SHA256
