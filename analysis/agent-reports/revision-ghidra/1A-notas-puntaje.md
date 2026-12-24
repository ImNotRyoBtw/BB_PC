# Revisión 1A contra Ghidra: notas, entrada, tiempo, puntaje y vida

Detalle por método: `1A-notas-puntaje.tsv` (841 filas, una por método).

| Veredicto | Métodos |
|---|---|
| IGUAL | 413 |
| CORREGIDA | 20 |
| DISTINTA sin corregir | 1 |
| FALTA | 323 |
| NO APLICA | 64 |
| DUDA | 21 |

De las 323 FALTA, 308 son Coin Frenzy y DPS Frenzy: dos modos enteros que el port no tiene. **Sus métodos no se leyeron línea a línea**; la fila solo dice que el modo no existe.

## Qué se corrigió, por efecto para el jugador

| Qué pasaba en el port | Original | Commit |
|---|---|---|
| Un hold vencido con un dedo en otro carril no quitaba vida ni combo | 0x2D060D8, 0x2D0667C | e7483e2 |
| Soltar un hold cerca del final sumaba +3 y combo, y luego fallo | 0x2CFFAF0 | 460bf77 |
| Tras revivir, los fallos de los 3 s siguientes ya no tenían la gracia del original | 0x2CF7508 | e7c1a24 |
| Pulsaciones más cortas que un fotograma se perdían; el ratón al cambiar de carril no soltaba y volvía a pulsar | 0x2D23624, 0x2D2368C | 54c86fa |
| Aventura: volvía al panel tras cada canción en vez de seguir con la siguiente; al morir avanzaba y se reportaba como superada | 0x2D1D574, 0x2D1DD24 | b2a0768 |
| Trial: el puntaje podía bajar de 0 o pasar del tope | 0x2CF8D3C, 0x2CF90BC | c6d57d7 |
| El hold completado desaparecía antes de que la cola llegara a la tecla | 0x2D0BE00 | bfb023c |
| La nota más próxima podía quedar tapada por las siguientes | 0x2D1948C | 7d96df8 |
| El efecto de tecla no salía en algunas notas y salía de más en la cabeza de los hold | 0x2D34EA8, 0x2D35024 | 4747886 |
| El tamaño de flecha de la skin no se aplicaba siempre | 0x2D0B070 | 0eb132c |
| Morir con VIP mostraba la cuenta atrás; el original deja cerrar al instante | 0x2D1B2A8 | 13165b4 |
| Progreso final con tope 100; el original llega a 110 | 0x2CF76B0 | cc03936 |

## Qué falta o queda en duda

- **Modo Historia**: el port solo tiene la lista, no se juega. Faltan también los vídeos de inicio y fin de historia y aventura (`PlayRoomCenter.endVideoPath`); en los 4 registros revisados no aparece ninguno.
- **Coin Frenzy** (el original solo lo abre con la temporada 16) y **DPS Frenzy** (World Boss, cuando el servidor manda `fever_infos`): sin portar.
- **8 iconos de nota especial** (`EffectNodeType`, BaseBeatmapCell): sin portar.
- **Boss Fight en invasión**: el original puntúa a los aliados con la escala del rival; el port no distingue ese modo dentro de la partida.
- **Redondeo en VS**: el original acumula en `float` y el port en `double`; puede variar 1 punto. No se tocó porque esos puntajes ya se verificaron con el servidor.
- **`clear` en el reporte de aventura**: en 6.0.6 el ensamblador siempre pone `false` (0x28A6508), y el port manda `true` al terminar. Un envío real con `true` fue aceptado, así que solo se cambió el caso de morir, que ahora manda `false`.
- **NodeEndDeltaTime** (0x2D0EA48): el original lo calcula una sola vez, con la velocidad de la primera canción de la sesión. Parece un descuido del original y no se copió.
- La cuenta de combos PK y la cuenta atrás inicial son del bloque 1B.

## Cómo se comprobó

- **Lectura**: decompilado legible, y ensamblador en los métodos donde el legible recorta código (GameStageController, PlayRoomLeanTouches, PlayRoomTime y otros).
- **Arnés sin Unity**: compara el código de juicio del port con un oráculo escrito a partir de esta misma lectura. 250 cartas con entrada humana, con retraso y con vida: 0 distintas (antes de corregir, con 25 cartas, había 6, 9 y 3). Prueba que el port hace lo que se leyó, no que la lectura sea correcta. Cubre solo los dos primeros arreglos de la tabla.

## Pruebas en el juego

PENDIENTE
