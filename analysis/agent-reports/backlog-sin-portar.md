# Backlog: pantallas del original sin portar (explorador 6-dic; 262 de 388 clases UI sin referencia)
Conteos = grep -ci en uploads\logs_frida_v1/v2, LogReal606, LogAll.
1. Guild/clan (~25 clases: GuildMainDialog, GuildMemberManagement*, JoinGuild*, CreateGuildDialog, PendingGuildApply/Invitation, GuildLevelUpDialog, GuildChange*, OutsideGuildOperationDialog). Red: guild/intro 34, guild/detail 29, guild/invite 2, guild/apply/pending 2. Botón GuildButton de VS muerto.
2. [AUDITADO 6-dic] Tareas periódicas: port cubre SignIn(Newbie/Periodic)/Daily/Weekly, hitos, claim POST task/period/reward, NewImage; añadido ActiveFirstRedDotPage (pestaña inicial = primera con punto rojo). task/battle(+reward/exchange) = pase de batalla (ya portado, RecoveredBattlePassCells). battle/activity/tasks|reward(s) = VSActivityManager -> HolidayEvents (HolidayTaskScroller/TaskCenterPage/Exchange/SignIn/LuckyWheel), SIN portar y fuera de PeriodicTask. Red: task/period/list 42, reward 12, task/battle 53, battle/activity/tasks 18.
3. [HECHO 6-dic] Buzón = Mailbox del VS, SIN UI propia: VersusPanel.LoadData -> VSGameManager.RefreshMailboxAsync (GET battle/mailbox/mail, todas las capturas reales mails=[]); MailboxManager.TryObtainAll hace POST {client_id,mail_id} y handlers Season(1)->SeasonRewardsHandler / BeatGod(2)->ShowSummonRewardDialog. Port: GET al abrir panel VS (RecoveredServiceClient.FetchMailbox), POST no ejecutado (log). Falta: handlers de dialogo si algun dia hay correo (sin respuesta real no hay forma de verificar).
4. Adventure/Story (7-dic, parcial): HECHO en RecoveredAdventure.cs el panel (titulo/subtitulo/Start con i18n, DetailDisplayPanel deslizable, nombre+portada del capitulo, recompensa tipo 1/2, slider de progreso con iconos de seccion y gris UIEffect, Pre/Next con GET real chapter_ids). Hecho tambien: escena del stage, PlayAdvBGM, result/report dry-run, sala de fin de capitulo. FALTA: GetDiamonds + result/reward del room, Next que inicie el capitulo siguiente, precarga AdventureAssetManager, UpgradeIcon, DragItem, recompensa tipo 5, Tracker.
5. Ruleta/LuckyWheel/PrizeWheel: lucky 29, roulette 12.
6. Sign-in periódico/novato (port: RecoveredSignIn.cs, revisar). signin 155.
7. SummonRewardDialog/SummonRewardDisplayDialog. summon 97.
8. Relic/NoviceGiftBag/RemovePopUpAds. relic 112.
9. Trial* (TrialPopup/Prepare/Comment/Evaluate/Record/Result/Start). trial 96.
10. GodSlaying / TeamVS prepare. god_slay 65, team_vs 75.
Baja evidencia: Career, RankChange/RankRevive, PreSeasonRankPanel.
