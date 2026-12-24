# Tienda y avisos de inicio (23-dic-2026)

Fallos que el usuario vio jugando `Builds\claude-latest`. Todo se probó con el driver, en ventana vertical, sin ningún POST de giro, compra, cobro ni equipar.

| # | Fallo | Estado |
|---|---|---|
| 1 | Loterías temáticas / skins EX no abren | Arreglado y visto |
| 2 | La lista de All no hace scroll | Arreglado y visto (barra, rueda y arrastre) |
| 3 | Probabilidad por debajo de All y Legacy | Arreglado y visto |
| 4 | Giro en Legacy premium con err_code 7 | Diálogos vistos con datos simulados; causa inferida; giro real sin probar |
| 5 | Canción gratis y misiones a la vez | Arreglado y visto (cola forzada) |
| 6 | Errores en la consola | Excepción de los packs: arreglada y vista. `Win32Exception`: arreglada sin ver. Diagnósticos repetidos: silenciados |
| 7 | Aviso EX encima de una canción | Arreglado y visto |

## 1. Loterías temáticas
- **Causa A:** `RecoveredThemedDialog.Open` cargaba el pack sin descargarlo ni convertirlo. En la consola del usuario salían 7 excepciones "Themed pack unavailable" (packs 3977740a… y d1862991…).
- **Causa B:** los packs de diciembre traen el Canvas `Dialog` con escala (0,0,0); el código solo corregía (0,0,1), así que se abría invisible.
- **Arreglo:** `Ensure` + precarga + rueda + aviso con Reintentar para cualquier pack; `FitRoot` corrige las dos escalas (a036340, b1abb70).
- **Visto** con los dos packs borrados de la caché (20261223_185836): se convierten solos y abren EX Niervin y EX Ultra M, con sus celdas, contadores (0/3, 0/6), barras 0/10 y 0/50, vista previa animada y botones.
- **También visto:** la rueda de carga mientras se prepara el pack (20261223_185836, 1) y el premio de 200 diamantes en el centro (20261223_191210, 2).
- **Sin ver:** el aviso con Reintentar cuando falla la descarga (no se forzó) y subir de nivel una skin EX.

## 2. Lista de All
- **Causa:** el prefab trae `FixSizedScrollerSlider`, que enlaza lista y barra, y el port no lo conectaba.
- **Arreglo:** se conecta al construir cualquier prefab que lo traiga (211a5a2). La sensibilidad de la rueda (65) es una adaptación para PC.
- **Visto:** rueda, barra y arrastre mueven el contenido (0 → 888, el final). Las otras pantallas con el mismo componente (clanes, invitaciones, tareas) no se revisaron una a una.

## 3. Probabilidad por debajo
- **Causa:** la rueda de carga inactiva (orden 32699) contaba al calcular el orden del siguiente diálogo. Tras pasar por clanes, Legacy salía en 32700, All en 32701 y Probabilidad en 1500.
- **Arreglo:** cada diálogo se abre encima de los visibles e ignora el rango reservado (`TopOrder`), equivalente a `sortingOrder = baseSort++` de `DialogTool.CreateDialog` (0x2CEC1B0).
- **Visto** tras repetir el paso por clanes: Legacy 41, All 42, Probabilidad 1500, y el clic cae en Probabilidad.

## 4. Giro en Legacy premium
- El cuerpo del POST coincide con el original (`client_id`, `id`, `guess`, `ptype`; firma de `PostLotteryRequest` igual en el dump 6.1).
- **Causa inferida, no confirmada:** el x10 diario es `ptype` 6 (VIP). El original (0x28FDEF4) abre el diálogo VIP y no envía nada si no hay suscripción; el port lo enviaba. El log del usuario no guardó `guess` ni `ptype`; ahora se registran en `[BBPC.Lottery]`.
- **Arreglo:** puerta VIP, puerta de diamantes (0x28DD5A8) y mensaje del servidor con Cancelar/Reintentar (0x2C9AAD0) en lugar de "Contrato de respuesta rechazado".
- **Visto con el simulador del driver:** el error del servidor encima de All (20261223_184117), el diálogo VIP y el paquete de 1500 diamantes (20261223_190532, 2 y 3). Estos dos se abrían tapados o sin fondo dentro de la tienda; corregido en c7b0951.
- La compra real de diamantes o VIP no existe en PC. En diamantes se avisa al pulsar; el botón SUBSCRIBE del VIP no hace nada visible. El precio sale como "-" porque la API no lo da.
- "REINTENTAR" se parte en dos líneas: el prefab trae 200 px, tamaño 40 y sin ajuste. No se tocó.

## 5. Avisos encimados
- **Causa:** la canción gratis se abría por su cuenta, fuera de la cola.
- **Original:** `MainRoomPopupManager` (0x291EA04) tiene dos colas: tienda (3 como máximo) y después canción gratis (0) y misiones (1), cada una esperando al cierre de la anterior.
- **Visto** (20261223_185315, 7 y 8): sale la canción gratis y, al cerrarla, las misiones. Se forzó con el driver, porque en las pruebas la canción gratis no sale sola. La cadena completa tienda → canción gratis → misiones no se vio seguida, ni el cierre del aviso EX con su X (el driver bloquea ese botón).
- `LoginTips` (prioridad 6 de la cola de tienda) no está portado.

## 6. Consola
- 7 excepciones del punto 1, ya arregladas y vistas.
- 1 `Win32Exception` de `Process.Kill` sobre un conversor ya terminado (`RecoveredDynamicRoles`); ahora se comprueba antes. No reproduje ese caso.
- Unas 13.900 de las 21.583 líneas del log del usuario eran trazas de pila de mensajes de diagnóstico, no errores. Ya no llevan pila, y los más repetidos (`textureRebuilt`, FontWarmup) solo salen con `BBPC_DIAG=1` (5c87453): están silenciados, lo que los provoca sigue ocurriendo.
- En mis ejecuciones, abriendo tienda, Legacy y All: entre 690 y 970 líneas y ninguna excepción. Son sesiones más cortas que la del usuario.

## 7. Aviso encima de la partida
- **Original:** `LoadingPresenter.Awake` (0x2CCCE20) llama a `DialogManager.DismissAllDialog`, y `PopoverPresenter.Start` (0x2AF62CC) cancela la cola al destruirse MainRoom. Es decir, cierra y corta; no retiene.
- **Arreglo** (00ea93d): al salir a jugar se cierra el aviso abierto y se corta la pasada; al volver a Home empieza otra. Los avisos de tienda salen una vez por arranque (0x290F730), salvo Attract, que se frena solo.
- **Visto** (20261223_185948): aviso EX abierto, se lanza una canción, el aviso se cierra y la partida queda limpia a los 12 y a los 32 s.
- Attract podía abrirse tarde si se salía a jugar durante su descarga; ahora se corta (721d7fc). Sin ver: esta cuenta ya tiene visto el de la temporada.
- En ese aviso faltaban los personajes: su orden de dibujo (1-2) quedaba detrás del fondo (900). Corregido en c7b0951 y visto (20261223_190532, 1). "Termina en" queda en parte detrás de un personaje: en el prefab ese texto está fuera de `UIAbove`; no lo comparé con una captura del original.

## Build
- `Builds\claude-latest` copiada el 23-dic a las 19:12, compilada con el código de 721d7fc (accesorios incluidos). Las DLL del juego son idénticas a las de la build probada; la copia en sí no se ejecutó.
- El árbol tenía 21 archivos sin commitear en `Assets/StreamingAssets` (`RankEffects`, `UiPacks` y una carpeta `UiPacks$M`) y muchos `.meta`. No son de esta tanda, no se tocaron y entran en la build, así que no sale solo de HEAD.
- Pantalla de Skins abierta en esa build (20261223_191349). Equipar y quitar decoraciones no se repitió.
