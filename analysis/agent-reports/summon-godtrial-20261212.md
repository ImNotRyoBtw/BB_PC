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
