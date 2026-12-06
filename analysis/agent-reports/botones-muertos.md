# Barrido de botones muertos (6-dic)
Paso del driver `btnsweep <etiqueta>` (RecoveredTestDriver.SweepButtons): lista cada Button activo con listeners runtime (m_Calls/m_RuntimeCalls por reflexion) + persistentes + EventTrigger. DEAD = ninguno. Salida: lineas `[BBPC.Sweep]` en Player.log. OJO: botones con handler propio (IPointerClickHandler sin onClick) salen DEAD aunque funcionen; verificar a mano. No pulsa nada.

## Cubierto (corrida 18:11, capturas _mcp_data/shots/20261206_181159_*)
- Home (87 botones): 0 DEAD.
- Pagina VS (20 botones): 4 DEAD, ruta MainCanvas/Versus/VersusPanel/MainVersusCanvas/NormalPanel/...
  1. BattleButton (VS Match online). Ghidra VSNormalPanel.DisplayClass14_0._Start_b__1: Tracker click_battle, SoundManager.Play(1), MatchStartInfo/GameStartInfo.Versus.Match(UseRelicCount), OnlineGameHelper.CreateOnlineGameImpl + WrapByJoining = matchmaking real (WS/UDP). NO portado: sin evidencia grabada de la cola publica ni cuenta para probarlo (solo hay 1040 de sala privada).
  2. GuildButton (clan). Ghidra _Start_b__7: Tracker click_clan, GuildManager.SafeShowGuildDialog. No existe GuildDialog en el port (solo la pestana Clan de invitaciones). Feature grande aparte.
  3. DetailButton (NormalPanel/DetailButton). Pendiente identificar handler en VersusPanel.c/SeasonPanel (no encontrado en VSNormalPanel).
  4. SeasonPanel/S28_VS_Remote/RoleCollect (RoleCollectionButton, boton de coleccion de roles del season). Pendiente.
  Los otros botones de VS (record, private room, friends, relic...) tienen listener.
- Friends dialog (29 botones): los mismos 4 de VS (detras del dialogo) y ninguno propio muerto.

## Sin barrer aun (lock ocupado)
Shop, Skins, Season panel, Settings, Sala privada (createroom hace POST real: barrer solo con sala ya creada por el usuario).
## Otros
- Chevron Recently played (captura 181159_2): el titulo "Online friend(s)" queda parcialmente tapado por la primera fila (distancia fila-titulo menor que en la foto original Screenshot_20261202_223847); alto de GetCellViewSize no esta en el Ghidra legible. Sin corregir.
