# DialogTool: diálogo "Consejos" de compra de nivel del pase (solo lectura)

## Cadena real (pase, comprar nivel con gemas)
1. BattlePassDialog.Awake (`_global/BattlePassDialog.c:~120-135`): el `Action` de `BattlePassDiamondBuyNextBar.onClickBuyAction` (+0x40) = `new Action(BattlePassManager.Instance, TryExchangeDiamondForNextLevel)`. Vía `SetOnClickBuyListener` (`_global/BattlePassDiamondBuyNextBar.c`, VA 0x2AF205C).
2. `BattlePassManager.TryExchangeDiamondForNextLevel` VA 0x266A35C (`_global/BattlePassManager.c:710-750`): NO llama a ShowConfirmPurchaseDialog. Hace `TextWithArgs("use_diamonds_levelup", [DiamondForNextRank price])` y llama
   `DialogTool.CreateAlertDialog(title=null, message, done=null, doneAction=new UnityAction<BaseDialog>(_TryExchangeDiamondForNextLevel_b__28_0), showCancel=true, showClose=false, cancel=null, cancelAction=null)`, luego `dialog.Show()` (vtable +0x198).
3. `BattlePassManager._TryExchangeDiamondForNextLevel_b__28_0` VA 0x266AC18: si no hay gemas muestra `CreateAlertDialog(... "gem_not_enough" ...)` y si hay, `CreateLoadingMaskDialog` + petición de canje.

## DialogTool: sobrecargas de confirmación/tips (NMNH/Game/DialogTool.c)
| Método (VA) | Diálogo instanciado (DialogManager.GetDialog<T>) | Prefab/clave |
|---|---|---|
| CreateAlertDialog (0x2CF0778, :7730) | BaseDialog | Assets/Dialog/BaseDialog.prefab (bundle basedialog_assets_all_f1004f5d…) |
| CreateErrorDialog (port lo cita) | BaseDialog | igual; title "tips", done "ok" |
| ShowConfirmPurchaseDialog(int price, string title, Action confirm, Action cancel) (0x2CF3784, :10578) | ConfirmPurchaseDialog | Assets/Prefabs/MainRoom/ShopPanel/BFStore/ConfirmPurchaseDialog.prefab (lightdialog10_assets_all_cdf50493…) |
| TryShowConfirmTipsDialog (0x2CEF674, :6717) | ConfirmTipsDialog | Assets/Prefabs/MainRoom/Login/ConfirmTipsDialog.prefab (bundle no verificado) |
| TryShowConfirmDeleteFriendDialog (0x2CEF788) | ConfirmDeleteFriendDialog | no verificado |
| ShowConfirmStarBoosterDialog(bool isAppend, Action, Action) | StarBoosterActivateDialog | no verificado |
| CreateInquiryDialog (0x2CECD0C) | InquiryDialog | no verificado |
| CreateLoadingMaskDialog (0x2CECAFC) | LoadingDialog | no verificado |

(El dump.cs 6.0.6 tiene las firmas de TryShowConfirmTipsDialog, ShowConfirmPurchaseDialog y ShowConfirmStarBoosterDialog en líneas 187858, 188080, 188086.)

## ShowConfirmPurchaseDialog (tienda, NO es el del pase)
- Instancia ConfirmPurchaseDialog; setea +0x10 (dialog), +0x18 confirm, +0x20 cancel (Actions); texto `TextWithArgs("purchase_confirm", [price string, title])` en el TipsText (+0x78) y listeners en botones (+0x48 cancel? / +0x50 confirm, UnityEvent en +0x100).
- Lo usan BFStoreDialog, BFStoreHelper, BFStorePreviewPanel, EmoticonShopDialog (`_global/*.c`).

## CreateAlertDialog: campos y textos (`NMNH/Game/DialogTool.c:7740-7800`)
- BaseDialog +0x28 = TitleText: title o I18N "tips" (= "Consejos").
- +0x30 = MessageText: message.
- +0x38 = DoneButton: done o I18N "ok" (= ACEPTAR); si done==null pone flag +0x61=1.
- +0x40 = CancelButton: cancel o I18N "cancel" (= CANCELAR).
- +0x48/+0x50 = botones con UnityEvent (+0x100) para doneAction/cancelAction; showCancel oculta el cancel si es 0.

## Bundles
- catalog.json (analysis/aa_android): InternalId 124 = Assets/Dialog/BaseDialog.prefab (bundle id 1 = basedialog_assets_all_f1004f5de74f20a99b76d58f3b36f412.bundle); id 237 = ConfirmPurchaseDialog.prefab (bundle id 20 = lightdialog10_assets_all_cdf50493372476899d92b7626678d079.bundle); id 218 = ConfirmTipsDialog.prefab.
- No he comprobado con UnityPy qué bundle contiene exactamente cada prefab (el mapeo es por grupo del nombre); hecho sin verificar en typetree.

## Diagnóstico "banda azul NO/YES"
- El pase no usa ConfirmPurchaseDialog; usa BaseDialog. Si el port pinta una banda azul NO/YES, probablemente es el ConfirmPurchaseDialog (lightdialog10) usado por error o un prefab sin sprites del panel. Sin verificar en el Player.
- RecoveredBattlePassVip.cs:28-30 ya llama RecoveredTipsDialog.Show (BaseDialog basedialog, pack md5 1c0e8ef7…). RecoveredVsPassDialog.cs:274-281 también habla de use_diamonds_levelup.

## Cómo portarlo
- Pase (BattlePassDiamondBuyNextBar onClick): llamar a RecoveredTipsDialog.Show(message = use_diamonds_levelup con precio, ok = TryExchange, cancelled, showCancel=true), no a ConfirmPurchaseDialog.
- Mantener textos i18n: title null→"tips", done null→"ok", cancel null→"cancel"; message "use_diamonds_levelup".
- Confirmar que RecoveredTipsDialog usa basedialog bundle (pack 1c0e8ef7…) y que su panel es morado.
- Reservar ConfirmPurchaseDialog (lightdialog10) solo para compras de tienda con purchase_confirm.
- Verificar con UnityPy en una copia del bundle basedialog qué contiene BaseDialog.prefab y lightdialog10 ConfirmPurchaseDialog.prefab.
