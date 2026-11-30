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

## Estado shop5 (puntos 10-14)
- 10: premium legacy tenia 2 RarityIcon por slot (uno inactivo bajo BFCoverBack, otro activo authored con "R"); ahora se aplica RecoveredRarity estricto a ambos conservando su activo (RecoveredShopScreen.BindLegacyPanel). Sin verificar en captura.
- 11: ProbabilitiesModel trae title+cover propios (verificado en shop_goods: "Rare BF", "GF", "Accessories", "BF Revivir"); la fila usa title+cover (sin rareza) y el type 5 usa decor.icon/title en BFCover (el original usa DecorCover con sprite de ubicacion: no portado). Contratos: RecoveredProbability.title/cover y RecoveredRewardModel.decor. Sin verificar en captura (no se llego a abrir el "?"). Saltos de linea del texto: no tocado.
- 12: la pagina Shop tiene su propio CountText (prefab "-") que la barra no refrescaba; RefreshWealthTexts lo rellena (SetOpen y Populate). En captura la barra muestra 4 tickets.
- 13: grid BF: spacing (4,0), padding (18,18,0,0) = HLG de BFStoreRowCell (filas contiguas de 407). Fuente de diamantes NO investigada.
- 14: cache de /shop/goods sin caducidad (antes 60 s), precarga en Initialize, Populate conserva scroll al refrescar, LoadingIndicator de pagina si existe (log "[BBPC.Shop] page LoadingIndicator=True"). La captura 1ª mostro las muestras del prefab vacias con la carga a medias (antes de la precarga). La precarga con pagina inactiva NO se ha probado (lock ocupado por otro obreo).

## Aclaración tienda (usuario, tras shop5)
El original NO precarga la tienda en el arranque. La pide UNA vez al entrar por primera vez. Mientras carga muestra la silueta ya construida (el layout de la página con sus celdas) más el loading indicator unos frames. Después la deja cacheada: al salir y volver no recarga.
Foto: la más reciente en uploads\Shop. shop5 añadió una precarga en Initialize: hay que revertirla y cargar al entrar. Antes el port mostraba la página vacía tipo placeholder.
