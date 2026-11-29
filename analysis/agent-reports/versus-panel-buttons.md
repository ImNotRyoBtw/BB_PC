# Inventario botones VersusPanel (original) vs port

Fuentes: typetree `analysis/typetree_api/out/base_seasonpanel.txt`; Ghidra `TODO_ordenado/TODO/1_GHIDRA_legible_Assembly-CSharp/_global` (VersusPanel.c, VSNormalPanel.c, VSNormalPanel.__c.c, VSNormalPanel.__c__DisplayClass14_0.c, VSPassBar.c, RankBar.c, PersonalEditorButtons.c, Summon/RelicUsageButton.c, Pages/MainRoom/SeasonPanel/*); Frida `analysis/uploads-1128/frida/RESUMEN_FRIDA.md`, `FLUJO_BUNDLES_CDN.md`; `LogReal606.txt` (conteos); port `Assets/BBPC/Runtime`.
Estado: "no ref" = ningun .cs del port menciona el nombre del GameObject/script. Rutas de Ghidra abreviadas a `_global/`.

| botón (GameObject) | script original | acción al clic | endpoint(s) | bundle/diálogo CDN | estado en port |
|---|---|---|---|---|---|
| RecordButton (VSNormalPanel.recordButton 0x20) | VSNormalPanel | `__c._Start_b__14_0`: DialogTool::TryShowRecordDialog → RecordDialog.RefreshData | no confirmado en LogReal (sin endpoint de record) | RecordDialog (no resuelto) | no ref (oculto/no funcional) |
| VSPassBar (VersusPanel/…/VSPassBar) | VSPassBar | ShowVSPassDialog: Tracker "click_vs_pass" + DialogManager.GetDialog(VSPassDialog) | VSPassModel por WS/API (no resuelto) | VSPassVipTipDialog carga role/bf_s28_bird.png, cover_bf_*; sin bundle directo | no ref (barra ausente) |
| RewardButton (RankBar.rewardButton) | RankBar | RankBar.RequestAllRankRewards → GetAllRewards → RankHelper::GetRewardModels | POST /beatmusic/battle/reward (Frida 4×), /battle/activity/reward (log 20×) | GetRewardDialog (Frida 10×); role/bf_s28_*, image/s28_master.png | no ref |
| RankBar (rank, stars, bonus, masterSlider) | RankBar | sin clic propio; anima estrellas/corazón/escudo/revive (DisplayStar*/DisplayRevive*) tras partida | GET battle/season (datos rango) | RankChangerDialog / RankReviveDialog (Ghidra 5×/5×) | no ref por nombre; navigation.json lo deja (ver nota) |
| StarBooster (RankBar/StarBoosterPresenter) | StarBoosterPresenter | ShowStarboosterAppend, VSOperationModel TryUseStarBoosterAsync | battle/starbooster (no confirmado) | — | no ref |
| DetailButton (VersusPanel.detailButton 0x50) | VersusPanel | `__c._Start_b__10_0` → abre detalle; PreSeasonRankPanel si aplica (`_Start_b__10_1`) | no resuelto | SeasonDisplayDetailDialog (Frida 2×) | no ref |
| BattleButton (VSNormalPanel.battleButton 0x40) | VSNormalPanel | DisplayClass14_0._Start_b__1: SoundManager + OnlineGameHelper.CreateOnlineGameImpl/WrapByJoining | WS AppWS (WSSimpleSendMessage 0x3ac) | — | online: zona Claude Code |
| PrivateRoomButton (VSBottom, 0x48) | VSNormalPanel | `_Start_b__14_2` → DialogTool::CreateChooseRoomDialog | WS/room (no resuelto) | ChooseRoomDialog.prefab (Frida 3×) | no ref |
| FriendsButton (0x58) + RedIcon | VSNormalPanel | `_Start_b__3` → DialogTool::CreateFriendsDialog → FriendsDialog.ShowWithInviteData("tab_battle"); oculta RedIcon con HintTagHelper.PendingFriendTs | red de amigos (ver zona online) | FriendsDialog | no ref |
| GuildButton (0x78) + RedDot (0x80) | VSNormalPanel | `_Start_b__7` → GuildManager.SafeShowGuildDialog | API guild (no resuelto) | Guild dialogs | no ref |
| UserInfo: NameBoxComponent (0x30) | NameBoxComponent / FriendOrEmojiComponent | muestra nombre/guild/ranking; FriendOrEmoji abre popup (`_Start_b__8`) | perfil profile/v2 (log 6×) | ShowEmoticonComponent | no ref |
| TeamButton (PersonalEditorButtons.teamButton) "Edit Team" | PersonalEditorButtons | `__Init_b__1_d`: VSTeamRolesManager.PrepareChangeSelectedRoles + DialogTool::CreateBattleBFTeamEditDialog; VSNormalPanel `_Start_b__6` refresca roles | teamvs/roles (no resuelto) | BattleBFTeamEditDialog | no ref |
| EditEmojiButton (editEmoButton) | PersonalEditorButtons | `__Init_b__0_d` → DialogTool::CreateEditEmojiDialog (RefreshGoods/RefreshEmoticon) | emoticon/goods (no resuelto) | EditEmoticonDialog | no ref |
| EntryEffectButton "Entry Effect" | PersonalEditorButtons | `__Init_g__showEntryEffectDialog_2_d` → DialogTool::CreateEntryEffectShopDialog (y CreateBuyEntryEffectInquiryDialog) | tienda entry effect (no resuelto) | EntryEffectShopDialog | no ref |
| RelicUsageButton (BattleParent) | RelicUsageButton | ShowDialog → DialogTool.ShowSummonIntroductionDialog + WaitForDismiss; texto Use1/Use10 | no resuelto | SummonIntroductionDialog (Frida 1×) | no ref |
| RoleCollectionButton (SeasonPanelContainer) | RoleCollectionButton (vacío) | DialogTool::CreateRoleCollectionDialogForSeason | no resuelto | RoleCollectionDialogForSeason | no ref |
| PreSeasonRankPanel.continueButton | PreSeasonRankPanel | cierra panel; muestra rango de temporada (RankEffectController) | GET battle/season | — | no ref |
| VSErrorPanel.retryButton | VSErrorPanel | VersusPanel.LoadData(refreshTs) de nuevo; texto "loading_fail_retry" | GET battle/season | — | no ref |
| VSNeedPlayPanel.goToPlayButton | VSNeedPlayPanel | VersusPanel b__14_0: VSGameManager.SendMatchActionRequest(…,3,1) / FinishVersusGame | match action (no resuelto) | — | parcial: RecoveredLeaderboard.cs:81 usa "GoToPlayButton" (otra pantalla) |
| VSComesoon (ComeSoonPanel) | VSComesoon | solo textos startText/countdown | — | — | no ref |
| SeasonPanel 3V3Button (TeamVS) | TeamVSButtonEventHandler | ProceedToPageAsync (Pages/MainRoom/SeasonPanel) | GET battle/season, task/period/list | hotfix S28_config_teamvs_<hash> | parcial: RecoveredSeasonPanel.cs:13 estados; clic no verificado |
| SeasonPanel BossFightButton | BossFightButtonEventHandler | ProceedToPageAsync | battle/bossfight/info, /create (log 10×) | hotfix S28_config (BossClear) | parcial: estados en RecoveredSeasonPanel.cs |
| SeasonPanel WorldBossButton | WorldBossButtonEventHandler | ProceedToPageAsync | worldboss (no resuelto) | — | parcial: estados en RecoveredSeasonPanel.cs |
| SeasonPanel HolidayEntryButton | HolidayButtonEventHandler | ProceedToPageAsync (HolidayButtonStateSelector) | task/period/list | Halloween26*/ holiday bundles | parcial: estados en RecoveredSeasonPanel.cs |

Notas:
- Puertos: RecoveredSeasonPanel.cs (4 botones y refresco de `battle/season?season_id`, RecoveredServiceClient.cs:55-65). Nada en el port referencia RecordButton, RewardButton, VSPassBar, RankBar, DetailButton, EntryEffect, TeamButton, RelicUsage, RoleCollection, PreSeasonRankPanel ni VSErrorPanel por nombre.
- RecoveredNavigation.cs:40 marca `.RankBar`, `.NameBoxComponent`, `.SeasonPanelPresenter` como "requiresModel" solo para scripts; `requiresModel` real (l.38) oculta PopupWindow, DetailDisplayPanel, BannerCell y LoadingIndicator. Los demás quedan con su jerarquía serializada sin lógica.
- Endpoints sin confirmar en LogReal606 (no hay grep de record/vspass/detail/entry/team): quedan como "no resuelto"; requieren un hook o grep de `DialogTool`/URL en LogReal.
- Pendiente de digerir: `_global/VSPassBar.c` (UpdateVSPass, WS del pase), `Pages/MainRoom/SeasonPanel/BaseSeasonPanelButtonEventHandler._HandleOnClick`, cuerpo de `VersusPanel.__c._Start_b__10_0`, `RankBar.RequestAllRankRewards` (URL exacta).

Prioridad (lo que falta, para datos reales): 1) RewardButton → POST battle/reward + GetRewardDialog; 2) RecordButton (buscar endpoint en LogReal); 3) VSPassBar (dialogo VSPassDialog + API); 4) DetailButton y PreSeasonRankPanel.continue; 5) TeamButton/EntryEffect/EditEmoji (tiendas y roles, probablemente zona online); 6) VSNeedPlay/VSError retry.

## Implementado: RewardButton -> SeasonDialogWithKeepSake
RecoveredSeasonDialog.cs (pack heavydialog7 33fcd04f, escenas SeasonDialogWithKeepSake/RewardBar). Lista rank_rewards con rewards>0 o rank 800 (9 barras, una por frame, ~420 ms total), nombre de rango, celdas diamante/rol/name_box, estado Received (status 2), barras maestras con name_box en RankNameBorder. Diferencias: pestana Keepsake sin portar (GET battle/keepsake/tasks, params/respuesta no capturados), MoreButton/Leaderboard de Beat God (IntroDialog), UpgradeIcon, particulas; el original no marca el rango actual (RewardBar.Refresh no lee Highlight); name_box en barras maestras no se vio cargado en la captura (verificar).
