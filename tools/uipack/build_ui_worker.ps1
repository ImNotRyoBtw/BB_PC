# Compila UiPackWorker.exe (mcs 4.5, sin funciones locales) a Assets\StreamingAssets\Recovered606\UiConverter.
# Reutiliza las DLL de AssetStudio de ..\StageConverter (no se duplican): el exe las resuelve en runtime.
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$studio='C:\Users\elpri\Downloads\AssetStudio.net472.v0.16.47'
$mono='C:\Program Files\Unity 2022.3.62f3\Editor\Data\MonoBleedingEdge'
$proj=if(Test-Path (Join-Path $root 'Assets')){$root}else{Join-Path $root 'unity/BB_PC'}
$target=Join-Path $proj 'Assets/StreamingAssets/Recovered606/UiConverter'
New-Item -ItemType Directory -Force -Path $target | Out-Null
$references=@('AssetStudio.dll','AssetStudioUtility.dll','Newtonsoft.Json.dll','SixLabors.ImageSharp.dll','System.Memory.dll','System.Buffers.dll','System.Runtime.CompilerServices.Unsafe.dll','System.Numerics.Vectors.dll') | ForEach-Object {'-r:'+(Join-Path $studio $_)}
& (Join-Path $mono 'bin/mono.exe') (Join-Path $mono 'lib/mono/4.5/mcs.exe') -langversion:latest ('-out:'+(Join-Path $target 'UiPackWorker.exe')) $references (Join-Path $PSScriptRoot 'UiPackWorker.cs')
if($LASTEXITCODE -ne 0){throw 'UI worker compilation failed'}
Copy-Item -LiteralPath (Join-Path $studio 'AssetStudioGUI.exe.config') -Destination (Join-Path $target 'UiPackWorker.exe.config') -Force
New-Item -ItemType Directory -Force -Path (Join-Path $target 'x64') | Out-Null
Copy-Item -LiteralPath (Join-Path $studio 'x64/Texture2DDecoderNative.dll') -Destination (Join-Path $target 'x64') -Force
$cfg=Join-Path $target 'UiPackWorker.exe.config';$x=Get-Content -Raw -LiteralPath $cfg
if($x -notmatch 'legacyCorruptedStateExceptionsPolicy'){$x=$x -replace '<runtime>','<runtime><legacyCorruptedStateExceptionsPolicy enabled="true"/>';Set-Content -LiteralPath $cfg -Value $x -Encoding UTF8}
$x=Get-Content -Raw -LiteralPath $cfg
if($x -notmatch 'loadFromRemoteSources'){$x=$x -replace '<runtime>','<runtime><loadFromRemoteSources enabled="true"/>';Set-Content -LiteralPath $cfg -Value $x -Encoding UTF8}
Write-Output 'UiPackWorker built'
