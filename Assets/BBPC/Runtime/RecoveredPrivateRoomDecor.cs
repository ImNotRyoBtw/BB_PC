using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Customize private room (EditRoomDialog de lightdialog18, pack be782b71...; UiPackWorker). Ghidra: EditRoomDialog (InitData/GetCellView/ChoiceDecor/BuyDecor), RoomDecorCell (RefreshUI/RefreshChoice),
    // DecorManager.GetRoomConfigAsync (GET battle/room/config?room_id) / PostRoomConfigAsync (POST {client_id,type:0,dids,room_id}); log real LOG_NET_v2.txt:536-562.
    // Pestanas: DecorDepth 3 = fondo (bg_*), 1 = frente (front_*), 0 = efecto (effect_*). Celda 220 de ancho (GetCellViewSize 0x435c0000).
    // No portado: aplicar el fondo animado (bundle android_bg_room_*) a la escena, DecorateInquiryDialog / compra con diamantes, MoveButton (plegar panel).
    public sealed partial class RecoveredPrivateRoom
    {
        public const string DecorPack = "be782b7150c284e93c32be5de28229a0";
        private const string NoOrnaments = "__NO_ORNAMENTS__";
        [Serializable] private sealed class DecorEnvelope { public int status = 0; public DecorData data = null; }
        [Serializable] private sealed class DecorData { public DecorGoods[] decors = null; public int result = 0; }
        [Serializable] private sealed class DecorGoods { public int ptype = 0, original_price = 0; public bool owned = false; public DecorInfo decor = null; }
        [Serializable] private sealed class DecorInfo { public string did = "", title = ""; public int type = 0, depth = 0; public DecorIcon icon = null; }
        [Serializable] private sealed class DecorIcon { public string[] urls = null; public string uri = ""; }

        private RecoveredUiTree decor; private DecorGoods[] decorAll; private int decorDepth = 3; private readonly Dictionary<int, string> decorChoice = new Dictionary<int, string>();
        private readonly List<GameObject> decorCells = new List<GameObject>(); private readonly List<DecorGoods> decorCellModels = new List<DecorGoods>();
        private RecoveredRoomWsDecor[] roomDecors;

        private void OpenDecor()
        {
            if (decor != null || !inRoom) return;
            Debug.Log("[BBPC.Room] Customize private room: abre EditRoomDialog");
            decor = BuildDialog(DecorPack, "EditRoomDialog", "EditRoomDialog", 60);
            if (decor == null) return;
            Wire(decor, "CloseButton", () => Kill(ref decor));
            Wire(decor, "SaveButton", () => StartCoroutine(SaveDecor()));
            Wire(decor, "AddButton", () => Debug.Log("[BBPC.Room] Decor: comprar diamantes (AddButton) no portado"));
            Wire(decor, "MoveButton", () => Debug.Log("[BBPC.Room] Decor: plegar panel (MoveButton) no portado"));
            Wire(decor, "Background", () => SetDecorDepth(3)); Wire(decor, "Foreground", () => SetDecorDepth(1)); Wire(decor, "ForegroundEffect", () => SetDecorDepth(0));
            try { SetText(decor, "DiamondsText", frontend.Account.Wealth.diamond.ToString(System.Globalization.CultureInfo.InvariantCulture)); } catch (Exception) { }
            SetTabText("Background", "vs_room_decor_back", "Background"); SetTabText("Foreground", "vs_room_decor_front", "Foreground"); SetTabText("ForegroundEffect", "vs_room_decor_effect", "Effect");
            StartCoroutine(LoadDecor());
        }

        private void SetTabText(string tab, string key, string fb) { var go = decor.Find(tab); var t = go != null ? go.transform.Find("Text") : null; if (t != null && t.TryGetComponent<Text>(out var tx)) { tx.supportRichText = false; tx.text = RecoveredLocalization.Text(key, fb); } }

        private IEnumerator LoadDecor()
        {
            Spin(true); string resp = null; var tree = decor;
            yield return frontend.Services.GetRoomConfig(roomId, v => resp = v);
            Spin(false);
            if (decor != tree || decor == null) yield break;
            DecorEnvelope e = null; if (resp != null) { try { e = JsonUtility.FromJson<DecorEnvelope>(resp); } catch (Exception ex) { Debug.LogWarning("[BBPC.Room] room/config ilegible: " + ex.Message); } }
            if (e == null || e.status != 1 || e.data == null || e.data.decors == null) { ShowError("vs_network_error", "Network error"); yield break; }
            decorAll = e.data.decors; Debug.Log("[BBPC.Room] room/config decors=" + decorAll.Length);
            // seleccion inicial = decor actual de la sala (payload.room.decors), si no "sin adorno"
            decorChoice[3] = null; decorChoice[1] = NoOrnaments; decorChoice[0] = NoOrnaments;
            if (roomDecors != null) foreach (var d in roomDecors) if (d != null && !string.IsNullOrEmpty(d.did)) decorChoice[d.depth] = d.did;
            SetDecorDepth(3);
        }

        private void SetDecorDepth(int depth)
        {
            if (decor == null || decorAll == null) return;
            decorDepth = depth;
            var tabs = new[] { new[] { "Background", "3", "biqoqian1-xz", "biaoqian1-wxz" }, new[] { "Foreground", "1", "biaoqian2-xz", "biaoqian2-wxz" }, new[] { "ForegroundEffect", "0", "biqoqian1-xz", "biaoqian1-wxz" } };
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = DecorPack });
            foreach (var t in tabs) { var go = decor.Find(t[0]); if (go != null && go.TryGetComponent<Image>(out var im)) { var sp = RecoveredUiPacks.Find(pack, t[1] == depth.ToString() ? t[2] : t[3]); if (sp != null) im.sprite = sp; } }
            var content = decor.Find("Container"); var cellScene = Array.Find(pack.scenes, x => x.name == "RoomDecorCell");
            if (content == null || cellScene == null) { Debug.LogWarning("[BBPC.Room] decor: Container/RoomDecorCell ausente"); return; }
            foreach (var c in decorCells) if (c != null) Destroy(c);
            decorCells.Clear(); decorCellModels.Clear();
            var list = new List<DecorGoods>();
            if (depth != 3) list.Add(new DecorGoods { ptype = 0, owned = true, decor = new DecorInfo { did = NoOrnaments, depth = depth } });
            foreach (var g in decorAll) if (g != null && g.decor != null && g.decor.depth == depth) list.Add(g);
            if (content.TryGetComponent<LayoutGroup>(out var lg)) lg.enabled = false; // posiciones del HorizontalLayoutGroup original: padding 10/15, spacing 10, celda 220
            var cr = (RectTransform)content.transform; cr.anchorMin = new Vector2(0, 1); cr.anchorMax = new Vector2(0, 1); cr.pivot = new Vector2(0, 1); cr.anchoredPosition = Vector2.zero;
            cr.sizeDelta = new Vector2(10f + list.Count * 230f, cr.sizeDelta.y);
            for (int i = 0; i < list.Count; i++)
            {
                var rt = RecoveredUiBuilder.Build(pack, cellScene, content.transform, frontend.PortraitCamera); var cell = rt.Find("RoomDecorCell");
                cell.transform.SetParent(content.transform, false); Destroy(rt.Root);
                var r = (RectTransform)cell.transform; r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1); r.sizeDelta = new Vector2(220f, r.sizeDelta.y); r.anchoredPosition = new Vector2(10f + i * 230f, -15f);
                var g = list[i]; decorCells.Add(cell); decorCellModels.Add(g); FillDecorCell(cell, g);
                if (cell.TryGetComponent<Button>(out var cb)) { cb.transition = Selectable.Transition.None; cb.onClick.AddListener(() => { decorChoice[decorDepth] = g.decor.did; RefreshDecorCells(); }); }
                var buy = FindDeep(cell.transform, "BuyButton");
                if (buy != null && buy.TryGetComponent<Button>(out var bb)) { bb.transition = Selectable.Transition.None; bb.onClick.AddListener(() => { decorChoice[decorDepth] = g.decor.did; RefreshDecorCells(); Debug.Log("[BBPC.Room] Decor: comprar " + g.decor.did + " (" + g.original_price + " diamantes): DecorateInquiryDialog/compra no portado"); }); }
            }
            RefreshDecorCells();
        }

        private static Transform FindDeep(Transform t, string n) { foreach (Transform c in t) { if (c.name == n) return c; var r = FindDeep(c, n); if (r != null) return r; } return null; }
        private static void SetActiveDeep(Transform root, string n, bool on) { var t = FindDeep(root, n); if (t != null) t.gameObject.SetActive(on); }

        // RoomDecorCell.RefreshUI (0x2DA4D18)
        private void FillDecorCell(GameObject cell, DecorGoods g)
        {
            bool none = g.decor.did == NoOrnaments;
            SetActiveDeep(cell.transform, "NormalObj", !none); SetActiveDeep(cell.transform, "NoDecorText", none);
            if (none) { SetActiveDeep(cell.transform, "BuyButton", false); return; }
            var tt = FindDeep(cell.transform, "TitleText"); if (tt != null && tt.TryGetComponent<Text>(out var tx)) { tx.supportRichText = false; tx.text = g.decor.title ?? ""; }
            SetActiveDeep(cell.transform, "DiamondObj", g.ptype == 1);
            var pt = FindDeep(cell.transform, "PriceText"); if (pt != null && pt.TryGetComponent<Text>(out var ptx)) ptx.text = g.original_price.ToString(System.Globalization.CultureInfo.InvariantCulture);
            SetActiveDeep(cell.transform, "BuyButton", !g.owned);
            var icon = FindDeep(cell.transform, "BFIcon"); string url = g.decor.icon != null && g.decor.icon.urls != null && g.decor.icon.urls.Length > 0 ? g.decor.icon.urls[0] : null;
            if (icon != null) { icon.gameObject.SetActive(true); if (icon.parent != null) icon.parent.gameObject.SetActive(true); } if (icon != null && url != null && icon.TryGetComponent<RawImage>(out var ri)) StartCoroutine(LoadIcon(ri, url));
        }

        private IEnumerator LoadIcon(RawImage target, string url)
        {
            foreach (var u in new[] { url.Replace("http://", "https://"), url })
            {
                using (var rq = UnityWebRequest.Get(u))
                {
                    rq.timeout = 30; yield return rq.SendWebRequest();
                    if (target == null) yield break;
                    if (rq.result == UnityWebRequest.Result.Success) { var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false); if (tex.LoadImage(rq.downloadHandler.data)) { target.texture = tex; target.color = Color.white; target.enabled = true; Debug.Log("[BBPC.Room] icono decor ok " + target.rectTransform.rect.size + " act=" + target.gameObject.activeInHierarchy); yield break; } }
                }
            }
            Debug.LogWarning("[BBPC.Room] icono de decor no descargado: " + url);
        }

        // RoomDecorCell.RefreshChoice (0x2DA4F38)
        private void RefreshDecorCells()
        {
            string cur; decorChoice.TryGetValue(decorDepth, out cur);
            for (int i = 0; i < decorCells.Count; i++)
            {
                var c = decorCells[i]; var g = decorCellModels[i]; if (c == null) continue;
                bool sel = g.decor.did == (cur ?? "");
                SetActiveDeep(c.transform, "SelectedObj", sel); SetActiveDeep(c.transform, "UsedObj", sel && g.owned); SetActiveDeep(c.transform, "OwnedObj", !sel && g.owned && g.decor.did != NoOrnaments);
            }
        }

        // PostRoomConfigAsync: SOLO por clic en Save. type 0 y los dids elegidos (no vacios).
        private IEnumerator SaveDecor()
        {
            if (busy || !inRoom) yield break;
            var dids = new List<string>();
            foreach (int d in new[] { 3, 1, 0 }) { string v; if (decorChoice.TryGetValue(d, out v) && !string.IsNullOrEmpty(v) && v != NoOrnaments) dids.Add("\"" + v + "\""); }
            foreach (var g in decorAll ?? new DecorGoods[0]) if (g != null && g.decor != null && !g.owned && dids.Contains("\"" + g.decor.did + "\"")) { Debug.Log("[BBPC.Room] Decor: " + g.decor.did + " no es tuyo; compra no portada, no se guarda"); yield break; }
            busy = true; Spin(true);
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"type\":0,\"dids\":[" + string.Join(",", dids.ToArray()) + "],\"room_id\":\"" + roomId + "\"}";
            string resp = null; yield return frontend.Services.PostRoomAction(RecoveredReadContracts.RoomConfig, body, v => resp = v);
            Spin(false); busy = false;
            DecorEnvelope e = null; if (resp != null) { try { e = JsonUtility.FromJson<DecorEnvelope>(resp); } catch (Exception) { } }
            if (e == null || e.status != 1) { ShowError("vs_network_error", "Network error"); yield break; }
            Debug.Log("[BBPC.Room] room/config guardado result=" + (e.data != null ? e.data.result : -1));
            Kill(ref decor);
        }
    }
}
