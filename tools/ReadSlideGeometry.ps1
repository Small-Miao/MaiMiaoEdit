# 仅提取指定版本 MajdataView 预制体中有序的轨迹变换，保留数据来源。
$ErrorActionPreference="Stop"
$root=Join-Path -Path "$PSScriptRoot" -ChildPath ".."
$source=Join-Path -Path "$root" -ChildPath "reference/MajdataView"
if ((git -C "$source" rev-parse HEAD) -ne "5786452b45647eb15229ad601dab959288c0d88a") {throw "请使用固定参考版本"}
$result=[ordered]@{}
foreach($file in Get-ChildItem -Path "$source/Assets/SlidePrefab" -Filter "*.prefab"){
    $src=Get-Content -LiteralPath "$($file.FullName)" -Raw -Encoding UTF8
    $parts=@{}
    $ids=@()
    foreach($match in [regex]::Matches($src,'(?ms)^--- !u!4 &(\d+)\r?\n(.*?)(?=^--- |\z)')){
        $id=$match.Groups[1].Value
        $body=$match.Groups[2].Value
        if($body.Contains("m_Father: {fileID: 0}")){
            $ids=@([regex]::Matches($body,'(?m)^  - \{fileID: (\d+)\}') | ForEach-Object {$_.Groups[1].Value})
        }
        $pos=[regex]::Match($body,'m_LocalPosition: \{x: ([^,]+), y: ([^,]+)')
        $angle=[regex]::Match($body,'m_LocalEulerAnglesHint: \{x: [^,]+, y: [^,]+, z: ([^}]+)')
        $flip=if($body.Contains("m_LocalScale: {x: -1,")){-1}else{1}
        $parts[$id]=@([double]$pos.Groups[1].Value,[double]$pos.Groups[2].Value,[double]$angle.Groups[1].Value,$flip)
    }
    if($ids.Count -lt 2){throw "$file 无数据"}
    $key=($file.BaseName -replace '^(Star_|Slide_)','' -replace '_','').ToLowerInvariant()
    $result[$key]=[Collections.Generic.List[object]]::new()
    foreach($id in $ids[0..($ids.Count-2)]){
        if(!$parts.ContainsKey($id)){throw "$file 缺少 $id"}
        $result[$key].Add($parts[$id])
    }
    "$key $($result[$key].Count)  $($result[$key][0])"
}
$result | ConvertTo-Json -Depth 6 -Compress | Set-Content -LiteralPath "$root/MaiEditor.Rulesets.Mai/SlideGeometry.json" -Encoding utf8NoBOM -Force
Copy-Item -LiteralPath "$source/LICENSE" -Destination "$root/MaiEditor.Resources/MajdataView-LICENSE.txt" -Force
