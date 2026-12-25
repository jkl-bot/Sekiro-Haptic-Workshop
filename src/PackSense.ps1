param(
    [string]$Work = "$env:LOCALAPPDATA\SekiroRumble\build-v1",
    [string]$Source=$PSScriptRoot,
    [string]$Stage="$env:LOCALAPPDATA\SekiroRumble\dualsense"
)
$ErrorActionPreference = "Stop"
$Work = (Resolve-Path -LiteralPath $Work).ProviderPath
$Out = [IO.Path]::Combine($Stage,"package")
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
        $f[0].Bytes = [IO.File]::ReadAllBytes("$Stage\patch\$entry")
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
            if ($tab.Rows.Count -ne 3141) { throw 'Bad effect count' }
            foreach ($id in 3999700..3999744) {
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
function Set-SonyAlias([string]$text,[string]$target,[string]$source,[string]$reference=$text) {
    $dest=[regex]::Matches($text,'<SubTexture name="'+[regex]::Escape($target)+'\.png"[^>]+/>')
    $src=[regex]::Matches($reference,'<SubTexture name="'+[regex]::Escape($source)+'\.png"[^>]+/>')
    if($dest.Count -ne 1 -or $src.Count -ne 1){throw "Invalid key mapping $target $source"}
    return $text.Replace($dest[0].Value,$src[0].Value.Replace('name="'+$source+'.png"','name="'+$target+'.png"'))
}
function Set-SonyKeys([string]$text,[int]$expected) {
    $all=[regex]::Matches($text,'name="(KG_[^"]+\.png)"')|ForEach-Object { $_.Groups[1].Value }
    $pairs=@($all|Where-Object {$_ -clike 'KG_PS4_*' -and ($all -ccontains $_.Replace('KG_PS4_','KG_'))})
    if($pairs.Count -ne $expected){throw 'Unexpected icon atlas'}
    foreach ($key in $pairs) {
        $sony=[IO.Path]::GetFileNameWithoutExtension($key)
        $text=Set-SonyAlias $text $sony.Replace('KG_PS4_','KG_') $sony
    }
    return $text
}
function Save-Prompts([string]$quality,[string]$hash) {
    $relative="menu\$quality\01_common.sblytbnd.dcx"
    $file=Join-Path $Stage $relative
    if((Get-FileHash -LiteralPath $file).Hash -ne $hash){throw 'Unexpected stock interface version'}
    $bundle=[SoulsFormats.BND4]::Read($file)
    if($bundle.Files.Count -ne 44){throw 'Unexpected interface size'}
    $enc=[Text.UTF8Encoding]::new($false,$true)
    $changes=0
    $reference=$enc.GetString(@($bundle.Files|Where-Object {[IO.Path]::GetFileName($_.Name) -ceq 'SB_Operating_03.layout'})[0].Bytes)
    foreach ($item in $bundle.Files) {
        $name=[IO.Path]::GetFileName($item.Name)
        if($name -notin 'SB_KG.layout','SB_KG_Big.layout','SB_Operating.layout','SB_Operating_02.layout','SB_Operating_03.layout'){continue}
        $before=$enc.GetString($item.Bytes)
        $after=$before
        if($name -eq 'SB_Operating.layout'){
            foreach($k in 'LR','LR_Batt','Trigger','Trigger_Batt'){
                $after=Set-SonyAlias $after ('MENU_X1_'+$k) ('MENU_PS4_'+$k)
            }
            $after=Set-SonyAlias $after 'MENU_Cross' 'MENU_Cross_PS4'
            $after=Set-SonyAlias $after 'MENU_Cross_Batt' 'MENU_Cross_PS4_Batt'
            $n=6
        }elseif($name -like 'SB_Operating_*'){
            $after=$before.Replace('imagePath="SB_Operating_02.png"','imagePath="SB_Operating_03.png"')
            $after=Set-SonyAlias $after 'MENU_XboxOne_TEST' 'MENU_PS4_03' $reference
            $n=1
        }else{
            $n=if($name -eq 'SB_KG.layout'){23}else{4}
            $after=Set-SonyKeys $before $n
            if((Set-SonyKeys $after $n) -cne $after){throw 'Icon aliases are inconsistent'}
        }
        if($before -ceq $after){throw "No changes to $name"}
        if((Get-PayloadDigest $item.Bytes) -ne (Get-PayloadDigest $enc.GetBytes($before))){throw 'Wrong charset'}
        $item.Bytes=$enc.GetBytes($after)
        $changes+=$n
    }
    if($changes -ne 35){throw 'Expected 27 key and 8 settings references per quality'}
    $dest=Join-Path $Out $relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    $bundle.Write($dest,[SoulsFormats.DCX+Type]::DCX_KRAK)
    $read=[SoulsFormats.BND4]::Read($dest)
    if($read.Files.Count -ne $bundle.Files.Count){throw 'Prompt entries missing'}
    for($j=0;$j -lt $read.Files.Count;$j++){
        $a=$bundle.Files[$j]
        $b=$read.Files[$j]
        if($a.Name -cne $b.Name -or $a.ID -ne $b.ID -or (Get-PayloadDigest $a.Bytes) -ne (Get-PayloadDigest $b.Bytes)){throw "Layout check failed at $j"}
    }
    Write-Output "$quality quality, 27 PS prompts and 8 PS settings aliases, 44 verified layouts"
}
function Save-DualSenseDamage {
    # Prevent the stock 10-frame cue from masking the short feedback.
    # Change six non-zero amplitude bytes, only in slot 0, in this profile.
    $relative='other\default.rumblebnd.dcx'
    $a=Join-Path "$Work\game" $relative
    if((Get-FileHash -LiteralPath $a).Hash -ne 'A5E3FA82DA8BD160BC41E7F145234364726C2CAE01DB0436423955B1E86D16E1'){throw 'Unknown rumble bank'}
    $src=[SoulsFormats.BND4]::Read($a)
    $edit=[SoulsFormats.BND4]::Read($a)
    $r=@($edit.Files|Where-Object { [IO.Path]::GetFileName($_.Name) -ceq 'padRumble.rmb' })
    if($r.Length -ne 1 -or $src.Files.Count -ne 43){throw 'Unexpected controller bank'}
    [byte[]]$b=$r[0].Bytes
    if([BitConverter]::ToInt32($b,0) -ne 256 -or [BitConverter]::ToInt32($b,4) -ne 16 -or [BitConverter]::ToInt32($b,16) -ne 196611){throw 'Unexpected rumble header'}
    $allow=@()
    foreach($q in @(0,1)){
        $baseOffset=[BitConverter]::ToInt32($b,24+$q*4)
        if($baseOffset -ne (4112+24*$q)){throw 'Unexpected motor offset'}
        foreach($n in 0..2){
            foreach($j in 4,5){
                $offset=$baseOffset+8*$n+$j
                if($b[$offset] -gt 0){$allow+=$offset;$b[$offset]=0}
            }
        }
    }
    if($allow.Count -ne 6){throw 'Unexpected amplitudes'}
    $r[0].Bytes=$b
    $dest=Join-Path $Out $relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    $edit.Write($dest,[SoulsFormats.DCX+Type]::DCX_KRAK)
    $read=[SoulsFormats.BND4]::Read($dest)
    if($read.Files.Count -ne $src.Files.Count){throw 'Missing entries'}
    for($j=0;$j -lt $read.Files.Count;$j++){
        $one=$src.Files[$j]
        $two=$read.Files[$j]
        if($one.Name -cne $two.Name -or $one.ID -ne $two.ID){throw 'Entry metadata changed'}
        [byte[]]$expected=$one.Bytes.Clone()
        if([IO.Path]::GetFileName($two.Name) -ceq 'padRumble.rmb'){
            foreach($idx in $allow){$expected[$idx]=0}
        }
        if((Get-PayloadDigest $expected) -ne (Get-PayloadDigest $two.Bytes)){throw 'Unexpected change to rumble or camera data'}
    }
    Write-Output 'Verified controller slot 0 gain only. 255 other slots and 42 camera files unchanged.'
}
$env:PYTHONDONTWRITEBYTECODE='1'
$env:PYTHONIOENCODING='utf-8'
Push-Location -LiteralPath $Work
try {
    python "$Source\SenseBuild.py" "$Stage\patch"
    if ($LASTEXITCODE -ne 0) { throw 'Action build failed' }
    Save-SekiroContainer 'param\gameparam\gameparam.parambnd.dcx' @('SpEffectParam.param','AtkParam_Pc.param','Bullet.param')
    $extra=@(Import-Csv -LiteralPath "$Stage\patch\MotionMap.csv" -Encoding UTF8 | ForEach-Object {$_.TAE} | Sort-Object -Unique)
    if($extra.Count -ne 33 -or $extra -notcontains 'a10.tae' -or $extra -notcontains 'a200.tae'){throw 'Movement tracks missing'}
    $events=@((@('a00.tae','a50.tae')+@(70..79 | ForEach-Object {'a'+$_+'.tae'})+$extra)|Sort-Object -Unique)
    Save-SekiroContainer 'chr\c0000.anibnd.dcx' $events
    Save-DualSenseDamage
    Save-Prompts hi 74EFA9CC8C117ECD83AA7E524A6E1F847B61A543D8EEFCF81E67967C09ACE3FA
    Save-Prompts low 625787AA8215AD06B18D4653C8F4D9F164C0C9FB554509D0F989FE4D04E555A9
} finally { Pop-Location }
