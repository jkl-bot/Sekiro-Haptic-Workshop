param(
    [string]$Source = $PSScriptRoot,
    [string]$Actions = "",
    [string]$StagedMaps = "",
    [string]$Output = "$env:LOCALAPPDATA\SekiroRumble\dualsense\checked"
)
# Offline build and simulation suite. Does not deploy or start any game or device.
$ErrorActionPreference='Stop'
$Source=(Resolve-Path -LiteralPath $Source).ProviderPath
$Output=[IO.Path]::GetFullPath($Output)
[void][IO.Directory]::CreateDirectory($Output)
$base=Split-Path -Parent $Source
if(!$Actions){$Actions=Join-Path $base 'tests\fixtures\DualSense动作事件.csv'}
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc=Join-Path $fx csc.exe
$refs=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/r:Microsoft.CSharp.dll')
$shared=@('SensePad.cs','SenseWire.cs','Motors.cs','SenseEffects.cs','VoiceCoils.cs','Grip.cs','Tuning.cs','HandTest.cs','Sticks.cs','Profiles.cs','WorkshopLink.cs')|ForEach-Object {Join-Path $Source $_}
$ui=@('/r:System.Xaml.dll','/r:System.Xml.dll',"/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\PresentationCore.dll",
    '/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll',"$Source\ShareBundle.cs","$Source\StudioProfiles.cs","$Source\SenseSession.cs","$Source\StudioArt.cs","$Source\StudioParams.cs","$Source\Studio.cs","/resource:$Source\Studio.xaml,Studio.xaml")
$runtime=@("$Source\LiveWorkshop.cs","$Source\LandingTracker.cs","$Source\SenseGame.cs","$Source\Rumble.cs","$Source\PadHost.cs","$Source\PadLink.cs")
function Invoke-BuildCommand([string]$Tool,[string[]]$Flags) {
    & $Tool @Flags
    if($LASTEXITCODE -ne 0){throw "Offline build failure $Tool ($LASTEXITCODE)"}
}
Invoke-BuildCommand $csc ($refs+@('/main:Program',"/out:$Output\Rumble.exe")+$shared+$runtime)
Invoke-BuildCommand $csc ($refs+@('/target:winexe','/main:PadHost',"/out:$Output\DualSenseHost.exe")+$shared+$runtime)
Invoke-BuildCommand $csc ($refs+@('/target:winexe','/main:Studio',"/win32icon:$Source\Studio.ico","/out:$Output\Studio.exe")+$shared+$ui)
Invoke-BuildCommand "$Output\Rumble.exe" @('--test')
$motorConfig=Join-Path $base 'config\Rumble.ini'
$snap=Join-Path $base 'tests\presets\DualSense-3.6-snap.ini'
$fixture=Join-Path $Output 'fixture'
[void][IO.Directory]::CreateDirectory($fixture)
[IO.File]::WriteAllText("$fixture\DualSense.ini","[DualSense]"+[Environment]::NewLine+"Flight=0"+[Environment]::NewLine)
foreach($test in 'ImpactCheck','GameCheck','InputCheck','HandsCheck','ViewCheck','SenseCheck'){
    $files=$shared
    $options=@()
    switch($test) {
        'ImpactCheck' {$files+=$runtime;$options=@($motorConfig)}
        'GameCheck' {$files+=$runtime;$options=@($Actions);if(Test-Path -LiteralPath $snap){$options+=$snap}}
        'InputCheck' {$files+=$runtime}
        'HandsCheck' {$options=@($Output)}
        'ViewCheck' {$files+=$ui;$options=@($fixture,$Output,(Join-Path $base 'config'))}
        'SenseCheck' {$options=@($motorConfig,"$Output\sample-hid.bin")}
    }
    Invoke-BuildCommand $csc ($refs+@("/main:$test","/out:$Output\$test.exe")+$files+@("$Source\$test.cs"))
    Invoke-BuildCommand "$Output\$test.exe" $options
}
$movement=Join-Path $base 'tests\fixtures\DualSense移动与忍杀.csv'
$travel=Join-Path $base 'tests\presets\DualSense-3.7-motion.ini'
if((Test-Path -LiteralPath $movement) -and (Test-Path -LiteralPath $travel)){
    Invoke-BuildCommand $csc ($refs+@('/main:MotionCheck',"/out:$Output\MotionCheck.exe")+$shared+$runtime+@("$Source\MotionCheck.cs"))
    Invoke-BuildCommand "$Output\MotionCheck.exe" @($movement,$travel)
}
$flight=Join-Path $base 'tests\fixtures\DualSense跳跃与落地.csv'
$pull=Join-Path $base 'tests\fixtures\DualSense忍杀拔刀.csv'
$latest=Join-Path $base 'tests\presets\DualSense-3.8-landing.ini'
if($StagedMaps){
    $flight=Join-Path $StagedMaps 'AirMap.csv'
    $pull=Join-Path $StagedMaps 'BladeMap.csv'
    $latest=Join-Path $Output 'DualSense.ini'
}
if((Test-Path -LiteralPath $flight) -and (Test-Path -LiteralPath $pull) -and (Test-Path -LiteralPath $latest)){
    Invoke-BuildCommand $csc ($refs+@('/main:AirCheck',"/out:$Output\AirCheck.exe")+$shared+$runtime+@("$Source\AirCheck.cs"))
    Invoke-BuildCommand "$Output\AirCheck.exe" @($movement,$flight,$pull,$latest,$travel)
    Invoke-BuildCommand "$Output\MotionCheck.exe" @($movement,$latest)
}
$utility=Join-Path $base 'tests\fixtures\DualSense葫芦与忍具.csv'
$stick=Join-Path $base 'tests\presets\DualSenseSticks-3.9.ini'
$defaultProfile=Join-Path $base 'config\DualSense.ini'
if($StagedMaps){
    $utility=Join-Path $StagedMaps 'UtilityMap.csv'
    $stick=Join-Path $Output 'DualSenseSticks.ini'
}
if((Test-Path -LiteralPath $utility) -and (Test-Path -LiteralPath $stick) -and (Test-Path -LiteralPath $defaultProfile)){
    Invoke-BuildCommand $csc ($refs+@('/main:UtilityCheck',"/out:$Output\UtilityCheck.exe")+$shared+$runtime+@("$Source\UtilityCheck.cs"))
    Invoke-BuildCommand "$Output\UtilityCheck.exe" @($utility,$defaultProfile,$stick)
    Invoke-BuildCommand $csc ($refs+@('/main:ProfileCheck',"/out:$Output\ProfileCheck.exe")+$shared+$runtime+$ui+@("$Source\ProfileCheck.cs"))
    Invoke-BuildCommand "$Output\ProfileCheck.exe" @($Output,$defaultProfile,$stick)
}
$saved=Join-Path $base 'tests\presets\DualSense-3.2-confirmed.ini'
$sharper=Join-Path $base 'tests\presets\DualSense-3.4-impact.ini'
if((Test-Path -LiteralPath $saved) -and (Test-Path -LiteralPath $sharper)){
    Invoke-BuildCommand $csc ($refs+@("/main:RouteCheck","/out:$Output\RouteCheck.exe")+$shared+@("$Source\RouteCheck.cs"))
    Invoke-BuildCommand "$Output\RouteCheck.exe" @($saved,$sharper)
}
$native=[scriptblock]::Create([IO.File]::ReadAllText("$Source\BuildPad.ps1"))
& $native -Source $Source -Output $Output
Write-Output "Build and simulation complete: $Output"
