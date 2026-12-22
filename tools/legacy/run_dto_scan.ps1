# Lista los DTO [Serializable] que se leen con DataContractJsonSerializer (exige todos los campos) y prueba cada uno con "{}". Uso: run_dto_scan.ps1 [carpeta Managed de una build]
param([string]$Managed = 'C:\Users\elpri\Downloads\BB_PC\Builds\claude-latest\BB_PC_Data\Managed')
$ErrorActionPreference = 'Stop'
$mono = Get-ChildItem 'C:\Program Files\Unity*\Hub\Editor\2022.3.62f3\Editor\Data\MonoBleedingEdge', 'C:\Program Files\Unity*\Editor\Data\MonoBleedingEdge' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $mono) { throw 'No encuentro MonoBleedingEdge de Unity' }
$tmp = Join-Path $env:TEMP 'bbpc_dto_scan'; New-Item -ItemType Directory -Force $tmp | Out-Null
Copy-Item (Get-ChildItem "$($mono.FullName)\lib\mono\gac\Mono.Cecil\0.11*\Mono.Cecil.dll" | Select-Object -First 1).FullName $tmp -Force
& "$($mono.FullName)\bin\mono.exe" "$($mono.FullName)\lib\mono\4.5\mcs.exe" -langversion:latest "-out:$tmp\DtoScan.exe" (Join-Path $PSScriptRoot 'DtoScan.cs') "-r:$tmp\Mono.Cecil.dll" -r:System.Runtime.Serialization.dll -r:System.Core.dll
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& "$($mono.FullName)\bin\mono.exe" "$tmp\DtoScan.exe" $Managed "$Managed\BBPC.Unity.dll"; exit $LASTEXITCODE
