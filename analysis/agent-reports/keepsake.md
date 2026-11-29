# Keepsake (VS) - API y UI

## Uso (probe.py en C:\Users\elpri\Downloads\testacc, backup probe.py.bak-20261129)
    python probe.py vs [--season-id N]     (solo GET; sin season_id lo deduce de battle/season)
Hace GET: battle/season?season_id=N&need_description=1&refresh_ts=0, battle/keepsake/tasks?id=N, battle/activity/tasks?season_id=N.
Respuestas redactadas en probe_out\*_battle_*.json; esquema en keepsake-response-schema.txt (esta carpeta).
Probado sin proxy (HTTP 200 los 3). Si falla: PROBE_PROXY.

## Parametros (Ghidra)
- keepsake/tasks: KeepsakeHelper.GetKeepsakeInfoRequest(id) -> Dictionary{"id": id}; log real id=28 (= season actual; SeasonDialogWithKeepSake.KeepsakeTasksID string).
- battle/season: VSGameManager.RefreshSeasonInfoAsync d__89: refresh_ts, need_description=1 (+season_id en el 2o GET del log).
- activity/tasks: VSActivityManager d__10: {"season_id": CurrentSeasonIDStr}.

## Esquema keepsake/tasks
{status:1, data:{tasks: TaskModel[][]}} -> KeepsakeTaskListModel.Tasks. Observado: 5 arrays de 1 elemento:
{tid:"28#2#s28_mariomadness#1", type:2, target:80, finish:0, status:0, rewards:[{type:2, role:{rid,rarity,title,icon,head_icon,animation{url,md5}...}}], keepsake:{id:"s28_mariomadness"}}.
Targets 80/60/45/30/20 (ids s28_mariomadness, sans, geometry, knux, blackimpostor). Sin tokens/ids personales.
TaskModel (offsets): Tid 0x10, Type 0x18, Target 0x1C, Finish 0x20, Rewards 0x28, Status 0x30, NeedAd, Desc, NeedProgress, Keepsake(ID) 0x48.
TaskRewardStatus: -1 Unknown, 0 Incomplete, 1 CompleteNotReceived, 2 Received.

## Campo -> UI (SeasonDialogKeepsakeTab / KeepsakeRewardBar.Refresh)
- Tab OnEnable -> StartLoadKeepsakeInfo -> GetKeepsakeTasks (KeepsakeHelper.RequestInfo); por cada TaskModel instancia un KeepsakeRewardBar (prefab rewardBarPrefab, lista instances) y llama Refresh(task).
- keepsake.id -> KeepsakeConfig.TryGetKeepsakeSprite(id) -> Image keepsakeItem (se oculta si sprite null).
- status==2 -> activa GameObject `obtained`.
- progressText = "{finish}/{target}"; bar.fillAmount = finish/target.
- rewards -> RewardDisplay.InitGameObject + RefreshUI(rewards).

## Reclamar
No hay POST de reclamar en KeepsakeRewardBar/SeasonDialogKeepsakeTab/KeepsakeHelper (solo lectura; sin ruta keepsake/*reward en el indice de rutas ni en LogReal606). El estado 1 (CompleteNotReceived) no tiene boton en estas clases: se asume entrega del servidor al cumplir el target. Los reclamos VS relacionados son otros: POST battle/activity/reward (tareas de temporada, body {client_id,season_id,activity_id,type,id,cost,active_type}) y battle/reward. No verificado que keepsake las use.
