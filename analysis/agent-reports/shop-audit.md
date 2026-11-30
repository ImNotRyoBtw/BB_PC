# Auditoria de la tienda (BB_PC vs original 6.0.6)
Fecha: 2026-11-30. Solo lectura.

## 1. Mapa original (Ghidra INDICE_clases.tsv, dump.cs)
- Entrada: NewNavigationBarController.__JumpToShopPage (Pages/MainRoom).
- Pages.MainRoom.Raffle.ShopManager: _LoadShop, _RefreshShopConfig, _GetPurchaseRequest, _GetShopDiscountRequest, _PostLotteryRequest (x2), _ShowThemedLottery, _InstantiateRoleExhibition.
- Pages.MainRoom.Raffle.ShopPanel: LotteryArea, ThemedLotteryArea, VSLegacyArea, VSLegacyPremiumArea, _LoadData, PurchaseBanner (confirmacion), OnClickEventArgs.
- ShopPanel/ProgressContainer, ShopPanel/ShopDrawButton, ShopPanel/VSLegacy/AllBFDisplay/* (AllBFDisplayDialog, BFCell, BFTripleCell, TitleCell), VSLegacy/Premium/RoleDisplayShelf.
- Loteria: Lottery/LotteryCentralDisplay, LotteryPresenter (_Draw, _SequentiallyProcessAllResults, _ShowRewards, _ShowChallengeUnlock, _ShowEXBFUpgrades, _ShowAutoUnlockedRoles, _ReclaimPaymentByCurrentStatus), LotteryRewardsShowcase (_PlayDrawAnimationAsync).
- Otros: Popup/Registries/ShopPopupRegistry, ThemedLotteryPopupRegistry, EntryEffect/Dialog/EntryEffectShopDialog, HolidayEvents/HolidayExchangeShopPage, PeriodicTask/BFTicketHelper, Reward/BFTicketPresenter.
- dump.cs: ShopPanel.OnClickEventArgs (linea 85390). Ghidra ShopPanel.c: campos shopScrollRect 0x20, loadingDialog 0x28, shopConfigModel 0x30. Direcciones 0x de metodos: no extraidas (no verificado).

## 2. Endpoints (LogShopown.txt, cuenta propia, api.makeawesomeapps.com)
- /beatmusic/shop/goods: GET/POST una vez, 200 JSON (banners, bf_store.role_goods_list, lottery_zone_v2, themed_lottery_zone).
- /beatmusic/shop/goods/lottery: POST x3 en el log (NMNH.Game.NetworkHelper.POSTRequest). Gasta moneda del juego.
- /beatmusic/shop/goods/purchase (body: type, id, rids[], diamond) y /beatmusic/shop/goods/discount: solo en docs/network-contracts.md y codigo; no aparecen en LogShopown (no verificado en log).
- Query comun: appid=com.happy.game.beat.music.fight.android, appname=beatmusic, v=7.7.7, langes=es-MX, phonetype=android, device_type=android.
- Precio con descuento (Ghidra BFStoreCell.UpdateDiscount): (int)((off*-0.01f+1f)*original) en float, truncado.

## 3. Estado del port
- Assets/BBPC/Runtime/RecoveredShopScreen.cs (686 lineas): carga Resources/RecoveredShop606/shop (prefabs originales), llena ShopPanel con GET goods, banners, BF store (BFStoreDialog), descuento, ThemedLotteryPanel/RafflePanel, ShopStatus (diagnostico visible). Tiene Buy (l.642) y Spin (l.656).
- RecoveredShopView.cs (300 lineas): no revisado en detalle.
- PLACEHOLDER: l.226 BuyButton/Text = "—" (compra con dinero real no implementada en Windows).
- l.181 usa "ThemeLotteryPanel" y l.184 "ThemedLotteryPanel": inconsistencia de nombre, verificar prefab.
- SIN RAMA: VS Legacy / VS Legacy Premium (AllBFDisplay, RoleDisplayShelf), ShopDrawButton, ProgressContainer, animacion de draw/rewards showcase, HolidayExchangeShop, EntryEffectShopDialog, popups de registries (no encontrados en Assets/BBPC/Runtime).
- Capturas originales (uploads/ordenadas INDICE, seccion tienda): "Sticker Store" (Sonic Bundle 3200->2000 gemas; stickers 500/200). Sin evidencia de clase ni endpoint en el port.

## 4. Faltantes priorizados (fuente)
1. Compra con dinero real (BuyButton "—"): fuera de alcance Windows, decision del usuario (codigo RecoveredShopScreen l.226).
2. Flujo de compra goods (PurchaseGoods, Buy l.642): no hay captura de compra en LogShopown; verificar respuesta (network-contracts.md).
3. Animacion de loteria: Ghidra Pages/MainRoom/Lottery/LotteryRewardsShowcase._PlayDrawAnimationAsync, LotteryPresenter._Draw.
4. Recompensas post-tirada: LotteryPresenter._ShowRewards, _ShowEXBFUpgrades, _ShowAutoUnlockedRoles, _ShowChallengeUnlock.
5. VS Legacy / Premium: Ghidra ShopPanel/VSLegacy/*.
6. ShopDrawButton y ProgressContainer: Ghidra ShopPanel/*.
7. ShopPopupRegistry / ThemedLotteryPopupRegistry: Ghidra Popup/Registries.
8. EntryEffectShopDialog y EntryEffectDisplayCell._RequestPurchaseEntryEffect: Ghidra EntryEffect/*.
9. HolidayExchangeShopPage: Ghidra HolidayEvents/Pages.
10. BFTicketPresenter / BFTicketCountComponent / BFTicketHelper: Ghidra Reward, PeriodicTask.
11. Sticker Store / My Stickers: sin clase ni endpoint localizado; buscar "Sticker" en Ghidra.
12. Refresco de configuracion: ShopManager._RefreshShopConfig y /goods/discount, cuando se disparan en el original (no verificado).

## 5. Assets faltantes
- Prefabs de dialogs (summon, ticket, vip tip, guild, private message): NO LOCALIZADOS. Busqueda sin coincidencias en analysis\typetree_api\data\assets\bin\Data, 6.0.6.zip y el xapk (unzip -l filtrado por aa/Android).
- Pendiente: listar aa/Android del xapk sin filtro o catalog.json para obtener nombres reales.
- Capturas: uploads\ordenadas\tienda\Beat Battle_2026-11-29-04-06-01.jpg (Sticker Store). analysis\p2\shop-16x9.png y shop-9x16.png (originales, no abiertas). validation\*\shop-original-route.png.
- analysis\tmp\shop_goods_response.json: respuesta goods para comparar con el port (no abierta).

## 6. Plan para el obrero (max 8)
1. Comparar shop_goods_response.json con el parseo de RecoveredShopPayload (solo lectura, sin POST).
2. Comparar RecoveredShopScreen con ShopPanel.c (Ghidra): anadir VS Legacy y ShopDrawButton.
3. Implementar animacion de loteria desde LotteryRewardsShowcase.c (sin POST).
4. Implementar recompensas post-tirada desde LotteryPresenter (_ShowRewards, _ShowEXBFUpgrades).
5. Buscar Sticker en Ghidra y prefabs; si no existe, dejar pendiente.
6. Buy y Spin SOLO con tap del usuario en el Player. NUNCA en pruebas automaticas: POST /goods/purchase y /goods/lottery gastan moneda real del juego.
7. Probar FetchShopGoods y RequestShopDiscount (GET, seguros).
8. Localizar bundles de dialogs en aa/Android (unzip -l del xapk sin filtrar) y listar nombres.

## Bundles aa/Android (extraídos 30-nov)
Todos los bundles Addressables del APK (75, 51 MB) están en C:/Users/elpri/Downloads/BB_PC/analysis/aa_android/. Incluyen vspassdialog, vspassticketdialog, vspassviptipdialog, summondialog, guilddialog, privatemessage, bossassaultdialog, lightdialog*/heavydialog*, toastmessage, catalog.json y las tablas de localización (spanish(es) incluida). Para ver los prefabs usa typetree_api y UiPackWorker (con BBPC_UI_DEPS).

## Sesion 30-nov (obrero tienda)
- Fotos originales (uploads/Shop, 19): 01-03 Super Paquete (banner Swap Selene/Shiirana/Ivory, 3 puntos); 04 VS Legacy + Premium Legacy "Get"; 05-07 dialogos AllBFDisplay (Racers 10/10, "All Bfs unlocked", lista BF Season/Event Limited, boton Probability); 08 Premium Legacy + RafflePanel (Guitar Stickman, 0/10, 0/50, x1 ticket / x10 2200); 09-10 dialogo Premium + lista Bundle; 11 BF Store con descuento 30%; 12-13 animacion de regalo x1 (50 gemas, Continuar, sin Saltar) y x10 (100, con Saltar); 14 rejilla Get10 "Reclamar"; 15 Joya; 16 ConfirmPurchaseDialog ("¿Usando 6160 Diamantes para comprar Bugs Bunny as BF?" NO/YES); 17-19 "Tienda BF" a pantalla completa (COMPROBAR TODO) con flecha atras.
- Hecho: ajuste de iconos (RecoveredCoverBinding.useAuthoredBox + anclas centrales: sizeDelta con anclas estiradas se sumaba al padre -> banner gigante recortado; BFIcon 200x200 con pivote 0,0 se desplazaba), RecoveredShopDialogs.cs (ConfirmPurchaseDialog lightdialog10 y RewardAnimationDialog heavydialog, packs en StreamingAssets/Recovered606/UiPacks), POST con log [BBPC.Shop].
- Falta: verificar en Player confirmacion/animacion/Comprobar todo (el boton ya abria BFStoreDialog en codigo; sin evidencia de por que no respondia), animaciones con triggers condicionales aproximadas con PlayState, _ShowEXBFUpgrades/_ShowAutoUnlockedRoles/_ShowChallengeUnlock, ShopDrawButton/ProgressContainer, SE_Ahyeah.
