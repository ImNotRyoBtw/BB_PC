# Reliquias ganadas online (13-dic-2026)

## Evidencia (uploads\Logs_frida_V4\LOG_NET_udp_V4_2.txt)
- #2435 (Boss Fight, WS IN 1131): `event_detail.rewards` incluye `{"type":12,"reward":{"type":15,"quantity":1}}` y `event_detail.relics:69`. battle/season previo: `relics:68`.
- #3834 (WS IN 1131, 6 jugadores): mismo reward type 12/15, `event_detail.relics:70` (69 -> 70).
- Tras salir de la sala el cliente hace GET battle/season (#2574, #3941): `data.relics` = 69 / 70 (coincide con el END). No hay POST de reliquias.
- boss_fight_reward del config dinamico: `"12":{"desc_without_args":"Obtained Summon Relic"}` = titulo de la fila.
- No hay `relics` en la respuesta de battle/process/report ni en el 1131 de 1v1/3v3 de estos logs (1v1: el original lo recibe en VSReportRewardInfo, sin ejemplo -> no portado).

## Ghidra
- BossFightAssaultEndPresenter.Start / TeamVSRoomEndPresenter.Start / VSHelper.ReportResult b__1: tras RefreshRewards, si `result.Relics` (Nullable<int>) tiene valor -> `RelicCenter.Update(valor)` (ReactiveProperty<int>, sin red). El contador NO se re-pide en el END.
- Reliquia en resultados: fila MissionDiamondCell + RewardDisplay con `RelicParent` (reward type 15). SummonRewardDialog (ShowSummonReward) solo se usa con `summon_rewards` (no vienen en estos logs).

## Port
- `RecoveredRelicUsage.UpdateRelics(fe, int?)`: parchea `data.relics` en `Services.Season.raw` (equivale a RelicCenter.Update; el siguiente GET battle/season lo reconfirma). Sin POST.
- `RecoveredBossFightRoomEnd`: RefreshRewards ahora muestra la fila type 12 con RelicParent (antes se omitia) y llama UpdateRelics. `WbReward.reward`, `WbEnd.relics` (RecoveredWorldBossRoomEnd.cs).
- `RecoveredTeamVsEnd`: `relics` ahora `int?` + UpdateRelics (la reliquia en la lista ya estaba).
- Sim: `bossfight_1131_in.json` ya llevaba el reward y relics:69.
- No tocado: RecoveredRoomBattle (1v1, sin evidencia), RecoveredVsPlatform.

## Parte 2 (13-dic-2026): verificacion en el sim
- Build de HEAD (+ working tree) compilada; `BBPC_BOSS_SIM=1 BBPC_BOSS_SIM_SKIP=20`, `bossfight; bossmatch; waitlog BossEnd]~escena~montada` (capturas verticales, _mcp_data\shots\20261213_111156_1.jpg).
- END de BossFight: filas "Clear!" 50, "Personal High Score *1" 30 y "Obtained Summon Relic" con el icono de RelicParent (moneda, x1). Texto = boss_fight_reward "12".desc_without_args.
- Player.log: `[BBPC.Relic] battle/season raw "relics":0` antes y `RelicCenter.Update(69) desde el END` despues (0 -> 69; el sim trae relics:69). No hay POST.
- Visto de paso (no de este cambio): NullReferenceException en RecoveredVsLoading.LoadRoles (RecoveredVsLoading.cs:219) durante la carga simulada; el END se monta igual. Sin investigar.
- Diferencia: no hay foto original del END con fila de reliquia; el icono/orden salen del prefab (MissionDiamondCell + RewardDisplay).
