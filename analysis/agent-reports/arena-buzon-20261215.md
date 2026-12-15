# Arena y Buzon (15-dic-2026)

## Buzon (MailHandler/Selector/Empty, MailItemModel, MailListResp, MailOpenResp)
- Original (Ghidra VersusBattle/Scrpits/Mailbox): NO hay vista de lista. Es un flujo automatico: VSGameManager.RefreshMailboxAsync (GET battle/mailbox/mail) -> MailboxManager.TryObtainAll -> por correo, MailHandlerSelector (dict MailDisplayType->IMailHandler, GetValueOrDefault; sin entrada = EmptyMailHandler) -> MailHandler.PostObtainRequest (POST {client_id,mail_id}) -> SeasonRewardsHandler (tipo 1, dialogo de recompensas) / BeatGodHintHandler (tipo 2, ShowSummonRewardDialog).
- MailItemModel(MailID, Description, Rewards, DisplayType), MailListRespModel, MailOpenRespModel(Rewards) son records DTO: ya cubiertos por MailItem/MailData/MailEnvelope en RecoveredServiceClient.FetchMailbox (GET real, log [BBPC.Mailbox]).
- Evidencia real (LogReal606/LogAll/HTTP_BB): 3 GET, todos `{"status":1,"data":{"mails":[]}}`; ningun POST obtain ni correo no vacio grabado. Sin datos no se porta la vista de handler (seria inventar esquema de respuesta open ni textos).
- Decision: sin cambios de codigo (el GET + dry-run con log ya existe). Pendiente si algun dia se graba un correo real: mapear handler->RecoveredRewardDisplay.

## Arena
- Sin vigencia en 6.0.6/S28: ningun `battle/arena` en LogReal606/LogF/LogAll/LogUI/HTTP_BB ni en uploads\logs_frida_v*; no hay prefab/escena del AssetRipper export que referencie ArenaManager/Arena; AttemptOpenArenaDialog no tiene llamadores en Assembly-CSharp (solo VersusPanel.SendArendInvalidEndActionIfNeed envia InvalidEnd y los presenters VS usan ArenaTransition).
- Unico rastro vivo: ArenaTransitionDialog (Resources_moved/Arena/Prefabs/Dialogs) y SE_Win_Arena; ya portado (RecoveredArenaTransition). Los prefabs estan en `Resources_moved` = codigo/modo retirado.
- Decision: NO portar ArenaDialog/Detail/Record/Result/WSArena*. Reabrir solo si aparece trafico `battle/arena` real.
