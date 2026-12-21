#Requires -Version 7.2
# 从干净的发布目录生成可直接上传的 Toy ZIP。常规独立站和调试入口不受影响。
[CmdletBinding()]
param(
    [string]$Destination = "artifacts/releases/toy-$(Get-Date -Format 'yyyyMMdd-HHmmss')",
    [switch]$NoRestore
)
$ErrorActionPreference = "Stop"
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
$output = [IO.Path]::GetFullPath($Destination, $repo)
$zip = Join-Path -Path "$output" -ChildPath "MaiEditor-Toy.zip"
if (Test-Path -LiteralPath "$zip") { throw "目标已存在，请另选输出目录 $zip" }

# 新目录可避免旧版指纹文件混入 ZIP。只从发布的 wwwroot 收集文件。
$stage = Join-Path -Path "$output" -ChildPath ("publish-" + [Guid]::NewGuid().ToString("N"))
$root = Join-Path -Path "$stage" -ChildPath "wwwroot"
$entry = Join-Path -Path "$stage" -ChildPath "toy-index.html"
$pending = Join-Path -Path "$stage" -ChildPath "toy.zip.tmp"
Push-Location -LiteralPath "$repo"
try {
    $options = @()
    if ($NoRestore) { $options += "--no-restore" }
    dotnet publish "MaiEditor.Web/MaiEditor.Web.csproj" -c Release -o "$stage" --nologo @options
    if ($LASTEXITCODE -ne 0) { throw "Web 发布编译失败" }
    $prepare = @'
import { readFile, writeFile } from 'node:fs/promises';
import { toyEntry } from './tools/web/entry.mjs';
const html = await readFile(process.argv[1], 'utf8');
await writeFile(process.argv[2], toyEntry(html, true), { flag: 'wx' });
'@
    node --input-type=module -e "$prepare" "$root/index.html" "$entry"
    if ($LASTEXITCODE -ne 0) { throw "无法创建 Toy 入口" }
    if ((Get-Item -LiteralPath "$entry").Length -gt 1000000) { throw "Toy 入口超过 1 MB" }

    $allowed = @(".html", ".css", ".js", ".json", ".wasm", ".data", ".md", ".png", ".jpg", ".jpeg",
        ".gif", ".webp", ".svg", ".ico", ".woff2", ".woff", ".ttf", ".wav", ".mp3", ".ogg", ".m4a", ".mp4", ".webm")
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $archive = [IO.Compression.ZipFile]::Open($pending, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath "$root" -Recurse -File -Force | Sort-Object -Property FullName) {
            $path = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
            if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "不发布链接 $path" }
            if ($path -match '\.(br|gz|map|pdb)$') { continue }
            $source = if ($path -ceq "index.html") { $entry } else { $file.FullName }
            # 与 wwwroot/platform.js 一致，只改 URL，保留原始资源字节和运行时摘要。
            if ($path -match '^Fonts/.+\.bin$|^_framework/.+\.dat$') {
                $path = [IO.Path]::ChangeExtension($path, ".data")
            } elseif ($path -match '(LICENSE|LICENCE|NOTICES)\.txt$') {
                $path = [IO.Path]::ChangeExtension($path, ".md")
            }
            if ([IO.Path]::GetExtension($path) -notin $allowed -or !$names.Add($path)) {
                throw "Toy 不支持该资源类型或文件名重复 $path"
            }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive, $source, $path, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $archive.Dispose() }
    $bytes = (Get-Item -LiteralPath "$pending").Length
    if ($bytes -gt 50000000) { throw "ZIP 超过 Toy 默认 50 MB 上限" }
    [IO.File]::Move($pending, $zip)
    [pscustomobject]@{ Path = $zip; Files = $names.Count; Bytes = $bytes; SHA256 = (Get-FileHash -LiteralPath "$zip" -Algorithm SHA256).Hash }
} finally { Pop-Location }
