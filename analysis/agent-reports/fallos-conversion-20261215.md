# Fallos de conversion, re-chequeo 15-dic-2026
- overnight.jsonl (27-nov): 3305 filas, 390 FAIL. Desglose real: 328 sin nota "load" (solo avisos holds/bpm/audio), ~60 filas load (CanvasRenderer ~27, ParticleSystem ~27, material/shader 6), 1 "cancelado", 1 sin PlayRoom. Las "287 canceladas" NO existen en el jsonl.
- Cache local: packs-v2 = 25 packs, 25 success=true, 0 fallidos (failed_packs.py: 0). Los bundles de las ~20 canciones fallidas NO estan en transport (119 bundles) -> worker_rerun.py no tiene nada que reconvertir sin descargarlos con el juego.
- Estado actual por causa (codigo): CanvasRenderer/Canvas/RawImage/VideoPlayer, ParticleSystem(+Renderer) = Skip (StagePackWorker.cs l.52); material/shader no estandar = Skip + material en source.json; "Multiple animator layers" = capas extra como controllers "<id>#L<n>" (l.239). Ya no queda ningun NotSupportedException conocido para estas causas.
- Timeouts: conversion en frio zm8 188 s, Aoq 192 s (> timeout 120 s de la auditoria); sin bug. Sin medida nueva (no hay bundles de esas canciones en cache).
- Verificado en Player el 11-dic (fallos-canciones-20261211.md): 6qbg/j0Ab, 4mbk/moDE, lzkY/Vp8z, EZzl/lBrz entran a PlayRoom. No se compilo ni cambio nada hoy.
- Pendiente: re-auditoria overnight con la build actual (borrar BBPC.Audit\overnight.done) para confirmar los ~20 stages; requiere descarga de bundles.
