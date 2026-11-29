# UI config bundles white / black (android_ui_config_*_2026052919)

## 1. Origen de la URL (white vs black)
- El servidor manda el perfil con `user_skin: {url, md5}` (campo de ProfileModel 0x38, Ghidra lo etiqueta `UserSkin`, RemoteLocationModel 0x10 URLStr, 0x18 MD5).
- Cuenta principal (LogReal606.txt): `.../mtools/beatmusic/ui/android_ui_config_black_2026052919`, md5 6915dc5c0f35dd773b478cce1f78c83f.
- Cuenta nueva (analysis/prueba-cuenta-nueva/prueba/*.txt): `..._white_2026052919`, md5 05ad65c9de4b37b5aa7361662e3b5abb.
- El cliente NO elige: la decisión es del servidor (no encontrada en Ghidra ni en el cliente; antigüedad/AB test no verificados).
- Bases: CDN `http://cdn.makeawesomeapps.com/mtools/beatmusic/ui/`.

## 2. Descarga y verificación
- curl a `analysis/typetree_api/bundles/android_ui_config_{white,black}_2026052919.assetbundle` (white 2328312 B, black 1188790 B). MD5 coinciden con el perfil.
- Formato UnityFS 2022/5.x; el binario no se ejecuta.

## 3. Cliente (Ghidra, carpeta 1_GHIDRA_legible_Assembly-CSharp)
- `NMNH/Game/UserProfileManager.c:1284` LoadNoteConfig(model, ct): llamado desde `UserProfileManager._FetchUserProfileAsync_d__11.c:257` con `profile+0x38` (user_skin).
- `UserProfileManager.__c__DisplayClass33_0.c:18` (_b__0): `new RemoteBundleRequest(model, AssetPathCenter.GameUIConfigDirectory (+0xD0), "GameUIConfig", 0)`; `GetItem<GameUIConfig>("ui_config", ...)`.
- `..._b__2` (line 79) devuelve `model+0x10` (URLStr) como nombre del item.
- Consumidor del resultado: `PlayRoom/PlayRoomTime.c:148` ReSetUIConfig(GameUIConfig) (ruta PlayRoom; resto de pantallas por GameUIConfig.get_* en UserProfileManager.c:42).
- GameUIConfigDirectory (0xD0) valor no encontrado en Ghidra (se asigna en runtime).

## 4. Contenido (typetree, out/ui_config_white.txt / black.txt / ui_config_fields.txt)
Mismo esquema, distintos assets. Ambos: GameUIConfig `ui_config` + SceneConfig `scene_config` + NavigationBarButtonsContainer + 5 MutualExclusionButton (Image); white tiene NormalNavigationBar_W, black NormalNavigationBar.
- Sprites de HUD (SceneConfig):
  - white: numbers 0-9; hitResult c_sick/c_good/c_bad/c_shit; result SICK/GREAT/BAD/MISS; comboSprite c_combo; countDown s_ready/s_set/s_go; bfGfIcons bgjz/gfjz/bf01/gf01; light/dark bf_light/bf_dark; tipsIcon Prompt.
  - black: numbers num0-9; hitResult sick/good/bad/shit; result PERFECT/NICE/OK/MISS; comboSprite combo; countDown ready/set/go; bfGfIcons c_BF_off/c_GF_off/c_BF_on/c_GF_on; light c_BF_on, dark c_BF_dark; tipsIcon yd.
- GameUIConfig:
  - vsChangeTeamsButton: white ett / black team; vsFriendButton: Friends / friends.
  - mainProgressTex/B: bf01/bfh (white) vs jindu/jindu02 (black).
  - matchAudio: SE_Match vs SE_Match_N.
  - loading: pic4.0 vs pic.
  - bfClickSound: *_Short_W vs *_Short; gfClickSound: Down_W.. vs Down..
  - battlePassIcon: iccon vs blue; storyCompleteIcon: weekClear vs week-clear.
  - defaultBfIcon/defaultBossIcon: DefaultPlayerHeadIcon/DefaultRivalHeadIcon vs c_BF_on/battleicon02.
- Sprites exclusivos: white tiene bf0/bf1/bf_light/bf_dark/c_bad/c_good...; black tiene bad_bg, great_bg, good, go, combo, c_GF_on...

## 5. Diferencias visuales (resumen)
Estilo de iconos de HUD: white = set "pixel/bf-gf" (bf01, c_*, num-less), black = set "c_*_on/off" + num0-9 + textos PERFECT/NICE/OK. Cambian también botones de navegación (_W), barra de progreso, iconos de Battle Pass/Story y audios de clic.

## Pendiente
- Confirmar qué pantallas toman cada sprite (solo PlayRoomTime.c revisado).
- Decisión de servidor white/black no determinada (falta más muestras de cuentas).
