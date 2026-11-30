# Auditoría POSTs 30-nov (auditor, solo lectura)
- /task/battle/exchange: OK. Campos {client_id,bid,cost,point}, igual que BattlePassManager b__28_0_d:115-154. Confirmación previa, sin reintentos, guard de doble clic. Arreglado: cost se recalcula al pulsar (antes quedaba capturado en el closure). Pendiente menor: con gemas insuficientes el original abre la tienda; "exchange" queda en pendingClaims si se cierra el diálogo con la confirmación abierta (fallo seguro).
- /task/battle/reward: OK ({client_id,bid,tid,type}, _TryReceiveReward_d__27).
- ChangeBattleTeam mflag 8: OK. Un slot vacío = null, siempre 3 entradas (UserProfileManager._UpdateVSBattleBFsAsync_d__24:83-148). BBPC_DRYRUN_TEAM=1 evita el POST.
- Riesgo de fidelidad: los decors del original son por slot (DecorManager+0x28[BFTeamMemberType]); el port los toma por rol. Al cambiar el rol de un slot con decors podría enviar decors:{} y borrarlos. Pendiente: capturar un POST real con decors.
