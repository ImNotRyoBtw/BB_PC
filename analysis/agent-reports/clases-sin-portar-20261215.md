# Clases Ghidra no mencionadas por el port (15-dic-2026)

Método: 2041 clases únicas en `1_GHIDRA_legible_Assembly-CSharp` (4878 .c); el port (232 .cs Runtime) nombra 857. Las 1184 restantes las clasificaron 4 exploradores (haiku) por nombre/carpeta/cabecera. Detalle: `clases-sin-portar-20261215.tsv`.
**Ojo:** CUBIERTA y PORTAR son inferencia por nombre, no verificación línea a línea.

| Categoría | Nº |
|---|---|
| CUBIERTA (probable, otro nombre en el port) | 616 |
| LIB (UniRx, DOTween, scrollers, NLayer, LiteNetLib…) | 264 |
| PORTAR | 148 |
| SDK (ads, login, AppsFlyer, IAP, push…) | 83 |
| VIEJA (debug/editor/test/temporada antigua) | 73 |

## PORTAR por área (a verificar antes de implementar)
- **Role Challenge** (modo entero): RoleChallenge* (Button/Display/Dialog/Presenter/PlayRoomManager/EndPresenter/Report/Model/Asset), JumpScarePresenter, ScareObject, NoteBoard, *SettlementDisplay.
- **Arena**: ArenaManager, ArenaDialog, ArenaDetail/Record/ResultDialog, ArenaWSEvent, WSArena*.
- **Buzón**: MailHandler(+Selector/Empty), MailItemModel, MailListResp/MailOpenResp.
- **NPC genérico** (~27: NPCComponent, NPCResourceManager, NPCAnimation*…) — 3v3 ya tiene NPC propios: comprobar qué falta.
- **Efectos VS S11–S20** (Giant, GodSlay, TomJerry, Tour, PrizeWheel, S17 NPC, NPCSing) — probablemente solo temporadas viejas.
- **Frenzy/oro** (DPSFrenzy*, Gold*, CoinFrenzy) — Fever inalcanzable en S28 (IsSeasonIndex(16)).
- **Fate** (DecideFateDialog…), color activators, BlackAndWhite, ErosionEffectCell, ScreenEffect.
- **Duelo** (DuelRequestDialog, WaitingForDuelReplyState), Guild GodSlaying load/modeinfo, WorldBossRPGManager, Trial blessings, AssaultTips, BasePKPhaseReplacer/PKPhaseVideoModel, JumpscareHintDialog, TaskCenter (sin bundle), SettingDialog (verificar vs ajustes del port).

## Verificación de las 616 "CUBIERTA" (cruce léxico, no de comportamiento) — `clases-cubiertas-verif-20261215.tsv`
OK 265 · DTO 64 · PARCIAL 274 · NO 13. NO: VSWinEffect, familia Huge (RoleHugeInfo…), ExtraShopPresenter/ExtraGoodsCell, VSComesoon, NodeSpriteHelper, StateMachines GameRound/PlayerRound/EnemyRound/TogetherRound/GameRoundMachine.
PARCIAL visibles: SignInDialog/paneles de check-in, LuckyWheel, Trial (votar/restart/grabación), WorldBoss anim/facción, TeamVS ShowWinnerEffect, KeyState FSM de toque, PlayRoomHealth ErrorTip, Holiday (roulette/boss clear), PopupManager genérico.
