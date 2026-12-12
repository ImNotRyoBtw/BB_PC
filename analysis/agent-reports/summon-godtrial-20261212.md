# Summon / GodTrial 12-dic (nada declarado PASS; el usuario verifica)
Hecho (commit 3c18773 + este cierre):
1. GET summon/tasks portado: RecoveredSummonTasks.cs -> SummonRewardDisplayDialog (Ghidra GodLeaderboardDialog click_detail). Captura vista: Weekly 200/400/800(cofre), Reset in 5 Day(s), descripcion OK. POST summon/reward dry-run.
2. Dialogo reliquias: boton God Trial 0/10 + "Close in 5 Day(s)" (TrialButtonPart) y clic -> lista Trial. Visto en captura (BBPC_RELIC_SIM=1).
3. GodLeaderboard: Power solo si max>0, WaitingForSummon solo rango>=800, My solo si hay "me" (Ghidra). Visto.
4. SongInfo Trial: halo de rango, Possible Rewards sumado (x150), "God Gift:" (level.rewards). Visto.
5. TrialCommentDialog (RecoveredTrialComment.cs, GET trial/comment) compila, pero el clic de prueba en RatingButton no abrio nada: SIN VERIFICAR.
Packs locales nuevos: UiPacks/5b7c3e9a... y 6c1d8e2f... ; rutas permitidas en RecoveredReadContracts.
Difiere aun: Seasonal "Next Reward" (nameframe) 0/33 se ve pequeno/cargando; lista Trial orden invertido y sin "Finish Trial I to Unlock"; halo en celdas; reliquias: recompensas sin "x1/x500" inline; comentarios sin paginacion/Author; cover/BFs de SongInfo en carga en la captura.
NoDeath: RecoveredTrialBattle NO lo pone (RoomBattle si); sin verificar en Ghidra si Trial es modo sin muerte.

## Cierre Trial/GodTrial 12-dic (obrero; nada declarado PASS)
1. Lista Trial (RecoveredTrialList): orden X arriba..I abajo (TrialChooseSongView: isTop=ultimo dataIndex), header "trial_list_finish_to_unlock"(IntToRoman) + premios Rewards+ProgressRewards (MergeByQuantity) solo sobre el nivel actual, texto oculto si es el ultimo; halo de rango en celda (RankImageComponent.RefreshRank); scroll inicial al nivel actual; CurrentMark solo en el actual, Mask/Chain solo en bloqueados. Captura vs foto 05-34-38: coincide. Difiere: el original maneja estados con Animator (DisplayType), aqui booleanos; "x1" de cohete/estrella se ve en el port y no en la foto.
2. Reliquias (RecoveredRelicUsage): recompensas con TrialRewardSmall -> icono + "x1 x1 x500" inline (foto 05-34-23). Si hay tipos distintos de 1/4/8 se mantiene RewardDisplay generico. Texto algo mas pequeno que la foto.
3. TrialCommentDialog: RatingButton verificado con `btnpos` (x=1144 y=382, hit=RatingButton real) + clickbtn -> abre, 10 filas. Paginacion (GET cursor_id=ultimo cursor, disparada al llegar al final: 2a pagina +10 filas visto en log), LoadingCellView/NoMoreCellView (packs locales 6c1d..62 / ..63 generados con UiPackWorker del bundle trialdialog), "Author" (myPart) solo si auid propio == creador. Sin verificar visualmente la celda loading/noMore (no llegue al final real); enviar sticker (POST) sin accion.
4. Next Reward (RecoveredSummonTasks.Season): para type 3 usa la vista NameBoxComponent del prefab (440x105) con fore_box, no RewardDisplay de 260. Visto en captura.
5. NoDeath: Ghidra TrialPlayRoomPresenter (<InitializeViewModel>b__0: blood<1 solo incrementa contador de PlayRoomCenter) y grep Revive vacio en Trial/TrialScene -> RecoveredTrialBattle pone s.NoDeath=true (no probado en partida).
Pruebas: bbpc_cli test --rebuild x1 + 2 reutilizando build; capturas _mcp_data\shots\20261212_144935_*.jpg y 145303_*.jpg.
