# Season panel y SeasonHotfixManager: decompilado (PARCIAL)

Fuentes: D:\TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp (Pages/MainRoom/SeasonPanel, _global, Manager, Model/DynamicConfig, Game/SO) y W:\analysis\m0\dumps\6.0.6\dump.cs.
Lo marcado "pendiente" no esta verificado.

## 1. Clases y campos serializados (dump.cs)
- BaseSeasonPanelButtonEventHandler (abstract): Button offset 0x20. Start() suscribe onClick a HandleOnClick, que usa BehaviourAbilityScope y llama ProceedToPageAsync (abstracto). Se cancela al destruir.
- BasePeriodDisplayButtonStateSelector (abstract): Button 0x20; Subject<long> OnRefreshRequested 0x28; EventHandler<PeriodResult> OnPostResult 0x30; PeriodResult previousResult 0x38. Metodos: CheckSeasonSpecialEntry, GetPeriodState (abstracto), SetActive(bool).
- BasePeriodicDisplayButtonStyle: periodDisplayButton 0x20; HandleResult(sender, PeriodResult) virtual.
- HolidayDisplayButtonStyle: openTimeText 0x28, titleText 0x30, buttonImage (NetImage) 0x38, closedTint 0x40, hintObj 0x50, prevURL.
- PeriodicGameModeButtonStyle: fightOpenTimeText 0x28, buttonImage (Image) 0x30, defaultSprite 0x38, unknownFightSprite 0x40, closedTint 0x48, canEnterWhenIncoming (bool) 0x58.
- PeriodicUpdateHandler: buttons (BasePeriodDisplayButtonStateSelector[]) 0x20; subscriptions List<IDisposable> 0x28.
- PeriodResult (struct): State (PeriodState), DiffTs (long), RequestingRefreshTs (Nullable long).
- PeriodState: Opening=0, Incoming=1, IncomingNextSeason=2, NoIncoming=3, NeedRefresh=4.
- SeasonPanelContainer: components List<Object> 0x20; roleCollectionButton 0x28; seasonPanelComponents 0x30. Metodos CheckSeasonSpecialEntry, RefreshRoleCollectionText.
- SeasonPanelSelector: containerForSeason SerializableDictionary<int,SeasonPanelContainer> 0x20; overrideContainer 0x28; Selected 0x30; _overrideInstance 0x38; _lastOverridePrefab 0x40; _lastSeasonId 0x48.
- SeasonPanelPresenter: arenaButton 0x20; starBoosterPresenter 0x28; seasonPanelSelector 0x30.
- BossFightPrepareRoomSeasonalPanelSelector: panelForSeason SerializableDictionary<int,BossFightPrepareRoomSeasonalPanel> 0x20; overrideContainer 0x28.
- Hijos de BaseSeasonPanelButtonEventHandler: BossFight, Holiday, TeamVS, WorldBoss (override ProceedToPageAsync).
- Selectores hijos: BossFight, Holiday, TeamVS, WorldBoss (override GetPeriodState).

## 2. Estado de cada boton (GetPeriodState)
- Tiempo: NMNH.Utility.Singleton<TimeCorrectionManager>.CurrentServerTimestamp() (hora de servidor corregida).
- TeamVS (TeamVSButtonStateSelector::GetPeriodState, VA 0x29094DC): VSGameManager.instance+0x48 -> +0xf0 = TeamVSEntryModel. Llama GetRelationOfClosePeriod(now):
  - 0 -> Opening, DiffTs = modelo+0x18 - now.
  - 1 -> Incoming si modelo+0x38 == VSGameManager.CurrentSeasonID(), si no IncomingNextSeason; DiffTs = modelo+0x28 - now.
  - 2 -> NeedRefresh, RequestingRefreshTs = modelo+0x28 si >0.
  - otro -> NoIncoming.
- WorldBoss: VSSeasonModel.GetCurrentDisplayingWorldBoss, VSRankModel.GetRank, WorldBossEntryModel.GetRelation, EnumExtension.GetValueWithDefaultValue. Offsets pendiente.
- BossFight: modelo = VSGameManager+0x48 -> +0xc0. Compara now con modelo+0x10 (fin) y modelo+0x20 (inicio). Si fin paso -> HintTagHelper.SetWeeklyBossesShowed(). Compara modelo+0x3c con VSGameManager+0x48+0x10 para elegir state 2 (si menor) o 1. Semantica exacta pendiente.
- Holiday: AppDynamicConfigManager.TryGetHolidayActivityModel (via VSGameManager+0xd8 y +0xe0). Si modelo+0x40 > now -> state 0; si modelo+0x18 > now -> state 1 con DiffTs = modelo+0x18 - now; sin modelo -> NoIncoming. Que campo es inicio/fin pendiente.

## 3. Click (ProceedToPageAsync)
- BossFight: SE_Tap (SEPlayer.PlayOneShot). Crea GameStartInfo.BossFight.Room(CurrentSeasonID) y llama OnlineGameHelper.CreateOnlineGame(...) con callback. Flujo online, no pagina directa. Request exacto pendiente.
- Holiday: HolidayHelper.GetMainDialog; compara VSActivityModel.EntryPageIndex; abre HolidayEventDialogBase.
- TeamVS: SE_Tap; SeasonHotfixManager.LoadTeamVSAsync (SeasonHotfixTeamVSSo) -> TeamVSGameManager.TryShowPrepareWithLoading.
- WorldBoss: SE_Tap; DialogTool.CreateWorldBossDisplayDialog -> WorldBossDisplayDialog.Init.
- No hay requests HTTP directos en los 4 handlers; van por managers.

## 4. Periodicidad (PeriodicUpdateHandler)
- Start(): EveryUpdate().Buffer(1 s).Subscribe -> por cada boton CheckSeasonSpecialEntry(). Recalcula cada 1 s.
- OnEnable(): Merge de OnRefreshRequested de todos los botones -> Buffer(1 s) -> Where(lista.Count > 0) (verificado: 0 < iVar1) -> First -> RefreshSeason(Ts).
- RefreshSeason(Ts): BusEvent codigo 0x67 con long Ts -> Eventbus.SendEvent. Receptor pendiente.
- OnDisable(): dispone suscripciones.
- Zona horaria: no aparece. Timestamp de servidor corregido (unidades ms asumidas, no verificado).

## 5. CheckSeasonSpecialEntry (BasePeriodDisplayButtonStateSelector.c, ~linea 110)
- GetPeriodState y switch sobre State:
  - 0, 1, 2 -> SetActive(true) si no hay OnPostResult; si hay, dispara OnPostResult con el state.
  - 3 (default) -> SetActive(false).
  - 4 (NeedRefresh) -> si AppConfigManager.AutoRefreshSeasonEnable(): si el previo era 4 y DiffTs anterior < actual -> SetActive(false) + OnPostResult(4); si RequestingRefreshTs tiene valor -> Subject<long>.OnNext(ts).
- Guarda previousResult.
- SetActive(bool): gameObject del Button.

## 6. SeasonHotfixManager (Manager/SeasonHotfixManager*.c)
- Campos: 3 pares PreloadRequest<string,RemoteBundleItemInfo> + UnityBundleMemoryCacher (Main, Attract, TeamVS); cachés _cachedAsset, _cachedAttractAsset, _cachedTeamVSAsset.
- Seleccion de bundle (__c__DisplayClass22_0, lambdas b__0/b__1/b__2):
  1. VSGameManager.CurrentSeasonID().
  2. AppDynamicConfigManager.TryGetSeasonHotfixBundleModel(seasonId) -> SeasonHotfixBundleConfigModel.
  3. Modelo.RemoteDataPackModelBase.RemoteLocation -> RemoteBundleItemInfo.
  4. RemoteBundleAsPathRequest(location, mainCacheDir, name) con nombre "SeasonHotfixManager_Main", "SeasonHotfixManager_Attract", "SeasonHotfixManager_TeamVS".
  5. Sin modelo -> NoBundleException("No season hotfix bundle available").
- SeasonHotfixBundleConfigModel (dump 101917): Main (JSON "main"), Attract ("attract"), TeamVS ("teamvs"), cada uno RemoteBundleItemModel.
- LoadAsync / LoadAttractAsync / LoadTeamVSAsync (LoadAsync en SeasonHotfixManager.c:204). TryReleaseMain/Attract/TeamVS liberan cache.
- SeasonHotfixSo (CreateAssetMenu "SO/SeasonHotfixSo"): seasonPanelOverride (SeasonPanelContainer) 0x18; bossFightPrepareOverride 0x20; vsPanelBgOverride SerializableDictionary<int,VSPanelBgPresident.BgInfo> 0x28; worldFactionRankBannerOverride 0x30; keepsakeOverride SerializableDictionary<string,Sprite> 0x38.
- SeasonHotfixAttractSo: attractEffectOverride (GameObject) 0x18.
- SeasonHotfixTeamVSSo: teamVSAppearanceOverrides SerializableDictionary<TeamVSAppearanceSlot,GameObject> 0x18; teamVSUIConfigOverride 0x20.

## 7. Referencias
- VA: BaseSeasonPanelButtonEventHandler::HandleOnClick 0x2904AA4; TeamVSButtonStateSelector::GetPeriodState 0x29094DC; PeriodicUpdateHandler::RefreshSeason 0x2908864; PeriodicUpdateHandler::_Start_b__2_0 0x29089E8; PeriodicUpdateHandler::_OnEnable_b__3_2 0x2908A48.
- Ficheros: Pages/MainRoom/SeasonPanel/BasePeriodDisplayButtonStateSelector.c, PeriodicUpdateHandler.c, Manager/SeasonHotfixManager.__c__DisplayClass22_0.c.

## 8. Pendiente (no verificado)
- Offsets de TeamVSEntryModel (+0x18 fin / +0x28 inicio / +0x38 season), WorldBossEntryModel, VSGameManager+0xc0 (BossFight), TryGetHolidayActivityModel.
- Receptor del BusEvent 0x67.
- Request HTTP exacto en CreateOnlineGame y HolidayHelper.GetMainDialog.
- AppConfigManager.AutoRefreshSeasonEnable (valor y origen).
- Formato RemoteBundleItemModel (URL, md5, version) y /app_config.
