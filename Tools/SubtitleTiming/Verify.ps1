param([Parameter(Mandatory)][string]$Exe,[Parameter(Mandatory)][string]$Folder)
$ErrorActionPreference="Stop"
$target=New-Item -ItemType Directory -Path $Folder
$rand=[Random]::new(37)
$starts=for($i=0;$i -lt 190;$i++){8000+$i*5600+$rand.Next(0,2500)}
foreach($extension in 'ass','srt'){
    foreach($offset in 0,3200){
        $lines=if($extension -eq 'ass'){'[Script Info]';'[Events]';'Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text'}
        $lines+=for($n=0;$n -lt $starts.Count;$n++){
            $t=[timespan]::FromMilliseconds($starts[$n]+$offset)
            $u=$t+[timespan]::FromMilliseconds(1600)
            if($extension -eq 'ass'){
                'Dialogue: 0,'+$t.ToString('h\:mm\:ss\.ff')+','+$u.ToString('h\:mm\:ss\.ff')+',Default,,0,0,0,,校准样本 '+$n
            }else{
                "$($n+1)";$t.ToString('hh\:mm\:ss\,fff')+' --> '+$u.ToString('hh\:mm\:ss\,fff');"校准样本 $n";''
            }
        }
        $lines|Set-Content -LiteralPath "$target/$offset.$extension" -Encoding utf8
    }
    $src="$target/0.$extension";$ref="$target/3200.$extension";$dest="$target/out.$extension"
    $hash=(Get-FileHash -LiteralPath $src).Hash
    & $Exe $src $ref $dest
    if($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $dest).Hash -ne (Get-FileHash -LiteralPath $ref).Hash){throw "incorrect timing $extension"}
    & $Exe $src $ref $src 2>&1 | Out-Null
    if($LASTEXITCODE -ne 1 -or (Get-FileHash -LiteralPath $src).Hash -ne $hash){throw "overwrite $extension"}
    "verified $extension +3.2 seconds and overwrite rejection"
    $copy="$target/manual.$extension"
    & $Exe --shift +3200 $src $copy
    if($LASTEXITCODE -or (Get-FileHash $copy).Hash -ne (Get-FileHash $ref).Hash){throw "manual shift $extension"}
    & $Exe --undo 3100 $src $copy 2>&1 | Out-Null
    if($LASTEXITCODE -ne 1 -or !(Test-Path $copy)){throw "wrong offset undo $extension"}
    & $Exe --undo +3200 $src $copy
    if($LASTEXITCODE -or (Test-Path $copy) -or (Get-FileHash "$copy.disabled").Hash -ne (Get-FileHash $ref).Hash){throw "undo $extension"}
    & $Exe --shift -3200 $ref $copy
    if($LASTEXITCODE -or (Get-FileHash $copy).Hash -ne $hash){throw "negative shift $extension"}
    & $Exe --undo -3200 $ref $copy 2>&1 | Out-Null
    if($LASTEXITCODE -ne 1 -or (Get-FileHash "$copy.disabled").Hash -ne (Get-FileHash $ref).Hash){throw "overwrite backup $extension"}
    $changed="$target/edited.$extension"
    Copy-Item -LiteralPath $copy -Destination $changed
    $copy=$changed
    Add-Content -LiteralPath $copy -Value 'user edit'
    $edited=(Get-FileHash $copy).Hash
    & $Exe --undo -3200 $ref $copy 2>&1 | Out-Null
    if($LASTEXITCODE -ne 1 -or (Get-FileHash $copy).Hash -ne $edited){throw "edited copy $extension"}
    & $Exe --shift 100 $src $src 2>&1 | Out-Null
    if($LASTEXITCODE -ne 1 -or (Get-FileHash $src).Hash -ne $hash){throw "source changed $extension"}
    & $Exe --shift -30000 $src "$target/negative.$extension" 2>&1 | Out-Null
    if($LASTEXITCODE -ne 1 -or (Test-Path "$target/negative.$extension")){throw "negative time $extension"}
    "verified $extension manual delay, advance, undo, conflicts and rejection"
}
if(Get-ChildItem -LiteralPath $target -Filter '*.tmp' -Force){throw 'temporary file leaked'}
exit 0
