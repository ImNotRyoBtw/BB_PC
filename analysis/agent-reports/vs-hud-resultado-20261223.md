# HUD, resultado y búsqueda de VS 1v1 frente a una partida real de 6.1 (23-dic)

Referencia: vídeo y capturas de `C:\Users\elpri\Downloads\BB_PC\analysis\phone-6.1-20261222\` (fuera de git: salen apodos). Valores: typetree de level9/level11, Ghidra y logs de red. Todo lo visto en el port son **simulaciones con datos grabados**: ninguna partida ni POST real.

## 1. Botón del ojo
- Es `EmoticonPresenters.muteButton`. Un toque suena `SE_Tap` e invierte `EmojiObjHelper.mute` (0x2D8509C). Oculta **solo los emoticonos del rival**; los propios se siguen viendo.
- Por defecto se ven. No se guarda: vuelve a visible en cada arranque. Sprites `xianshi` / `yincang`.
- Portado en `RecoveredVsEmoji.cs`. Probado: con el ojo apagado no sale el emoticono del rival de 40 s; al encenderlo vuelve a salir el de 60 s.

## 2. Emoticonos en 1v1
- Botón, panel (`DialogImage`, el cajón antiguo: `RefreshData(modo 1, "game_room", type=false)`) y burbujas con las medidas del typetree. Con `play_type` 2 se invierte `reversalList`, así que la moneda queda siempre en el lado propio.
- La insignia de debajo de la moneda **no es del botón**: es el icono de clan (`clanicon`) del nombre propio. El nombre del clan de esa cuenta se ve en blanco. El port ya lo dibuja si hay clan.
- En vivo van por **WebSocket 3020**, `location` 3 en partida y 4 en el resultado. No van por UDP (`EmoticonManager` 0x277127C, `LOG_NET_v2`).
- Contra una repetición no se envía nada: se reproducen los `emoticon_send_actions` grabados del rival (`CheckEmoticonSimSend` 0x2D4AB34) y los propios se guardan para `process/report` y `battle/report`.

## 3. Resultado
| Punto | Antes en el port | Ahora |
|---|---|---|
| Entrada | aparecía de golpe | página rota y resultado debajo (`OnReportResultFinish_133_0`) |
| Estrella de favorito | apagada | `shoucangw` / `shoucangl` de level9, con clic y aviso |
| "Score" | en inglés | `Score_es` ("Puntuación"), del `LocalizedImage` de level9 |
| Nombre propio | sin botón | moneda de emoticonos |
| Rival | sin botones | me gusta (WS 958) y agregar amigo (`friend/apply`) |
| Aviso de me gusta | 240 unidades demasiado arriba y sin pulgar | misma altura que en el vídeo, con pulgar; el propio sale como "Tú" en verde |
| Marcador ajustado (≤100) | porcentajes | puntos por juicio y lo no obtenido (`ShowByNumber` 0x2769CF0) |
| Gemas, barra y premios en 1v1 contra repetición | salían vacíos | se leen de la respuesta de `battle/report` |

- El aviso de invitación de amigo compartía el mismo desplazamiento de 240 y se corrigió con el mismo cambio. Ese no se ha vuelto a ver en pantalla.
- **Sin anuncios en PC**: el botón de multiplicar solo detiene el cursor. En el original abre un anuncio y luego hace un POST.
- "Narrow Lose", "Not Activated" y "a?adido" salen así en la tabla `es` que usa el port. No se han retocado.

## 4. Búsqueda y pantalla VS
- La búsqueda (roles pasando, fondo rojo, VS, barras) ya estaba portada. Comparada con el vídeo, faltaban tres cosas:
  1. La página rota se abría otra vez sobre la pantalla VS. Ahora se abre sobre el escenario.
  2. La barra de carga del rival no se movía. Ahora sigue `FakeRivalLoading` (0x2745AA8) y la partida espera a que llegue a 100.
  3. Con efecto de entrada, el HUD se veía alrededor de 1 s antes de ocultarse. Ahora está oculto desde el principio (`VSPlayRoomPresenter.Start`).
- La fusión con el rojo y el destello del VS no se capturaron cuadro a cuadro en el port.

## 5. Comprobaciones pedidas con la misma build
| Comprobación | Resultado |
|---|---|
| 14f356f, partida que arranca antes de acabar la entrada | Forzado con `BBPC_SIM_EE_SHORT=1`: HUD y teclas vuelven con fundido al empezar la partida |
| Dos 1v1 seguidas | Dos pares: `s29pka`→`s29` y `s29pkb`→`s29`. En el menú y al empezar la segunda no se ven restos de Legacy, cofre, HUD ni emoticonos. La segunda se vio hasta 13 s y 6 s, no hasta el final |
| Aviso de me gusta al salir | Si se acepta enseguida, el aviso sigue unos segundos sobre el menú. No se comprobó si el original hace lo mismo |
| Freeplay con fallos (Headache, dificultad 1) | La nota fallada sigue bajando y sale de pantalla. El combo pasa de 10 a 1 y se pierde un corazón; las siguientes se juzgan bien. Al morir, las notas se quedan quietas detrás de "Reiniciar?" |

En freeplay no se comparó con una captura anterior al cambio; "no cambian" se apoya en que combo y juicio son coherentes en esa partida.

## 6. Qué falta o no se ha verificado
- Envío y recepción reales por WS 3020 y 958, `friend/apply` y favoritos: en las pruebas quedan en simulación.
- Una respuesta real de `battle/report` recibida por el port: se probó con la grabada de S29.
- Cerrar el panel tocando fuera: el clic simulado del driver no pasa por ese camino.
- Emoticonos en el resultado: el botón se ve, no se abrió.
- Los emoticonos del rival en las pruebas son inyectados: las muestras no traen ninguno grabado.
- No portado: refrescar la relación cuando aceptan la amistad, `fever_hit` de la respuesta y el cobro del multiplicador.
- Visto de paso y sin tocar: la sala privada manda `refer` 7 e `immediate` false al agregar amigo; por la tabla del original (0x11A6190) sería 2 y true.

## Variables de prueba nuevas (solo Development Build)
`BBPC_SIM_REPLY=1` (respuesta grabada de `battle/report`), `BBPC_SIM_EMO=1` (emoticonos del rival a 12, 40 y 60 s), `BBPC_SIM_NARROW=1` (marcador ajustado), `BBPC_SIM_EE_SHORT=1` (arranque antes de acabar la entrada), `BBPC_BOT_SKIP=desde-hasta` en ms (el botplay no toca esas notas).

Capturas: `_mcp_data/shots/20261223_hud_*.jpg` (montajes). Commits: e1cc6b2, ea813a3.
