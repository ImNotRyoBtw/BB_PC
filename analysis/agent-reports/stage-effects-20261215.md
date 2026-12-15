# Efectos de escena/rol no portados (15-dic-2026)

Conclusion: ninguna cancion/rol de freeplay usa estos scripts; no se porta nada (portarlos sin bundle que los use seria inventar).

## Evidencia
- El conversor (`StagePackWorker.cs` l.53/77-80) lanza `NotSupportedException("MonoBehaviour requires a verified Windows adapter: ns.Clase")` ante cualquier MonoBehaviour que no sea BossExtraConfig (RawImage/CanvasScaler/GraphicRaycaster se omiten). Por tanto cualquier stage con ColorActivator/BlackAndWhite/etc. habria fallado con ese texto.
- `BBPC.Audit\overnight.jsonl` (27-nov, 3305 canciones, 2915 PASS/390 FAIL): 0 apariciones de "MonoBehaviour requires". Fallos de conversion reales: ParticleSystem (27), CanvasRenderer (27), shaders snow_challenge/White (6), 287 cancelados (timeout; sin dato).
- Scan UnityPy de los 118 bundles locales en `transport\`: scripts presentes = BossExtraConfig, EntryEffectConfig, NPCBundleConfig, S12MidEffectConfig, GroupedAudio, SliderUIInfoConfig, ConfigurationObj, RoleEntryAnimExtra, Image, RawImage, CanvasScaler, GraphicRaycaster. Ninguno de la lista pedida.
- Ghidra: los consumidores estan fuera de freeplay: BlackAndWhite (S8HolidayEventDialog), BlackRendering/ErosionEffectCell (VSRoleCorruptPresenter, CorruptDisplay: Spongebob/Gumball kill, modo Corrupt), ScreenEffect (DPSFrenzyPresenter, WorldBossRPG), ColorActivatorBase/GraphicColorNode/SpriteColorNode/MaterialColorActivator/ParticleSystemColorActivator (VersusBattle/Scrpits/NPC, prefabs de NPC), NPCComponent (CoinFrenzy, VSTomJerry, BossFightNpc, TeamNpc), VSRoleFateEffectPresenter (VS fate).

## Tabla script -> canciones afectadas
Todos: 0 canciones (de 3018 con resultado de conversion). Lo desconocido: 287 canceladas por timeout y roles/skins no auditados (la auditoria usa roles por defecto).

## Pendiente / recomendacion
Re-auditar los 287 cancelados tras el arreglo de timeouts (sesion MCP); si alguno falla con "MonoBehaviour requires ...Clase", ahi aparece el script real. Estos efectos solo se portarian dentro de los modos Corrupt/World Boss/VS NPC, con captura del original (no hay evidencia de red/UI en esos modos). Sin cambios de codigo ni build.
