# Compila GamePadWorker.exe junto a StagePackWorker.exe (no esta en files.json).
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$studio='C:\Users\elpri\Downloads\AssetStudio.net472.v0.16.47'
$mono='C:\Program Files\Unity 2022.3.62f3\Editor\Data\MonoBleedingEdge'
$target=if($args.Count -gt 0){$args[0]}else{Join-Path $root 'unity/BB_PC/Assets/StreamingAssets/Recovered606/StageConverter'}
$references=@('AssetStudio.dll','AssetStudioUtility.dll','Newtonsoft.Json.dll','SixLabors.ImageSharp.dll','System.Memory.dll','System.Buffers.dll','System.Runtime.CompilerServices.Unsafe.dll','System.Numerics.Vectors.dll') | ForEach-Object {'-r:'+(Join-Path $studio $_)}
& (Join-Path $mono 'bin/mono.exe') (Join-Path $mono 'lib/mono/4.5/mcs.exe') -langversion:latest ('-out:'+(Join-Path $target 'GamePadWorker.exe')) $references (Join-Path $root 'tools/freeplay/GamePadWorker.cs')
if($LASTEXITCODE -ne 0){throw 'GamePad worker compilation failed'}
if($args.Count -eq 0){Copy-Item -LiteralPath (Join-Path $target 'StagePackWorker.exe.config') -Destination (Join-Path $target 'GamePadWorker.exe.config') -Force}
Write-Output 'GamePadWorker built'
