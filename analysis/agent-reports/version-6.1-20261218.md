# Version 6.1 / err 38 "too lower version" (18-dic-2026)

## Causa
El servidor (S29) exige `v` (URLHelper.AssembleGetURLStr, "v" = BaseUtilities.GetVersionName = Application.version) >= minimo. Probado en vivo (GET battle/season, mismo resto de query):
- v=6.0.6 -> err_code 38 (reproducido), 6.0.7 -> 38 (reporte previo), 6.1 -> OK, 7.7.7 -> OK.
- Los logs reales (LogReal606) llevan v=7.7.7 y unique_device_id sufijo "v7.7.7": el hook de captura forzaba esa version (la app 6.0.6 real ya estaba por debajo del minimo).
- No hay version_code/firma en la query: `build` = cadena del SO, no el versionCode. URLHelper es IDENTICO en 6.0.6 y 6.1 (mismos params; el port ya omite channel/afuid/aasqid/idfa/ac, no requeridos).

## Cambio
`Assets/BBPC/Runtime/RecoveredServiceClient.cs` CommonQuery: default de `v` 6.0.6 -> "6.1" (env BBPC_APP_VERSION sigue pudiendo anularlo). Rebuild (--rebuild) + `test "wait 50"`: battle/season responde y se aplica, sin "rechazado". No se copio a Builds\claude-latest.

## APK 6.1
versionName 6.1, versionCode 588 (6.0.6 = 576). PlayerSettings bundleVersion 6.1 / 6.0.6, productName "Beat Stage". Extraido en analysis\m0\apk-6.1 (libil2cpp.so, global-metadata.dat, AndroidManifest.xml, manifest.json). Dump (Il2CppDumper 6.7.46): analysis\m0\dumps\6.1 (dump.cs, script.json, il2cpp.h, stringliteral.json, DummyDll).

## Diferencias 6.0.6 -> 6.1 (tipos 16584 -> 16635; strings +42/-7)
- Red: NetworkHelper +GetResponseHeadersWithDnsAsync/ResolveDnsForDiagnosticsAsync (strings dns_host, dns_resolved_ips, dns_error: diagnostico, sin impacto de protocolo visible); DeserializeResponseDataAsync reescrito.
- Billing: GoogleBillingClient -> BillingClient (billingclient nuevo: PendingPurchasesParams, QueryPurchasesParams, ReplacementMode en vez de ProrationMode, external links). Irrelevante en PC.
- Gameplay VS/TeamVS: nuevo modo "Legacy" (LegacyExecutionCore, LegacyResolutionConfig "legacy_resolution_config", LegacyWinnerAction, LegacyNpcPlayback, VSGameManager.IsLegacyMixSeason, VSLegacyController/TeamLegacyController StartLegacySettlement/ApplyS23Defense, PkData.SetResolution + npcId serializable, PKAnimationControllerBase.RunLegacySongAndExit/PrepareLegacyNpc/CancelLegacyNpc).
- NPC: NPCAsset.SourceConfig/RemoteDependenciesComplete/GetLegacySingingLevel, NPCSingPresenter Bind/Unbind/MoveToWinner/EnsureLegacySeasonBinding, NPCS14/S15 controllers (Generation, KillIfCurrent, EvenEffect), NPCFacingComponent.SetScale/TweenScale, NPCPositioningComponent.MoveToAnchorAndWait.
- Roles: TeamVSRoleAssets/VSRoleAssets +LoadNPCAsset/LoadSliderAsset/LoadWinAsset/GetNPCUrl/RecordFailure/HasLoadFailures (strings "UI/Stage/PKSliders", "TeamVS/Default", "S29SceneEffects"); RoleDecorRolePart/RoleEntryAnim/OffenseAndDefenseComponent (BeginRoleExecution, displacement vector, ReplaceContentFromPrefab).
- Otros: SeasonPanelSelector (CleanupOverrideInstance eliminado), SeasonHotfixManager.Dispose, VSHitRecordHelper.JudgeTimedHit, S15NPCInfo.GetAttack, ComboCountManager.ResetData, PKPhaseVideoModel.GetSelfResult, TeamMidEffectController (PlayS24Attack -> PlayS23DefenseForSide, PlayLegacyResolution).
- Sin cambios en URLHelper/CommonParams/HttpHelper ni en rutas HTTP detectables por nombre; endpoints nuevos no verificados (los literales de ruta no cambian en stringliteral).
