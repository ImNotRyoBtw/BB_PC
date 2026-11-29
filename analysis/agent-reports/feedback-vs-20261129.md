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
