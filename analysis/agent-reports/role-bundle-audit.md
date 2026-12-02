# Auditoría de bundles de rol (skins mal vistas) — parcial

Estado: investigación cortada por límite de turnos. Lo marcado "NO VERIFICADO" no se comprobó.

## Bundles copiados (analysis\role_bundles\)
- temp bf: `role:bf_temp` md5 045f5f180ff249e6cc36e1eec387cdce → `C:\Users\elpri\Downloads\BB_PC\analysis\role_bundles\045f5f180ff249e6cc36e1eec387cdce.bundle`; pack `packs-v2\c0714eb188346e48c5d20e90daf085c2`
- pájaro rojo: `role:bf_s28_bird` md5 1007e5cf6e7235e5c199137312405d53 → `...\1007e5cf6e7235e5c199137312405d53.bundle`; pack `packs-v2\ceff0b16aa5948cdf3c7dbfa626be53b`
- BF normal: `role:neo_normal` md5 47266d00b40e74291a0c3a5afa4e3e52 → `...\47266d00b40e74291a0c3a5afa4e3e52.bundle`; pack `packs-v2\79cd257ad75bb4cfc973afb79f9f0590`
- Rutas de packs: `C:\Users\elpri\AppData\LocalLow\DefaultCompany\BB_PC\BBPC.Content606\packs-v2\<key>` (no bajo BB_PC directo).
- Scripts de análisis (fuera del proyecto): `...\scratchpad\dumpt.py`, `bind.py`, `clips*.py`, `tree.py` (UnityPy, python -I).

## Pájaro rojo (bf_s28_bird)
- Prefabs en el bundle: SOLO `bf_play_ugoku`. `bfs` declara bf_play, bf_play_ugoku, bf_play_giant, bf_death; los otros tres no existen en el bundle.
  - `RecoveredDynamicRoles.cs:InstantiateRole` (~l.238-243) devuelve null si falta el prefab → fallback no verificado.
- Jerarquía (verificada en bundle y source.json):
  - `bf_play_ugoku` (raíz, pos 0, scale 1, controller `bf_play_ugoku`, estados: sonic_fly (default, loop, 3 s), JetAnim, New Animation).
  - hijo `bf_red` (pos 1.5,-1.085; scale -0.44,0.44,0.44; controller `bf_red`, con idle/up/down/left/right_success/fail).
  - nieto `bf_red` (SpriteRenderer, size 3.37×2.89 u, ppu 100, sortingOrder 3).
- Bindings: el animator de `bf_red` usa path crc32("bf_red") = 1958876278 (renderer y posición del nieto). Path "" (crc 0) = raíz para sonic_fly.
- sonic_fly (source.json): floats m_LocalPosition.x/y/z en path "" con 5 keys; y = 0, ±0.2 en t=0.75 y 2.25 (vuelo arriba/abajo); t=0 duplicado.
- Clips idle/up/etc.: solo sprite tracks y posición en up/right/left_success (x≈0.07 constante).
- Lo que sí parece distinto del original: el vuelo vive en el controller de la RAÍZ (no en el holder `_ugoku`). `RecoveredRolePresentation.cs:74-75` toma child 0 (= bf_red, el holder con idle) como dyn; la raíz pasa a "passive" y se reproduce por timers (`RecoveredRolePresentation.cs:38-40, 81`). Si el passive no se muestrea, sale estático. NO VERIFICADO en Player.
- "Sale grande": la escala efectiva del pájaro = 3.37 u × 0.44 × raíz. Si FitHeight (RecoveredRolePlayer.cs:40) o la escala del holder se pierden, sale más grande. NO VERIFICADO.

## temp bf (bf_temp)
- Prefab: solo `bf_play`. Raíz pos (1.283,-1.178), scale 0.38, controller bf_tempbf; hijo `bf_tempbf` renderer size 4.05×5.32, orden 3.
- Clips: idle, up/down/left/right_success y _fail. NO hay curvas de escala en ningún clip (bindings: attr0 = sprite, attr1 = posición en up_success/right_success). Por tanto "se agranda en bf click" no viene de una curva de escala del bundle.
- Sprites de click con tamaños de frame distintos (up_0 394×545, 383×541; right 375×535, 376×533; idle 405×532) y pivots distintos. Diferencia pequeña (~3%): no explica el agrandado por sí sola. Sospecha: el reset de escala de Play() (ver abajo) o un pivot/recorte de frame. NO VERIFICADO.

## BF normal (neo_normal) — referencia que se ve bien
- Raíz pos (1.477,-1.2), scale 0.4. Clips solo con sprite track (17 frames en dense), sin curvas de transform. Es el caso sencillo y correcto.

## Runtime (funciones concretas)
- `RecoveredDynamicRoles.cs:281` Initialize: captura posición/escala/rotación de TODOS los transforms de la subtree en ese momento.
- `RecoveredDynamicRoles.cs:289` Play(): repone esos valores capturados antes de muestrear. Cualquier escala aplicada después (FitHeight) se pierde en cada cambio de estado.
- `RecoveredRolePlayer.cs:40` FitHeight: `transform.localScale *= target/height` (solo raíz). Se pisa con el punto anterior.
- `RecoveredIdleReplay.cs` (completo): parche que reimpone la escala "ajustada" tras reset. Confirma el bug de fondo.
- `RecoveredDynamicRoles.cs:293-313` SpriteTrack/Sample: path "" = raíz; path con "/" usa transform.Find (multinivel OK). Curvas m_LocalScale/m_LocalPosition/m_LocalEulerAngles soportadas; rotation (`m_LocalRotation`) sí en runtime.
- Interpolación Hermite con slopes (Evaluate, l.~322); sin tangentes ajustadas, infiniteOut → constante.
- `RecoveredDynamicRoles.cs:254-266` Node(): escala/posición del source se aplican tal cual; AddComponent del animator después de hijos.

## Conversor (`tools\freeplay\StagePackWorker.cs`)
- l.142: `type==4&&(attribute==1||attribute==3||attribute==4)` → rotación (attr 2) se descarta sin aviso. No afecta a estos tres bundles (no tienen attr 2), pero sí a otros.
- Sprite paths: el conversor usa el path crc → nombre del último nivel en algunos casos (bf_red); NO VERIFICADO en todos los casos.
- No revisé el campo PPU/pivot de sprites contra el original (ppu 100 OK en los tres).

## Qué arreglar (por impacto)
1. `RecoveredSpriteAnimator.Play` (RecoveredDynamicRoles.cs:289): no restaurar escala/posición de la raíz ni de nodos con escala de rol externa; capturar la escala del rol aparte (o aplicar FitHeight como padre) y quitar el parche de `RecoveredIdleReplay.cs`.
2. `RecoveredRolePresentation.cs:74-82`: para `_ugoku`, el animator de la raíz (sonic_fly) debe ser el activo o sus curvas de raíz deben muestrearse siempre; verificar con un timer real en Player.log.
3. Fallback de prefabs ausentes (`bf_play`, `bf_play_giant`, `bf_death` del pájaro/temp): confirmar en Player.log qué prefab se usa; si es el BF por defecto, eso explica el tamaño.
4. `RecoveredRolePlayer.FitHeight` (l.40): medir altura con el rol ya en escala final y aplicar a la raíz de la skin, no multiplicar sobre escala acumulada.
5. `StagePackWorker.cs:142`: añadir attr 2 (rotación) y registrar en `result.json` las curvas descartadas.
6. Pivot/frame de sprites de temp bf (click): comparar rect/pivot con el original en Player (no verificado).
7. Dedup de keys con mismo time (sonic_fly t=0) en el conversor: revisar que no rompa Evaluate.
8. Pájaro "invisible" equipado: NO investigado.
