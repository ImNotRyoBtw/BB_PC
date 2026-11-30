# Layout de iconos de rol y decor_info (original vs port)

## 1. Qué es decor_info
- `decor_info` = dict por DecorLocation -> `RoleLocationDecorInfo { mflag (MFlag), anchor (Vector2) }` (dump.cs ~80645; campos JsonProperty "mflag" 0x10 y "anchor" 0x18).
- DecorLocation (dump.cs ~80622): 2=CenterTop, 5=CenterMid, 7=LeftBottom, 9=RightBottom.
- mflag = bitmask MFlag (dump.cs): 1 BF, 2 GF, 4 Revive, 8 Battle_BFs, 16 Role_Decor, 32 Room_Decor, 64 Entry_Effect.
  - `RoleLocationDecorInfo.IsSupportDecor` (Pages/MainRoom/RoleLocationDecorInfo.c:43): tipo 2 (GF) -> bit 2; tipo 1 (Role) -> bit 16. Así 18 = acepta decor de rol + GF; 16 = solo rol.
- anchor = punto [x,y] (normalizado) donde se engancha el decor de ese slot sobre el cuerpo del rol en 3D: `RoleDecorContainer.UpdateDecorFromPrefabWithAnchors` (NMNH/Game/Components/RoleDecorContainer.c:552, lee info+0x18 en línea ~617) y `LoadDecor(location, decorModel, roleAnchor)` (c:3405).
- Conclusión: es layout de decors del rol en escena 3D, NO layout del icono/portada.

## 2. Qué imagen usa cada celda y cómo se ajusta (original)
- RoleModel campos: Icon 0x28, HeadIcon 0x30, HeadIconDark 0x38 (Pages/MainRoom/RoleModel.c:8-10), todos CoverModel.
- Portada de rol: `BFCoverComponent.UpdateRole(RoleModel, width, high, useBg, finish, v2)` (_global/BFCoverComponent.c:98) -> `LoadTexture` -> `CoverModel.URL` (c:~106). No llama SetNativeSize/preserveAspect/AspectRatioFitter (grep 0 en BFCoverComponent.c, BFCoverNetImage.c, DecorCoverComponent.c). El tamaño viene de los args width/high del llamador.
- HeadIcon/HeadIconDark se usan en precarga y equipos VS (NMNH/Game/LoadingPresenter.c:565 PreloadHeadIcon; VersusBattle TeamVSUIConfig), no en celdas de pase/tienda.
- Marcador de decor (decoricon/*): `DecorCoverComponent.UpdateDecor(DecorModel, w, h, finish)` (_global/DecorCoverComponent.c:~40-75) pone `DecorHelper.GetLocationSprite(DecorModel.GetDecorLocationInfo)` en iconImage; es el icono de posición del DECOR (de su locations), no decor_info del rol.
- Limitación: no encontré en Ghidra el caller de pase/tienda que elige Icon frente a HeadIcon; el dato está en el prefab (typetree) y no lo verifiqué.

## 3. Qué hace el port hoy
- RecoveredBattlePassCells.cs:142-144: Role -> `role.icon` en `RateBg/BFCover/BFIcon`; Decor -> `decor.icon`; Border -> NameBox.
- RecoveredBattlePassCells.cs:165: marcador de location con `RecoveredRewardSprites.DecorLocation(decor)` (RecoveredRewardSprites.cs:26, usa decor.locations -> decoricon/<key>), correcto respecto a Ghidra.
- RecoveredBattlePassCells.cs:175: `useAuthoredBox = variant != "NameBox"`.
- RecoveredShopScreen.cs:480 (`BindCover(..., "Container/BFCover/BFIcon", good.role.icon, true)`), :592, :610; BindCover en :174-180 fija binding.useAuthoredBox.
- RecoveredCoverCache.cs:114-135 (RecoveredCoverBinding.Bind/Display), :183-215: si fitParent, escala uniforme `min(bounds/tex)` con bounds = fitBox o authoredSize (rect authored del RawImage) y recoloca en el centro authored; si no hay caja, usa el rect del padre.
- decor_info NO se usa para celdas: solo en RecoveredBattleTeamDialog.cs:294-301 (decor equipado por slot) y RecoveredRolePost.cs:76-96 (guardar decors). Ningún archivo lo usa para posicionar iconos.
- Probable causa del icono mal puesto: la caja de ajuste (authoredSize) y el pivote/anchors del RawImage del prefab, no decor_info. Falta comprobar el RawImage (rect, uvRect, pivot, preserveAspect) del BFCover/DecorCover con typetree.

## 4. Qué cambiar (propuesta, no aplicada)
- No usar decor_info para iconos de celda (no es layout de portada). Mantenerlo solo para decor 3D y guardado.
- Sacar del prefab (typetree/UnityPy de copia de bundle) el RawImage BFIcon/DecorIcon: rect, pivot, anchors, uvRect; comparar con authoredSize del port.
- Si el original no escala uniforme (p.ej. width/high fijos), reemplazar `min(bounds/tex)` por el tamaño exacto del args del llamador.
- Confirmar qué CoverModel (Icon vs HeadIcon) recibe el pase/tienda en el caller original (buscar callers de BFCoverComponent.UpdateRole en Ghidra; no hecho).
- Mantener DecorLocation (decoricon/*) como marcador, tomado de decor.locations (ya así).
- Validar con captura de VS Pass/tienda tras build (no marcar PASS sin el usuario).

Fuentes: Ghidra `C:\Users\elpri\Downloads\TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp` (_global/BFCoverComponent.c, _global/DecorCoverComponent.c, NMNH/Game/Components/RoleDecorContainer.c, Pages/MainRoom/RoleModel.c, RoleLocationDecorInfo.c); dump.cs `C:\Users\elpri\Downloads\BB_PC\analysis\m0\dumps\6.0.6\dump.cs`; muestra `C:\Users\elpri\Downloads\BB_PC\seasonnn_R.txt` (decor_info en "Fuzz").

## 5. Tabla caller original -> caja (wi, hi) y estado en el port (30-nov, iconfit)
Original: BFCoverComponent.LoadTexture b__0 = ajuste uniforme dentro de (wi,hi); nunca estira ni usa el rect authored. fillAuthored eliminado.
| Caller original | (wi, hi) | Port |
|---|---|---|
| BFCoverNetImage / DecorCoverNetImage.LoadWithIndicator (celdas BattlePass, KeyReward, VSPassDialog) | 270 x 260 | fitBox 270x260 (RecoveredBattlePassCells, RecoveredVsPassDialog) |
| BFStoreCell (tienda) | 260 x 230 | fitBox (RecoveredShopScreen.AddBfCell, tambien via VisibleBind) |
| IconButton / TeamIconButton (Skins, Edit Team) | 260 x 230 | Defer(..., box) en RecoveredSkinsScreen/BattleTeamDialog |
| SeasonDisplayDialog rol | 210 x 210 | fitBox (RecoveredSeasonDialog) |
| RewardDisplay (GetRewardDialog) | referencedSize prefab lightdialog6 = 400 x 520 | fitBox (RecoveredGetRewardView) |
| GlPanel (Explain), BFCell (dialogo BF), BuyEmoticonBundle | referencedSize/referenceSize del prefab | NO verificado: sigue useAuthoredBox (RecoveredExplainDialog, RecoveredShopDialogs:122) |
| Shop featured/progress (ShowImage/BFImage, BfImage), RafflePanel | no localizado | sigue useAuthoredBox |
| ShopBannerCell | textura sin tamano | sin cambio |
Otros callers vistos: AddFriendCell/DealFriend 200x200, OwnBfCell 180x180, EXBFSelectionCell 200x200, RoleDisplayCell 200x180, Get10Reward 250x250, SBFDialog 500x500 (no portados).
