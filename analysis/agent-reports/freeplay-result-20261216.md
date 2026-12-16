# Result room freeplay (16-dic)
Repro: Twiddle Finger (6qbg/j0Ab), botplay, vertical. Antes: _mcp_data/shots/20261216_174123_4.jpg ; despues: 20261216_175401_3.jpg.
Player.log: sin excepciones/avisos de la pantalla. No es regresion de particulas/packs/BannerDialog (ResultRoom sale de gameplay.json, no de UiPacks).
Defectos vs original (CellViewResultHeader/ResultTextPresenter, Ghidra):
1. Banners SICK/GREAT/BAD con grafiti de la cover (ui_config result_i) detras del Text: duplicado. CellViewResultHeader no tiene campo cover; solo el Text recibe HitResult.str. Causa: b1bbaa0 (12-dic) aplicaba la cover en PlayRoom.ShowResult. Corregido: quitado.
2. Texto "LOCAL . MISS . HP" (invento del port) solapaba la lista "Otros exitos". Corregido: Text desactivado (no existe en original).
No tocado: artista muy largo ("VS GEGAGEDIGEDAGEDAGO CHICKEN NUGGET") se envuelve/recorta con ghost a la derecha: Text bestFit min 36 del original con dato largo (mismo comportamiento esperado; sin foto real para comparar).
Archivo: Assets/BBPC/Runtime/RecoveredPlayRoom.cs (ShowResult). Falta: verificar en Player por el usuario; no hay foto real de la ResultRoom freeplay en uploads.
