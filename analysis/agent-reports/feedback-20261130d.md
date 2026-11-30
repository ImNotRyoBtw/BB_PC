# Feedback 30-nov (4ª tanda)
Fotos nuevas en C:\Users\elpri\Downloads\BB_PC\uploads\: Team_edit_y_skin (8), Leaderboard (7), Free Song (3), Skin_Name_change_and_Season buttons (8).
AUTORIZACIÓN DEL USUARIO: arreglar el CONVERSOR de roles "definitivamente", aunque sea zona MCP (StagePackWorker.cs, RecoveredDynamicRoles.cs, RecoveredRolePlayer.cs…), siempre que sea sin chocar y documentando cada cambio para la sesión MCP en analysis/agent-reports/mcp_aaa.txt.

## Conversor de roles / skins
1. Skin reclamada: el original es un pájaro rojo pequeño que flota arriba y abajo; en el port se ve grande y estática.
2. Al equiparse la skin bugeada, la skin queda INVISIBLE.
3. temp bf se agranda en la animación "bf click" de Skins. Los bundles de skin traen Transform (escala/estiramiento), AnimationClips, Animator, partículas… y el port los ignora o los hardcodea.
4. Edit Team: A BF aparece encima de temp BF al entrar después de pasar por Skins y Season (rol que se queda cargado).

## Skins / Edit Team
5. El botón "Elegir" es distinto en Skins y en Edit Team (ver fotos Team_edit_y_skin).
6. Cambiar nombre: todavía no deja cambiarlo y no suena SE al pulsarlo.
7. "bf click": el original lo repite solo cada ~5 s; su sonido es distinto según cuenta nueva o antigua. El port fuerza el de cuenta nueva y debe usar el de cuenta ANTIGUA. Llevarlo también a Edit Team.

## Canción gratis
8. El diálogo se queda vacío unos frames: el original carga stage/free en el arranque (confirmar) y lo cachea.
9. SE: en el original suenan 'Ahora no' y la X, y Obtener&Jugar con OTRO sonido (probablemente el mismo de pulsar Jugar en freeplay; comprobar si el port ya lo tiene).

## Tienda
10. Legacy: una skin S muestra los iconos S y R pegados.
11. "?": la fila Rare BF 3 % sale con nombre e icono de temp bf. El original pone "Rare BF" con su icono propio. Además, los saltos de línea del texto difieren.
12. Al entrar a la tienda, los BF tickets salen "-" y vuelven al valor real en el main room.
13. Tienda BF: celdas más separadas que en el original. La fuente de los diamantes es dudosa.
14. Tienda vacía unos frames al entrar (¿caché de la request?). El super bundle muestra un loading indicator en el original.

## Leaderboard (auditar)
15. Durante la carga, el original no muestra celdas, ni barras de desafío y región, y el globo va sin texto. El port sí enseña las barras. El original pone el nombre del país ("México"), no "región".
