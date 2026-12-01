# Feedback usuario 30-nov (noche) sobre build claude-latest (shop5+lb+roleconv+uiconfig+freesong)

1. Leaderboard: sale botón "reclamar diamantes" (recompensa de ranking); al pulsarlo no pasa nada.
2. Pájaro rojo (skin): flota MUY rápido, mala posición, enorme. En lobby, Skins y todas partes. El arreglo de conversor anterior no sirvió.
3. Tienda: NullReferenceException en RecoveredShopScreen.RefreshWealthTexts:100 (objeto destruido en page.Objects) -> YA ARREGLADO por el jefe (pair.Value==null).
4. Tienda: al entrar la primera vez el original muestra la SILUETA (bundles + legacy ya montados) con loading; el port enseña una tienda vacía placeholder. No fiel.
5. Tienda: clic en "Super bundles" no hace nada.
6. Free song: muchas líneas rosas (errores/avisos) en la consola de dev y el diálogo se queda vacío. Log: GET /beatmusic/stage/free se llama 3 veces (reintentos) y luego stage/info; canción 2NqYZL "cancelado" (OperationCanceledException en RecoveredDynamicRoles.Convert:56).
7. VS: el botón "ver recompensas" de rangos no tiene la animación del original.
8. Icono Beat God estático: en el original brilla y tiene partículas de relámpagos.
9. Navigation bar (pestañas de abajo): en el original suena un SE al pulsar; en el port no.
10. Queja general: dejar cosas sin confirmar. Cada obrero DEBE verificar con captura su punto y decir qué se vio.
