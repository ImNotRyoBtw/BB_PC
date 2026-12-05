# ESTADO DEL PORT (documento vivo; léelo primero; actualízalo al terminar algo: 1–3 líneas por cambio)
Reglas: analysis\agent-reports\REGLAS_OBRERO.md. Directiva vigente: feedback-20261205a.md (cabecera).
Evidencia: Ghidra C:\Users\elpri\Downloads\TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp; dump C:\Users\elpri\Downloads\BB_PC\analysis\m0\dumps\6.0.6\dump.cs (grep); logs reales C:\Users\elpri\Downloads\BB_PC\LogReal606.txt, uploads\logs_frida_v1\LOG_NET*.txt, uploads\logs_frida_v2\LOG_NET_v2..v4.txt (grep); fotos uploads\<tema>\ (comparar, no medir).
Respuestas de servidor grabadas: _mcp_data\server_replies\ (crear; una por caso real permitido).

## Hecho y confirmado por el usuario
- Sala: crear/entrar, keepalive >20 s, emoji de sala llega, disco gira, dificultad sincroniza, fondo se refleja, copiar código, animación fight al ENTRAR, borrar caché.
## Hecho, sin confirmar en real
- Batalla sala: 1040 parse, UDP, sin chequeo unlock, LoadFailed/OtherPlayerLeft dialogs, ArenaTransition salida, Quit HUD, resultado con roles/namebox.
- Invitar a sala (BgImage), Reply/Ignore toast, Sticker store (filas, covers, banners, BuyEmoticonBundleDialog), PurchaseDecorsDialog, BannerDialog+SBFDialog+cola popups, GamePlayCount, AppRun install time.
## Abierto (feedback-20261205a.md numerado)
- Sala: stage/info sin asset en partida de sala → "Falta descriptor/conversor" (stage s28 VS no en catálogo freeplay); icono canción VsLoading; borde omega; anim VS al iniciar; banner sala con huecos; "free".
- Amigos: FriendGameInviteDialog escena ausente (no llegan invitaciones); Invite de friend list; stickers desde amigos; ClearPlayers; block dialog sin fondo; sticker enviado/banner tamaños.
- EE preview + EE en online (conversor permitido). Tienda deforme. Pase freeplay animación reward.
- Nuevo: BossFight, 3v3, WorldBoss (logs Frida del usuario).
- Tienda (5-dic, obrero tienda): packs rotativos cover_res_pack (Legacy exhibition "Racers" 4e8c7d39) ahora se descargan+convierten solos (RecoveredUiPacks.Ensure, UiPackWorker sin raices = prefab raiz; llamado en RecoveredShopScreen.Load); shop.json tenia sprites con nombre duplicado (title/1/2/3 en VSLegacyPanel/Premium: premium mostraba logo "VS Legacy") -> sprites por pid (title_676, 1_591, 2_580, 3_597); discount_left via i18n. Pasos driver: shopgoto <Slot>, shopclick <Slot>, passclaimsim.
- Pase freeplay (5-dic): ClaimBattlePassReward devolvia null porque la respuesta real es data.reward{type,quantity} (parser exigia tipo plano) -> no salia GetRewardDialog. Corregido en RecoveredReadContracts.ReadBattlePassRewardResult. Respuesta guardada en _mcp_data\server_replies\battle_pass_reward.json.
- BossFight fase 1 (SIN COMPILAR/PROBAR, lock ocupado por "tienda" >40 min): RecoveredBossFight.cs (create -> WS RoomSocket -> ArenaTransition -> Prepare = level13, pack b055f16b...; ReturnButton -> quit), PostBossAction + whitelist en RecoveredServiceClient, SeasonPanel BossFightButton (Opening) -> Open, driver `bossfight`/`bossleave`. WS IN se vuelca a persistentDataPath\bossfight_ws.log (sin log real de WS bossfight). Packs UI: a330a658 (WorldBoss Display/Leaderboard/GuildPrepare/NoKey), 0e4fa091 (BossRewardDialog), 439ebcf0 (WeeklyBossesDialog). Escenas: level13 Prepare, level14/31 Loading, level15 PlayRoom BF, level19 PlayRoom WorldBoss. Falta: jugadores/roles/boss en Prepare, Loading, PlayRoom, RoomEnd, WorldBoss completo.
