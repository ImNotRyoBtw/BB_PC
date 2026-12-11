$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$studio='C:\Users\elpri\Downloads\AssetStudio.net472.v0.16.47'
$mono='C:\Program Files\Unity 2022.3.62f3\Editor\Data\MonoBleedingEdge'
$target=Join-Path $root 'unity/BB_PC/Assets/StreamingAssets/Recovered606/StageConverter'
New-Item -ItemType Directory -Force -Path (Join-Path $target 'x64') | Out-Null
$references=@('AssetStudio.dll','AssetStudioUtility.dll','Newtonsoft.Json.dll','SixLabors.ImageSharp.dll','System.Memory.dll','System.Buffers.dll','System.Runtime.CompilerServices.Unsafe.dll','System.Numerics.Vectors.dll') | ForEach-Object {'-r:'+(Join-Path $studio $_)}
& (Join-Path $mono 'bin/mono.exe') (Join-Path $mono 'lib/mono/4.5/mcs.exe') -langversion:latest ('-out:'+(Join-Path $target 'StagePackWorker.exe')) $references (Join-Path $root 'tools/freeplay/StagePackWorker.cs')
if($LASTEXITCODE -ne 0){throw 'Stage converter compilation failed'}
foreach($name in @('SixLabors.Fonts.dll','SixLabors.ImageSharp.Drawing.dll','AssetStudio.dll','AssetStudioUtility.dll','AssetStudio.PInvoke.dll','Texture2DDecoderWrapper.dll','K4os.Compression.LZ4.dll','Newtonsoft.Json.dll','SixLabors.ImageSharp.dll','System.Memory.dll','System.Buffers.dll','System.Runtime.CompilerServices.Unsafe.dll','System.Numerics.Vectors.dll','System.ValueTuple.dll','Mono.Cecil.dll')){Copy-Item -LiteralPath (Join-Path $studio $name) -Destination $target -Force}
Copy-Item -LiteralPath (Join-Path $studio 'x64/Texture2DDecoderNative.dll') -Destination (Join-Path $target 'x64') -Force
Copy-Item -LiteralPath (Join-Path $studio 'AssetStudioGUI.exe.config') -Destination (Join-Path $target 'StagePackWorker.exe.config') -Force
Copy-Item -LiteralPath (Join-Path $root 'Android_pibby_elastic3') -Destination (Join-Path $target 'schema.bundle') -Force
$base=Get-Content -Raw -LiteralPath (Join-Path $root 'unity/BB_PC/Assets/BBPC/Resources/RoleStages606/Dunk/source.json') | ConvertFrom-Json
$defaults=@{}
foreach($name in @('BF_Default','GF_Default')){if(@($base.prefabs | Where-Object {$_.name -eq $name}).Count -ne 1){throw 'Original shared actor missing'};$defaults[$name]='RoleStages606/Generated/'+$base.stage.bundleMd5+'/'+$name}
# PrefabsList.SavePrefab fallbacks (APK RolePrefabs, *_selfmade) used when a role is not inside the stage bundle. Previously added by hand to defaults.json; this script regenerates the file, so they live here.
foreach($name in @('bg_zavodila_casanova','bg_WhittyStreet','bg_city','bg_normal','bg_impostorgreen','bg_car-D','bg_stage','bg_Tricky','bg_tankman','bg_selfmade','BF_selfmade','GF_selfmade','GF_week7_song1-3','BOSS_selfmade')){$defaults[$name]='RoleStages606/Generated/apk606/'+$name}
$defaults['bg_Hex']='RoleStages606/Generated/'+$base.stage.bundleMd5+'/bg_Hex'
[pscustomobject]@{resources=$defaults;cameraSize=$base.stage.cameraSize} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $target 'defaults.json') -Encoding UTF8
$files=Get-ChildItem -LiteralPath $target -File -Recurse | Where-Object {$_.Extension -ne '.meta' -and $_.Name -ne 'files.json' -and $_.Name -notlike 'EntryEffectWorker*' -and $_.Name -notlike 'StageParticleWorker*' -and $_.Name -ne 'fmod.dll'} | Sort-Object FullName | ForEach-Object {[pscustomobject]@{path=$_.FullName.Substring($target.Length+1).Replace('\','/');sha256=(Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant()}}
[pscustomobject]@{version=1;files=@($files)} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $target 'files.json') -Encoding UTF8
Write-Output ('Worker packaged: '+$files.Count+' files')
