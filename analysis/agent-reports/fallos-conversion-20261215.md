# Fallos de conversion, re-chequeo 15-dic-2026
- overnight.jsonl (27-nov): 3305 filas, 390 FAIL. Desglose real: 328 sin nota "load" (solo avisos holds/bpm/audio), ~60 filas load (CanvasRenderer ~27, ParticleSystem ~27, material/shader 6), 1 "cancelado", 1 sin PlayRoom. Las "287 canceladas" NO existen en el jsonl.
- Cache local: packs-v2 = 25 packs, 25 success=true, 0 fallidos (failed_packs.py: 0). Los bundles de las ~20 canciones fallidas NO estan en transport (119 bundles) -> worker_rerun.py no tiene nada que reconvertir sin descargarlos con el juego.
- Estado actual por causa (codigo): CanvasRenderer/Canvas/RawImage/VideoPlayer, ParticleSystem(+Renderer) = Skip (StagePackWorker.cs l.52); material/shader no estandar = Skip + material en source.json; "Multiple animator layers" = capas extra como controllers "<id>#L<n>" (l.239). Ya no queda ningun NotSupportedException conocido para estas causas.
- Timeouts: conversion en frio zm8 188 s, Aoq 192 s (> timeout 120 s de la auditoria); sin bug. Sin medida nueva (no hay bundles de esas canciones en cache).
- Verificado en Player el 11-dic (fallos-canciones-20261211.md): 6qbg/j0Ab, 4mbk/moDE, lzkY/Vp8z, EZzl/lBrz entran a PlayRoom. No se compilo ni cambio nada hoy.
- Pendiente: re-auditoria overnight con la build actual (borrar BBPC.Audit\overnight.done) para confirmar los ~20 stages; requiere descarga de bundles.

## Parte 2: re-auditoria dirigida (15-dic-2026, build Builds\claude-latest 06:23)
- Corrida: `audit 0 5000 idx=<62 indices> timeout=240 unlock out=reaudit3` (driver ya soportaba `idx=`; sin cambios de codigo). Los 62 = filas `load:` del overnight.jsonl (60 NotSupportedException CanvasRenderer/ParticleSystem/material + i=287 zm8/RYR "cancelado" + i=247 Aoq/ejE "sin PlayRoom"). Resultado en BBPC.Audit\reaudit3.jsonl.
- **62/62 PASS (carga + Prepared, sin warnings/errores de conversion).** Incluye 6qbg/j0Ab, 4mbk/moDE, lzkY/Vp8z, EZzl/lBrz, 3qER/W9AL, MBnw/d7X9, D3RV/B6V5, Yjvo/7mEZ, JBzx/E6Ad y las tripletas (variantes de dificultad) 2365-3001. Ninguna FAIL: nada que arreglar en conversor/runtime. Solo PASS de carga; no verifica visuales.
- Captura (botplay 70 s, 4mbk/moDE Oh God No): escenario, personajes, notas y HUD correctos; sin particulas (runtime ParticleSystem pendiente, conocido).
- Tiempos en frio: Aoq/ejE 119 s, zm8/RYR 95 s, el resto <40 s (el audit anterior daba 188-192 s; ahora <=120 s). Desglose Aoq (result.json.timing): total conversion 78 s = sprites 71 s (decodificar atlas 41 s, resto ~31 s), carga 3 s, clips/ctrl 3 s, JSON+escritura <1 s; los ~40 s restantes son descarga/preparacion. Optimizacion futura: decodificacion de atlas/sprites (paralelizar o cache por atlas).
- Disco: libre 11 GB antes y despues.
