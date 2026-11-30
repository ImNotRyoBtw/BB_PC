# Panel VS: rango (RankBar) y equipo de 3 roles (idle) + Edit Team

Fuentes: typetree `analysis/typetree_api/out/base_seasonpanel.txt` (líneas 10-20, 118-170, 686-697);
Ghidra `TODO_ordenado/.../1_GHIDRA_legible_Assembly-CSharp` (_global/RankBar.c, RankIconHelper.c,
RankImageComponent.c, VSTeamRolesManager.c, VSNormalPanel*.c, NMNH/Game/UserProfileManager*.c);
`analysis/uploads-1128/notas/logs_y_notas/*POST_equip_*.json`; `analysis/uploads-1128/frida/RESUMEN_FRIDA.md`;
`unity/BB_PC/analysis/agent-reports/season-response-schema.txt`; port `Assets/BBPC/Runtime/RecoveredRolePost.cs`, `RecoveredReadContracts.cs`, `RecoveredSeason.cs`, `RecoveredSkinPreview.cs`, `RecoveredNavigation.cs`.

## 1. GameObjects destino (NormalPanel de VSNormalPanel, Canvas sorting 8)
- `VersusPanel(Clone)/MainVersusCanvas/NormalPanel` (VSNormalPanel) con campos: rankBar, nameBoxComponent, roleQueue, editorButtons (PersonalEditorButtons), battleButton, etc.
- `NormalPanel/UserInfo` (RectTransform pos (0,850), 100x100, anchor 0.5/0):
  - `NameBoxComponent` (pos (0,-350), 440x105): nameText, rankingText, guild parent (hidden), friend/emoji.
  - `RankBar` (RankBar; anchor 0,1 → 1,1; pos y -345; alto 150): hijos `BgImage`, `Rank` (RankImageComponent + RankEffectController + MasterSlider), `StarsByRank` (5 StarLight0..4 con Animator StarsChange), `StarsByNumber`, `ComeSoonText` (inactivo), `NumberText`, `RewardButton`, `BonusSlider`, `MasterSlider`, `DefendCardPresenter`, `StarBoosterPresenter`.
- `NormalPanel/RoleQueue` (RoleQueue, centro 0,0): transforms Single / Couple(CoupleLeft, CoupleRight) / Triple(TripleLeft, TripleMiddle, TripleRight), más `ShowEmoticonComponent`. Los 3 roles se colocan en TripleLeft (-330,150), TripleMiddle (-220,40), TripleRight (-100,150), con scale 145 y SortingGroup orden 4/5/3.
- `NormalPanel/PersonalEditorButtons` (PersonalEditorButtons): `EditEmojiButton` (pos -90,-96.5), `TeamButton` (pos -120,-270.5; 200x147; Image sprite "team"; Text "Edit Team"; key de texto no visible en typetree), `EntryEffectButton`.

## 2. Rango -> sprite/texto (RankBar)
- Dato: `Season.record.rank_info` (VSRankModel: Rank 0x10, Level 0x14, Star 0x18, CurrentHeart, MaxHeart, BonusPoint, RankNum, UpdateTs). Port: `RecoveredSeason.cs:34` ya lee `record.rank_info.rank` a `player_rank`.
- `RankBar.RefreshCurrentRankUI(curRank, level, stars, bonus)` -> `RefreshMaxRankImage(curRank, level)` + `GetMaxStars(curRank, level)` + bucle de StarLight -> `RefreshCurrentStars`.
- `RefreshMaxRankImage`: `RankEffectController.TryActivityEffect(curRank)` (effects platinum/diamond/master/legend) y `RankIconHelper.GetRankSpriteByRl(rank, level)` -> `RankImageComponent.SetSprite`.
- `RankIconHelper.GetRankSpriteByRl` (0x… ver _global/RankIconHelper.c:136): rango codificado en centenas (100 bronce,200 plata,300 oro,400 y superiores...); carga desde Resources `RankIcon/1-3` (y variantes), con el sufijo de nivel. Detalle exacto del nombre de sprite NO verificado línea a línea.
- Texto: `numberText` (estrellas) y `RankImageComponent.numText`/`beatGodObj` (Master/God). Master: `MasterSlider` con `InitMasterSlider(selfRank, starts)`.
- `VSRankModel.GetRank` (VersusBattle/VSRankModel.c:136) normaliza Rank a enum Ranks (100/200/300/400, else -1).
- Sin bundle: sprites en `analysis/typetree_api/out/sprites_base/sprites.json` (no revisado a fondo para RankIcon).

## 3. Los 3 roles en idle
- `VSNormalPanel.RefreshTeamRolesAsync` -> `VSTeamRolesManager.RefreshSelectedPrefabsAsync` -> `LoadPlayerSelectedBFPrefabsAsync` / `LoadBFRolesPrefabsAsync` / `LoadRolesFirstPrefabAsync` (prefabs de rol del bundle), `GetSelectedPrefabs()`, `GetSelectedRoles()`, `GetSelectedRids()`, `GetSelectedExLevels()`, `GetSelectedDecors()`.
- Los prefabs se instancian dentro de RoleQueue Single/Couple/Triple según el número de equipados (1/2/3). Idle = animator de rol en estado idle (mismo patrón que BoyAnimator/GirlAnimator, ver `RecoveredSkinPreview.cs`).
- Fallback: si no hay equipo (`selectedRoles` vacío / `__DEFAULT_BF__`), usa `OwnRolesManager` (VSTeamRolesManager.c ~línea 90).

## 4. De dónde salen los 3 roles
- `VSTeamRolesManager.InitSelectedRoles` / `CheckUserProfile` / `UpdateSelectedBF` leen `UserProfileManager` (singleton) -> campo `battle_bfs` (array `RecoveredServerRole[]`, port `RecoveredReadContracts.cs:18`) del perfil (`/beatmusic/user/profile/v2`, `FetchUserProfileAsync`). Inferencia: el perfil trae `battle_bfs` con los 3 elegidos; `UpdateUserProfile` copia `selectedRoles` de vuelta.
- Evidencia real: `battle_bfs` aparece 1 vez en LogReal606.txt (no se vio el cuerpo en el grep corto); no verificado el contenido.

## 5. Edit Team y endpoints
- Botón `TeamButton` -> `VSNormalPanel`/`PersonalEditorButtons.TeamVS` -> `VSTeamRolesManager.PrepareChangeSelectedRoles` -> `BattleBFTeamEditDialog` (Prefab `Assets/Prefabs/MainRoom/BattleTeam/BattleBFTeamEditDialog.prefab`; ruta en `DialogParent/BattleBFTeamEditDialog(Clone)`: MainEditPanel/BgPanel/IconScroll/Container/TeamTripleCell(Clone)/LayoutGroup/TeamIconButton1..3, ShowBFQueue/SelectButton/ListButtons, CloseButton; 31 métodos en `Pages/MainRoom/BattleBFTeamEditDialog.c`).
- Guardar equipo VS: `UserProfileManager.UpdateVSBattleBFsAsync(RoleModel[])` -> body `"battle_bfs"` (UserProfileManager._UpdateVSBattleBFsAsync_d__24.c:164). Ruta HTTP no leída en el decompilado corto (revisar `_d__24.c` líneas 150-170).
- Equip BF/GF/Revive (otro flujo, mismo dialog de Roles): `POST /beatmusic/role/config`, body `{"client_id":"<32hex>","mflag":N,"bf":{"rid":"...","decors":{}}}` (mflag BF=1, GF=2, Revive=4). Capturas reales: `20261107_234347_POST_equip_bf.json`, `_234511_POST_equip_gf.json` (200, `{"status":1,"data":{"result":0}}`), `_235459_POST_equip_revive.json` (200 pero `err_code 7 "Invalid request from client"`). Las peticiones no guardan body en el JSON de captura; el body GF/Revive es INFERIDO (RecoveredRolePost.cs:24).
- Ghidra: `UserProfileManager.UpdateBFAsync` (keys client_id, mflag, bf), `UpdateGFAsync`, `UpdateReviveAsync`, `UpdateCacheRolesAsync` (keys bf, gf, revive), `ChangeRoleConfigInfoAsync` (route `/beatmusic/role/config`).
- Otros: `POST /beatmusic/role/action` `{"action":1,"state":0|1|2,"ids":[rid]}` (pin/hide, ya en port `RecoveredReadContracts.cs:142`).

## 6. Qué del port se reutiliza
- Rango: `RecoveredSeason.cs:34` (player_rank) ya existe; falta pintar RankBar. RecoveredNavigation.cs:40 marca RankBar/NameBoxComponent como "requiresModel" -> se ocultan en el clon de escena; hay que cambiar eso para mostrarlos.
- Roles idle: `RecoveredSkinPreview.Show(key,bundle,prefabName,target,...)` (idle, Tap, GF/BF) reutilizable para el RoleQueue; `RecoveredRoleAssets.Instantiate(md5,name,parent)` (zona de la otra sesión: solo uso).
- Equipo: `RecoveredRolePost.cs` (RecoveredBfOperation, mflag BF validado; GF/Revive inferidos); `RecoveredReadContracts.cs` `battle_bfs`, `RoleConfig`; `RecoveredSkinsScreen.cs` (lista de roles, estado/pin).
- Falta: ninguna pantalla de Edit Team del VS en el port (BattleBFTeamEditDialog); ningún POST de `battle_bfs` (UpdateVSBattleBFsAsync) en el port.

## Pendientes / no verificado
- Nombres exactos de sprites RankIcon y el mapeo nivel->sprite (leer `_global/RankIconHelper.c` 136-209 con Ghidra completo).
- Ruta HTTP y body de `UpdateVSBattleBFsAsync` (no leído).
- Contenido real de `battle_bfs` en la cuenta de prueba.

## Implementado (RankBar + RoleQueue, solo mostrar)
- `Assets/BBPC/Runtime/RecoveredVsHome.cs` (nuevo, enganchado desde `RecoveredSeasonPanel.Initialize/SetOpen`). `RecoveredNavigation.cs`: `.RankBar` ya no esta en requiresModel (el componente lo oculta hasta tener Season). NameBox: ya lo rellena `RecoveredFrontend.ApplyProfileName` (screen_name del perfil); se mantiene en requiresModel.
- `RecoveredSeason.cs`: parsea `record.rank_info` (rank/level/star/bonus_point), `max_rank_info` y `rank_rewards` -> `GetMaxStars(rank, level)` (RankHelper.Init: dict[rank][level] = rank_info.star).
- RankIconHelper.GetRankSpriteByRl: id 100..500 -> "1".."5", 550 -> "6", 600/700/800 -> "7"/"8"/"9"; `"-"+level` salvo 600/700/800 o level 0. Sprites `Resources/Recovered606/Sprites/RankIcon_<nombre>.png` (25 sprites 500x500 de resources.assets, rellenados a m_Rect con textureRectOffset; verificado byte a byte contra resources.assets_1403).
- RefreshCurrentStars/SetUIDisplayForState: rank<600 -> StarBg_i si i<max, StarLight_i si i<star, StarsByRank on / StarsByNumber off; >=600 -> NumberText=star. BonusSlider.value=bonus_point. Image del icono solo si rank<800; GodImage si >=800. Sin sprite -> se oculta.
- RoleQueue: battle_bfs del perfil persistido; vacio -> BF equipado; "__DEFAULT_BF__" -> BF_Default (bundle Dunk 62dffd...). Grupo Single/Couple/Triple segun cuenta; [0]=centro (SortingGroup 5), luego izquierda (4) y derecha (3) como los slots originales (escala 145 heredada del slot). Idle relanzado cada 0.5 s (BoyAnimator.PlayIdleIfNeed). Carga con Resources.LoadAsync + 1 actor por frame, rueda RecoveredClaimLoading.
- No portado / sin verificar: skins de pago (no hay prefab reconstruido: se omiten con aviso `[BBPC.VsHome]`); MasterSlider (InitMasterSlider, rank>=600); corazones/escudos/StarBooster/DefendCard (ocultos, la respuesta no trae datos); efectos de particulas del rango; asignacion de indices [1],[2] a izquierda/derecha inferida de los ordenes de SortingGroup (AddAnimators truncado en el decompilado).

## Guardar equipo VS (resuelto)
- Ruta: `POST https://api.makeawesomeapps.com/beatmusic/role/config?<CommonQuery>` (UserProfileManager.UpdateVSBattleBFsAsync -> ChangeRoleConfigInfoAsync, "/beatmusic/role/config", _d__24.c / _d__27.c).
- Body (Ghidra _d__24.c:150-170): `{"client_id":"<Guid N>","mflag":8,"battle_bfs":[<info|null>,<info|null>,<info|null>]}` (+ `"token"` solo si hay token de sala). mflag 8 = MFlag.Battle_BFs. Loop de 3 slots; rol null -> null.
- `<info>` = RoleModel.ConvertBFToPostInfo (RoleModel.c:896): `{"rid":..,"decors":{<DecorLocation>:{"type":N,"did":..}},"ex_level":N (solo si tiene)}`. El port envia `decors:{}` (sin modelo de decor).
- Evidencia real: LogReal606/HTTP_BB/LogF solo traen la LECTURA del perfil con `battle_bfs:[{rid:"bf_revbf",...,decor_info},null,null]` (3 slots, objetos/null). NO hay ningun POST mflag 8 capturado; body inferido del decompilado.
- Original guarda en `BattleBFTeamEditDialog.Close` si `VSTeamRolesManager.NeedUpdate` (preview != seleccionado), no en cada celda.

## Skins no default en RoleQueue
- El port solo puede dibujar el BF por defecto (bundle Dunk 62dffd.., prefab BF_Default via RecoveredSkinPreview/Resources). RecoveredSkinsScreen tambien: skins no default = portada estatica. Falta: descargar `animation.url/md5` del rol (role/own), convertirlo con StagePackWorker/RecoveredDynamicRoles a prefab y exponer una API para instanciar un rol por rid; eso vive en RecoveredDynamicRoles/RecoveredRoleAssets/StagePackWorker (zona de la otra sesion). Sin eso VsHome omite el rol con [BBPC.VsHome].

## Edit Team (BattleBFTeamEditDialog)
- Prefab en `lightdialog11_assets_all_52ed5bcd...bundle` (APK aa/Android). Convertido con UiPackWorker (roots BattleBFTeamEditDialog + TeamTripleCell) a `Assets/StreamingAssets/Recovered606/UiPacks/8cc8a349726c0202456795e8d1797a6f/` (md5 del bundle).
- `Assets/BBPC/Runtime/RecoveredBattleTeamDialog.cs`; `RecoveredVsHome` engancha TeamButton; `RecoveredBattleTeamOperation` (RecoveredRolePost.cs) + `RecoveredServiceClient.ChangeBattleTeam`.

## Edit Team: layout exportado y POST con decors (2026-11-29)
- UiPackWorker (tools/uipack, copia en W y en el repo) ahora exporta HorizontalLayoutGroup/VerticalLayoutGroup/GridLayoutGroup (layout), ContentSizeFitter (fit), LayoutElement, ScrollRect (content/viewport como "t<pathid>"), Slider y CanvasScaler en el formato de RecoveredUiData. Pack 8cc8a349... reconvertido (6 layouts, 2 scroll, 3 scaler; content/viewport resueltos). RecoveredUiBuilder: guardas para fit/scroll nulos.
- Resultado: el dialogo abre en el Player (shot: fondo morado, personaje, barra, 3 pestanas, celda del BF, scroll). Sin Exception.
- POST battle_bfs: decors = por cada location de decor_info del rol con `decor` equipado (RoleDecorModel type 1 -> {"type":1,"did"}, 2 -> {"type":2,"rid"}), tomado del battle_bfs del perfil con el mismo rid o del rol propio (RoleModel.c:896). Contrato nuevo RecoveredRoleDecorEquip. La cuenta de prueba no tiene decors -> `{}`. Forma de `decor` en el servidor no capturada: inferida del dump (RoleLocationDecorInfo."decor"). No se envio el POST real.

## Edit Team: filtro, ayuda "?", celdas y escala del rol VS (2026-11-29)
- Filtro/orden (ShowBFQueue/SortButton): Ghidra `BattleBFTeamEditDialog.<Start>b__6` = `OwnRolesHelper.RarityOrder = (RarityOrder+1)%4`, texto `RarityOrderText` (0 order_by_default "Default", 1..3 por rareza / tiempo / all) y recarga la lista. Es el mismo estatico que Skins: ahora `RecoveredSkinsScreen.RarityOrder` (static) compartido; la lista del equipo aplica la logica de `GetOwnBfs/DealTopRoleState` (modo 3 incluye ocultos). Probado: el texto cicla en el Player. El "All" de la captura original = modo 3 persistido desde Skins.
- Skins ya tiene SortButton, Pin y Hide (`RecoveredSkinsScreen.BindArrange`, POST role/action via `ArrangeRole`; no se enviaron POST en pruebas). Reglas del usuario: Default BF no muestra Pin/Hide (cubierto: `arrangeable = !entry.Default`); pineada y en uso: solo "Pinned" (al pulsar despinea); con "Elegir" activo: "Pin" y a la derecha "Hide". El port muestra Pin+Hide con texto PINNED/HIDDEN segun estado (toggle) en TODA skin no default, no solo con Elegir: pendiente de contrastar con `StateSetButtons.Refresh` 0x28B731C / `CustomBfPanel.RefreshSetButton` (no verificado a fondo aqui).
- "?" (IntroduceButton) -> `DialogTool.CreateQueueDescriptionDialog`; prefab `QueueDescriptionDialog` en lightdialog12 (md5 bc812186...), convertido con UiPackWorker a `StreamingAssets/Recovered606/UiPacks/bc8121867d8c438e9e68f6a2b4922cce` (root QueueDescriptionDialog). Texto = battle_team_explain (+ _a + " " + _b). Los 3 BFIcon (RawImage sin textura en el prefab) se rellenan con el icono del BF por defecto. No portado: auto-mostrar la primera vez (`needPushDescriptionDialog`).
- Celda default: BfNameText = bf_initial_role, DefaultText solo para modelo nulo (sin solape). Slot 2/3 vacio: "En uso" cuando el modelo nulo ya esta en un slot vacio.
- TeamButton ("Edit Team"): no hay codigo en Ghidra que ponga cabezas (teamButtonIcon sin uso en PersonalEditorButtons); las tres cabezas son parte del sprite `team` del prefab, ya iguales en el port.
- RoleQueue: la escala 145 de los slots se respeta; el actor salia ~10% mas pequeno que en la captura original -> `RoleScale` 1.1 (env BBPC_VS_ROLE_SCALE para calibrar). `RoleQueue.NormalizeHeight` (0x2AF9020, ajusta a un tamano de referencia con CanvasScaler) no portado.
- Ghidra `StateSetButtons.Refresh` 0x28B731C: modelo nulo -> oculta el grupo; si no, boton 0 texto `order_topped`/`order_top` y boton 1 `order_hidden`/`order_hide` (i18n) con iconos buttonIcons[estado]. El port usa literales "PIN/PINNED/HIDE/HIDDEN" en vez de esas keys (diferencia). Las reglas "pineada+en uso = solo Pinned; Elegir activo = Pin y Hide" dependen de `CustomBfPanel.RefreshSetButton` (no decompilado aqui): sin verificar.

## Skins Pin/Hide y ayuda Edit Team (29-nov, 3 lineas)
- Skins: Hide se oculta si la skin esta en uso o en profile.battle_bfs (StateSetButtons.RefreshSelected 0x28BA2F4 + CustomBfPanel ~l.1804; BattleBFs=+0x48 en dump); textos i18n order_top/topped/hide/hidden. No portado: cambio de sprites buttonIcons ni offsetMin/sizeDelta de Pin/Hide.
- Edit Team "?": la raiz authored (Canvas tamano 0) ahora se reparenta/estira como SeasonDialog; logs "[BBPC.TeamEdit] ayuda CG/dlg" con alpha/rect/escala. No BF: BFCover sin Image (sin rect blanco).
- Pendiente feedback: pestanas amarillo/cyan (sprites light/darkSpriteA/B del dialogo, hoy solo tinte), actor A BF algo alto, "temp bf" (oculta; sprite estatico gigante), bocina recortada.

## RankBar: StarBooster, VSPassBar, rareza S (29-nov, 3 lineas)
- RecoveredRarity.Find cae a Resources/RecoveredSkins606/skins (s/1k/2k/3k/u/ex*); StarBooster en RankBar = star_boost.count, UpdateCard 0x2AF9D88 (x0 gris no interactable / x{n}). Captura: "x0" visible.
- "Claim Reward" es VSPassBar.ClaimTip (HasAnyCompleteReward), no RankBar; hoy contador = rank_rewards status 1 (0 en la cuenta de prueba, asi que no se vio el tip); click solo log [BBPC.Claim]. Falta: nivel/exp real de VSPass. Nombre bestFit: refit forzado, sin confirmar.

## Roles bajo demanda (29-nov-2026)
- `RecoveredSkinPreview.LoadRole` (spinner clonado del Splash en la posicion del preview, PrepareRole cancelable por `gen`, InstantiateRole bf_play/gf_play + RecoveredRolePlayer, misma caja que el Default; si falla queda la portada y log `[BBPC.Skins]`) usado por Skins y Edit Team; VS RoleQueue anima los battle_bfs de pago con FitHeight a la altura del Default (`RecoveredVsHome.LoadRoles`).
- Iconos de celda (BFIcon) solo al entrar en el viewport: `RecoveredVisibleBind` (Skins y Edit Team); cache en disco por RecoveredCoverCache. Prueba forzada con env `BBPC_FORCE_DYNAMIC_ROLE=1` (usa default_bf.animation como skin). Falta: probar con skin de pago real, constante NormalizeHeight, GF en Edit Team.

## Visual 13-17 (29-nov-2026)
- Cohete Star Booster: el prefab usa Button.m_Transition=SpriteSwap (disabled = sprite `jiasuanniuhui`, sharedassets3 id 551, exportado a Resources/Recovered606/Sprites); `RecoveredVsHome.SetBoosterSprites`. Private Room: `VSSeasonModel.PrivateRoom` (Nullable<bool>, JSON `private_room`) activa PrivateRoomButton (`RecoveredSeasonData.private_room`, `ApplyBottomButtons`); punto rojo de Clan oculto. Ayuda Edit Team: `_a.TrimEnd() + "\n" + _b` (4 lineas como el original).
- NoBF: BFCover desactivado en celda vacia NO quita el rect blanco (sigue visible); no es ningun Graphic activo del log `[BBPC.TeamEdit] NoBF graf` (solo marco, tick, DefaultText, NumberImage, Text): pendiente. SeasonDialog: el original tambien parte los nombres largos en 2 lineas (rect 380x80, bestFit 20-40); el separador en Ghidra es " - ".

## Edit Team: pestanas, tarjeta No BF, actor (2026-11-29, EditTeam3)
- TeamIconButton.sprites del bundle = [bfd, xuanzhongdi, bukexuandi] (planos, sin hueco blanco; los de RecoveredSkins606 tienen hueco). Inyectados en pack.json a mano (UiPackWorker no exporta refs de MonoBehaviour) junto con lightSpriteA/B (biqoqian1-xz, biaoqian2-xz); No1/No3 usan A, No2 usa B (activa=xz amarillo, resto wxz).
- Actor del slot: PreviewOffset (-5,-105) en RecoveredBattleTeamDialog (pies ~15 px sobre "En uso", captura 04-05-35). La "bocina" de A BF es el RarityIcon "r" de la celda, no un decor.
