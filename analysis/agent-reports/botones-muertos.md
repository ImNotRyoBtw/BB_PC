# Barrido de botones muertos (6-dic)
Paso del driver `btnsweep <etiqueta>` (RecoveredTestDriver.SweepButtons): lista cada Button activo con listeners runtime (m_Calls/m_RuntimeCalls por reflexion) + persistentes + EventTrigger. DEAD = ninguno. Salida: lineas `[BBPC.Sweep]` en Player.log. OJO: botones con handler propio (IPointerClickHandler sin onClick) salen DEAD aunque funcionen; verificar a mano. No pulsa nada.

## Cubierto (corrida 18:11, capturas _mcp_data/shots/20261206_181159_*)
- Home (87 botones): 0 DEAD.
- Pagina VS (20 botones): 4 DEAD, ruta MainCanvas/Versus/VersusPanel/MainVersusCanvas/NormalPanel/...
  1. BattleButton (VS Match online). Ghidra VSNormalPanel.DisplayClass14_0._Start_b__1: Tracker click_battle, SoundManager.Play(1), MatchStartInfo/GameStartInfo.Versus.Match(UseRelicCount), OnlineGameHelper.CreateOnlineGameImpl + WrapByJoining = matchmaking real (WS/UDP). NO portado: sin evidencia grabada de la cola publica ni cuenta para probarlo (solo hay 1040 de sala privada).
  2. GuildButton (clan). Ghidra _Start_b__7: Tracker click_clan, GuildManager.SafeShowGuildDialog. No existe GuildDialog en el port (solo la pestana Clan de invitaciones). Feature grande aparte.
  3. DetailButton (Ghidra VersusPanel.Start + VersusPanel.__c._Start_b__10_0): Tracker click_season_notice_board, SE_Tap, lee VSGameManager.seasonInfo (+0x48) con strings PlayerPrefs "Pref.VS.Season.Description" y ".Detail" (si vacias), DialogTool.CreateSeasonDisplayDialog -> SeasonDisplayDialog.RefreshData(seasonInfo) (campos: titleText, endText, rewardNameText/NumText, nameBoxComponent, descriptionText, bfCoverComponent, detailDialogButton -> SeasonDisplayDetailDialog, ya portado como RecoveredDetailDialog). FALTA: prefab SeasonDisplayDialog (convertir con UiPackWorker; no esta en el pack ac397d08, que solo trae SeasonDisplayDetailDialog), y los datos: GET /beatmusic/battle/season?...&season_id=28&need_description=1 (visto en LogAll.txt linea 1589; el port no envia need_description) cuya respuesta trae description/detail (guardadas en PlayerPrefs por VSGameManager._RefreshSeasonInfoAsync_d__89). NO implementado.
  4. SeasonPanel/S28_VS_Remote/RoleCollect (RoleCollectionButton): OnClick -> DialogTool.CreateRoleCollectionDialogForSeason(seasonID) = PlayRoom.RemoteSeasonRoleCollectionDialog (Ghidra PlayRoom/RemoteSeasonRoleCollectionDialog.c, RoleCollectionButton._OnClick_d__6/_GetDialog_d__8, RoleCollectionDescriptorModel). Dialogo grande con lista de roles del season, sin portar ni datos grabados. NO implementado.
  5. GuildDialog (GuildMainDialog y familia, bundle guilddialog b0e20404 ya convertido solo en parte para invitaciones): FEATURE GRANDE aparte (miembros, solicitudes, gestion, busqueda, creacion).
  Los otros botones de VS (record, private room, friends, relic...) tienen listener.
- Friends dialog (29 botones): los mismos 4 de VS (detras del dialogo) y ninguno propio muerto.

## Corrida 2 (shop/skins/settings, Player.log copiado en %TEMP%\sweep_run2.log)
- Shop (37): 7 DEAD, todos inter=False: 6 DiamondsPanel/BuyButton + BgPanel2/DiamondPurchaseComponent/AddButton. Sin productos de diamantes en esa corrida ("Tienda sin datos: requiere identidad propia y hora verificadas"): estado, no boton muerto. Reverificar con tienda cargada (compras reales no se pulsan).
- Skins (21): 2 DEAD inter=False: ShowBF/GamePadButton y ShowBF/SelectButton (estado: skin equipada/no poseida). Reverificar con otro rol seleccionado.
- Settings (99): 0 DEAD.
- Home ya sin muertos; Season panel = los de VS (Detail/RoleCollect).
## Sin barrer
Sala privada (createroom hace POST real: barrer solo con sala ya creada por el usuario).
## Otros
- Chevron Recently played (captura 181159_2): el titulo "Online friend(s)" queda parcialmente tapado por la primera fila (distancia fila-titulo menor que en la foto original Screenshot_20261202_223847); alto de GetCellViewSize no esta en el Ghidra legible. Busqueda en Ghidra: GetCellViewSize de FriendsDialog/FriendsScrollView NO esta decompilado (la base generica BaseFriendsScrollView<T> no tiene simbolos legibles; GuildFriendsScrollView solo tiene PreProcess*); solo se podria sacar de script.json/dump con la instancia generica. Sin corregir.
