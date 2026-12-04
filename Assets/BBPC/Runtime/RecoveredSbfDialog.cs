using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // SBFDialog ("SBF Available", lightdialog4 -> pack 6826a51f, UiPackWorker) mostrado por SBFPopupRegistry (MainRoomPopupManager, OncePerStartUp).
    // OJO: NO es el aviso "Bundle purchased. Go to check character?" (ese es JumpToBfDialog, ya portado en RecoveredShopScreen.OpenJumpToBf).
    // ShouldShowImpl 0x29157FC: ahora - HintTagHelper.LatestShowPanelTs >= 0 y alguna lotteryV2 con type==1, IsLotteryPoolNew(id) y alguna probability
    //   cuya rewards[0] sea rol (type 2) con role != null. CreateTaskFactory b__2_0 0x2915C48: GetSBFLotteryAndIndex (primera lottery type==1 y nueva; indice en la lista),
    //   primera probability valida -> TryShowSbfDialog + RefreshUI(pro); Close/Later -> cerrar; goToCheck -> NavigationBar.JumpToShopLuckyDrawArea(indice*451; el port usa la posicion real del panel) + Dismiss;
    //   luego SaveRecordedLotteryPool(id) y SetLatestShowPanelTs(ahora) y WaitForDismiss.
    public static class RecoveredSbfDialog
    {
        public const string PackMd5 = "6826a51f73d79e020fb2ef2a7881e7b9";
        private const string RecordedKey = "bbpc.hint.recorded_lottery_pools", TsKey = "bbpc.hint.latest_show_panel_ts";
        private static bool offered; // OncePerStartUp

        private static bool IsNew(string id) { return Array.IndexOf(PlayerPrefs.GetString(RecordedKey, "").Split(','), id) < 0; }
        private static void Record(string id) { if (!IsNew(id)) return; var cur = PlayerPrefs.GetString(RecordedKey, ""); PlayerPrefs.SetString(RecordedKey, cur.Length == 0 ? id : cur + "," + id); PlayerPrefs.Save(); }
        private static RecoveredProbability FirstRole(RecoveredRaffleZone z)
        {
            if (z?.probabilities == null) return null;
            foreach (var p in z.probabilities) if (p?.rewards != null && p.rewards.Length > 0 && p.rewards[0] != null && p.rewards[0].type == 2 && p.rewards[0].role != null) return p;
            return null;
        }

        // Llamado al terminar la carga de la tienda (ShopManager precarga al inicio). force = BBPC_TEST_SBF=1 (solo prueba): ignora lo ya visto.
        public static void Offer(RecoveredFrontend f, RecoveredShopPayload store, RecoveredCoverCache covers)
        {
            if (offered || f == null || store?.lottery_zone_v2 == null) return;
            offered = true;
            f.StartCoroutine(Run(f, store, covers));
        }

        private static IEnumerator Run(RecoveredFrontend f, RecoveredShopPayload store, RecoveredCoverCache covers)
        {
            bool force = Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_TEST_SBF") == "1";
            var zones = store.lottery_zone_v2; RecoveredRaffleZone zone = null; RecoveredProbability prob = null; int index = 0;
            for (int i = 0; i < zones.Length; i++)
            {
                var z = zones[i];
                if (z == null || z.type != 1 || string.IsNullOrEmpty(z.id) || !(force || IsNew(z.id))) continue;
                var p = FirstRole(z); if (p == null) continue;
                zone = z; prob = p; index = i; break;
            }
            Debug.Log("[BBPC.Sbf] zonas=" + zones.Length + " candidata=" + (zone != null ? zone.id : "ninguna") + " force=" + force);
            if (zone == null) yield break;
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (!force && now - long.Parse(PlayerPrefs.GetString(TsKey, "0")) < 0) yield break;
            // MainRoomPopupManager.CheckAndShow corre con la sala principal visible: esperar a Home.
            float give = Time.unscaledTime + 240f;
            while (Time.unscaledTime < give && (f.Navigation == null || f.Navigation.Current != MainPage.Home)) yield return null;
            if (f.Navigation == null || f.Navigation.Current != MainPage.Home) yield break;
            Show(f, zone, prob, index, covers);
        }

        public static RecoveredUiTree Show(RecoveredFrontend f, RecoveredRaffleZone zone, RecoveredProbability prob, int index, RecoveredCoverCache covers)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            var scene = pack != null ? Array.Find(pack.scenes, s => s.name == "SBFDialog") : null;
            if (scene == null) { Debug.LogWarning("[BBPC.Sbf] SBFDialog: " + RecoveredUiPacks.LastError); return null; }
            var tree = RecoveredUiBuilder.Build(pack, scene, f.transform, f.PortraitCamera);
            var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
            RecoveredShopDialogs.Layer(root, 900);
            var role = prob.rewards[0].role;
            // RefreshUI: BfNameText = pro.title o, si vacio, reward.role.title.
            var nameT = RecoveredShopDialogs.Find(tree, "BfNameText");
            if (nameT != null && nameT.TryGetComponent<Text>(out var nt)) nt.text = !string.IsNullOrEmpty(prob.title) ? prob.title : (role.title ?? "");
            // BFCoverComponent.UpdateRole(500,500,...): portada = pro.cover o el icono del rol; rareza/fondo con los sprites del propio prefab.
            var cover = RecoveredShopDialogs.Find(tree, "BFCover");
            var rarity = RecoveredShopDialogs.Find(tree, "RarityIcon");
            RecoveredRarity.Apply(pack, cover != null ? cover.GetComponent<Image>() : null, rarity != null ? rarity.GetComponent<Image>() : null, role);
            foreach (var n in new[] { "UpgradeIcon", "Upgrade", "MAX" }) { var t = RecoveredShopDialogs.Find(tree, n); if (t != null) t.gameObject.SetActive(false); } // GetUnlockType de un rol sin poseer: ningun marcador
            var icon = RecoveredShopDialogs.Find(tree, "BFIcon");
            var img = prob.cover != null ? prob.cover : role.icon;
            if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && img != null)
            {
                icon.gameObject.SetActive(true);
                var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>();
                b.useAuthoredBox = true; b.fitBox = ((RectTransform)icon).sizeDelta;
                b.Bind(covers, img, raw, null, false, true);
            }
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "Close"), close);
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "Later"), close);
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "PlaySoonButton "), () =>
            {
                Debug.Log("[BBPC.Sbf] goToCheck index=" + index);
                close(); f.Navigation.Select(MainPage.Shop); f.ShopScreen?.JumpToLuckyDrawArea(index);
            });
            // Tras mostrarlo: SaveRecordedLotteryPool(id) y SetLatestShowPanelTs(ahora).
            Record(zone.id); PlayerPrefs.SetString(TsKey, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()); PlayerPrefs.Save();
            Debug.Log("[BBPC.Sbf] SBFDialog abierto lottery=" + zone.id + " role=" + role.rid + " nombre=" + (nt0(nameT)));
            return tree;
        }
        private static string nt0(Transform t) { return t != null && t.TryGetComponent<Text>(out var x) ? x.text : ""; }
    }
}
