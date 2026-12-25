# Verify the share bundle without running its contents, extracting a file, or opening a game.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Zip,
    [string]$Preset,
    [switch]$Published
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$path=(Resolve-Path -LiteralPath $Zip).ProviderPath
if($Published -and (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne 'D9C67A8AB4AE81F90044EBF221B3B53367325BC858A2A3ECD997A130742CCCD4'){
    throw 'This is not the v4.0.0 release archive.'
}
$required=@(
    '只狼触感工坊.exe','安装与启动.exe','先读我.txt','Full/Rumble.exe','Full/SteamRumble.exe',
    'Full/DualSenseHost.exe','Full/SekiroPS5.dll','Full/full.me3','Full/dualsense.me3',
    '分享组件/动作差分.sw4','分享组件/生成组件.exe','runtime/me3-v0.14.0/bin/me3.exe',
    'runtime/me3-v0.14.0/bin/me3-launcher.exe','runtime/me3-v0.14.0/bin/me3_mod_host.dll',
    'runtime/me3-v0.14.0/LICENSE-APACHE','runtime/me3-v0.14.0/LICENSE-MIT',
    'Full/DualSense.ini','Full/DualSenseSticks.ini','Full/Rumble.ini'
)
$archive=[IO.Compression.ZipFile]::OpenRead($path)
$sha=[Security.Cryptography.SHA256]::Create()
try{
    if($archive.Entries.Count -ne ($required.Count+1)){throw 'Unexpected ZIP entry count'}
    $sum=$archive.GetEntry('SekiroWorkshop/SHA256.txt')
    if(!$sum -or $sum.Length -gt 65536){throw 'Invalid manifest'}
    $r=[IO.StreamReader]::new($sum.Open(),[Text.Encoding]::UTF8)
    try{$lines=@($r.ReadToEnd().TrimEnd() -split '\r?\n')}finally{$r.Dispose()}
    if($lines.Count -ne $required.Count){throw 'Unexpected manifest length'}
    foreach($rel in $required){
        $item=$archive.GetEntry("SekiroWorkshop/$rel")
        if(!$item -or $item.Length -lt 1 -or $item.Length -gt 32MB){throw "Missing or invalid $rel"}
        $stream=$item.Open()
        try{$hash=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}finally{$stream.Dispose()}
        if($lines -cnotcontains "$hash  $rel"){throw "Manifest mismatch for $rel"}
        if($Preset -and $rel -ceq 'Full/DualSense.ini' -and (Get-FileHash -LiteralPath $Preset -Algorithm SHA256).Hash -ne $hash){
            throw 'Standalone preset does not match the ZIP.'
        }
    }
    Write-Output "PASS $($required.Count) files and one SHA256.txt. No unlisted entries."
    if($Preset){Write-Output 'PASS standalone preset matches Full/DualSense.ini byte for byte.'}
}finally{
    $sha.Dispose()
    $archive.Dispose()
}
