# Pendientes de partida (23-dic-2026)

Nada de esto está dado por bueno: lo verifica el usuario en el Player. Direcciones = VA de la 6.0.6 en `1_GHIDRA_legible_Assembly-CSharp`.

## 1. Evento `christmas_2026` (tipo 3: ruleta, tareas y check-in)

**Qué faltaba.** El diálogo ya abría por tipo, pero la ruleta era solo dibujo: el botón escribía en el registro, las celdas ganadas no se marcaban y el sprite del botón "extra" se buscaba con el nombre de Halloween.

**Cambios (`RecoveredHolidayEvent.cs`)**
- Sorteo completo según `HolidayRoulettePresenter.OnClickDrawFun` (0x293D264): máscara, botón pulsado (0,-25), comprobación de saldo, POST tipo 2, el halo gira hasta la celda cuyo `pid` devuelve el servidor, 0,3 s, sonido, premio y nueva lectura de datos.
- Celdas: máscara "conseguido" con `wins`, fondo según tipo de premio, clic en la celda = vista previa, premios de tipo 5 (decoración) y 7 (emoticono).
- Todo ganado: el botón compra el artículo repetible (`shop[0]`, tipo 3). Sprite extra `choujianganniu2` (Halloween) o `anniu01` (Navidad), leídos del typetree.
- Punto rojo de la ruleta = coste ≤ saldo (0x29EF748). Antes estaba siempre apagado.
- Error de carga de una página: aviso con reintentar y cancelar (cancelar cierra el evento).
- `RecoveredServiceClient.RefreshSeasonThenMailbox`: si cambia el evento con el juego abierto se vuelve a pedir `app_config/dynamic`. La copia de hoy trae "invalid text!" en los textos de `christmas_2026`.

**Sin evidencia.** No hay tráfico grabado del POST tipo 2: el cuerpo sale de `AsRoulette` (0x2A05F30) y la respuesta `{rewards,pid,cost}` de `ActivityRewardRespModel`.

**No portado.** Personaje 3D en el centro de la ruleta y filtro gris del estado "todo ganado".

**Visto en el Player** (simulado, POST en dry-run). Diálogo de `christmas_2026` con su paquete: sorteo con halo, premio y celda marcada (700 → 500); estado con los 10 ganados, artículo repetible 59/99 → 60/99 (500 → 450). El título sale como "invalid text!" porque es lo que manda hoy el servidor. Capturas `20261223_evento_montaje.jpg` y `20261223_evento2_montaje.jpg`.

**Datos de prueba.** `holidaysim next` = modelo real de `christmas_2026` con la ruleta real de Halloween 2026; `holidaysim nextwins` = respuesta real con los 10 premios ganados (LogF, id 136). La ruleta de Navidad aún no existe en ningún log.

## 2. Audio desfasado con la CPU al 100 %

**Causa.** El port usaba `AudioSettings.dspTime` como reloj de la canción también en partidas en vivo. Sin CPU, el mezclador se salta bloques y `dspTime` avanza menos que el tiempo real: canción, notas y audio se retrasan juntos. El registro no lo veía porque comparaba el audio con ese mismo reloj.

**Original.** En vivo, `AudioPlayer` trabaja en modo 1: hora de servidor − inicio de partida (0x2CDEDC4). Solo recoloca el audio al empezar y al volver de segundo plano (`VSPlay`, 0x2CE85C0).

**Cambio.** `RecoveredAudioPlayback.PlayVs(..., live)` usa ese modo en 1v1 contra humano, 3v3, BossFight y WorldBoss. Freeplay, Trial y rival grabado siguen igual, como en el original.

**Adaptación de Windows** (el original no lo hace a mitad de partida). Si el audio se aleja más de 150 ms del reloj se recoloca con la fórmula de `VSPlay`, como mucho una vez por segundo. Por debajo, la deriva normal entre la tarjeta de sonido y el PC se absorbe variando la velocidad del audio un 0,5 % como mucho.

**Medidas** (línea `[BBPC.Sync]`, partida contra el rival local):

| Prueba | Atraso con el reloj antiguo (`atraso_dsp`) | Desfase audio/partida ahora |
|---|---|---|
| Partida entera, antes de añadir la corrección de velocidad | sube despacio hasta 134 ms a los 189 s | el mismo |
| Mezclador parado 8 s (`BBPC_SIM_AUDIOSTALL=20-28`) | 5,1 s y ya no se recupera | hasta 0,7 s durante el parón; de 28,4 s en adelante, menos de 50 ms |

- El parón es provocado: el hilo de sonido duerme 60 ms por bloque. Una ráfaga de 45 s con tres procesos de prioridad alta no reprodujo el retraso, así que el caso original de 19 s no se ha repetido tal cual.
- Mientras dura el parón el audio se oye a saltos; las notas y el rival siguen a tiempo.
- En las cuatro fases el SYNC salió a fin +309…+319 ms.

## 3. Golpes del rival

- **39 caducados: no es un fallo.** Contados sobre la grabación: con los 60 ms de retraso del simulador caducan exactamente 39 acciones, todas checkpoints de notas largas, y 958 + 39 = 997. El checkpoint lleva el `ts` de la cabeza y el original salta lo que pase de 300 ms (`DealRemoteHitActions`, 0x2D36600). No se cambia nada. Con el reloj nuevo la partida completa dio 956 + 41 = 997.
- **Nota larga de los dos en la misma tecla: no es un fallo.** La carta de prueba tiene 32 casos (desde 189,7 s). En la partida local cada lado cerró la suya y los totales cuadran con los enviados; en pantalla se ven el bucle de color propio y las notas grises del rival. Son de 136 ms: con notas largas de verdad no hay muestra.
- **Toque vacío del rival**: visto en los toques aislados de 200,8 a 201,2 s; aro gris sin borde rojo, como en 0x2D38ADC. Sin cambios de código.
- Captura: `20261223_holds_montaje.jpg` (arriba la misma tecla, abajo los toques vacíos).

## 4. Sala privada: agregar amigo

Confirmado y corregido: `refer` 2 e `immediate` true. `FriendOrEmojiComponent` (0x2D88DD4) no pasa `refer`, `RequestFriendApply` (0x2995FD0) usa entonces `GetFriendReferFromAppLocation` (0x2C6CA04), y el enum del dump da `PrivateRoom = 2` y `WorldBoss = 7`. POST real no enviado.

## 5. 3v3, Trial y `fever_hit`

- **Volteo en el cruce** (tema de S22/S28): a los 250 ms, de golpe, en roles y NPC (`_SwitchPosition_d__22`). Antes: roles al acabar y NPC estrechándose.
- **Emoticono en 3v3**: burbuja en un canvas de pantalla con sitio por puesto: (80,-75), (120,-260) y (210,40), escala 0,9, x negada y espejo en el bando Boss (`.ctor` de `TeamActingComponent`, confirmado en el typetree de level22). Se apaga al cambiar de puesto y en el cruce, que la deja en (±140,40) a escala 1 (`SetEmojiPos`, 0x2D62E04).
- **Icono por defecto sin rol**: textura original `VersusBattle/DefaultPlayerHeadIcon` del APK, en 1v1 y Trial.
- **`fever_hit`**: con rival grabado se lee de la respuesta de `battle/report`. Solo tendría efecto en la temporada 16.
- **Decoraciones por rol en Trial: no portadas.** Ningún modo del port pinta decoraciones de skin dentro de la partida; hace falta ese sistema entero (`RoleDecorDecorPart`).

## 6. `EntryEffects/godentry` y efecto de muerte de S28

- **`godentry`** regenerado con el conversor actual (`configPathId` 5324 del `data.unity3d`) y `ee_fill_particles.py`. Las dos máscaras tenían el corte nulo; ahora 0,2, igual que en el typetree. También entran datos que el conversor viejo no sacaba: animaciones de material (de 21 a 37 curvas en un clip), `SortingGroup` y un material más.
- El audio se conserva del paquete anterior: el conversor no encuentra `resources.resource` dentro de `data.unity3d`. Son los mismos dos clips.
- Sin exportar: la malla propia de `g1` y `g2` (id 535); el conversor solo admite el cuadrado de Unity.

## 7. HDR apagado en partida (`RecoveredNoHdr`, commit 367b63d)

- **Original:** las cámaras de las escenas traen `m_HDR=true`, pero los tres niveles de `GraphicsSettings` llevan `useHDR=false`, que manda sobre la cámara. Se dibuja sin HDR; el cambio se queda.
- **Comparado con capturas del port anteriores al cambio** (no con el original), en instantes parecidos pero no idénticos:

| Prueba | Antes | Ahora | Visto |
|---|---|---|---|
| Akage `lzkY/Vp8z` | `20261211_193240_2` | `20261223_hdr_akage.jpg` | mismo rojo de fondo (191,43,69 / 191,43,68); no hay captura antigua del tramo del contorno rojo (126 s) |
| Oh God No `4mbk/moDE` | `20261215_105749_1/2` | `20261223_hdr_ohgodno.jpg` | brasas presentes, 29 partículas en el log en las dos |
| `vsmatch sim s29pkc` | `20261223_052619_*` | `20261223_hdr_s29pkc.jpg` | niebla, caras y máscara con brillo parecido; las caras salen en sitios aleatorios, así que no se puede restar píxel a píxel |
