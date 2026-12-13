# BossFight bugs (13-dic) - estado

NADA compilado ni probado en Player: el lock de build lo tenia otro obrero todo el rato; no hay capturas antes/despues. Revision estatica de compilacion hecha. Probar con: wait 240; bossfight; shot (+ clicks en coordenadas de captura).

| # | Estado | Evidencia / cambio |
|---|---|---|
| 1 Bosses this week | hecho (sin probar) | Prefab: Content = VerticalLayoutGroup spacing 175 + ContentSizeFitter; el port forzaba ignoreLayout y paso 130+175. Ahora deja actuar al layout (RecoveredBossFight.ShowWeeklyBosses). Falta MoreButton ("?" del dialogo): Ghidra WeeklyBossesDialog.c no tiene handler, pendiente. |
| 2 Iconos de rango en compañeros | hecho (sin probar) | ShowSlots: RankImageComponent/RankEffectController solo con jugador y rank_info (SlotPlayer.rank_info, WS 1010 trae player.rank_info). Falta: no se guarda rango aplicado (puede duplicar particulas en cada WS). |
| 3 VS panel visible | parcial | HideVsPanelCanvases desactiva Canvas del panel con overrideSorting>=40 que no son de la sala y loguea "[BBPC.Boss] canvas del panel VS oculto: <nombre>"; se restauran en OnDestroy. No verificado que el culpable sean canvases. |
| 4/9 Summon: X no cierra | hecho (sin probar) | SummonIntroductionDialogForBossfight tiene CloseButton y Leaderboard sin cablear. Ghidra SummonIntroductionDialogBase b__20_2: Tracker use_no_relic + SE_Tap + RelicUsage=0 + cierra. RecoveredRelicUsage.ShowDialog (compartido con el 1v1). |
| 5 "99999 relics" | hecho (sin probar) | Era el texto placeholder del prefab (OwnedRelicDisplayComponent). Ghidra Start: texto = RelicCountObservable = battle/season relics. Ahora se rellena con season.relics. |
| 6 Leave this room? | hecho (sin probar) | ReturnButton -> AskLeave: BaseDialog con vs_ask_exit_room, ok/cancel (OnlineVsDialogHelper.ExitInquiry, llamado desde BossFightPreparePresenter.__c). OK = Leave() previo; Cancelar = quedarse. Driver `bossleave` llama Leave() directo (no pasa por el dialogo). |
| 7 3v3 "item not exist" | hecho (sin probar) | Player.log:20252 err_code 6. El GET real (LOG_NET_uddp_2 #47, V4 #1627) lleva &season_id=28; el port enviaba teamvs/info sin season_id. Corregido en RecoveredTeamVsPrepare y RecoveredTeamVsMatch (solo GET). |
| 8 Botones | parcial | Edit Team (RecoveredBattleTeamDialog + status 3/2|1), Entry Effect (RecoveredEntryEffectDialog), Edit Emoji (RecoveredPrivateRoom.OpenEmojiEditorFromHome) cableados. "?" ExplainButton = WeeklyBossesDialog segun Ghidra BosssfightModeInfoPresenter b__7_0 (ya estaba). Falta guarda vs_cannot_editing de PrivateRoom (invitado en Ready). |
| 10 Leaderboard | hecho (sin probar) | Es el boton Leaderboard del dialogo Summon: Ghidra b__20_3 = Tracker click_rank + SE_Tap + GodLeaderboardDialog (GET battle/summon/leaderboard) -> RecoveredGodLeaderboard.Open(fe,null,100) (nuevo param de orden). |
| 11 Boss Assault | hecho (sin probar) | BossAssaultPresenter.Refresh: boton activo solo si boss_fight.boss_assault != null en la respuesta del servidor. AssultButton oculto si no viene; clic solo log (BossAssaultDialog no portado). |
| 12 Iniciar solo | hecho (sin probar) | Ghidra BossFightPreparePresenter.RefreshButton: MinPlayers solo en GuildGodSlayingRoom. needMin = godSlaying. 1032 sigue en SendUnverified (sim). |
| Invitar (+) | hecho (sin probar) | Original: click_invite_friend -> ShowInvite -> GameInvitationDialog/CreateFriendsDialog. Ahora abre RecoveredFriendsDialog.OpenGameInvitation(dry:true): 950 solo log (InviteSendDry). Clan: OpenClanCall como antes. |

## Inventario de botones (original -> port)
ReturnButton hecho; ExplainButton hecho; RelicUsageButton (Summon) hecho+Close/Leaderboard; BattleButton/ReadyButton/CancelButton ya estaban; TeamButton/EditEmojiButton/EntryEffectButton hechos; InviteButton x3 hecho; AssultButton hecho (oculto/log); FriendButton y EmojiButton por jugador: FALTAN (BindFriendButtons de PrivateRoom reutilizable; POST friend/apply real); CollectButton Seasonal ya estaba; Holiday CollectButton: falta (coleccion extra no grabada).

Archivos: RecoveredBossFight.cs, RecoveredRelicUsage.cs, RecoveredGodLeaderboard.cs, RecoveredFriendsInvite.cs, RecoveredTeamVsPrepare.cs, RecoveredTeamVsMatch.cs.
