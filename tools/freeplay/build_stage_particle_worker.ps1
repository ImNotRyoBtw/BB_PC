# Compiles StageParticleWorker.exe. NOT in files.json (that hash keys the stage pack cache).
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$studio='C:\Users\elpri\Downloads\AssetStudio.net472.v0.16.47'
$mono='C:\Program Files\Unity 2022.3.62f3\Editor\Data\MonoBleedingEdge'
$target=Join-Path $root 'unity/BB_PC/Assets/StreamingAssets/Recovered606/StageConverter'
$references=@('AssetStudio.dll','AssetStudioUtility.dll','Newtonsoft.Json.dll','SixLabors.ImageSharp.dll','System.Memory.dll','System.Buffers.dll','System.Runtime.CompilerServices.Unsafe.dll','System.Numerics.Vectors.dll') | ForEach-Object {'-r:'+(Join-Path $studio $_)}
& (Join-Path $mono 'bin/mono.exe') (Join-Path $mono 'lib/mono/4.5/mcs.exe') -langversion:latest ('-out:'+(Join-Path $target 'StageParticleWorker.exe')) $references (Join-Path $root 'tools/freeplay/StageParticleWorker.cs')
if($LASTEXITCODE -ne 0){throw 'Stage particle worker compilation failed'}
Copy-Item -LiteralPath (Join-Path $target 'StagePackWorker.exe.config') -Destination (Join-Path $target 'StageParticleWorker.exe.config') -Force
Write-Output 'StageParticleWorker built'
