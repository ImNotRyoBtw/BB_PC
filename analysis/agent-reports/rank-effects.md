# Efectos del icono de rango VS (30-nov) - para el runtime de particulas pendiente
Fuente: `analysis/typetree_api/out/vs_panel.txt` l.342-384 (prefab VS panel, UI base data.unity3d). Mismo arbol en SeasonDialog/RecordDialog (RankImageComponent).

## Boton RewardButton ("ver recompensas", VS panel l.529)
Solo Image(sprite jl)+Button(ColorTint)+Text(vs_reward). SIN Animator ni DOTweenAnimation en el prefab; RankBar.c no anima el boton. No hay animacion propia que portar (solo tinte al pulsar).

## GodImage (rank >= 800), hijos: HandsImage (q-s), BallImage (9-q), NumText
- BallImage tiene Animator con controller `BallImage` (resources.assets pid 804) y un unico clip `ball` (loop, 2 s, 5 fps):
  curva anchoredPosition.y (crc 538195251 = m_AnchoredPosition.y): 0 -> 40 (t 0..1, smoothstep 3t^2-2t^3 x40) -> 0 (t 1..2, smoothstep inverso). PORTADO (flotacion de la bola).
- ParticleSystems (SIN portar, falta runtime). Todos looping, playOnAwake, bajo `Partical` (UIParticle, m_Scale 100, size 200x200, scale 0 en el prefab -> ver m_Scale de UIParticle):
  | nodo (orden) | lengthInSec | startLifetime | material |
  | TeXiao | 8 | 0.7 (prewarm) | glow6_ADD_ForUI |
  | hijo 1 | 5 | 1.0 | sparkle2 |
  | hijo 2 (cullingMode 3) | 1 | 0.3 | lightray3 |
  | hijo 2a | 5 | 0.15 | levelup3 |
  | hijo 2b | 1 | 0.7 | circle |
  | hijo 2c | 1 | 0.6 | cloud_2x2_soft |
  | ShanDian (relampagos) | 1 | 0.5 | lightning_spritesheet_3x3 (spritesheet 3x3, TextureSheetAnimation) |
- Los materiales son del UI base; el dump trunca cada ParticleSystem a ~1500 chars: emision, forma, color/size over lifetime NO volcados todavia (re-dump con dump_hier.py sin truncar, nodos l.358-383).
## RankEffectController (rank 400-800) tambien trae ParticleSystems (grab2, sparkle_ADD, glow6_ADD_ForUI, sparkle2, levelup3, circle) y un Animator `shandian` (clip shandian, sharedassets3 pid 335) en BoosterEffect: sin portar.
