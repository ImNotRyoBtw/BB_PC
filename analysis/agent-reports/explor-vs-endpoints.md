# Explorador: Star Booster, Star Shield, Keepsake, Revive, Friends (VS)

Fuentes: Ghidra 1_GHIDRA_legible_Assembly-CSharp, dump.cs 6.0.6, LogReal606.txt / LogAll.txt (grep).

## 1. Star Booster
- Pulsar: StarBoosterPresenter::UseStarBooster VA=0x2AFA048 -> <UseStarBooster>d__24::MoveNext VA=0x2AFB5C0.
- Si HasActivated (get_HasActivated VA=0x2AF9970): toast star_booster_cantuse_repeat, no hace nada mas.
- SI pide confirmacion: StarBoosterActivateDialog + DialogTool.ShowConfirmStarBoosterDialog. Textos: star_booster_confirm, star_booster_use_desc ("Get extra stars faster. Confirm to use it?").
- POST al confirmar: VSOperationModel::TryUseStarBoosterAsync VA=0x29F0520 -> TrySimplePostRequestAsync<StarBoosterUsedResponseModel> a /beatmusic/battle/item/operation.
- Body real (LogReal606 ~6933-6963): {"client_id":"<GetNewClientID>","season_id":28,"action":1,"item_type":8,"match_id":null}. Nombres de propiedades no encontrados en dump.cs.
- Respuesta: StarBoosterUsedResponseModel { star_boost: VSStarBoosterModel{count,end_ts}, rank_diff: VSRankDiffModel }. Ejemplo real: "star_boost":{"count":1} y {"count":0,"end_ts":...}.
- Animacion: RankBar::ShowStarboosterAppend VA=0x271A5C0 / AppendAnimation VA=0x271A698.
- Append pasivo: VSOperationModel::TryAppendStarBoosterAsync VA=0x29F0618, mismo endpoint /beatmusic/battle/item/operation (action no verificado).
- No hay flag de "activar en siguiente partida": es POST directo y efecto inmediato en star_boost.count/end_ts.

## 2. Star Shield / DefendCard
- Visual: DefendCardPresenter (cardCountText, heartText, InitCard(int), InitHeart(int), ShowDefendAnimationByIndex), iniciado desde RankBar (RankBar.c:138).
- RankBar::DisplayShieldDecreaseAnimation VA=0x27199CC, IsShieldChanged VA=0x2719550; contador local RankHelper.get/set_CurrentShieldSaved.
- NO encontre POST para usar escudo ni logica de uso automatico al perder. Dato no verificado; el descuento parece venir del report/rank_diff (campo "star_shield" aparece en las claves del log).

## 3. Keepsake (SeasonDialogWithKeepSake)
- Dialogo: SeasonDialogWithKeepSake (Start, ShowTab, RefreshData, KeepsakeTasksID) y SeasonDialogKeepsakeTab (GetKeepsakeTasks VA=0x2A3CE80).
- GET: KeepsakeHelper.RequestInfo(id) -> GetKeepsakeInfoRequest -> /beatmusic/battle/keepsake/tasks. id = keepsake_tasks_id del perfil (ej. "28" en LogAll).
- Respuesta: Response<KeepsakeTaskListModel{Tasks: TaskModel[][]}>. TaskModel: tid(string), type(int), target(int), finish(int), rewards(RewardModel[]), status(TaskRewardStatus), need_ad(int).
- Celdas: KeepsakeRewardBar.Refresh(TaskModel): texto "{0}/{1}" (finish/target), barra, rewardDisplay=rewards, icono de KeepsakeConfig, GameObject "obtained".
- Respuesta real de keepsake/tasks: no capturada en logs (body del id 291 ausente).
- Claim: NO hay endpoint keepsake en SeasonDialogKeepsakeTab. Candidatos genericos (no confirmados para keepsake): /beatmusic/battle/activity/reward (VSActivityManager._ObtainReward), /beatmusic/battle/reward (VSPassManager._TryRequestBattleReward). Pendiente.

## 4. Revive en partida
- ReviveButtonControl.RefreshButton VA=0x27D5838: QuerySkuTimes(0xffffd8f6) (= -10006 int32; enum IAPManager.SkuType no hallado en dump).
  - >=1: reviveTimesText = count + "/10" (literal fijo en ReviveButtonControl.c:189/347, no viene del servidor) y muestra reviveTimesButton.
  - 0: muestra reviveADButton (anuncio).
- QuerySkuTimes lee UserInfoManager.currentWealthModel (0 si no hay). El contador sale del wealth/profile del servidor.
- Revive gratis: GameStageController::FreeReviveTimesContinueButtonClicked VA=0x2D1CFB0. NO hace POST: Tracker game_room/revive/times_revive, StopPlay, CancelCountdown, GameStageViewModel.Increase, RefreshButton. No encontre donde se descuenta el SKU (posible server-side; no verificado).
- Revive VIP: GameStageController ReviveTimesCount path (vip_revive), tambien sin POST en el handler.
- Report: GameStageController._ReportResultStoryAndRetry_d__89 -> POSTRequest("/beatmusic/result/report", extra). Body real (LogAll ~1995): client_id, sid, aid, role, progress, score, perfect, great, good, miss, has_full_combo, blood, full_score, c_count, game_mode, bf, arrow, click_effect, gf, actual_bf, actual_gf, revive, decors, rsids, extra_blood{ab_extra_hp}.
- OJO: "revive":"__DEFAULT_REVIVES__" es el rid del SKIN de revive equipado, NO un contador de usos. No vi campo de "revivio N veces" en el report; no hay muestra de partida con revive usado.

## 5. Friends
- Manager/FriendManager: /beatmusic/friend/list (RequestFriendList d__16), /friend/pending (d__18), /friend/search (d__17), /friend/apply (d__19), /friend/process (d__22), /friend/remove (d__20).
- Invitar: BossFightPreparePresenter (click_invite_friend). No encontre URL de invitacion para VS.
- Sin ejemplos reales de body/respuesta de friend/* en LogAll/LogReal606.

## No encontrado
- Enum SkuType de -10006 y donde se descuenta el revive gratis.
- Endpoint de claim del keepsake.
- Respuestas reales de keepsake/tasks e item/operation.
