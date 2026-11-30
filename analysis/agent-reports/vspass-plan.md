# VS Pass: plan de port (y pase freeplay a arreglar)

Fuentes: Ghidra `TODO_ordenado/TODO/1_GHIDRA_legible_Assembly-CSharp/_global/` (VSPass*, BattlePass*), dump.cs 6.0.6 (`analysis/m0/dumps/6.0.6/dump.cs`), `seasonnn_R.txt` (un /season real), `docs/network-contracts.md`.

## 0. Separación pedida
- **Pase freeplay (arreglar):** `BattlePassDialog`, `BattlePassManager`, `BattlePassDiamondBuyNextBar`, `BattlePassExtraRewardCell`, `BattlePassAnimBar`, `BattlePassRewardCell`, `BattlePassKeyRewardView`. Port: `RecoveredBattlePassBar.cs`, `RecoveredBattlePassCells.cs` (únicos archivos *Pass* en Runtime).
- **VS Pass (portar):** `VSPassDialog`, `VSPassBar`, `VSPassManager`, `VSPassModel`, `VSPassLevelModel`, `VSPassRewardModel`, `VSPassRewardCellModel`, `VSPassRewardCell`, `VSPassFooterCell`, `VSPassExchangedModel`, `VSPassTicketDialog`, `VSPassVipTipDialog`. Port: `RecoveredVsHome.cs` (ApplyPassBar), `RecoveredSeason*.cs`. No existe aún ningún archivo VSPass* en Runtime.

## 1. Clases VS (qué hacen)
- `VSPassManager` (dump 0x…50757, Singleton): `CurrentVSPass`, `UpdateVSPass(vsPass, fullUpdate)`, `GetCurrentLevel/GetCurrentLevelExp/GetCurrentLevelTargetExp/GetNextRankRequireExp/GetNextRankRequireCostDiamond/GetDiamondPerExp`, `TryRequestBattleReward(seasonID, model)` (Ghidra 0x278F32C), `TryExchangeDiamondForNextLevel(seasonID)` (0x278F46C). Fuente: `/season` → `vs_pass`.
- `VSPassDialog` (BaseDialog + EnhancedScroller): `RequestReceiveReward` (0x273F064), `RequestBuyExp` (0x273F150), `RefreshVSPassIfVipChanged`, `ShowBuyExpDialog`. Usa `OwnRolesManager::GetUnlockType` para skins.
- `VSPassBar` (lobby, `ApplyPassBar` en VsHome): nivel, progreso, fin, punto rojo "Claim Reward".
- `VSPassTicketDialog`, `VSPassVipTipDialog`: diálogo del ticket y tip VIP (`vip_pass` tracker, `enter_refer`).

## 2. Endpoints VS (Ghidra)
- Reclamar recompensa: `POST /beatmusic/battle/reward` (VSPassManager._TryRequestBattleReward_d__31.c:112). Body: `client_id`, `season_id`, `type`, `receive_id` (= `model.receive_id`, p.ej. "1_free_2", "1_premium_2").
- Comprar nivel (diamantes): `POST /beatmusic/battle/exchange` (_TryExchangeDiamondForNextLevel_d__32.c:140). Body: `client_id`, `season_id`, `cost`, `exp`, `exp_exchange`. Comprueba "Diamond not enough".
- Datos: `GET /beatmusic/battle/season` (ya usado por el port).
- Role unlock con reason: el único caller hallado es `CollectionManager.UnlockRoleByReason(reason, collectionID)` → `POST /beatmusic/role/unlocking/v2` (body: client_id, reason, collection_id; respuesta `CollectionUnlockRoleRespModelV2.roleDict`). **No he encontrado que VSPassDialog lo llame** (el grep de "pass"/"reward" en VSPassDialog.c no dio nada). Para skins del VS Pass el original parece pasar por `/battle/reward` y el servidor responde con RewardModel; el unlock de rol queda NO verificado.
- Respuestas reales: no pude leer respuestas de `battle/reward` ni `battle/exchange` en LogPass.txt/HTTP_BB.txt (greps con timeout). Pendiente.

## 3. Endpoints freeplay (pase base)
- Reclamar: `POST /beatmusic/task/battle/reward` (BattlePassManager._TryReceiveReward_d__27.c:78).
- Comprar nivel: `POST /beatmusic/task/battle/exchange` (BattlePassManager.__TryExchangeDiamondForNextLevel_b__28_0_d.c:154).
- Ojo: el port de freeplay probablemente usa otro path; comparar con `RecoveredBattlePassCells.cs`.

## 4. Campos JSON (verificado en seasonnn_R.txt, /season)
- Raíz `data`: `start_ts`, `end_ts` (fin = end_ts ms; sample 1797566400000), `vs_pass`, `star_shield` (311 = protectores de estrella/keepers), `star_boost` {`count`: 317}, `rank_rewards[].rank_info{min_star,level,star}`, `record`, `prev_season`.
- `vs_pass`: `is_premium`(bool), `has_purchased`(bool), `exp`(int), `exp_by_diamond`(float), `level_tasks[]`.
- `level_tasks[]`: `level`, `exp_by_diamond`(5.0), `min_exp`, `free[]`, `premium[]`.
- Cada tarea: `receive_id` ("1_free_2"), `reward{type, role{rid,type,rarity,title,icon{urls,uri},animation{url}…}}`. `type` observado: 2 (rol/skin). `type` 4, 8 también aparecen en free (tipos de reward a confirmar en RewardModel).
- Estado de reclamado: campo `status` (visto 1 en free) — mapear con `TaskRewardStatus` (ChangeLevelAllRewardStatus).
- `vs_pass.exp=0` y `is_premium=false` en la muestra: no hay ejemplo de nivel 41 ni de VIP comprado; el usuario tiene nivel 41 en cuenta real → necesito una /season con esa cuenta (probe.py).

## 5. Bundles/UI (inventario)
- No he llegado a inventariar Addressables `aa/Android` del APK ni typetree_api/data (la búsqueda de Bash fue denegada por el clasificador; no reintenté). Pendiente.

## 6. Qué reutilizar del pase freeplay
- Reutilizable: estructura de celdas (RecoveredBattlePassCells), barra (RecoveredBattlePassBar), lógica de estados por `status`.
- Reescribir: VSPassManager/VSPassDialog (endpoints /battle/*, modelo vs_pass con `level_tasks`), `ApplyPassBar` en VsHome, lobby.

## Plan en pasos
1. Obtener /season real de la cuenta (probe.py, solo grep de comando) y guardar vs_pass completo (nivel 41, status, rewards types).
2. Confirmar tipos de reward (type 2/4/8…) y `status` contra RewardModel en Ghidra.
3. Confirmar en logs/headless la respuesta de /beatmusic/battle/reward y /exchange (role unlock o no).
4. Crear modelo C# VSPassModel/LevelTask/RewardTask con los campos de §4.
5. Implementar VSPassManager.TryRequestBattleReward/TryExchangeDiamondForNextLevel con body de §2.
6. Portar VSPassDialog: FREE/PREMIUM, oscurecer no alcanzados, tick, candado VIP, botón comprar nivel, "Ends in N Day(s)" con end_ts, GetRewardDialog con brillo y 2º botón.
7. Lobby VSPassBar: nivel real, progreso x/5, Claim con punto rojo, star_shield/star_boost reclamables.
8. Arreglar pase freeplay (mismos fallos) en BattlePass* con endpoints /task/battle/*.
9. Auditar skin/accesorio por type (icono de accesorio, tamaño).
10. Probar con el driver y capturas; informar sin declarar PASS.

## Bundles aa/Android (extraídos 30-nov)
Todos los bundles Addressables del APK (75, 51 MB) están en C:/Users/elpri/Downloads/BB_PC/analysis/aa_android/. Incluyen vspassdialog, vspassticketdialog, vspassviptipdialog, summondialog, guilddialog, privatemessage, bossassaultdialog, lightdialog*/heavydialog*, toastmessage, catalog.json y las tablas de localización (spanish(es) incluida). Para ver los prefabs usa typetree_api y UiPackWorker (con BBPC_UI_DEPS).

## Pase freeplay: estado (30-nov)
- Hecho: "ends_in"+TimeHelper (RecoveredTimeText), estados UpdateLockStatus (tick/candado/VIP sin reclamar), mascara de niveles no alcanzados, FinalSBF (ultimo VIP), NextByDiamond (coste=max(pbd,1)*(target-point), confirmacion use_diamonds_levelup, POST task/battle/exchange {client_id,bid,cost,point}), tipos 2 (rareza) / 5 (accesorio fit), "received" X/Y. Archivos: RecoveredBattlePass{Bar,Cells,Dialog}.cs. Item 9: BattlePassManager solo llama RewardHelper.DealReward (local), no hay role/unlocking/v2.
- Falta: dialogo VIP real (placeholder), BattlePassKeyRewrad (rol siguiente), vistas StarShield/StarBooster/Emoticon, segundo boton de GetRewardDialog, rol (type 2) en GetRewardDialog; verificar en Player con la cuenta real (nivel 2, 3/5).

## VS Pass portado (30-nov, Claude Code) - sin verificar en Player
- Codigo: RecoveredVsPass.cs (modelo+estado: nivel/exp/coste segun VSPassManager), RecoveredVsPassBar.cs (VSPassBar del lobby), RecoveredVsPassDialog.cs (VSPassDialog + GetRewardDialog + VipTip), RecoveredServiceClient.PostVsPass (/battle/reward, /battle/exchange), star_shield -> DefendCardPresenter.Card en RecoveredVsHome. Packs UiPackWorker (roots VSPassDialog/VSPassTicketDialog/VSPassVipTipDialog, BBPC_UI_DEPS=toastmessage) en StreamingAssets/Recovered606/UiPacks/{50d67ef..,4ac850..,a7860e..}.
- Tipos de reward (RewardModel.RewardType): 1 diamante, 2 rol, 3 border/name_box, 4 StarShield (star keeper), 5 decor, 7 emoticon, 8 StarBooster. Una fila por (nivel, indice de tarea): level_tasks[i].free[j]/premium[j].
- Falta: footer VSPassFooterCell, TextureNumbers (nivel como Text), KeyReward dinamico con scroll, compra VIP, VSPassTicketDialog, tipos 7/12+ en celdas, POST reward/exchange no probados contra el servidor.
