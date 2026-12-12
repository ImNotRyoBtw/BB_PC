# Arranque en frio (12-dic, obrero carga-frio)
Metodo: Content606+Covers606 renombrados a .bak (47+6 MB), `bbpc_cli test` sin cache; build %TEMP%\bbpc_mcp (2 nucleos). Restaurado (47/6 MB verificados).
## Linea de tiempo (run base, build previa, t desde inicio)
- 0,45 s Splash; Start/Initialize 3,7 s (frio; 1,3-1,8 s con disco caliente) y SOLO despues arranca la red (t=4,8 s).
- Red: 1er lote (advertise/config/init-config/time, en paralelo) responde ~4-12 s despues (handshakes TLS en 2 nucleos; luego 0,3 s/req); 2o lote 1-2 s. Splash espera total 15,2 s (base) / 7,06 s (otra corrida base).
- Congelaciones: gaps 0,5-1 s en Initialize (carga de texturas/GC); sin ellas la barra gira (rueda, sin porcentaje inventado).
- Hallazgo: CatalogEnvelope.Parse tenia memo de 1 hueco; con 3 parseos concurrentes (cache de disco 3,7 s hilo, red 3,5 s hilo) el hilo principal reparseaba 4,6 MB: "online catalog parse" 2854-5053 ms CONGELADO (corridas C/D). Antes salia bien solo por orden de llegada.
## Cambios (RecoveredFrontend.cs, RecoveredServiceClient.cs, SongCatalog.cs)
1. Red anticipada: `Services.StartOwnOnlineTest()` en Start() tras pintar el Splash, en paralelo a Initialize (si WantsOnlineBoot; `BBPC_EARLYNET=0` lo desactiva). Initialize reproduce AccountChanged/Completed si la red ya acabo antes de enlazarlos.
2. Memo de catalogo de 4 huecos (sin reparseo en hilo principal).
3. Logs nuevos: `[BBPC.Net] enviar/respuesta <ruta> ms`, `CatalogEnvelope.Parse sin memo`.
## Antes -> despues (frio, mismo equipo; la red varia mucho entre corridas)
| | antes | despues |
| Splash espera total | 15,2 s / 7,06 s | 4,96 s |
| MainRoom listo (t) | 19,4 s / 8,9 s | 7,2 s |
| parse catalogo en hilo principal | 0 (suerte) a 5053 ms | 0 ms |
| 6qbg/j0Ab SongPreparation->PlayRoom | 17,6 s (C) | 13,5 s |
Capturas/boton: entra a PlayRoom y botplay arranca (driver). No comparado visualmente con original salvo tiempos.
## Pendiente / notas
- Primer lote TLS 4 s: no reducible sin tocar el stack (4 conexiones nuevas simultaneas; un warm-up previo de 1 conexion no ayudo: 4,0 s igual).
- Cold: FileNotFoundException en RecoveredShopScreen.AddZones:776 (ui-v1\...\Sprites\bg__*.png ausente, tienda cargando con pack aun sin extraer); no ocurria en la corrida de 120 s sin tienda. Sin arreglar.
- exit 1 reproducido 1 vez (build previa, tras `shot` 2 en wait 60 #3, ~125 s): cierre ordenado (Input System ShutdownInProgress), sin excepcion; ultima linea [BBPC.WS] cerrado/hilo terminado. No se repitio en 4 corridas posteriores. Ademas: otro obrero (teamvs) pisó el lockdir (owner) y abrio Unity -> mi build fallo con "another Unity instance" una vez.
