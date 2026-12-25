param(
    [string]$Source=$PSScriptRoot,
    [Parameter(Mandatory=$true)][string]$Output
)
$ErrorActionPreference='Stop'
$Source=(Resolve-Path -LiteralPath $Source).ProviderPath
[void][IO.Directory]::CreateDirectory($Output)
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc=Join-Path $fx csc.exe
$refs=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
$wpf=@('/r:System.Xaml.dll','/r:System.Xml.dll',"/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\PresentationCore.dll")
& $csc @refs "/out:$Output\生成组件.exe" "$Source\PackInfo.cs" "$Source\PrepareAssets.cs"
if($LASTEXITCODE){throw 'worker build'}
& $csc @refs @wpf /target:winexe "/win32icon:$Source\Studio.ico" "/out:$Output\安装与启动.exe" "$Source\PackInfo.cs" "$Source\Setup.cs" "/resource:$Source\Setup.xaml,Setup.xaml"
if($LASTEXITCODE){throw 'window build'}
& $csc @refs @wpf "/out:$Output\SetupCheck.exe" "$Source\PackInfo.cs" "$Source\Setup.cs" "/resource:$Source\Setup.xaml,Setup.xaml"
if($LASTEXITCODE){throw 'setup test build'}
& $csc @refs /main:ShareCommand "/out:$Output\ShareCommand.exe" "$Source\ShareBundle.cs" "$Source\Profiles.cs" "$Source\Sticks.cs" "$Source\SenseEffects.cs" "$Source\Tuning.cs" "$Source\SenseWire.cs" "$Source\SensePad.cs"
if($LASTEXITCODE){throw 'export command build'}
