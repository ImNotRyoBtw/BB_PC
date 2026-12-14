# NYOOOM (gEG6/mJAW, boss Rewrite): AnimatorOverrideController - 14 dic 2026
- Causa: el Animator de NYOOOM (bg_s28_tornado) usa un AnimatorOverrideController; StagePackWorker.Visit lo rechazaba y la exportacion exigia AnimatorController.
- Fix (tools\freeplay\StagePackWorker.cs): Visit visita controller base + clips override; en la exportacion se resuelve el controller base, se construye ovMap(clip original -> clip override) y se exportan los clips override y los estados con el clip sustituido. El controller exportado usa el id del override (Id(aoc)), asi el nodo Animator lo encuentra sin cambios de runtime.
- Prueba: worker_rerun gEG6 -> OK sprites=62 clips=14 (antes fallo). En juego: nuevo paso driver `playjob FILE` (SongItem JSON, RecoveredTestDriver.cs) -> "PlayRoom listo", captura _mcp_data\shots\20261214_150228_1.jpg (Sonic + BF, HUD; NYOOOM sale en un cambio de fondo posterior, no verificado en pantalla).
- Otras canciones con el mismo fallo: ninguna en packs-v2 cacheado (99 jobs) ni en BBPC.Audit\*.jsonl; solo esta.
- Limitaciones: override con base que sea otro override no soportado (lanza error); sin cambios de runtime.
