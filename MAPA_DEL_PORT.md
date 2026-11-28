# MAPA DEL PORT BB_PC — dónde está cada cosa (original ↔ port)
Generado el 28-nov-2026 cruzando `TODO_ordenado` (Ghidra Assembly-CSharp 6.0.6: `INDICE_clases.tsv` 4.883 clases e `INDICE_rutas_y_textos.md`) con `Assets/BBPC/Runtime`. Rutas del decompilado: `C:\Users\elpri\Downloads\TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp\<archivo>.c` (el nombre = ruta de la clase en el índice). El estado del port viene de notas del usuario y memoria, **no está verificado en el Player**.

## 1. Panel "VS" = SEASON PANEL (MainRoom)
El botón VS del menú principal abre el **SeasonPanel** (`Pages/MainRoom/SeasonPanel/`, 22 clases). Son 4 botones de modo + actualización periódica; cada uno usa `BaseSeasonPanelButtonEventHandler.HandleOnClick` (con `Pages.BehaviourAbilityScope`) y su `ProceedToPageAsync`:
| Botón | Clases (Pages/MainRoom/SeasonPanel) | A qué se conecta |
|---|---|---|
| **3V3 / TeamVS** | `TeamVSButtonEventHandler` (+`_ProceedToPageAsync`), `TeamVSButtonStateSelector` | `Manager.SeasonHotfixManager.LoadTeamVSAsync` → `Game.SO.SeasonHotfixTeamVSSo` (ScriptableObject **dentro del bundle de temporada**) → `TeamVSGameManager` (`VersusBattle/Online/Scripts/TeamVS`), `TeamVSHelper` (rutas `/beatmusic/battle/teamvs/*`) |
| **BossFight** | `BossFightButtonEventHandler`, `BossFightButtonStateSelector` | `BossFightManager` (`/beatmusic/battle/bossfight/*`, `/godslaying/*`, `/role/collection`), `Pages/MainRoom/BossFight/`, `Model/BossFight` |
| **WorldBoss** | `WorldBossButtonEventHandler`, `WorldBossButtonStateSelector` | `WorldBossHelper` + `WorldBossManager` (`/battle/worldboss/*`; abre 5 min cada 12 h según tus notas), `Model/WorldBoss`, UDP (`NMNH/UDP`, `FlyingWormConsole3/LiteNetLib`) |
| **Holiday** | `HolidayButtonEventHandler`, `HolidayDisplayButtonStyle`, `HolidayButtonStateSelector` | `Pages/MainRoom/HolidayEvents` (75 clases), `SeasonHotfixManager.LoadAsync/LoadAttractAsync` |
| (periódico) | `PeriodicUpdateHandler`, `PeriodResult`, `BasePeriodicDisplayButtonStyle`, `BasePeriodDisplayButtonStateSelector`, `PeriodicGameModeButtonStyle` | decide estado/estilo de cada botón por periodo (activo/cerrado/contador) |
VS 1v1 / online (no es un botón del panel; lo abre el flujo de VS): `VersusBattle/Online` (**976 clases**, la mayor área), `VSGameManager` (`/battle/season`, `/battle/match/v2`, `/match/action`, `/process/resource[/v2]`, `/process/report`), `OnlineVSGameManager` (`/battle/room/create|join|quit`), `VSPlayerResultManager` (`/battle/report`), `VSRaceCoinManager` (`/report/fever`), `VSPassManager` (`/battle/exchange`, `/battle/reward`), `VSActivityManager` (`/battle/activity/*`), `ArenaManager` (`/battle/arena`), `Trial*` (`/battle/trial/*`), `SummonHelper` (`/battle/summon/*`), `VersusBattle/SeasonIntroduction` (49), `Model/DynamicConfig/SeasonGuideModel` (guía/video de temporada, `NewNavigationBarController.CheckPopupSeasonVideo`), `Popup/Registries/Versus/SeasonDescriptionRegistry`.
Efectos de temporada en partida: `PlayRoom/S11Effect … S19Effect` (S17=63, S14=40, S16=30, …) y `PlayRoom/S18Effect/GodLoadTeamVsPanel`.
**Port actual:** solo botones placeholder sin request (nota del usuario). Pendiente todo lo anterior. Evidencia de red real: `LogReal606.txt` (summon 1v1, worldboss/create y clics de season panel), `docs/network-contracts.md`.

## 2. Cómo carga assets el juego original (y el análogo en el port)
| Original (Ghidra) | Qué hace | Port |
|---|---|---|
| `SimpleAssetBundleManager` (`..cctor` usa `/asset`; `GetVideoPath` escribe `<videoDir>/<name>_video.mp4` desde TextAsset) | gestor central de bundles de stage/roles/bg: descarga, caché en disco, carga | `RecoveredStageContent` (descarga a `BBPC.Content606/transport/<md5>`) + `RecoveredDynamicRoles` + `StagePackWorker.exe` (AssetStudio, convierte a pack PNG/json) |
| `AssetUtils.LoadBundleAsync / LoadBundleAsPathAsync`, `BundleNotFoundException` | carga bundle por nombre/ruta | idem (`RecoveredRoleAssets.Instantiate`) |
| `RemoteResource.Requests.RemoteBundleRequest / RemoteBundleAsPathRequest`, `PreloadableRemoteGameObjectRequests`, `BundleResolvingException` | peticiones remotas de bundles/prefabs (UI, skins, cosas fuera del stage) | sin equivalente genérico (cada pantalla trae su pack: `RecoveredUiPacks`) |
| `Wing.Tools.UWebCache.AssetBundleRequest`, `NMNH.Game.CustomCacheableDownloadHandler` (`/WebCache/`), `NMNH.AssetBundle.DiskSpaceNotEnoughException` | caché web/descarga con espacio en disco | `RecoveredCoverCache`, `RecoveredContentBytes` (hash md5/sha) |
| `BeatmapFetcher` (`FetchVideoPath`), `BeatmapResourceManager` (`nmnhbpmdtmp`, `nmnhbpmdadvtmp`, `nmnhbeginvideotmp.mp4`, `nmnhendvideotmp.mp4`) | descarga .bpm/.bpmd y videos begin/end de la canción | `RecoveredStageContent` (.bpm→`RecoveredBeatmap`), videos begin/end **no portados** |
| `Manager.SeasonHotfixManager` (LoadAsync/LoadAttractAsync/LoadTeamVSAsync, `NoBundleException`) + `SeasonHotfixBundleConfigModel` | bundle de temporada ("hotfix") con SOs: `SeasonHotfixSo`, `SeasonHotfixAttractSo`, `SeasonHotfixTeamVSSo` | **no portado** (prerrequisito del panel VS) |
| `PrefabsList.SavePrefab` + `RolePrefabs/{BF,GF,BOSS,BG}/<name>` | prefabs de roles del bundle; si faltan usa `*_selfmade` | `RecoveredDynamicRoles.ConvertWithFallbacks`, `RecoveredRoleAssets` |
| `Model.DynamicConfig.RemoteBundleItemInfo/Model` | config dinámica (`/app_config/dynamic`) que lista bundles remotos | `RecoveredConfiguration`, `RecoveredReadContracts` |
Videos de fondo de canción: prefab con Canvas+RawImage(RenderTexture)+VideoPlayer(URL); `BgVideoPlayer.AddVideo(url)` (ya portado en `RecoveredBgVideo`, por verificar).

## 3. Mapa del decompilado por área (carpetas de `INDICE_clases.tsv`)
| Carpeta | Clases | Qué es |
|---|---|---|
| `_global` (raíz) | 1409 | managers/diálogos sueltos: ShopBannerCell, ArenaDetailDialog, GuildMain*, OwnRolesManager, EntryEffectManager, BFTicketHelper, IAP… |
| `VersusBattle/Online` | 976 | VS online 1v1/3v3/boss/worldboss: managers, red, UDP/WS, hit records |
| `NMNH/Game` | 357 | núcleo de juego: beatmap, celdas, hit judgement, BeatmapFetcher/ResourceManager, CustomCacheableDownloadHandler |
| `VersusBattle/Scrpits` (sic) | 168 | NPC, escenas VS |
| `Pages/MainRoom` | 150 (+Popup 77, HolidayEvents 75, ShopPanel 45, PeriodicTask 41, Raffle 34, Lottery 22, SeasonPanel 22, FriendsSystem 17, EntryEffect 15, Reward 14, AccountTransfer 13, TaskCenter 12, BossFight 9, EXBF 9, PushView 7, SetPanel 7) | pantalla principal y sus paneles |
| `Pages/PlayRoom` | 23 (+MainRoom 17) | pantalla de juego/selección de canción |
| `Pages/Purchase` | 9 | compras IAP |
| `PlayRoom/S11..S19Effect`, `Appearance`, `RoleChallenge`, `UIConfig` | ~250 | efectos de temporada, apariencia (gamepad bundles), retos de rol |
| `Manager` (+Component) | 119 (+13) | managers globales (Friend, WorldBoss, BossFight, SeasonHotfix, AppWS, Adventure…) |
| `Model/*` | ~60 | modelos (BossFight, DynamicConfig, TeamVS, WorldBoss) |
| `ShopModels` | 29 | tienda |
| `NMNH/Utility|Module|Ads|UDP|Model|Common` | ~150 | singletons, anuncios, UDP |
| `UI/EnhanceScroll`, `EnhancedUI`, `MagneticScrollView`, `EnhancedScrollerDemos/*` | ~150 | scrollers de terceros |
| `FlyingWormConsole3/LiteNetLib`, `NLayer/Decoder`, `Wing/Tools`, `AssetsTools/Decor`, `Universal/Modules`, `Scripts/Debug` | ~170 | LiteNetLib (UDP), decoder mp3, utilidades |
Otros DLL (Ghidra `2_GHIDRA_legible_otros_dll`): UnityWebSocket (WS), Sqids (ids), GzipCompressor, protobuf-net, MaxSdk, AppsFlyer.

## 4. Port (`Assets/BBPC/Runtime`) ↔ original
| Área | Archivos del port | Original principal |
|---|---|---|
| Arranque/navegación/frontend | `RecoveredFrontend` (66 KB), `RecoveredNavigation`, `PortBootstrap`, `RecoveredStorage` | MainRoom/NavigationBar |
| Red/servicios | `RecoveredServiceClient` (65 KB), `RecoveredReadContracts` (41 KB), `RecoveredRequestEvidence`, `RecoveredLocalAccountState` | `RequestHelper*`, `AppConfigManager`, `TimeCorrectionManager`… (ver tabla de rutas §5) |
| Catálogo/selección de canción | `RecoveredCatalogView/Index/Layout`, `RecoveredChoiceLevelDialog`, `RecoveredDifficultyStyles`, `RecoveredSongRecommender`, `RecoveredCoverCache`, `SongCatalog` | `ChoiceLevelCanvasDialog`, `DifficultyStyleConfig` |
| Preparación de canción | `RecoveredStageContent`, `RecoveredDynamicRoles`, `RecoveredRoleAssets`, `RecoveredStageUnlock`, `RecoveredPreparationTrace`, `RecoveredClaimLoading` | `SimpleAssetBundleManager`, `BeatmapFetcher`, `PrefabsList` |
| Juego | `RecoveredPlayRoom`, `RecoveredStageSession`, `RecoveredBeatmap`, `RecoveredRolePresentation`, `RecoveredNoteEffects`, `RecoveredJudgementFeedback`, `RecoveredStageOverlays`, `RecoveredHealth`, `RecoveredCountdown`, `RecoveredAudioPlayback`, `UnityAudioClock`, `WindowsLaneInput`, `RecoveredBgVideo` | `NMNH/Game`, `GameBeatmapCellDefine`, `BossAnimator`… |
| Resultado | `RecoveredResultPanel`, `RecoveredResult606`, `RecoveredClaimReward`, `RecoveredDiamondRewardDialog`, `RecoveredRewardsDialog`, `RecoveredRewardSprites` | ResultRoom |
| Home/diálogos | `RecoveredHomeDialogs` (40 KB), `RecoveredLegacyDialog`, `RecoveredThemedDialog`, `RecoveredExplainDialog`, `RecoveredSignIn`, `RecoveredPeriodicTasks`, `RecoveredBattlePassBar/Cells`, `RecoveredLeaderboard`, `RecoveredStoryView` | Popup registries, TaskCenter, BattlePassManager (`/beatmusic/task/battle*`) |
| Tienda/skins | `RecoveredShopScreen/View`, `RecoveredSkinsScreen`, `RecoveredSkinPreview`, `RecoveredRolePost`, `RecoveredRevivePreview`, `RecoveredRarity` | ShopPanel, ShopModels, OwnRolesManager |
| UI base | `RecoveredUiBuilder`, `RecoveredUiPacks`, `RecoveredUiData`, `RecoveredCanvasScaler`, `RecoveredMarqueeText`, `RecoveredNestedScrollRect`, `RecoveredLocalization` | — |
| Test/validación (no producto) | `*Validation.cs`, `RecoveredTestDriver`, `RecoveredDebugCapture`, `RecoveredStageProbe/Replay`, `RecoveredSongLog` | — |
Sin portar (según notas): SeasonPanel/VS online, BossFight, WorldBoss, 3v3, Trial, Arena, Guild, Friends, Raffle/Lottery (parcial), Holiday events, videos begin/end, SeasonHotfix, WS (`/ws/home`), UDP.

## 5. Rutas del servidor (del índice de Ghidra) → clase que las llama

### /app_config
- `/app_config` ← AppConfigManager.FetchAsync
- `/app_config/advertise` ← ADConfigManager.FetchAsync
- `/app_config/dynamic` ← AppDynamicConfigManager.FetchAsync

### /asset
- `/asset` ← SimpleAssetBundleManager..cctor

### /beatmusic/adventure
- `/beatmusic/adventure/info` ← AdventureManager.GetChapterModelByIndex

### /beatmusic/battle/activity
- `/beatmusic/battle/activity/reward` ← VSActivityManager.ObtainReward
- `/beatmusic/battle/activity/rewards` ← VSActivityManager.RefreshRewardsInfoAsync
- `/beatmusic/battle/activity/tasks` ← VSActivityManager.RefreshActivityTasksInfoAsync

### /beatmusic/battle/arena
- `/beatmusic/battle/arena` ← ArenaManager.RefreshArenaInfoAsync

### /beatmusic/battle/bossfight
- `/beatmusic/battle/bossfight/create` ← BossFightManager.TryPostCreateGameRoomRequest
- `/beatmusic/battle/bossfight/info` ← BossFightManager.TryGetBossFightRoomInfo
- `/beatmusic/battle/bossfight/join` ← BossFightManager.TryPostJoinGameRoomRequest
- `/beatmusic/battle/bossfight/quit` ← BossFightManager.TryPostExitGameRoomRequest
- `/beatmusic/battle/bossfight/reward` ← BossFightManager.PostReceiveRewardRequest

### /beatmusic/battle/exchange
- `/beatmusic/battle/exchange` ← VSPassManager.TryExchangeDiamondForNextLevel

### /beatmusic/battle/godslaying
- `/beatmusic/battle/godslaying/create` ← BossFightManager.TryPostCreateGuildGodSlayingGameRoomRequest
- `/beatmusic/battle/godslaying/join` ← BossFightManager.TryPostJoinGuildGodSlayingGameRoomRequest
- `/beatmusic/battle/godslaying/quit` ← BossFightManager.TryPostExitGuildGodSlayingGameRoomRequest

### /beatmusic/battle/item
- `/beatmusic/battle/item/operation` ← VSOperationModel.TryAppendStarBoosterAsync, VSOperationModel.TryUseStarBoosterAsync

### /beatmusic/battle/keepsake
- `/beatmusic/battle/keepsake/tasks` ← KeepsakeHelper.GetKeepsakeInfoRequest

### /beatmusic/battle/mailbox
- `/beatmusic/battle/mailbox/mail` ← MailHandler.PostObtainRequest, VSGameManager.RefreshMailboxAsync

### /beatmusic/battle/match
- `/beatmusic/battle/match/action` ← ArenaManager.SendInvalidEndActionRequest, VSGameManager.SendMatchActionRequest
- `/beatmusic/battle/match/error` ← VSGameManager.SendMatchErrorRequest
- `/beatmusic/battle/match/v2` ← VSGameManager.MatchRivalAsync

### /beatmusic/battle/process
- `/beatmusic/battle/process/report` ← VSPlayerResultManager.TryReportHitRecord
- `/beatmusic/battle/process/resource` ← VSGameManager.LoadRivalRecordDataAsync
- `/beatmusic/battle/process/resource/v2` ← BossFightManager.TryLoadFakeUserHitRecordWithProgressIfNeed, TeamVSGameManager.TryLoadFakeUserHitRecordWithProgressIfNeed, VSGameManager.LoadRivalRecordDataAsyncV2 …

### /beatmusic/battle/report
- `/beatmusic/battle/report` ← VSPlayerResultManager.ReportPlayResult
- `/beatmusic/battle/report/fever` ← VSRaceCoinManager.ReportFeverResult

### /beatmusic/battle/reward
- `/beatmusic/battle/reward` ← BossFightManager.GetReward, RankHelper.GetArenaReward, RankHelper.GetRewardModels …

### /beatmusic/battle/room
- `/beatmusic/battle/room/config` ← DecorManager.GetRoomConfigAsync, DecorManager.PostRoomConfigAsync
- `/beatmusic/battle/room/create` ← OnlineVSGameManager.TryPostCreateGameRoomRequest
- `/beatmusic/battle/room/join` ← OnlineVSGameManager.TryPostJoinGameRoomRequest
- `/beatmusic/battle/room/quit` ← OnlineVSGameManager.TryPostExitGameRoomRequest

### /beatmusic/battle/season
- `/beatmusic/battle/season` ← VSGameManager.RefreshSeasonInfoAsync

### /beatmusic/battle/summon
- `/beatmusic/battle/summon/leaderboard` ← SummonHelper.GetLeaderboard
- `/beatmusic/battle/summon/reward` ← SummonHelper.PostSummonRewards
- `/beatmusic/battle/summon/tasks` ← SummonHelper.GetSummonTasks

### /beatmusic/battle/teamvs
- `/beatmusic/battle/teamvs/create` ← TeamVSHelper.CreateGameRoom, TeamVSHelper.CreateGuildGameRoom
- `/beatmusic/battle/teamvs/info` ← TeamVSHelper.Get3V3InfoRequest
- `/beatmusic/battle/teamvs/join` ← TeamVSHelper.JoinGameRoom
- `/beatmusic/battle/teamvs/match` ← TeamVSHelper.CreateGameMatch
- `/beatmusic/battle/teamvs/quit` ← TeamVSNetworkCenter.TryPostExitGameRoomRequest
- `/beatmusic/battle/teamvs/reward` ← TeamVSHelper.PostReceive3V3RewardRequest

### /beatmusic/battle/trial
- `/beatmusic/battle/trial/comment` ← TrialRequestHelper.GetTrialCommentAsync, TrialRequestHelper.PostTrialCommentAsync
- `/beatmusic/battle/trial/list` ← TrialRequestHelper.GetTrialListAsync
- `/beatmusic/battle/trial/prepare/choice` ← TrialRequestHelper.GetSongChoiceAsync, TrialRequestHelper.PostSongChoiceAsync
- `/beatmusic/battle/trial/prepare/list` ← TrialRequestHelper.GetTrialPrepareListAsync
- `/beatmusic/battle/trial/prepare/record` ← TrialRequestHelper.GetSongRecordInfoAsync
- `/beatmusic/battle/trial/prepare/record/confirm` ← TrialRequestHelper.PostSongRecordConfirmAsync
- `/beatmusic/battle/trial/prepare/record/report` ← TrialResultManager.PostSongRecordDetailAsync
- `/beatmusic/battle/trial/prepare/record/submit` ← TrialRequestHelper.PostSubmitRecordAsync
- `/beatmusic/battle/trial/process/resource` ← TrialRequestHelper.GetHitRecordAsync
- `/beatmusic/battle/trial/report` ← TrialResultManager.PostSongChallengeDetailAsync

### /beatmusic/battle/worldboss
- `/beatmusic/battle/worldboss/create` ← WorldBossHelper.CreateRoom
- `/beatmusic/battle/worldboss/join` ← WorldBossHelper.JoinRoom
- `/beatmusic/battle/worldboss/leaderboard` ← WorldBossHelper.TryGetLeaderBoardInfo
- `/beatmusic/battle/worldboss/leaderboard/guild` ← WorldBossHelper.TryGetGuildLeaderBoardInfo
- `/beatmusic/battle/worldboss/match` ← WorldBossHelper.CreateMatch
- `/beatmusic/battle/worldboss/quit` ← WorldBossManager.TryPostExitGameRoomRequest

### /beatmusic/emoticon
- `/beatmusic/emoticon/list` ← EmoticonManager.RequestEmoticonList
- `/beatmusic/emoticon/sync` ← EmoticonManager.RequestSyncEmoticon

### /beatmusic/favorite
- `/beatmusic/favorite/add` ← CollectionHelper.SetCollect
- `/beatmusic/favorite/delete` ← CollectionHelper.CancelCollect
- `/beatmusic/favorite/list` ← CollectionHelper.LoadFavoriteModelList

### /beatmusic/friend
- `/beatmusic/friend/apply` ← FriendManager.RequestFriendApply
- `/beatmusic/friend/list` ← FriendManager.RequestFriendList
- `/beatmusic/friend/pending` ← FriendManager.RequestFriendPending
- `/beatmusic/friend/process` ← FriendManager.RequestFriendProcess
- `/beatmusic/friend/remove` ← FriendManager.RequestFriendRemove
- `/beatmusic/friend/search` ← FriendManager.RequestFriendSearch

### /beatmusic/gamepad
- `/beatmusic/gamepad/config` ← GamePadApperanceInfos.PostUpdateSelected
- `/beatmusic/gamepad/list` ← GamePadAppearanceManager.GetInfoAsync, GamePadAppearanceManager.GetInfoBlockedAsync

### /beatmusic/guild
- `/beatmusic/guild/apply` ← GuildHelper.PostApplyImpl
- `/beatmusic/guild/apply/pending` ← GuildHelper.GetPendingApplyImpl
- `/beatmusic/guild/apply/process` ← GuildHelper.PostProcessApplyImpl
- `/beatmusic/guild/create` ← GuildHelper.PostCreateImpl
- `/beatmusic/guild/detail` ← GuildHelper.GetDetailImpl
- `/beatmusic/guild/disband` ← GuildHelper.PostDisbandImpl
- `/beatmusic/guild/intro` ← GuildHelper.GetIntro
- `/beatmusic/guild/invite` ← GuildHelper.PostInviteImpl
- `/beatmusic/guild/invite/pending` ← GuildHelper.GetPendingInviteImpl
- `/beatmusic/guild/invite/process` ← GuildHelper.PostProcessInviteImpl
- `/beatmusic/guild/member/designate` ← GuildHelper.PostDesignateMemberImpl
- `/beatmusic/guild/member/remove` ← GuildHelper.PostRemoveMemberImpl
- `/beatmusic/guild/profile` ← GuildHelper.PostProfileImpl
- `/beatmusic/guild/quit` ← GuildHelper.PostQuitImpl
- `/beatmusic/guild/recommend` ← GuildHelper.GetRecommendImpl
- `/beatmusic/guild/search` ← GuildHelper.GetSearchImpl

### /beatmusic/leaderboard
- `/beatmusic/leaderboard/challenge` ← RankPresenter.GetChallengeModel
- `/beatmusic/leaderboard/challenge/prize` ← ChallengeRewardDialog.GetRankRewarded
- `/beatmusic/leaderboard/region` ← RankPresenter.GetAreaModel
- `/beatmusic/leaderboard/rules` ← RankPresenter.GetRuleByID
- `/beatmusic/leaderboard/world` ← RankPresenter.GetWorldModel

### /beatmusic/result
- `/beatmusic/result/report` ← AdventureManager.ReportResultStoryAndRetry, AdventureRoomController.ReportResult, GameStageController.ReportResultStoryAndRetry …
- `/beatmusic/result/reward` ← AdventureRoomController.LoadCombo, DiamondRewardBar.RequestMultipleReward, ResultDiamondPart.LoadCombo …

### /beatmusic/role
- `/beatmusic/role/action` ← OwnRolesHelper.RequestChangeRoleStatus
- `/beatmusic/role/collection` ← BossFightManager.RequestBossCollection, CollectionManager.FetchAsync
- `/beatmusic/role/config` ← UserProfileManager.ChangeRoleConfigInfoAsync
- `/beatmusic/role/info` ← OwnRolesManager.GetBFInfoAsync
- `/beatmusic/role/own` ← OwnRolesManager.RefreshOwnRolesFromServer
- `/beatmusic/role/preview` ← OwnRolesManager.PostBFPreviewStateAsync
- `/beatmusic/role/unlocking/v2` ← CollectionManager.UnlockRoleByReason

### /beatmusic/shop
- `/beatmusic/shop/goods` ← ShopManager.RefreshShopConfig
- `/beatmusic/shop/goods/discount` ← ShopManager.GetShopDiscountRequest
- `/beatmusic/shop/goods/emoticon` ← EmoticonManager.RequestShopEmoticonList
- `/beatmusic/shop/goods/entryeffect` ← EntryEffectManager.RequestEntryEffectList
- `/beatmusic/shop/goods/lottery` ← ShopManager.PostLotteryRequest, ShopManager.PostLotteryRequest
- `/beatmusic/shop/goods/purchase` ← ShopManager.GetPurchaseRequest

### /beatmusic/stage
- `/beatmusic/stage/free` ← FreeSongHelper.StartAsync
- `/beatmusic/stage/info` ← PushViewDialog.StartAsync, StageInfoFetcher.StartAsync
- `/beatmusic/stage/list` ← SongsManager.LoadSongsItems
- `/beatmusic/stage/unlocking` ← MainViewController.ReportADRewarded, PushHandler.ReportADRewarded, RecommendDialog.ReportADRewarded …

### /beatmusic/story
- `/beatmusic/story/info` ← PushViewDialog.StoryAsync, StoryInfoFetcher.StartAsync
- `/beatmusic/story/list` ← StoriesManager.LoadStoryItems
- `/beatmusic/story/unlocking` ← MainViewController.ReportADRewarded, PushHandler.ReportADRewarded, ResultViewController.ReportADRewarded

### /beatmusic/task
- `/beatmusic/task/battle` ← BattlePassManager.RefreshBattlePassData, BattlePassManager.RefreshBattlePassDataForChange
- `/beatmusic/task/battle/exchange` ← BattlePassManager.<<TryExchangeDiamondForNextLevel>b__28_0>d
- `/beatmusic/task/battle/reward` ← BattlePassManager.TryReceiveReward
- `/beatmusic/task/period/list` ← PeriodicTasksHelper.GetPeriodTaskListImpl
- `/beatmusic/task/period/reward` ← PeriodicTasksHelper.PostPeriodTaskRewardImpl
- `/beatmusic/task/signin` ← SignInManager.StartAsync
- `/beatmusic/task/signin/reward` ← SignInCell.ReportRewarded

### /beatmusic/user
- `/beatmusic/user/box/list` ← UserNameManager.GetBoxModelList
- `/beatmusic/user/delete` ← UserProfileManager.PostUserAccountDelete
- `/beatmusic/user/login` ← LoginManager.<>c__DisplayClass13_0.<<Login>g__OnSuccessCallback|0>d
- `/beatmusic/user/logout` ← LoginManager.<>c__DisplayClass14_0.<<LogOut>g__LogOutServer|0>d
- `/beatmusic/user/profile/v2` ← UserProfileManager.FetchUserProfileAsync, UserProfileManager.PostUserProfileAsync
- `/beatmusic/user/transfer` ← AccountTransferHelper.<>c__DisplayClass4_0.<InvokeTransferImpl>b__2
- `/beatmusic/user/wealth` ← UserInfoManager.FetchAsync, UserInfoManager.TryFetchUserWealthAsync

### /common
- `/common/feedback` ← FeedbackHelper.PostFeedbackRequest
- `/common/init/config` ← AppInitHelper.RequestInitInfo
- `/common/prompt` ← MainViewController.<>c.<Start>b__26_0, PromptManager.VerifyAppAvailable
- `/common/push/token` ← AndroidPushManager.ReportToken
- `/common/time/sync` ← TimeCorrectionManager.FetchServerTimeDeltaAsync
- `/common/unique_device_id` ← UDIDManager.St

### /payment
- `/payment/google/verification` ← IAPHelper.VerifyBuyToServerAsync

### /service
- `/service/log/event` ← ServerLogManager.Report

### /ws
- `/ws/home` ← AppWSManager.ConnectServer, AppWebSocketConfig..ctor

## 6. Cómo investigar algo concreto (sin gastar tokens)
1. Buscar la clase en `INDICE_clases.tsv` (`grep -i`), abrir solo ese `.c` con Read offset/limit (cada método trae firma C# y VA).
2. Si es red: buscar la ruta aquí (§5) y la respuesta real en `LogReal606.txt`/`LogShopown.txt`/`HTTP_BB.txt` con grep del endpoint (delegar al explorador haiku).
3. Si es UI/prefab: typetree real del bundle (UnityPy/AssetRipper/AssetStudio) — `DumpTree` del conversor para prefabs; `analysis/integration-v418/assetripper-export`.
4. Para portar un panel entero: explorador → resumen (clases, rutas, prefabs, logs) → obrero implementa → comparar contra captura/asset original.
