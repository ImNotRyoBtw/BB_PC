# Fallos de canciones 2026-12-11
Fuente: BBPC.Audit\overnight.jsonl (3305 filas, 27-nov: 2915 PASS / 390 FAIL) + packs-v2 (77 packs stage: 75 ok, 2 fallidos = roles).
| Causa | Canciones | Estado |
|---|---|---|
| Warnings no de carga (holds dur 0: 260; bpm chart!=catalogo: 46; audio!=catalogo: 17; log warn: 7; ultima nota>audio: 1) | 331 | no es fallo de carga, sin tocar |
| CanvasRenderer sin adapter | 27 | ya arreglado en 42eb3ac (skip Canvas/RawImage/VideoPlayer); auditoria desfasada. 6qbg/j0Ab entra a PlayRoom |
| ParticleSystem sin adapter | 27 | ya omitido (skip) + RecoveredStageParticles; 4mbk/moDE entra a PlayRoom y se ven partidas de fondo |
| Material/shader (Unlit/Blooming2D 3: lzkY,O3VK,poLZ; snow_challenge 3: EZzl,lw9j,OqKW) | 6 | ARREGLADO (21276a4 + ed510bc): el conversor ya no lanza; emite shader+floats+colores en source.json renderer.material y el runtime aplica BBPC/Blooming2D y BBPC/SnowOnTexture (result.skipped sigue listando "Material:..." por informar, pero SI se aplica) |
| "cancelado" (zm8/RYR), sin PlayRoom (Aoq/ejE, restriction), gEYv 1 error log | 3 | zm8: entra a PlayRoom (preparacion 188 s por conversion en frio > timeout 120 s de la auditoria; sin bug). gEYv: el InvalidDataException "Chart exceeds stage duration" ya no existe en el codigo (auditoria desfasada). Aoq/ejE: entra a PlayRoom tras 192,8 s (conversion en frio; captura _194124_1; sin POST). gEYv/9m6w: PlayRoom en 0,6 s, juega (_193532_1), sin Exception en log (catalogo unlock_status=False, sin POST) |
| Roles "Multiple animator layers" (bf_s28_3v3_sonic, bossfight_s28_blackimpostor) | 2 roles | sin arreglar |
Las "287 canceladas" del CLAUDE.md ya no aparecen en el jsonl (solo 1).
## Arreglo
StagePackWorker.cs (ambas copias): material no estandar -> Skip y continua (antes NotSupportedException). OJO: cambia files.json/exe -> la clave packs-v2 cambia: reconversion de TODAS las canciones.
## Verificado en Player (botplay, capturas _mcp_data\shots)
Antes de los shaders (11-dic mediodia): lzkY/Vp8z, EZzl/lBrz (fondo blanco), 4mbk/moDE, 6qbg/j0Ab entraban a PlayRoom. Ver la seccion siguiente para el estado actual.
## Queda
- Sin foto original para comparar nieve/bloom (solo logica transcrita 1:1). O3VK/poLZ/lw9j/OqKW usan los mismos shaders segun la auditoria; sin probar en el Player.
- Roles con varias capas de animator (bf_s28_3v3_sonic, bossfight_s28_blackimpostor) sin tocar. Re-auditar (overnight) con la build nueva.
- Capturas de esta tanda: _191010_2/_4 (EZzl), _193240_2 (lzkY ~130 s), _192445_1 (zm8), _193532_1 (gEYv), _194124_1 (Aoq), _194422_1 (6qbg, sin regresion).

## 11-dic (tarde): shaders de stage
- Worker: SpriteRenderer.renderer.material = {shader,name,floats,colors} (StagePackWorker.MatJson, ambas copias). Runtime: RecoveredStageMaterial.Apply (RecoveredDynamicRoles.Node) -> Shader.Find BBPC/Blooming2D | BBPC/SnowOnTexture.
- BBPCSnowOnTexture.shader traducido 1:1 del GLSL gles3 hw_tier00 del bundle (Blend One OneMinusSrcAlpha, ZTest Always, ZWrite Off, Cull Off; 60 capas). BBPCBlooming2D verificado contra el shader de Akage: mismas constantes (0.0303030312, 0.392699093, 0.333333343), 2 pases, mismo blend/ZTest/ZWrite/Cull.
- EZzl/lBrz fondo blanco: CAUSA DEMOSTRADA. Nodo Snow = sprite PNG 256x256 blanco solido, escala 20, sortingOrder 11; sin el material se pintaba con Sprites-Default (quad blanco opaco). Con el material: nieve + escena visible (_191010_2/_4).
- lzkY/Vp8z: log "[BBPC.StageMaterial] Unlit/Blooming2D" a ~125 s (bf2/boss4 hijos bf1_n/boss1_n; _Scale=0, _Extrude=1, _Color blanco, _BloomingColor morado); captura _193240_2.
- Las packs-v2 convertidas con 21276a4 se reconvierten otra vez (cambia el exe).

## 11-dic (noche): re-auditoria acotada (build con ed510bc + driver idx=)
Se anadio `idx=a,b,c` al paso `audit` del driver (solo esos indices; indices verificados = mismos sid/aid que overnight.jsonl). 27 representantes (1-2 por grupo contiguo) de las 62 filas con "load:" viejas; las 62 no se probaron una a una: el resto se asume por grupo (mismo stage/causa). Salida: BBPC.Audit\reaudit.jsonl / reaudit2.jsonl.
| Antes | Despues | Canciones |
|---|---|---|
| FAIL load (NotSupportedException material/Canvas/Particle/shader) | PASS | 21 de 27: Aoq/ejE, zm8/RYR, 6qbg/j0Ab, XM7r/Jb25, 3qER, wlDR, nX6O, lzkY, O3VK, poLZ, M0WK, vk0A, xpM3, vkDp, JBzx, gEYv, Yjvo, EZzl, lw9j, OqKW |
| FAIL load | solo aviso no de carga | bQ9Y (bpm), 4mbk/moDE (hold dur 0), xp3D, MBnw, Yjwb (audio!=catalogo), D3RV (bpm) |
| FAIL load: "Animation binding: 224/1460864421" (RectTransform m_AnchoredPosition.x) | PASS tras arreglo | JBZz/0BDy, o6gJ/B6bM, L23D/1gpe (3 canciones, Silly Billy/CopyKat) |
Arreglo: StagePackWorker.cs, binding type 224 (RectTransform, UI Canvas ya omitido) se descarta conservando slots (como path inexistente). worker_rerun JBZz OK (sprites=130 clips=31); PASS en juego (reaudit2). Sin POST (driver => dry-run en RecoveredNetPolicy). Pendiente: 3038-3040 ("log: 3 warnings", no son fallo de carga) no re-auditadas; roles "Multiple animator layers" sin tocar.
