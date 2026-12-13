# SubModule (sub-emitters) en efectos de entrada/rango, 2026-12-12
- Aviso: RecoveredParticleBuilder.ApplySystem (l.349) "[BBPC.RankFx] modulo activo sin mapear SubModule". Stages ya lo resolvian (RecoveredStageParticles.LinkSubEmitters, StageParticleWorker/UiPackWorker exportan psId/emitterId).
- Efectos APK (EntryEffects/*/ee.json: beatgod, legend, left/right) venian de ee_fill_particles.py sin psId/emitterId. Parcheados (UnityPy, ruta GameObject -> pid resources.assets, 0 ambiguos): psId + subEmitters[].emitterId. Solo beatgod y legend tienen SubModule activo (type 0 Birth, props 0, prob 1).
- Runtime: RecoveredEntryEffectPlayer.BuildNode pone subExternal y llama RecoveredStageParticles.LinkSubEmitters (ahora internal) -> AddSubEmitter. Commit 5fcbf1f. Compila (build hecha y copiada a Builds\claude-latest).
- NO verificado: el guion 3v3 sim llego a la partida (GO!) sin disparar el efecto legend; Player.log sin "sin mapear" y sin "sub-emisor" (no se ejercito). Pendiente probar con un rol legend.
- Falta: EntryEffectWorker.cs (bundles descargados) no exporta psId/emitterId; ee_fill_particles.py sin actualizar (si se regenera ee.json repetir parche).
- Win particles (RankFx "win"): win.json Clouds usa material UIDefault (sharedassets16 pid 2): _MainTex NULL en el bundle (typetree), shader builtin 10770; RenderMode 4 (Mesh quad 10207), UVModule desactivado, startColor blanco alpha 1. Es decir el original tambien tendria quads blancos salvo que UIParticle aporte textura; sin evidencia de ello no se cambio. Glow (Default-Particle) ok. Falta evidencia visual del original.
- Cuadrado blanco en la carga de BossFight (mano del rol rojo): no es RankFx; no diagnosticado (probable sprite/material de rol).

## Cierre (obrero-ee, 12-dic)
- EntryEffectWorker.cs (tools\freeplay, ambas copias iguales): nodos ParticleSystem exportan psId (archivo:pathid) y subEmitters[].emitterId (SubIds, igual que StageParticleWorker). Recompilado con build_entry_effect_worker.ps1 (OK). ee_fill_particles.py tambien emite psId/emitterId (ruta particlePending, resources.assets:pid) y se copio a unity\BB_PC\tools\freeplay.
- Driver: nuevo paso `eeplay <nombre|md5=<md5>>` (RecoveredTestDriver.cs): preview del efecto en el canvas raiz.
- Prueba `eeplay legend` (shot _mcp_data\shots\20261212_224927_1.jpg): haz de luz + rafaga visibles; Player.log: "sub-emisor VerticalStrike -> Particle System tipo=0 props=0", sin "sin mapear".
- Efecto descargado 3c6b1118... (cache borrada, reconvertido con el worker nuevo, carga sin error): NO tiene ParticleSystem (ni los otros 2 cacheados), asi que psId no se ejercita en bundles descargados; solo se comprobo que la conversion no regresa. Falta probar un bundle descargado con particulas.
- Visual del efecto descargado no concluyente (captura sin efecto visible a 8 s; preview sin rol propio). No se comparo con foto original.
