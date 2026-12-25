# Windows PowerShell 5.1, .NET Framework 4.8 and Visual C++ x64.
# Builds into out/ only. No game, network, Steam changes, or controller required.
[CmdletBinding()]
param(
    [string]$ReleaseZip
)
$ErrorActionPreference='Stop'
$Root=$PSScriptRoot
$source=Join-Path $Root 'src'
$out=Join-Path $Root 'out'
$bin=Join-Path $out 'bin'
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(!(Test-Path -LiteralPath $csc)){throw 'Missing .NET Framework x64 compiler.'}
if($ReleaseZip){
    $ReleaseZip=(Resolve-Path -LiteralPath $ReleaseZip).ProviderPath
    $expected='D9C67A8AB4AE81F90044EBF221B3B53367325BC858A2A3ECD997A130742CCCD4'
    if((Get-FileHash -LiteralPath $ReleaseZip -Algorithm SHA256).Hash -ne $expected){throw 'Use the original v4.0.0 full release ZIP.'}
}
foreach($file in @('config\DualSense.ini','config\Rumble.ini','config\DualSenseSticks.ini',
    'tests\fixtures\DualSense动作事件.csv','tests\fixtures\DualSense移动与忍杀.csv',
    'tests\fixtures\DualSense跳跃与落地.csv','tests\fixtures\DualSense忍杀拔刀.csv',
    'tests\fixtures\DualSense葫芦与忍具.csv','tests\presets\DualSense-3.2-confirmed.ini',
    'tests\presets\DualSense-3.4-impact.ini','tests\presets\DualSense-3.6-snap.ini',
    'tests\presets\DualSense-3.7-motion.ini','tests\presets\DualSense-3.8-landing.ini',
    'tests\presets\DualSenseSticks-3.9.ini')){
    if(!(Test-Path -LiteralPath (Join-Path $Root $file) -PathType Leaf)){throw "Missing fixture $file"}
}
[void][IO.Directory]::CreateDirectory($bin)
Push-Location -LiteralPath $bin
try {
    & "$source\BuildSense.ps1" -Source $source -Output $bin
    & "$source\BuildShare.ps1" -Source $source -Output $bin
    & $csc /nologo /codepage:65001 /platform:x64 /optimize+ /target:winexe /r:System.Windows.Forms.dll "/out:$bin\SteamRumble.exe" "$source\SteamRumble.cs"
    if($LASTEXITCODE){throw 'Steam launcher build failed'}
    & $csc /nologo /codepage:65001 /platform:x64 /optimize+ "/out:$bin\RealParity.exe" "$source\RealParity.cs"
    if($LASTEXITCODE){throw 'Parity test build failed'}
    & "$bin\RealParity.exe" "$bin\Studio.exe" "$bin\DualSenseHost.exe" "$Root\config\DualSense.ini"
    if($LASTEXITCODE){throw 'Editor and host outputs differ'}
} finally { Pop-Location }
if(!$ReleaseZip){Write-Output "Build and checks complete. Binaries in $bin";return}

# Import only the six pinned non-source inputs. Never copy a local game or user profile.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$dist=Join-Path $out 'SekiroWorkshop'
foreach($dir in @('Full','分享组件','runtime\me3-v0.14.0\bin')){
    [void][IO.Directory]::CreateDirectory((Join-Path $dist $dir))
}
$archive=[IO.Compression.ZipFile]::OpenRead($ReleaseZip)
try{
    foreach($name in @('分享组件/动作差分.sw4','runtime/me3-v0.14.0/LICENSE-MIT',
        'runtime/me3-v0.14.0/LICENSE-APACHE','runtime/me3-v0.14.0/bin/me3.exe',
        'runtime/me3-v0.14.0/bin/me3-launcher.exe','runtime/me3-v0.14.0/bin/me3_mod_host.dll')){
        $entry=$archive.GetEntry("SekiroWorkshop/$name")
        if(!$entry){throw "Missing $name"}
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $dist $name),$true)
    }
}finally{$archive.Dispose()}
Copy-Item -LiteralPath "$bin\Studio.exe" -Destination "$dist\只狼触感工坊.exe"
Copy-Item -LiteralPath "$bin\安装与启动.exe" -Destination "$dist\安装与启动.exe"
Copy-Item -LiteralPath "$bin\生成组件.exe" -Destination "$dist\分享组件\生成组件.exe"
Copy-Item -LiteralPath "$Root\docs\先读我.txt" -Destination "$dist\先读我.txt"
foreach($file in @('SteamRumble.exe','Rumble.exe','DualSenseHost.exe','SekiroPS5.dll')){
    Copy-Item -LiteralPath "$bin\$file" -Destination "$dist\Full\$file"
}
foreach($file in @('Rumble.ini','DualSense.ini','DualSenseSticks.ini','dualsense.me3','full.me3')){
    Copy-Item -LiteralPath "$Root\config\$file" -Destination "$dist\Full\$file"
}
$package=Join-Path $out 'Sekiro-Haptic-Workshop-local-win-x64.zip'
& "$bin\ShareCommand.exe" $dist $package
if($LASTEXITCODE){throw 'Package creation failed'}
Write-Output "Local build packaged in $package"
