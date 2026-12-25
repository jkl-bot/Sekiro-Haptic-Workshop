param(
    [string]$Work = "$env:LOCALAPPDATA\SekiroRumble\build-v1",
    [string]$Out = "$PSScriptRoot\..\Full\data"
)
$ErrorActionPreference = "Stop"
$Work = (Resolve-Path -LiteralPath $Work).ProviderPath
$Out = [IO.Path]::GetFullPath($Out)
$tool = Join-Path $Work 'UXM Selective Unpack.exe'
if ((Get-FileHash -LiteralPath $tool).Hash -ne 'B9C7397E3530160A6EDA53E4438B75C1C6D1C47B70A503001FF55CD1175B0764') { throw 'Unexpected build tool version' }
$dll = [System.Reflection.Assembly]::LoadFrom($tool)
$null = $dll.GetType("UXM.FormFileView").GetField("SelectedFiles").GetValue($null)
[System.Threading.SynchronizationContext]::SetSynchronizationContext($null)
$null = $dll.GetType("UXM.Util").GetMethod("GetBHD5Game").ReturnType
$env:Path = "$Work\game;" + $env:Path
function Get-PayloadDigest([byte[]]$Buffer) {
    $hash = [System.Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($hash.ComputeHash($Buffer)) } finally { $hash.Dispose() }
}
function Save-SekiroContainer([string]$Relative,[string[]]$Entries) {
    $bundle = [SoulsFormats.BND4]::Read("$Work\game\$Relative")
    $target = Join-Path $Out $Relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    foreach ($entry in $Entries) {
        $f = @($bundle.Files | Where-Object { [IO.Path]::GetFileName($_.Name) -ceq $entry })
        if ($f.Length -ne 1) { throw "Cannot identify $entry" }
        $f[0].Bytes = [IO.File]::ReadAllBytes("$Work\patched\$entry")
    }
    $bundle.Write($target,[SoulsFormats.DCX+Type]::DCX_KRAK)
    $after = [SoulsFormats.BND4]::Read($target)
    if ($after.Files.Count -ne $bundle.Files.Count) { throw "Entry count changed" }
    for ($j=0; $j -lt $after.Files.Count; $j++) {
        $orig = $bundle.Files[$j]
        $f = $after.Files[$j]
        if ($f.Name -cne $orig.Name -or $f.ID -ne $orig.ID -or (Get-PayloadDigest $f.Bytes) -ne (Get-PayloadDigest $orig.Bytes)) { throw "Verification failed: $j" }
        $leaf = [IO.Path]::GetFileName($f.Name)
        if ($leaf -eq 'SpEffectParam.param') {
            $tab = [SoulsFormats.PARAM]::Read($f.Bytes)
            $tab.ApplyParamdef([SoulsFormats.PARAMDEF]::XmlDeserialize("$Work\SpEffect.xml"))
            if ($tab.Rows.Count -ne 3101) { throw 'Bad effect count' }
            foreach ($id in 3999700..3999704) {
                $row=$tab[$id]
                if ($row['saveCategory'].Value -ne -1 -or $row['vfxId'].Value -ne -1 -or $row['changeHpRate'].Value -ne 0 -or $row['effectTargetAttacker'].Value -ne [int]($id -in (3999700,3999701,3999704)) -or [Math]::Abs($row['effectEndurance'].Value-0.055) -gt 0.001) { throw "Marker error $id" }
            }
        }
        if ($leaf -eq 'AtkParam_Pc.param') {
            $tab = [SoulsFormats.PARAM]::Read($f.Bytes)
            $tab.ApplyParamdef([SoulsFormats.PARAMDEF]::XmlDeserialize("$Work\AtkParam.xml"))
            $counts = @(0,0,0,0,0)
            foreach ($row in $tab.Rows) {
                foreach ($col in 0..4) {
                    $id=$row["spEffectId$col"].Value
                    if ($id -ge 3999700 -and $id -le 3999704) { $counts[$id-3999700]++ }
                }
            }
            if (($counts -join ',') -ne '35,145,0,0,40') { throw 'Invalid weapon/item count' }
            if ($tab[7000150]['spEffectId0'].Value -ne 3999704 -or $tab[7000160]['spEffectId0'].Value -ne 3999704 -or $tab[5000100]['spEffectId0'].Value -ne 3999701) { throw 'Shuriken and chase marker mixup' }
        }
        if ($leaf -eq 'Bullet.param') {
            $tab = [SoulsFormats.PARAM]::Read($f.Bytes)
            $tab.ApplyParamdef([SoulsFormats.PARAMDEF]::XmlDeserialize("$Work\BulletParam.xml"))
            $counts = @(0,0)
            foreach ($row in $tab.Rows) {
                foreach ($col in 0..4) {
                    $id=$row["spEffectId$col"].Value
                    if ($id -eq 3999704) { $counts[0]++ }
                    if ($id -eq 3999701) { $counts[1]++ }
                }
                if ($row['spEffectIDForShooter'].Value -ge 3999700) { throw 'Invalid launch trigger' }
            }
            if (($counts -join ',') -ne '44,35') { throw 'Invalid projectile count' }
            foreach ($id in 700050,700060,700250,700260,700000,700010) {
                if ($tab[$id]['spEffectId0'].Value -ne 104012 -or $tab[$id]['spEffectId1'].Value -ne 3999704) { throw "Projectile marker error $id" }
            }
        }
    }
    Write-Output "Verified $($after.Files.Count) entries of $Relative"
}
Push-Location -LiteralPath $Work
try {
    python "$PSScriptRoot\build.py"
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    Save-SekiroContainer 'param\gameparam\gameparam.parambnd.dcx' @('SpEffectParam.param','AtkParam_Pc.param','Bullet.param')
    Save-SekiroContainer 'chr\c0000.anibnd.dcx' @('a50.tae','a76.tae')
} finally { Pop-Location }
