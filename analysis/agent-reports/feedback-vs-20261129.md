# Feedback usuario 29-nov (original vs port)

## Edit Team (RecoveredBattleTeamDialog.cs)
1. Tarjeta "No BF": en el original NO lleva el rect blanco de rareza; el port sí.
2. Con filtro "All" aparece "temp bf" que antes no estaba; sprite estático y gigante.
3. "A BF" tiene una bocina detrás recortada.
4. Botón "?" (arriba derecha): no abre About Team Editing.
5. A BF idle (actor grande) está muy arriba; en el original queda unos px encima de "En uso".
6. Franja de pestañas No.1/2/3: original = cyan para no seleccionadas, AMARILLO para la actual; port = cyan oscuro / cyan normal (sprites equivocados).

## SeasonDialog / Recompensas (RecoveredSeasonDialog.cs)
7. Rangos Maestro de ritmo (micrófono) y Beat God: brillo giratorio detrás (¿el de GetRewardDialog de misiones?); los demás rangos usan otro brillo distinto. Port: ningún brillo.
8. Original muestra "S" (rareza de la skin, del JSON) junto a la rareza; port no.
9. Texto "Micrófono de diamante" en el original en una línea; port parte en línea nueva (parece solo en ítems de bonus points).
10. Barra de bonus points (se llena según bonus points de /season): al final el original tiene icono Star Booster "x0" (gris con 0, a color con >0; campo star booster en /season). Port: hueco vacío.

## Carga bajo demanda (Edit Team y Skins)
11. Iconos de skin (encima del rect de rareza): se descargan solo para las celdas visibles al hacer scroll. Se colocan solos y quedan en caché de disco, así que al volver se cargan de caché. Reusar RecoveredCoverCache/BindSprite.
12. Al pulsar una skin, el original descarga su asset bundle bajo demanda. Mientras tanto muestra un "loading" pequeño en la posición de la skin, no centrado. Al terminar aparece la skin animada. Necesita una API de rol por rid (convertir el bundle android desde role.animation.url/md5, async y con caché). Esa API va en archivos de la zona MCP (RecoveredDynamicRoles/RecoveredRoleAssets), así que se le pide a la sesión MCP.

## Aclaración punto 10 (captura uploads\ordenadas\vs-panel\Beat Battle_2026-11-29-04-05-11.jpg)
La "barra de bonus points" es la RankBar del VS (RecoveredVsHome): icono de rango + 3 estrellas + barra fina de progreso.
Al final de la barra, abajo a la derecha, va el icono del cohete Star Booster con "x0" (gris con 0).
Encima de la barra hay un botón "1 | Claim Reward" con punto rojo (recompensas pendientes).

## Pendientes visuales (tanda siguiente)
13. Cohete Star Booster: el gris del port no es el mismo que el del original. Revisar ColorBlock.disabledColor del Button del prefab (¿se exporta?) o CanvasGroup/tinte.
14. Ayuda Edit Team: saltos de línea distintos (¿_a + "\n" + _b?).
15. Rect blanco en la tarjeta No BF (sigue tras 6511034).
16. Nombres de rango en SeasonDialog partidos en 2 líneas ("Micrófono de Bronce - II"). El refit no sirvió; revisar el rect/fuente del NameText.
17. Private Room no aparece en el VS (solo Clan centrado con punto rojo); el original muestra Clan y Private Room lado a lado.

## Deuda técnica
- Pack Edit Team 8cc8a349…: tiene 5 sprites inyectados a mano (bfd, xuanzhongdi, bukexuandi, biqoqian1-xz, biaoqian2-xz) que salen de refs de MonoBehaviour. UiPackWorker no exporta refs de sprites de MonoBehaviour, así que reconvertir el pack (p. ej. con un nuevo marcador pad.vN) los perdería. Pendiente: que el worker las exporte.
- jiasuanniuhui.png está en Resources/Recovered606/Sprites, ignorado por git.

## Feedback 30-nov (cuenta real)
Edit Team/Skins:
- CRÍTICO: elegir No BF asignó A BF → 3 A BF en el lobby.
- temp bf: idle sin loop.
- Al cambiar de skin queda 1 frame de la anterior.
- PNG estático encima de A BF en idle.
- Iconos de Skins no cargan (rects cyan).
- Icono de celda pequeño.
- Fuente del botón de orden y de "En uso" = la fuente del botón jugar.
- Toast de hide: "THE CHARACTERS ARE HIDDEN; SWITCH TO 'ALL' SORTING TO VIEW THEM".
- Pin no adelanta a la Default (¿correcto?).

VS Pass (heredado del pase freeplay):
- Comprar niveles.
- Oscurecer niveles no completados.
- VIP: reclamar sin VIP no hace nada.
- Skins: role unlock con reason pass.
- GetRewardDialog con brillo y 2º botón.
- "Ends in N Day(s)".
- Botón "Obtén recompensas" con corona → diálogo VIP.
- Rect +500 diamantes con candado.
- Barra de nivel real.
- Número de nivel real.
- Accesorio gigante, sin distinguir de skin.
- Skin S con rect blanco.
- Reclamar star keepers y star boosters.

Lobby season:
- VSPassBar: nivel real (41), 3/5, Ends in, Claim Reward con punto.
- Número de protectores de estrella.

SeasonDialog:
- "Micrófono de / Diamante - IV": el wrap difiere.
- Faltan partículas (MCP).
- Icono de Beat God = cuadro blanco "500".

Assets:
- Hay más bundles en assets/aa/Android (vs pass, vip tip, ticket, summon, guild, private message, boss assault, gamepad…).
