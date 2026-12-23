# Particulas crunch y bugs abiertos (22-dic)

Estado: codigo en 698cb13 y commit posterior; build hecha y copiada a `Builds\claude-latest` (22-dic ~18:30). Nada dado por aprobado.

## 1. Texturas crunch (formatos 64/65)
- Causa: AssetStudio 0.16.47 parsea mal el Texture2D crunched de 2022.3 (`image_data` de 1 byte, `m_StreamData` null). El decoder estaba; nunca recibia datos.
- Arreglo: `FixCrunch()` en `tools/uipack/UiPackWorker.cs` (copia de trabajo y repo) repone `image_data` desde el `.resS` usando `m_StreamData` del typetree. Marca nueva `crunch.v1`.
- `Assets/BBPC/Runtime/RecoveredUiPacks.cs`: un pack persistente sin `crunch.v1` y con "Texture decode failed" en `result.json` se regenera (compilado; la regeneracion de un pack persistente no se ha probado).
- 16 packs de StreamingAssets reconvertidos. Pixeles identicos a UnityPy (diferencia 0 por canal) en grab2, sparkle, sparkle2, lightning_spritesheet_3x3 (bundle lightdialog20). En los bundles de `aa_android` revisados (se saltaron los de mas de 60 MB) las 729 texturas crunch son todas 65; no habia ninguna 64 que probar.
- Hallazgo extra: 5 packs (6c1d8e2f, 7e4a...92, 7e4a...93, b46fb1ed, b5b1c3b9) tenian texturas ETC2 de particulas (formato 47: glow, circle, etc.) distintas por completo de UnityPy; las nuevas coinciden y se sustituyeron.
- Avisos restantes en packs 7e4a...93/97 ("particle omitido Glow", indice fuera de limites) y en 92/96 (1 cada uno): no son de texturas; sin investigar.
- Ojo: `tools/uipack/build_ui_worker.ps1` de la copia del REPO calcula mal la raiz (escribe en unity/BB_PC/unity/BB_PC). Compilar con `W\tools\uipack\build_ui_worker.ps1`.
- En `BBPC.Content606\ui-v1` hay carpetas `97500eb5....tmp` de conversiones antiguas; no se tocaron.

## 2. Bugs
- a) Corregido (`RecoveredStageSession.Summary`): el original (`GameStageViewModel::GetResultSummary` 0x2CF7FA0) recorre solo los modelos registrados, en orden de registro, y corta en el primero sin resultado (`cmp w8,#1; b.eq` en 0x2CF80B4; p.ej. hold sujeto al morir). El reparto perfect/great/good/miss ya era igual (0x2CF6CE4, 0x2CFAA3C). Probado el resultado normal (vssim: 100% SICK); NO probada la muerte a mitad de hold.
- b) SIN VERIFICAR: 0 excepciones en Player.log en vssim y en Home con popups forzados. `BannerDialog` en si no llego a abrirse (quedo en cola tras el popup EX tematico; el driver bloquea ese LaterButton por su regla anti-compras). Sin cambio.
- c) Sin cambio: `SlidingRewardBarPresenter::Start` 0x28453F8 = DOLocalMove +-292, 1.67 s, `SetEase` (0x3157458) con `Ease.Linear`=1, en bucle; el port ya lo hace.
- d) Sin cambio: con el sticker en cache se ve el arte sin spinner (`20261222_181821_1.jpg`).

## Capturas (`_mcp_data\shots`)
- `20261222_180939_1.jpg`: BeingSummoned con destellos (regresion ok a la vista).
- `20261222_181516_3.jpg`: carga 3v3 S29 con 6 jugadores y brillo tras los iconos de rango. NO se distinguen destellos/rayos.
- `20261222_183053_2.jpg`: resultado VS, 100% SICK, barra de diamantes.

## Carga 3v3: que se ve y por que
- Los destellos visibles en esa pantalla no salen del pack reconvertido sino de `StreamingAssets/Recovered606/RankEffects` (`ApplyRankEffect`, equivalente de UIParticle), que ya tenia grab2, sparkle, sparkle2 y lightning. Los sistemas del pack quedan detras (orden 0 bajo Canvas `Rank` orden 23): son duplicados tapados.
- Rayos: `ShanDian` cuelga de `Partical/TeXiao` (GodImage, rango >= 800); la sala simulada (`Sim/teamvs_room_1040.json`) es toda de rango 700, asi que esta simulacion no puede mostrarlos.
- `shader sin mapear: ?` (shaderPid 10770) es `UI/Default` (comprobado en unity_builtin_extra); la mezcla alfa que aplica `RecoveredStageParticles` coincide, el aviso es ruido. En cambio `RecoveredParticleBuilder` pinta esos mismos materiales en aditivo (decision previa, linea ~155): posible divergencia, sin tocar.
- Regeneracion de packs persistentes: `ui-v1\97500eb5...` y `5d6a7e2b...` aun no tienen `crunch.v1`; no probada.

## Parte 2 (22-dic noche)

Commits: f0af9de, fa9a443, 7a34223, 13debf8, dfb3cc8, 6ec63e3, f48987c. Build de f48987c copiada a `Builds\claude-latest`. Nada dado por aprobado.

### 1. Mezcla de particulas (typetree: unity_builtin_extra, bundle unitybuiltinshaders y bundles aa_android; external FileID 2 de sharedassets3 = `Resources/unity_builtin_extra`)
| Shader (PathID) | Mezcla real | Materiales | Keywords / queue | Antes en el port |
|---|---|---|---|---|
| UI/Default (10770, 5128772788652239957) | One OneMinusSrcAlpha, rgb*=a (ignora _SrcBlend/_DstBlend/_TintColor) | grab2, sparkle2, circle, cloud_2x2_soft, lightray3, sparkle_ADD, glow6_ADD(_ForUI), levelup3, lightning, UIDefault | ninguna / -1 | RankEffects: aditivo (mal); packs: alfa (bien) |
| Mobile/Particles/Additive (-7507344123457173615) | SrcAlpha One | glow1, glow1 1, lightning, shui | ninguna / -1 | alfa (mal) |
| Particles/Standard Unlit (-3801517640135355048) | la del material: magic_orb3 y ring_ADD 5/1; healing_AB 5/10 | esos 3 | _ALPHABLEND_ON _FADING_ON / 3000 | alfa (mal en los 5/1) |
| Mobile/Particles/Extension/Additive Multiply (-5520382340163187056) | SrcAlpha One; GLSL: tex*vertex*_Color | guangquan_251 (_Color 1, .91, .35) | ninguna / -1 | alfa sin tinte (mal) |
| Mobile/Particles/Alpha Blended (4286312126772125146) | SrcAlpha OneMinusSrcAlpha | circle, glow02 1, sekuai, glow1_ADD0904 1 | ninguna / -1 | alfa (bien) |
| Sprites/Default (4406650972873471458, 10753) | One OneMinusSrcAlpha | trans | ninguna / -1 | alfa |
- Arreglo solo en runtime (`RecoveredParticleBuilder.MakeMaterial`, `RecoveredStageParticles.MakeMaterial`/`BuiltinShaderName`): no hay que regenerar packs.
- Sin tocar: `UltraMTentacles/UnlitTransparent` (Ember, Mist) sigue "sin mapear" (alfa).

### 2. Regeneracion de packs
- `RecoveredUiPacks.Stale/Publish`: ya no se borra el pack viejo; se convierte aparte y se sustituye solo si sale bien. Igual en `RecoveredAddressables` y `RecoveredSeasonHotfixLoader`.
- La primera tanda se regeneraba por `ptex.v1` (no llegaba a la rama crunch); repetida con `ptex.v1` en las copias, la unica causa es `crunch.v1` + "Texture decode failed": mismo resultado y ya sin `.tmp`.
- Probado en el Player con 3 COPIAS de un pack (paso `uipackensure`): bundle ausente (404) y corrupto: pack viejo intacto (hash); bueno: sustituido y con `crunch.v1`. Las copias se borraron. No probadas las rutas de Addressables y hotfix.
- El caso corrupto dejaba un `.tmp`; arreglado (f48987c) y comprobado.

### 3. Rayos 3v3
- `BBPC_FORCE_RANK` (solo Development Build) aplicado en `RecoveredTeamVsMatch.Refresh`. Player.log: 6 celdas con `build god/- sistemas=7 escala=150` a rango 800.
- Capturado en una pasada posterior (`20261222_204944_1.jpg`, ~11 s tras Random; las anteriores dispararon pronto): 6 celdas con icono God 800+. Los RAYOS no se distinguen en esa foto fija. El icono de rango queda encima del nombre; no comparado con el original.

### 4. Dialogos (rango forzado 800, `_mcp_data\shots`)
- `20261222_203528_1` MasterChange y `_5` RankChange: icono con destellos.
- `20261222_204241_2` RecordDialog: icono God con brillo y destellos. `_3` SeasonDialog: iconos God 500 con destellos tenues.
- No comparados con fotos del original.
- Visto: el popup "Winter Celebration" se abre en la pestana VS y queda POR ENCIMA de RecordDialog y SeasonDialog (`20261222_203528_3/4`). Sin investigar.

### 5 y extras
- `tools/uipack/build_ui_worker.ps1` detecta la raiz (misma copia en el repo y en `BB_PC\tools\uipack`); ejecutado desde el repo: compila y escribe en `Assets\...\UiConverter` (binarios restaurados despues).
- Pedidos del coordinador (dfb3cc8): el banner espera tambien a `RecoveredVsMatch/VsMatching`; `OptionalField` en los DTO de `RecoveredTrial`. Compilados, sin prueba especifica.
- PlayerPrefs `__VS_*` guardados antes de las pruebas y restaurados (el rango forzado los ensuciaba).
