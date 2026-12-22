# Particulas crunch y bugs abiertos (22-dic)

Estado: codigo y assets hechos (commit 698cb13). SIN build ni capturas: el lock `bbpc_build.lockdir` siguio en manos de `legacy-port` durante toda la sesion (lo estaba usando; no se toco).

## 1. Texturas crunch (formatos 64/65)
- Causa: AssetStudio 0.16.47 parsea mal el Texture2D crunched de 2022.3 (`image_data` de 1 byte, `m_StreamData` null). El decoder estaba; nunca recibia datos.
- Arreglo: `FixCrunch()` en `tools/uipack/UiPackWorker.cs` (copia de trabajo y repo) repone `image_data` desde el `.resS` usando `m_StreamData` del typetree. Marca nueva `crunch.v1`.
- `Assets/BBPC/Runtime/RecoveredUiPacks.cs`: un pack persistente sin `crunch.v1` y con "Texture decode failed" en `result.json` se regenera (compilacion sin verificar).
- 16 packs de StreamingAssets reconvertidos. Pixeles identicos a UnityPy (diferencia 0 por canal) en grab2, sparkle, sparkle2, lightning_spritesheet_3x3 (bundle lightdialog20). No probada ninguna textura formato 64.
- Hallazgo extra: 5 packs (6c1d8e2f, 7e4a...92, 7e4a...93, b46fb1ed, b5b1c3b9) tenian texturas ETC2 de particulas (formato 47: glow, circle, etc.) distintas por completo de UnityPy; las nuevas coinciden y se sustituyeron.
- Avisos restantes en packs 7e4a...93/97 ("particle omitido Glow", indice fuera de limites) y en 92/96 (1 cada uno): no son de texturas; sin investigar.
- Pendiente: los `.meta` de los ficheros nuevos los genera Unity en la proxima build (commit aparte). Sin meta/commit todavia.
- Ojo: `tools/uipack/build_ui_worker.ps1` de la copia del REPO calcula mal la raiz (escribe en unity/BB_PC/unity/BB_PC). Compilar con `W\tools\uipack\build_ui_worker.ps1`.
- En `BBPC.Content606\ui-v1` hay carpetas `97500eb5....tmp` de conversiones antiguas; no se tocaron.

## 2. Bugs (revisados en codigo)
- a) Resultado por calidad: el port coincide con `GameStageViewModel::GetResultSummary` (0x2CF7FA0) y `ValidScoreResultCount` (0x2CF6CE4 tap, 0x2CFAA3C hold): en un hold, cabeza y checkpoints validos cuentan como perfect. Sin cambio. Detalle no replicado: el original corta el recorrido si un modelo registrado tiene hitResult None (p.ej. muerte a mitad de hold).
- b) Excepciones de RecoveredBannerDialog en vssim: posible arreglo posterior (effb948). SIN VERIFICAR.
- c) Ease del cursor: `SlidingRewardBarPresenter::Start` (0x28453F8, desensamblado): DOLocalMove a (292,50) y (-292,50), 1.67 s cada uno, Ease 1 = Linear, loops int.MaxValue; el prefab arranca en (-292,50). El port (RecoveredResult606.CursorX) ya es igual. Sin cambio.
- d) Sticker del maker: el arte se descarga y convierte (`BBPC.Content606\stickers\*-v1` con sticker.png) y `RecoveredBattleEmoji.Show` apaga el spinner al cargar; la captura del 18-dic fue durante la descarga. Sin cambio; falta captura con cache.

## Pruebas pendientes (una build, luego sin --rebuild)
1. `teamvs sim29`: destellos/rayos en la carga 3v3.
2. VsLoading o BeingSummoned: que las particulas sigan bien.
3. `vssim` (ver relics-1v1-20261214.md): sin excepciones de BannerDialog.
4. Trial (ver stickers-partida-20261218.md): arte del sticker visible.
Despues: copiar a `Builds\claude-latest` con el lock cogido.
