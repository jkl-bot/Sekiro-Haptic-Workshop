param(
    [string]$Source=$PSScriptRoot,
    [string]$Output="$env:LOCALAPPDATA\SekiroRumble\dualsense\checked"
)
$ErrorActionPreference='Stop'
[void][IO.Directory]::CreateDirectory($Output)
$vswhere=Join-Path "${env:ProgramFiles(x86)}" "Microsoft Visual Studio\Installer\vswhere.exe"
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vs){throw 'Visual C++ x64 toolset missing'}
$vc=(Get-ChildItem -LiteralPath "$vs\VC\Tools\MSVC" -Directory|Sort-Object {[version]$_.Name} -Descending|Select-Object -First 1).FullName
$sdk=Get-ItemPropertyValue -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -Name KitsRoot10
$version=(Get-ChildItem -LiteralPath "$sdk\Include" -Directory|Where-Object {Test-Path "$($_.FullName)\um\dinput.h"}|Sort-Object {[version]$_.Name} -Descending|Select-Object -First 1).Name
$bin="$vc\bin\Hostx64\x64"
$opts=@('/nologo','/std:c++17','/utf-8','/EHsc','/O2','/W4','/MT','/GS','/DUNICODE','/D_UNICODE',"/I$vc\include","/I$sdk\Include\$version\ucrt","/I$sdk\Include\$version\um","/I$sdk\Include\$version\shared")
$libs=@('/link','/nologo','/DYNAMICBASE','/NXCOMPAT','/INCREMENTAL:NO',"/LIBPATH:$vc\lib\x64","/LIBPATH:$sdk\Lib\$version\ucrt\x64","/LIBPATH:$sdk\Lib\$version\um\x64",'dxguid.lib','uuid.lib','kernel32.lib','user32.lib')
$target=Join-Path $Source 'SekiroPS5.cpp'
& "$bin\cl.exe" @opts /DCHECK_PAD_ABI "$target" "/Fo$Output\PadABI.obj" "/Fe$Output\PadABI.exe" @libs dinput8.lib
if($LASTEXITCODE){throw 'Input test compile failed'}
& "$Output\PadABI.exe"
if($LASTEXITCODE){throw "Pad ABI failure $LASTEXITCODE"}
& "$bin\cl.exe" @opts /LD "$target" "/Fo$Output\SekiroPS5.obj" "/Fe$Output\SekiroPS5.dll" @libs
if($LASTEXITCODE){throw 'Input module compile failed'}
