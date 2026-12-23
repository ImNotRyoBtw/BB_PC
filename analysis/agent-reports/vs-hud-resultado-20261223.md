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
- La búsqueda (roles pasando, fondo rojo, VS, barras) ya estaba portada. Comparada con el vídeo, faltaba esto:
  1. La página rota se abría otra vez sobre la pantalla VS. Ahora se abre sobre el escenario.
  2. La barra de carga del rival no se movía. Ahora sigue `FakeRivalLoading` (0x2745AA8) y la partida espera a que llegue a 100.
  3. Con efecto de entrada, el HUD se veía alrededor de 1 s antes de ocultarse. Ahora está oculto desde el principio (`VSPlayRoomPresenter.Start`).
  4. La búsqueda se abría de golpe. Ahora entra con la página rota (vídeo, 0:05) y, al cancelar, se cierra igual (`BackToTab` 0x2743054). El reloj empieza a contar cuando aparece la pantalla.
  5. Al frenar la ruleta, el reloj se queda parado (`_Start_b__46_1` 0x2744CC0).
  6. Faltaba la **insignia de rango propia** en la carga y en el resultado. La respuesta 1210 no la trae; ahora sale del registro de la temporada (`battle/season`).
- Cancelar se oculta `delay` ms después de recibir el rival (`HideCancelButtonDelay`). En el vídeo desaparece hacia 00:03; en la simulación, hacia 00:14, porque el port espera 9 s antes de entregar la respuesta grabada, que trae `delay` 5000.
- La fusión con el rojo y el destello del VS no se capturaron cuadro a cuadro en el port.

## 5. Comprobaciones con la build final (10:21, main en 487c6ed)
| Comprobación | Resultado |
|---|---|
| Cancelar antes de encontrar rival (orden del driver) | vuelve al menú |
| Cancelar con el rival ya encontrado (clic) | cierra a negro con la página rota y vuelve al menú |
| Clic en Cancelar durante la página rota (dos veces) | no hace nada: la animación tapa los clics; la búsqueda sigue y se puede cancelar después |
| Buscar otra vez tras cancelar | la búsqueda se abre y llega hasta el resultado |
| Insignia propia | sale en la carga y en el resultado |
| Emoticonos propios en el registro | dos envíos; el `process/report` generado es JSON válido y los lleva dentro (no se envió) |
| 14f356f, partida que arranca antes de acabar la entrada | forzado con `BBPC_SIM_EE_SHORT=1`: HUD y teclas vuelven con fundido |
| Dos 1v1 seguidas (`s29pkb` con Legacy, luego `s29`) | sin restos de Legacy, cofre, HUD ni emoticonos; la segunda se vio hasta 30 s |
| Freeplay con fallos (Headache, dificultad 1) | la nota fallada sigue bajando y sale de pantalla; combo 10 → 1, un corazón menos, y las siguientes se juzgan bien |
| 3v3 `teamvs sim29pk` | llega al resultado y vuelve a la pantalla previa. Las tres fases de Legacy se ven en el registro; las capturas solo cubren desde 2:03 de canción |

- `while (!shown)` de `RecoveredVsMatch`: podía esperar para siempre si la página rota fallaba. Ahora, a los 5 s abre la búsqueda sin ella. Ese caso no se ha provocado.
- El aviso de me gusta sigue unos segundos sobre el menú si se acepta enseguida. No se comprobó si el original hace lo mismo.
- En freeplay no se comparó con una captura anterior al cambio.
- La build lleva una línea de registro de prueba ("json valido=False") que es una comprobación mía mal hecha, no un fallo del dato. Ya está quitada del código.

## 6. Qué falta o no se ha verificado
- Envío y recepción reales por WS 3020 y 958, `friend/apply` y favoritos: en las pruebas quedan en simulación.
- Una respuesta real de `battle/report` recibida por el port: se probó con la grabada de S29.
- HUD que vuelve al acabar el efecto de entrada con su duración normal: se vio con el HUD ya puesto, no el fundido.
- Cerrar el panel tocando fuera: el clic simulado del driver no pasa por ese camino.
- Emoticonos en el resultado: el botón se ve, no se abrió.
- Los emoticonos del rival en las pruebas son inyectados: las muestras no traen ninguno grabado.
- No portado: refrescar la relación cuando aceptan la amistad, `fever_hit` de la respuesta y el cobro del multiplicador.
- Visto de paso y sin tocar: la sala privada manda `refer` 7 e `immediate` false al agregar amigo; por la tabla del original (0x11A6190) sería 2 y true.

## Variables de prueba nuevas (solo Development Build)
`BBPC_SIM_REPLY=1` (respuesta grabada de `battle/report`), `BBPC_SIM_EMO=1` (emoticonos del rival a 12, 40 y 60 s), `BBPC_SIM_NARROW=1` (marcador ajustado), `BBPC_SIM_EE_SHORT=1` (arranque antes de acabar la entrada), `BBPC_BOT_SKIP=desde-hasta` en ms (el botplay no toca esas notas).

Capturas: `_mcp_data/shots/20261223_hud_*.jpg` y `20261223_hud2_*.jpg` (montajes). Commits: e1cc6b2, ea813a3, ae984a5.
