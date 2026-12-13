# Particulas UVModule Sprites (mode 1), 12-dic
- Causa: particles.json solo guardaba PPtr<Sprite> en UVModule.sprites; ni worker ni runtime los resolvian -> material "1" sin _MainTex = cuadrados blancos (Glitched Finn, xing/fushi).
- StageParticleWorker.cs (ambas copias: workspace tools\freeplay y repo): nueva SpriteInfo() en Entry: por sprite anade tex (ExportTexture del atlas a ptextures/), texRect [x,y,w,h] (sp.m_RD.textureRect, origen abajo-izq), pivot, ppu, name. Recompilado (build_stage_particle_worker.ps1 OK).
- RecoveredStageParticles.cs: ApplySprites (tras ApplySystem/LinkSubEmitters): Sprite.Create por entrada + AddSprite; si el material no trae _MainTex, MaterialPropertyBlock con la textura del atlas (como hace Unity). NeedsReexport: re-exporta si hay UVModule mode 1 sin "texRect".
- UiPackWorker / EntryEffectWorker: no se tocan; no hay ningun particles/ee.json cacheado ni StreamingAssets con UVModule mode 1 (solo este pack 0fb6f4c4). Si aparece, aplicar el mismo SpriteInfo.
- Prueba: StageParticleWorker.exe sobre el pack 0fb6f4c4: xing 1 sprite, fushi 4 sprites (FS_0..3) con tex/rect. Driver `role glitchedfinn <url> 60e5acf8... ` con BBPC_ROLE_KEEP=1 (captura _mcp_data\shots\20261213_003013_2.jpg): rol con particulas texturadas, sin cuadrados blancos; fushi/xing playing con n>0.
- BossFight sim (BBPC_BOSS_SIM): la partida carga; el rol propio no es Glitched Finn, sin cuadrados (20261213_002835_3.jpg).
- worker_rerun.py: no reconvierte nada para "glitched" (no hay jobs fallidos; StagePackWorker no se modifico).
- No verificado: el camino NeedsReexport automatico (el pack se re-exporto a mano con el exe); sin foto original para comparar la forma/color de xing/fushi; sprites rotados en atlas (packing rotation) no contemplados.
