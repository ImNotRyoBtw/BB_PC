# Season panel: estados de periodo (PeriodState) - Ghidra + dump.cs 6.0.6

Fuentes: Ghidra TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp (ficheros citados) y analysis\m0\dumps\6.0.6\dump.cs (lineas dadas).
Nullable<T> = {bool hasValue @+0, valor @+8 si long / @+4 si int}. En los modelos de dump, el campo Nullable esta en X y su valor en X+8 (long) o X+4 (int).
PeriodState (dump.cs:87718): Opening=0, Incoming=1, IncomingNextSeason=2, NoIncoming=3, NeedRefresh=4.
PeriodResult (dump.cs ~87736, struct): State @0x0 (int), DiffTs @0x8 (long), RequestingRefreshTs @0x10 (Nullable long).
DEFAULT = valor estatico PeriodResult de TypeInfo+0xb8 (su valor real esta en el .cctor, NO inspeccionado).

## 1. TeamVSEntryModel (dump.cs:99864, TypeDefIndex 3007)
- 0x10 PeriodID (string, JSON "period_id")
- 0x18 CloseTs (long, "close_ts")
- 0x20 RefreshTs (Nullable long, "refresh_ts"); su valor esta en 0x28
- 0x30 RoundTaskResetTs (long, "round_task_reset_ts")
- 0x38 NextStartSeasonID (int, "next_start_season_id")
- 0x40 SummonEntry (SummonEntryModel, "summon_entry")
- GetRelationOfClosePeriod(long ts) VA 0x2969C9C (dump.cs:99945; Ghidra Model/TeamVS/TeamVSEntryModel.c:140):
  if (ts < CloseTs) return 0;
  if (RefreshTs.value /*0x28*/ <= ts) return 2;   // NO comprueba hasValue
  return 1;
  Devuelve 0, 1 o 2 (enum WorldBossEntryModel.Relation).

## 2. BossFight
- VSGameManager+0x48 = CurrentSeasonModel (VSSeasonModel). VSSeasonModel+0x10 = SeasonID (int). VSSeasonModel+0xC0 = BossFightEntry.
- BossFightEntryModel (dump.cs:102763): 0x10 CloseTs (long, "close_ts"); 0x18 RefreshTs (Nullable long, valor @0x20, "refresh_ts"); 0x28 CollectionID ("collection_id"); 0x30 ExtraCollectionID ("extra_collection_id"); 0x38 NextStartSeasonID (Nullable int, valor @0x3c, "next_start_season_id"); 0x40 SummonEntry ("summon_entry").
- BossFightButtonStateSelector.GetPeriodState VA 0x2905958 (Ghidra Pages/MainRoom/SeasonPanel/BossFightButtonStateSelector.c):
  vsgm = VSGameManager.Instance; e = vsgm.CurrentSeasonModel.BossFightEntry   // null -> throw (noreturn)
  now = TimeCorrectionManager.CurrentServerTimestamp()
  if (e != null && (e.CloseTs - now == 0 || e.CloseTs < now)) {              // cerrado
      HintTagHelper.SetWeeklyBossesShowed(false)                              // efecto secundario
      ref = e.RefreshTs.value                                                 // 0x20
      if (ref < 1) return DEFAULT;
      if (now - ref != 0 && ref <= now) return PeriodResult(NeedRefresh=4, DiffTs=now-ref, RequestingRefreshTs=ref);
      if (vsgm.CurrentSeasonModel.SeasonID < e.NextStartSeasonID.value) return PeriodResult(IncomingNextSeason=2, DiffTs=ref-now);
      return PeriodResult(Incoming=1, DiffTs=ref-now);
  } else {                                                                    // abierto (CloseTs > now)
      return PeriodResult(Opening=0, DiffTs=e.CloseTs-now, RequestingRefreshTs=null);
  }

## 3. WorldBoss
- VSSeasonModel+0xE8 = WorldBossEntry (WorldBossEntryModel[]); VSSeasonModel+0xF0 = TeamVSEntry.
- WorldBossEntryModel (dump.cs:99036): 0x10 ID; 0x18 PeriodID; 0x20 Description; 0x28 DescriptionGuild; 0x30 Role; 0x38 CloseTs (long, "close_ts"); 0x40 StartTs (long, "start_ts"); 0x48 RemainingPlays (int); 0x4C SeasonID (int); 0x50 HighestDiamond; 0x54 PlayMode; 0x58 RewardReceive; 0x60 RewardReceiveGuild; 0x68 MinRank (Ranks).
- VSSeasonModel.GetCurrentDisplayingWorldBoss(ts) VA 0x29F3F14 (Ghidra VersusBattle/VSSeasonModel.c:918): recorre WorldBossEntry; el bucle sigue mientras
  (e.CloseTs < ts) || (e.StartTs <= ts && e.RemainingPlays < 1). Devuelve el elemento que no cumple (lectura parcial: el bloque final no esta cerrado del todo; verificar).
- WorldBossEntryModel.GetRelation(ts) VA 0x29685D4 (Ghidra Model/WorldBoss/WorldBossEntryModel.c:358):
  if (CloseTs < ts) return 2;
  if (ts < StartTs) return 0;
  return RemainingPlays < 1 ? 2 : 1;
- WorldBossButtonStateSelector.GetPeriodState VA 0x2909D40 (Ghidra Pages/MainRoom/SeasonPanel/WorldBossButtonStateSelector.c). Rank: iVar1 = VSSeasonModel+0x38 (modelo rank) +0x10 -> VSRankModel.GetRank, o -1 si null.
  now = CurrentServerTimestamp()
  vsm = VSGM.CurrentSeasonModel
  if (vsm == null || vsm.WorldBossEntry == null) return DEFAULT;
  cur = vsm.GetCurrentDisplayingWorldBoss(now)
  if (cur != null) {
     rel = cur.GetRelation(now)
     if (rel == 0) {                                     // aun no empieza
        if (vsm.SeasonID < cur.SeasonID) { if (rank < cur.MinRank) return DEFAULT; st = IncomingNextSeason(2) }
        else                             { if (rank < cur.MinRank) return DEFAULT; st = Incoming(1) }
        diff = cur.StartTs - now
     } else if (rel == 1) {                              // en curso
        if (vsm.SeasonID < cur.SeasonID || rank < cur.MinRank) return DEFAULT
        st = Opening(0); diff = cur.CloseTs - now
     } else return DEFAULT                               // rel == 2
  } else {                                               // no hay boss mostrandose
     last = WorldBossEntry[Count-1]                      // EnumExtension.GetValueWithDefaultValue(arr, len-1)
     ref = last.CloseTs (0 si null)
     return PeriodResult(NeedRefresh=4, DiffTs=now-ref, RequestingRefreshTs=ref)
  }
  Lectura de ramas aproximada: confirmar en el .c si importa.

## 4. Holiday
- Origen: AppDynamicConfigManager._FetchAsync_d__5 hace GET AssembleGetURLStr("/app_config/dynamic") (Ghidra NMNH/Game/AppDynamicConfigManager._FetchAsync_d__5.c:110). El JSON va al diccionario configs; TryGetDictionaryValue(key) VA 0x2CABFB4. Clave "holiday_activity" (Ghidra AppDynamicConfigManager.c:1259).
- TryGetHolidayActivityModel(string activityID) VA 0x2CACB98 (dump.cs:180482): busca configs["holiday_activity"][activityID] y deserializa con Newtonsoft JsonConvert.DeserializeObject. Null si no existe.
- VSSeasonModel+0xD8 = Activity (VSActivityModel, dump.cs:112015): 0x10 Type; 0x18 ActivityID (string); 0x20 ActivePoint; 0x38 IntroduceCloseTs (long); 0x40 CloseTs (long).
- VSSeasonModel+0xE0 = NextActivity (VSNextActivityModel, dump.cs:112977): 0x10 ActivityID (string, JSON "activity_id"); 0x18 OpenTs (long, JSON "open_ts").
- HolidayActivityModel (dump.cs:101278, JSON de /app_config/dynamic): 0x10 EntryCover (CoverModel, "entry_cover"); 0x18 EntryTitle ("entry_title"); 0x20 EntryTitleColor ("entry_title_color"); 0x28 EntryTimeColor ("entry_time_color"); 0x30 PopupWindow; 0x38 MainWindow; 0x40 TokenNotEnoughMessage; 0x48 PlayRoomConfig.
  (Los +0x18/+0x40 que pediste son de VSActivityModel / VSNextActivityModel, no de HolidayActivityModel.)
- HolidayButtonStateSelector.GetPeriodState VA 0x29061C0 (Ghidra Pages/MainRoom/SeasonPanel/HolidayButtonStateSelector.c):
  act = VSGM.CurrentSeasonModel.Activity (+0xD8); nxt = VSGM.CurrentSeasonModel.NextActivity (+0xE0)
  curHol = act ? TryGetHolidayActivityModel(act.ActivityID) : null;   bVar1 = curHol != null
  nxtHol = nxt ? TryGetHolidayActivityModel(nxt.ActivityID) : null;   bVar2 = nxtHol == null
  now = CurrentServerTimestamp()
  if (bVar1 && act.CloseTs != now && now <= act.CloseTs) return PeriodResult(Opening=0, DiffTs=act.CloseTs-now)
  if (bVar2) return DEFAULT (NoIncoming)
  if (nxt == null) -> error (noreturn)
  if (now < nxt.OpenTs) return PeriodResult(Incoming=1, DiffTs=nxt.OpenTs-now)
  return PeriodResult(NeedRefresh=4, DiffTs=now-nxt.OpenTs, RequestingRefreshTs=null)
  Holiday no produce estado 2 (IncomingNextSeason). Lectura aproximada del bloque bVar1/else.

## 5. Textos (estilos)
- Contador: TimeHelper.GetRemainingTimeString(DiffTs). Clave segun estado: estado 0 -> I18N.Text("close_in"); otro -> I18N.Text("open_in").
- HolidayDisplayButtonStyle.HandleResult (Pages/MainRoom/SeasonPanel/HolidayDisplayButtonStyle.c:140-210):
  - estado 3 o 4 -> oculta el boton (SetActive false). Estados 0,1,2 -> visible si hay modelo.
  - openTimeText = key + " <color=" + EntryTimeColor(+0x28) + ">" + remaining + "</color>" (si el color no parsea: blanco).
  - titleText = EntryTitle(+0x18), color EntryTitleColor(+0x20); imagen = EntryCover.URL.
- PeriodicGameModeButtonStyle.HandleResult (PeriodicGameModeButtonStyle.c:15-150): estado 3/4 -> oculto; estado 2 sin unknownFightSprite -> oculto.
  - texto = key + " <color=#FEC53D>" + remaining + "</color>" (color fijo).
  - sprite: estado 2 -> unknownFightSprite (0x40); otros -> defaultSprite (0x38). Tinte closedTint (0x48) si estado != 0.
  - interactivo: estado 0 -> true; otros -> canEnterWhenIncoming (estado 2 -> !=2 segun Ghidra).
- Claves de localizacion: "close_in", "open_in" (Universal.Modules.Base.I18N.Text). No hay formato numerico adicional.
- Boss/WorldBoss/TeamVS: no revise el estilo de texto (BasePeriodicDisplayButtonStyle.HandleResult solo parcial).

## Limitaciones
- Ghidra es decompilacion automatica: confirmar ramas exactas en el .c si una comparacion importa.
- No revise los .cctor (NoIncoming estatico) ni TimeCorrectionManager.CurrentServerTimestamp (asumido hora servidor en segundos).
- TeamVS lee el valor del Nullable sin mirar hasValue.
