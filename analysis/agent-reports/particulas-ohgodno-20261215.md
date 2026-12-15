# Particulas Oh God No (4mbk/moDE) - 15-dic-2026
- Cadena verificada: result.json omite ParticleSystem x1 -> StageParticleWorker OK (particles-result.json success, 1 nodo "LiZi" en prefab bg2_c_ohgodno, material lavaparticle Mobile/Particles/Alpha Blended) -> RecoveredStageParticles.Attach en RecoveredDynamicRoles.Node. bg2 se activa a 7132 ms (ambient background_index 2) y no se revierte.
- Shader BBPC/StageParticle esta en Resources/Shaders (incluido). Sorting 13 vs sprites bg 10: por encima.
- Build actual (HEAD, sin cambios de codigo): Player.log "probe LiZi mode=0 shader=BBPC/StageParticle n=29 playing=True visible=True order=13". Capturas a ~40 y ~80 s de cancion (botplay): se ven brasas/chispas naranjas pequenas sobre el suelo/lava.
- Conclusion: no habia bug en el codigo actual; la captura de la Parte 2 del 15-dic 06:23 se tomo con un build previo o las brasas (0.3 de tamano, alpha) pasan desapercibidas a 70 s. Sin diferencia contra el original medida (no hay captura del original). Solo verificado visualmente por el usuario.
- No probado: otras canciones con ParticleSystem.
