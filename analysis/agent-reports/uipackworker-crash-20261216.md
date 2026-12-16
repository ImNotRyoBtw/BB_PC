# UiPackWorker 0xC0000005 en lightdialog11 (16-dic-2026)

Causa: `PartTexture` (texturas de ParticleSystem) llamaba a `ConvertToStream` en Texture2D ETC2_RGBA8 cuyo `image_data` AssetStudio 0.16.47 deja truncado (1 B; los datos estan en `.resS` via `m_StreamData`, que el parser de AssetStudio no lee, es null). `Texture2DDecoderNative.DecodeETC2A8` lee fuera de rango -> AccessViolation (no capturable, el proceso muere). Texturas: glow, circle, ring, glow6, healing, lightning_spritesheet_3x3 (particulas lizi/zhuan/XianTiao/Heal/NovaCircle...). Reproduce solo con las 4 raices del bundle (con 0 raices o 1 raiz de BattleBFTeamEditDialog va distinto: ver abajo); lightdialog31 tambien caia (2 raices).

Arreglo (tools\uipack\UiPackWorker.cs, `StreamEtc2` + guarda en `PartTexture`): si ETC2_RGBA8 y datos truncados, se lee `m_StreamData` del typetree crudo (`Data(t)`), se toma mip0 del `.resS` (reader por nombre de archivo) y se decodifica con el `EtcDec` gestionado ya existente; si no se puede, `InvalidDataException` (WARN "Texture decode failed", el pack sigue). Exe recompilado: Assets\StreamingAssets\Recovered606\UiConverter\UiPackWorker.exe.
Verificado: PNG recuperado == UnityPy bit a bit (glow, healing; diferencia 0.0).

Pruebas por consola (59 bundles de Addressables\Android con sus raices reales del index.json, exe viejo vs nuevo):
- Viejo: 2 fallos (lightdialog11, lightdialog31, 0xC0000005). Nuevo: 59/59 exit 0.
- Hashes: en los otros 57 bundles solo cambian/aparecen archivos `ptextures/*.png` (texturas de particulas antes ausentes con WARN); pack.json/anim.json/Sprites/etc. identicos.
- Pack nuevo de lightdialog11: las 4 escenas (BattleBFTeamEditDialog...) identicas al pack previo (JSON de escenas igual).
Juego: tras borrar el pack ui-v1\52ed5bcd..., `aa BattleBFTeamEditDialog` convierte el bundle completo en el juego y construye ("aa OK"), pack recreado con las 4 escenas. Edit Team real (boton del panel VS) se ve igual antes/despues (capturas 20261216_011258_1 y _011502_1; usa UiPacks propio, no depende de este pack).
Pendiente: el reintento "solo con el prefab pedido" de RecoveredAddressables.cs ya no hace falta (dejado como red de seguridad). Restos: ui-v1\52ed...8840.tmp, 73e4...14136.tmp, 85a3...7116.tmp son carpetas tmp huerfanas de crashes antiguos (no borradas). Las particulas con textura recuperada no se han mirado en pantalla (el runtime las usa si las pinta).
