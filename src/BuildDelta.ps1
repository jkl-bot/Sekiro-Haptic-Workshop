param(
    [string]$Work="$env:LOCALAPPDATA\SekiroRumble\build-v1",
    [string]$Sandbox="$env:LOCALAPPDATA\SekiroRumble\dualsense",
    [string]$Source=$PSScriptRoot,
    [string]$Full="$PSScriptRoot\..\Full",
    [Parameter(Mandatory=$true)][string]$Output
)
# Developer only. Input folders contain local original files and verified
# target packages. Package only the output .sw4 instructions, never the
# intermediate data used to compare both copies.
$ErrorActionPreference='Stop'
$bin=[IO.Path]::GetFullPath($Output)
$dev=(Resolve-Path -LiteralPath $Source).ProviderPath
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
[void][IO.Directory]::CreateDirectory($bin)
$tool="$work\UXM Selective Unpack.exe"
if((Get-FileHash -LiteralPath $tool).Hash -ne 'B9C7397E3530160A6EDA53E4438B75C1C6D1C47B70A503001FF55CD1175B0764'){throw 'Unexpected version of UXM'}
if((Get-FileHash -LiteralPath "$work\game\oo2core_6_win64.dll").Hash -ne '988E8226D129B03011A96F51B476E86D38C0C3E817266375A78A7CF3B85D93C4'){throw 'Unexpected local codec'}
$dll = [System.Reflection.Assembly]::LoadFrom($tool);$null = $dll.GetType("UXM.FormFileView").GetField("SelectedFiles").GetValue($null)
[System.Threading.SynchronizationContext]::SetSynchronizationContext($null)
$null = $dll.GetType("UXM.Util").GetMethod("GetBHD5Game").ReturnType
$env:Path="$work\game;"+$env:Path
$patch=Join-Path $bin "changes";[void][IO.Directory]::CreateDirectory($patch)
$spec=@('chr\c0000.anibnd.dcx','param\gameparam\gameparam.parambnd.dcx','menu\hi\01_common.sblytbnd.dcx','menu\low\01_common.sblytbnd.dcx','other\default.rumblebnd.dcx')
$i=0
foreach($kind in @('dualsense','data')){
    foreach($rel in $spec){
        if($kind -eq 'data' -and $rel -notin $spec[0..1]){continue}
        $file=Join-Path "$full\$kind" $rel
        if(!(Test-Path -LiteralPath $file)){throw "Missing staged target $file"}
        $base=if($rel.StartsWith('menu')){Join-Path $sandbox $rel}else{Join-Path "$work\game" $rel}
        $a=[SoulsFormats.DCX]::Decompress($base)
        $t=[SoulsFormats.DCX+Type]::Unknown
        $b=[SoulsFormats.DCX]::Decompress($file,[ref]$t)
        $rebuilt=[SoulsFormats.DCX]::Compress($b,$t)
        $hash=(Get-FileHash -LiteralPath $file).Hash
        $again=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($rebuilt)).Replace('-','')
        if($hash -ne $again){throw "roundtrip changed $rel"}
        "$i $kind\$rel $($a.Length) $($b.Length) $t $hash"
        [IO.File]::WriteAllBytes("$patch\$i.raw",$a)
        [IO.File]::WriteAllBytes("$patch\$i.edit",$b)
        [IO.File]::WriteAllText("$patch\$i.spec","$kind\$rel"+"|"+(Get-FileHash -LiteralPath $base).Hash+"|"+$hash+"|"+$t,[Text.Encoding]::ASCII)
        $i++
    }
}

if($i -ne 7){throw 'Missing inputs'}
& $csc /nologo /codepage:65001 /optimize+ /platform:x64 /r:System.IO.Compression.dll "/out:$bin\MakePatch.exe" "$dev\MakePatch.cs"
if($LASTEXITCODE){throw 'Difference tool failed to build'}
& "$bin\MakePatch.exe" "$bin\changes" "$bin\动作差分.sw4"
if($LASTEXITCODE){throw 'Failed to generate the patch'}
$digest=(Get-FileHash -LiteralPath "$bin\动作差分.sw4").Hash
if(![IO.File]::ReadAllText("$dev\PackInfo.cs").Contains($digest)){throw "New difference file hash $digest. Compare against verified local game before release."}
"Verified: $digest"
