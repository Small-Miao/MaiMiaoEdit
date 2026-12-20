# 上游 https://github.com/re-poem/MajdataViewX · minepig 与 MajdataViewX 团队。烟花来自青山散人。
# 传入指定提交的本地检出目录。只补充缺失文件，不改动原有皮肤。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Source,
    [string]$Skin = (Join-Path (Split-Path -Parent "$PSScriptRoot") "Skin"),
    [switch]$VerifyOnly
)

$ErrorActionPreference = "Stop"
$revision = "9c7100c32705f99f05a55cf36e1e036afb2d1844"
$Source = (Resolve-Path -LiteralPath "$Source").Path
$Skin = (Resolve-Path -LiteralPath "$Skin").Path
$target = Join-Path "$Skin" "MajdataViewX"
$classic = if (Test-Path -LiteralPath "$Skin/sd" -PathType Container) { Join-Path "$Skin" "sd" } else { $Skin }
if ((git -C "$Source" rev-parse HEAD) -ne $revision) { throw "请使用 MajdataViewX 提交 $revision" }
$files = @(git -C "$Source" ls-tree -r --name-only HEAD -- "Assets/StreamingAssets/Skin" | Where-Object { $_.EndsWith(".png") })
if ($files.Count -ne 203) { throw "上游 Skin 文件清单不完整" }
$effects = @("Circle", "ColorBall", "Firework", "Hex_Perfect", "Star_Perfect", "TouchEffectCircle", "TouchEffectStar_1", "TouchEffectStar_2")
$files += @($effects | ForEach-Object { "Assets/Sprites/Effect/$_.png" })
$modified = git -C "$Source" status --porcelain --untracked-files=no -- "Assets/StreamingAssets/Skin" "Assets/Sprites/Effect"
if ($LASTEXITCODE -ne 0 -or $modified) { throw "上游贴图有改动或检出不完整" }
if (!$VerifyOnly) { New-Item -Path "$target" -ItemType Directory -Force | Out-Null }

$shared = 0
$seen = @{}
foreach ($path in $files) {
    $name = Split-Path -Leaf "$path"
    # 指引线 Slide.png 与轨道 slide.png 在不区分大小写的文件系统中同名。
    if ($path -like "*/NoteGuideSkins/*") { $name = "Guide_$name" }
    if ($seen.ContainsKey($name)) { throw "重名贴图 $name" }
    $seen[$name] = $true
    $inputPath = Join-Path "$Source" "$path"
    $basePath = Join-Path "$classic" "$name"
    $outputPath = Join-Path "$target" "$name"
    $hash = (Get-FileHash -LiteralPath "$inputPath" -Algorithm SHA256).Hash
    if (!(Test-Path -LiteralPath "$outputPath" -PathType Leaf)) {
        if ((Test-Path -LiteralPath "$basePath" -PathType Leaf) -and (Get-FileHash -LiteralPath "$basePath" -Algorithm SHA256).Hash -eq $hash) {
            $shared++
            continue
        }
        if ($VerifyOnly) { throw "缺少贴图 $name" }
        Copy-Item -LiteralPath "$inputPath" -Destination "$outputPath" -Force
    }
    if ((Get-FileHash -LiteralPath "$outputPath" -Algorithm SHA256).Hash -ne $hash) {
        throw "贴图与指定提交不同，已保留原文件 $name"
    }
}
Write-Output "MajdataViewX $revision 通过校验。共 $($files.Count) 张，复用 $shared 张，独立目录 $($files.Count - $shared) 张。"
