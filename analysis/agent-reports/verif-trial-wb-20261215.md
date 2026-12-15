# Verificacion Trial / WorldBoss (15-dic-2026) - original (Ghidra) vs port

Fuente: `1_GHIDRA_legible_Assembly-CSharp\VersusBattle\Online\Scripts\{TrialScene,Trial\Http,WorldBoss}`, `VersusBattle\Scrpits\WorldBattle`. Evidencia de red: solo grep (LOG_NET_v2/v3/udp_V4_2, LogReal606).

## 1) Trial
| Clase original | Original | Port antes | Estado |
|---|---|---|---|
| EvaluationButtons / TrialEvaluateDialog.Start b__7_1 | `likeState` 0/1/2; clic = toggle (`state != X ? X : 0`); `sprites[]` (typetree real del pack: zan01, zan02, cai01, cai02): estado 0 like=[0] dis=[2]; 1 like=[1] dis=[2]; 2 like=[0] dis=[3]; `HasLikeValue(state != 0)`; `GetVoteType` Up=1/Down=2/null | color gris/blanco en vez de sprites, sin toggle; Done siempre activo | PORTADO (RecoveredTrialEvaluate.cs): toggle, sprites originales, Done interactable y CommentPart activo solo con voto (b__7_1(enable); Init: canEva => ambos off; Ghidra), UpdateRating local (upvote/downvote++). POST dry-run. |
| TrialEvaluateDialog.SendComment / TrialRequestHelper.PostTrialCommentAsync | body `{client_id(GetNewClientID), level_id, type(TrialCommentType), eid, vote_type solo si HasValue}`; tras OK `TrialLevelInfoViewModel.UpdateRating(type)` | dry-run, "vote_type dislike sin evidencia" | vote_type dislike = 2 (enum TrialVoteType Up=1/Down=2, dump.cs); sigue DRY-RUN (cambia estado). |
| TrialRequestHelper.GetTrialCommentAsync | GET `/beatmusic/battle/trial/comment?level_id&cursor_id` | RecoveredTrialComment: paginacion cursor_id, has_reached_end | OK (ya identico). |
| TrialEvaluateDialog CommentPart / EmoticonComponent (`RefreshData(3,"trial_comment")`) | selector de stickers si `!canEvaluate` | no portado | PENDIENTE (EmoticonComponent de selector, sin POST real verificable). canEva original = `iVar2 == 0` (entero reactivo del TrialLevelInfoViewModel); el port abre siempre con canEva=true. |
| TrialStartPanel / RecordingSkills | `TrialPlayRoomPresenter.startPanel.ShowWithRestartButton()` = flujo de GRABACION del maker (trial_record_time_left, trial_game_abandon); RecordingSkills = AddEnergy/DealSkill de la grabacion | no en ningun UiPack (escena TrialPlayRoom no empaquetada) | NO se porta: es la grabacion (God Trial / Prepare), sin evidencia de red (godtrial-20261214.md). |
| TrialAnimationPresenter (SI lo usa TrialChallengePresenter: InstantiateBossByIndex, SetRoleDecorsEnable, TrySwitchRole, UpdateAnimation, VSRefresh; tambien PlayBfAnim/PlayBossAnim/RefreshNameText) | BF = rol propio, Boss = rol del maker (record_info.battle_bfs) animado por sus hits | el port usa el boss/bf del stage normal; no hay rol del maker en escena | PENDIENTE (mismo hueco transversal que abajo) |
| RestoreSkills + TrialChallengePresenter.RestoreGodSkill/RestoreEmptyHit/RestoreRoleSwitch/CheckEmoticonSimSend | el replay del maker reproduce `god_effects[ts,type,eff_id]` (14 en trial_process.json), `free_moves[ts,key]` (559: BossAnimator trigger por tecla = personaje del maker se mueve), `emoticon_send_actions[ts,eid]` (8, stickers del maker) y cambia el icono de cabeza (VSLifeBar.SetLeftHeadIcon) | el ghost solo usa `actions`+`miss_events` (WbProc) | PENDIENTE (visible): requiere el rol del maker en escena como "boss" (TrialAnimationPresenter.InstantiateBossByIndex/PlayBossAnim). Ese presentador de rol rival (y TrialAnimationPresenter.PlayBossAnim) no existe en NINGUN modo online del port (VS 1v1 tampoco). Es una feature transversal, no un parche. |

## 2) WorldBoss / Faccion
| Clase | Original | Port | Estado |
|---|---|---|---|
| WorldBossAnimationPresenter | instancia boss/bg/gf/BFs de la cancion, PlayBFAnim/PlayBossAnim por hit, VSRefresh | los BFs de los 9 jugadores via RecoveredWorldBossRoles (WorldBossContainerPresenter); boss/bg/gf = stage normal del PlayRoom | Parcial por diseno (el port usa el pipeline de escena del PlayRoom); sin animacion de ataque entre BFs y boss |
| WorldBossEffectPresenter | PlayRpgEffect(playerID, ActionEventType, RpgEffectType), refuse/death/boom/firework, RefreshBossLife/BfLife | no portado | Sin evidencia: en TODOS los process de WB grabados `action_events = None` y no hay eventos RPG en LOG_NET; no se inventa. |
| WorldFactionManager/Extension/RankModel | alimentado por `battle/season data.world_faction_rank {CurrentRank,NextUpdateTs,FactionInfo}` (VSGameManager.UpdateWorldFactionManager) | no hay consumidor | Sin datos: la temporada actual (28) no trae `world_faction_rank` (solo `world_faction:0` en payloads UDP/WS, ya enviado por el port). Solo existia en temporada 27 (textos `world_rank_desc`). No-op fiel (grep `world_faction_rank` en uploads\ y server_replies\: 0 resultados). |

## Cambios de codigo
- `Assets/BBPC/Runtime/RecoveredTrialEvaluate.cs` (EvaluationButtons).

## Prueba
Compila (build 15-dic 16:29). `trialresult` + captura (BBPC_SHOT_ASPECT=1): dialogo con zan01/cai01, Done verde. Un clic en Like (driver `click 158 480`) NO cambio la captura: no verificado el toggle/sprites zan02/cai02 ni CommentPart oculto/visible (el texto 'Trial of ...' bajo los botones sigue visible: puede ser MessageLabel base o CommentText; sin resolver). upvote++ local es simulado (el original lo hace tras OK del POST). Sin copia a Builds\claude-latest.
