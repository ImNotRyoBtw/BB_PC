# Ruleta de eventos, Summon, godentry y decoraciones de rol (23-dic-2026)

Nada declarado como aprobado: falta que el usuario lo vea en el Player. Todas las pruebas son simuladas o de solo lectura; ningún POST que cambie estado.

## 1. Ruleta tipo 1/3: centro y filtro gris

**Qué hay en el original**
- El recuadro crema con el "?" es el estado sin celda elegida: `RefreshData` (0x2689930) llama a `SetHaloPos(-1)` y este a `InitShowReward` (0x2689F38). No faltaba nada ahí.
- Al elegir una celda de rol, `ShowRewardByModel` (0x268A054) pinta el rol vivo: `RoleDecorContainer` → `RoleDisplayCamera` (ortográfica, 2,0) → `RenderTexture` 318x328 → `RawImage` `PreviewImage/RoleDisplay`. Las vistas 2 y 5 del `RewardDisplay` "Roulette" son null.
- Filtro gris: `S8HolidayDrawButton.SetFinished` (0x2941F2C) → `SetGrayOn` (0x2942150); lo quitan `ClearState` (0x2941DB8) y `OnDisable` (0x2941D70). Es `BlackAndWhite.OnRenderImage` (0x26BC98C) con `PostEffect/BlackWhite`: gris (0,2125 / 0,7154 / 0,0721) dentro de `GrayEffectRect`, sin tocar `GrayEffectIngoreRect`.

**Qué se ha portado**
- `RecoveredHolidayEvent.cs`: rol animado del centro (`ShowCenterRole`) con cámara, textura, escala y altura máxima leídas del pack; filtro gris (`RefreshGray`), que se apaga al salir de la página.
- `BBPCBlackWhiteRect.shader`: misma fórmula. Diferencia: el original es un efecto de cámara; aquí es una capa entre el diálogo y los avisos.
- `RecoveredDynamicRoles.cs`: si quien preparaba un rol lo cancelaba (al girar la ruleta), el que esperaba recibía "Role preparation failed" y el centro quedaba vacío. Ahora lo retoma.
- Driver: `holidaycell N` elige una celda sin tirar.

**Visto:** centro con dos roles distintos, y celdas en gris con las 10 ganadas y el artículo repetible en color. El "invalid text!" del título viene del servidor.

**Sin portar:** premio de tipo 5 (decoración) en el centro.

El gris se apaga al pasar a Tasks (visto).

## 2. Menús frente a las capturas 6.1

| Menú | Diferencia | Evidencia | Estado |
|---|---|---|---|
| Summon | Premios pequeños y diálogo 20 px más bajo | `rewardDisplayPrefab` = `SummonIntroductionDialogReward`, 123,85x93 con icono 66,3 / 58; el port usaba `TrialRewardSmall` (32 de alto) | Corregido: mismas medidas y posiciones que la captura |
| Summon | Use x3 y Use x10 en color sin reliquias suficientes | `SummonIntroductionDialogBase.<Refresh>b__21_0` (0x2B85468): `notEnoughRelicSprite` = `button03` y botón desactivado | Corregido |
| Summon | "Slay God" en una línea; en el móvil, en dos | Mismo prefab, texto y tamaño; el ajuste automático queda justo en el límite del hueco (150) | Sin tocar: depende de la resolución |

## 3. `EntryEffects/godentry`: malla propia g1/g2

- El conversor (`tools/freeplay/EntryEffectWorker.cs`, las dos copias iguales) exporta ahora `meshData` (vértices, submallas, normales, uv, colores) cuando el MeshFilter usa una malla del propio bundle. En godentry son g1 (22 vértices) y g2 (20), en 8 nodos.
- `RecoveredEntryEffectPlayer.OwnMesh` la reconstruye.
- Sus materiales usan `Particles/Standard Unlit`, que no entra en la build (ningún material del proyecto lo referencia) y caían al material por defecto. Nuevo `Assets/BBPC/Resources/Shaders/BBPCParticlesStandardUnlit.shader`.
- Visto en la prueba 20261223_153130 (6 y 7): anillo, plumas y los rayos de luz empezando a salir. No visto: el efecto entero a plena intensidad ni dentro de una partida.
