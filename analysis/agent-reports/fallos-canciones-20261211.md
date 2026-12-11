# Fallos de canciones 2026-12-11
Fuente: BBPC.Audit\overnight.jsonl (3305 filas, 27-nov: 2915 PASS / 390 FAIL) + packs-v2 (77 packs stage: 75 ok, 2 fallidos = roles).
| Causa | Canciones | Estado |
|---|---|---|
| Warnings no de carga (holds dur 0: 260; bpm chart!=catalogo: 46; audio!=catalogo: 17; log warn: 7; ultima nota>audio: 1) | 331 | no es fallo de carga, sin tocar |
| CanvasRenderer sin adapter | 27 | ya arreglado en 42eb3ac (skip Canvas/RawImage/VideoPlayer); auditoria desfasada. 6qbg/j0Ab entra a PlayRoom |
| ParticleSystem sin adapter | 27 | ya omitido (skip) + RecoveredStageParticles; 4mbk/moDE entra a PlayRoom y se ven partidas de fondo |
| Material/shader (Unlit/Blooming2D 3: lzkY,O3VK,poLZ; snow_challenge 3: EZzl,lw9j,OqKW) | 6 | ARREGLADO ahora: el conversor ya no lanza, cuenta Skip("Material:shader:nombre") en result.skipped |
| "cancelado" (zm8/RYR), sin PlayRoom (Aoq/ejE, restriction), gEYv 1 error log | 3 | sin investigar |
| Roles "Multiple animator layers" (bf_s28_3v3_sonic, bossfight_s28_blackimpostor) | 2 roles | sin arreglar |
Las "287 canceladas" del CLAUDE.md ya no aparecen en el jsonl (solo 1).
## Arreglo
StagePackWorker.cs (ambas copias): material no estandar -> Skip y continua (antes NotSupportedException). OJO: cambia files.json/exe -> la clave packs-v2 cambia: reconversion de TODAS las canciones.
## Verificado en Player (botplay, capturas _mcp_data\shots)
lzkY/Vp8z (20261211_184015_1) y EZzl/lBrz (_184519_1): entran a PlayRoom y juegan; 4mbk/moDE (_185035_1): fondo y personajes; 6qbg/j0Ab (_185535_1): entra a PlayRoom.
## Difiere del original / queda
- Sin el shader: no hay bloom (Blooming2D, ya hay BBPC/Blooming2D en Resources/Shaders) ni nieve (SnowOnTexture); EZzl se ve fondo blanco sin personajes a los 30 s (revisar si es falta del shader/bg).
- Siguiente paso fiel: emitir shader+props en source.json y aplicar en runtime.
- Re-auditar (overnight) con la build nueva; investigar zm8, Aoq, gEYv; roles con varias capas de animator.
