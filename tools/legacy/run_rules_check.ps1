# Compila las reglas puras de Legacy fuera de Unity (mcs de Unity) y ejecuta los casos derivados del decompilado.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$mono = Get-ChildItem 'C:\Program Files\Unity*\Hub\Editor\2022.3.62f3\Editor\Data\MonoBleedingEdge', 'C:\Program Files\Unity*\Editor\Data\MonoBleedingEdge' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $mono) { throw 'No encuentro MonoBleedingEdge de Unity' }
$out = Join-Path $env:TEMP 'bbpc_legacy_rules_check.exe'
$core = Join-Path $repo 'Assets\BBPC\Core'
& "$($mono.FullName)\bin\mono.exe" "$($mono.FullName)\lib\mono\4.5\mcs.exe" -langversion:latest "-out:$out" (Join-Path $PSScriptRoot 'LegacyRulesCheck.cs') (Join-Path $repo 'Assets\BBPC\Runtime\RecoveredLegacyRules.cs') "$core\NoteJudgement.cs" "$core\GameplayTypes.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& "$($mono.FullName)\bin\mono.exe" $out; $rc = $LASTEXITCODE; Remove-Item $out; exit $rc
