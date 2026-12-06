# Auditoria 1 a 1 (obrero auditor, 5-6 dic)
Capturas del port: _mcp_data\shots\20261206_014101_* (landscape/ASPECT, VS/rename), 20261206_072530_* (vertical 444x960: lb1-3, skin, rename, team, pass). Cuenta de prueba distinta a la de las fotos (sin nameframes, sin clan, sin free song hoy), asi que datos no comparables; solo estructura.

| Foto / pantalla | Diferencias vistas | Estado |
|---|---|---|
| Free Song (ProgressiveFreeSongDialog) | Franja titulo: el port ponia sprite=null+negro 0.6 (medido de foto). Original: BG sprite songback (negro alpha 201/255). | Corregido (RecoveredHomeDialogs.ShowFreeStage). RecommendDialog: sin dialogo en el port (sin etapa gratis hoy), no verificable. |
| Freeplay | Estructura igual (cabecera gemas/ticket, FREEPLAY, STORY MODE, tabs, filas, barra). Port: boton ADS rojo y banner "Ends in 4 Day(s)" en vez de Claim Reward (estado de cuenta); icono de la 5a pestana = auriculares (foto: carita) - depende del rol equipado, sin verificar. | Sin diferencias de layout |
| Leaderboard | Cabecera, tabs Desafio/pais, filas con puntos, fila propia magenta y separador de recompensa 300 presentes. Port abre ya desplazado a la fila propia (37); fotos solo muestran el tope: no verificado si el original salta a la fila propia. Nameframes: ninguna fila visible tenia box propio (cuenta/ranking sin ellos); no pude reproducir el fallo de carga. | Pendiente verificar scroll inicial (Ghidra) |
| Skin / nombre | Cambia tu nombre: titulo, 1000 gemas, Cancelar/CONFIRM presentes (CONFIRM resuelto). Port: barra de nombre simple (cuenta sin nameframe/clan); faltan los 3 botones "+" verdes (slots de equipo) de la foto: probable dependencia de cuenta, no verificado. Error de consola "Coroutine couldn't be started because 'BBPCAnimatedPreview' is inactive". | Error corregido (guard en RecoveredSkinPreview.LoadRole), sin compilar/probar |
| Season panel / Mi record | Dialogo Temporada: titulo, rol, nombre, estadisticas, "Rango mas alto". Titulo en port "Temporada 28-Grand Dash" envuelto por ancho de pantalla distinto; sin clan/nameframe por cuenta. | Estructura igual |
| Team edit | openteam no mostro el dialogo en 072530_6 (solo skin tab + consola de error). Falta verificar con foto Team. | Pendiente |
| Pase freeplay / VIP | Battle Pass: Ends in, BATTLE PASS, OBTEN RECOMPENSAS, barra de nivel, Free/VIP Pass, filas 1-3, boton 250 gemas, CERRAR. Mismas piezas que la foto. | Sin diferencias de layout |

## Pendientes antiguos
- bf click: hecho (Tap pone actionTimer=0).
- Rename CONFIRM: visible en captura. Hecho.
- Lottery RewardAnimationDialog: zona tienda, no tocado.
- Particulas de rango, revive, nameframes del leaderboard: no verificados (necesitan cuenta con esos datos / partida).
