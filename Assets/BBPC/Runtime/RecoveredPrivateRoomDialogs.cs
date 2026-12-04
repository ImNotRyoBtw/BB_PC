using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Dialogos de la personalizacion de sala. DecorateInquiryDialog (pack be782b71, lightdialog18; UiPackWorker): RefreshData(message,type): type 2 = salir con cambios sin guardar
    // (MessageText = vs_room_decors_exit_ask_save, Done = vs_room_decors_exit_with_save, Cancel = vs_room_decors_exit_with_no_save); RefreshData(goods,...) = compra de decoracion
    // (TitleText = vs_room_purchase_decors, DecorationPrice visible, Done = purchase, Cancel = cancel). Botones con SE_Tap (DisplayClass12_0/13_0).
    // CustomRoomPresenter.ShowEditRoomDialog.b__0 (Close): CheckUseChoiceDiff -> sin diferencias cierra; con diferencias abre el dialogo type 2. b__1 (Done) = SaveDecorModelList + cerrar (b__3 finish); b__2 (Cancel) = quit_without_save.
    // Compra: ShopManager.CreatePurchaseParam: {client_id, type = GoodsType.Decor (3), dids:[did], diamond (si ptype==1)}; POST /beatmusic/shop/goods/purchase SOLO al pulsar Purchase.
    public sealed partial class RecoveredPrivateRoom
    {
        private RecoveredUiTree inquiry; private readonly Dictionary<int, string> decorSaved = new Dictionary<int, string>();

        private void SnapshotDecorSaved() { decorSaved.Clear(); foreach (var kv in decorChoice) decorSaved[kv.Key] = kv.Value; }
        // OnlinePrepareManager.CheckUseChoiceDiff: la eleccion actual difiere de la guardada.
        private bool DecorChoiceDiffers()
        {
            foreach (int d in new[] { 3, 1, 0 }) { string a, b; decorChoice.TryGetValue(d, out a); decorSaved.TryGetValue(d, out b); if ((a ?? "") != (b ?? "")) return true; }
            return false;
        }

        private void TryCloseDecor()
        {
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            if (!DecorChoiceDiffers()) { CloseDecor(); return; }
            Debug.Log("[BBPC.Room] Decor: cambios sin guardar -> DecorateInquiryDialog (vs_room_decors_exit_ask_save)");
            OpenInquiry(2, null, () => { CloseInquiry(); StartCoroutine(SaveThenClose()); }, () => { CloseInquiry(); Debug.Log("[BBPC.Room] Decor: quit_without_save"); CloseDecor(); });
        }
        private IEnumerator SaveThenClose() { yield return SaveDecor(); if (decorSaveOk) CloseDecor(); }

        private void CloseInquiry() { Kill(ref inquiry); }
        private void OpenInquiry(int type, DecorGoods g, Action done, Action cancel)
        {
            if (inquiry != null) return;
            inquiry = BuildDialog(DecorPack, "DecorateInquiryDialog", "Canvas", 70); if (inquiry == null) return;
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            Show(inquiry, "DiamondPrice", false); Show(inquiry, "DecorationPrice", type == 0);
            Show(inquiry, "MessageText", type == 2); Show(inquiry, "TitleText", type != 2);
            if (type == 2)
            {
                SetText(inquiry, "MessageText", RecoveredLocalization.Text("vs_room_decors_exit_ask_save", "Do you want to save the current changes?"));
                SetText(inquiry, "DoneText", RecoveredLocalization.Text("vs_room_decors_exit_with_save", "Save"));
                SetText(inquiry, "CancelText", RecoveredLocalization.Text("vs_room_decors_exit_with_no_save", "Don't save"));
            }
            else
            {
                SetText(inquiry, "TitleText", RecoveredLocalization.Text("vs_room_purchase_decors", "Purchase decoration"));
                SetText(inquiry, "DoneText", RecoveredLocalization.Text("purchase", "Purchase")); SetText(inquiry, "CancelText", RecoveredLocalization.Text("cancel", "Cancel"));
                if (g != null) { SetText(inquiry, "DecorNameText", g.decor.title ?? ""); SetText(inquiry, "DecorPriceText", g.original_price.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
            }
            Wire(inquiry, "DoneButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); done(); });
            Wire(inquiry, "CancelButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); cancel(); });
            Wire(inquiry, "CloseButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); CloseInquiry(); });
        }

        // EditRoomDialog.BuyDecor: elige el decor (SetChoiceDecorModel) y, si no es tuyo, abre DecorateInquiryDialog.
        private void BuyDecor(DecorGoods g)
        {
            decorChoice[decorDepth] = g.decor.did; RefreshDecorCells(); PreviewDecor(g);
            if (g.owned) return;
            OpenInquiry(0, g, () => { CloseInquiry(); StartCoroutine(PurchaseDecor(g)); }, CloseInquiry);
        }

        // PurchaseDecorsDialog.RefreshData (0x2DA9D6C): una DecorationPriceCell (nombre + precio) por decor sin comprar, AllPriceText = suma; DoneButton (b__0): si diamantes >= total, compra todo y guarda (b__1 -> SaveDecorModelList); si no, DecorateInquiryDialog type 1 (IAP, no portado).
        private RecoveredUiTree purchaseDecors;
        private void OpenPurchaseDecors(List<DecorGoods> list)
        {
            if (purchaseDecors != null) return;
            purchaseDecors = BuildDialog(DecorPack, "PurchaseDecorsDialog", "PurchaseDecorsDialog", 80); if (purchaseDecors == null) return;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = DecorPack }); var cellScene = Array.Find(pack.scenes, x => x.name == "DecorationPriceCell");
            var host = purchaseDecors.Find("DecorsTransform"); int total = 0;
            foreach (var g in list)
            {
                total += g.original_price;
                if (host == null || cellScene == null) continue;
                var rt = RecoveredUiBuilder.Build(pack, cellScene, host.transform, frontend.PortraitCamera); var cell = rt.Find("DecorationPriceCell");
                cell.transform.SetParent(host.transform, false); Destroy(rt.Root);
                var n = FindDeep(cell.transform, "DecorNameText"); if (n != null && n.TryGetComponent<Text>(out var nt)) nt.text = g.decor.title ?? "";
                var p = FindDeep(cell.transform, "DecorPriceText"); if (p != null && p.TryGetComponent<Text>(out var pt)) pt.text = g.original_price.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            SetText(purchaseDecors, "AllPriceText", total.ToString(System.Globalization.CultureInfo.InvariantCulture));
            SetText(purchaseDecors, "TitleText", RecoveredLocalization.Text("vs_room_ask_purchase_decors_title", "Purchase Decoration"));
            SetText(purchaseDecors, "MessageText", RecoveredLocalization.Text("vs_room_saved_unpurchase_decors", "The room you saved contains unpurchased content:"));
            SetText(purchaseDecors, "TotalText", RecoveredLocalization.Text("vs_room_decors_price_total", "Total:"));
            SetText(purchaseDecors, "NoText", RecoveredLocalization.Text("close", "Close")); SetText(purchaseDecors, "YesText", RecoveredLocalization.Text("purchase", "Purchase"));
            Wire(purchaseDecors, "CancelButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref purchaseDecors); });
            Wire(purchaseDecors, "DoneButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); StartCoroutine(PurchaseAllDecors(list, total)); });
        }

        private IEnumerator PurchaseAllDecors(List<DecorGoods> list, int total)
        {
            if (busy) yield break;
            int have = 0; try { have = frontend.Account.Wealth.diamond; } catch (Exception) { }
            if (have < total) { Debug.Log("[BBPC.Room] Decors: diamantes insuficientes (" + have + " < " + total + "): el original abre DecorateInquiryDialog type 1 (IAP), no portado"); yield break; }
            var ids = new List<string>(); foreach (var g in list) ids.Add("\"" + g.decor.did + "\"");
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"type\":3,\"dids\":[" + string.Join(",", ids.ToArray()) + "],\"diamond\":" + total.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
            if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_DRYRUN_TEAM") == "1") { Debug.Log("[BBPC.Room] DRYRUN POST " + RecoveredReadContracts.ShopGoodsPurchase + " body=" + body + " (sin POST)"); yield break; }
            busy = true; Spin(true); string resp = null;
            yield return frontend.Services.PostRoomAction(RecoveredReadContracts.ShopGoodsPurchase, body, v => resp = v);
            Spin(false); busy = false;
            DecorEnvelope e = null; if (resp != null) { try { e = JsonUtility.FromJson<DecorEnvelope>(resp); } catch (Exception) { } }
            if (e == null || e.status != 1) { RecoveredToast.ShowFavoriteTips(frontend, RecoveredLocalization.Text("purchase_failed", "Purchase failed")); yield break; }
            foreach (var g in list) g.owned = true;
            Kill(ref purchaseDecors); RefreshDecorCells();
            for (int i = 0; i < decorCells.Count; i++) FillDecorCell(decorCells[i], decorCellModels[i]);
            RefreshDecorCells();
            yield return frontend.Services.RefreshWealth(WealthRefreshTrigger.Payment, w => { });
            try { SetText(decor, "DiamondsText", frontend.Account.Wealth.diamond.ToString(System.Globalization.CultureInfo.InvariantCulture)); } catch (Exception) { }
            yield return SaveDecor();
        }

        private IEnumerator PurchaseDecor(DecorGoods g)
        {
            if (busy) yield break;
            int have = 0; try { have = frontend.Account.Wealth.diamond; } catch (Exception) { }
            if (g.ptype == 1 && have < g.original_price) { Debug.Log("[BBPC.Room] Decor: diamantes insuficientes (" + have + " < " + g.original_price + "): el original abre la compra IAP de diamantes (vs_room_purchase_decors_iap_to_diamond), no portada"); yield break; }
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"type\":3,\"dids\":[\"" + g.decor.did + "\"]" + (g.ptype == 1 ? ",\"diamond\":" + g.original_price.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") + "}";
            if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_DRYRUN_TEAM") == "1") { Debug.Log("[BBPC.Room] DRYRUN POST " + RecoveredReadContracts.ShopGoodsPurchase + " body=" + body + " (sin POST)"); yield break; }
            busy = true; Spin(true); string resp = null;
            yield return frontend.Services.PostRoomAction(RecoveredReadContracts.ShopGoodsPurchase, body, v => resp = v);
            Spin(false); busy = false;
            DecorEnvelope e = null; if (resp != null) { try { e = JsonUtility.FromJson<DecorEnvelope>(resp); } catch (Exception) { } }
            if (e == null || e.status != 1) { RecoveredToast.ShowFavoriteTips(frontend, RecoveredLocalization.Text("purchase_failed", "Purchase failed")); yield break; }
            g.owned = true; RefreshDecorCells(); if (decorDepth == g.decor.depth) { for (int i = 0; i < decorCells.Count; i++) if (decorCellModels[i] == g) FillDecorCell(decorCells[i], g); RefreshDecorCells(); }
            yield return frontend.Services.RefreshWealth(WealthRefreshTrigger.Payment, w => { });
            try { SetText(decor, "DiamondsText", frontend.Account.Wealth.diamond.ToString(System.Globalization.CultureInfo.InvariantCulture)); } catch (Exception) { }
        }
    }
}
