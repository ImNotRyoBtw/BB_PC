using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // GetRewardDialog (lightdialog6): RewardDisplay.views = {1,2,7,10 -> BFCover (BFCoverPresenter), 3 -> NameBoxComponent, 4 -> KeepStar,
    // 5 -> DecorCover, 8 -> StarBooster, 12 -> BFTicket}. Tipos sin vista (11, 15-17, 6/9...) no pintan nada (RewardDisplay.RefreshUI retorna).
    // cancelButton = null en el prefab: solo hay GetButton (doneButton = closeButton). No hay 2o boton.
    public static class RecoveredGetRewardView
    {
        private static Transform P(Transform root, string path) { return root == null ? null : root.Find(path); }

        // mask = GetRewardDialog/MaskImage del arbol ya construido; deja activa solo la vista del tipo.
        public static void Bind(RecoveredFrontend frontend, RecoveredUiData data, Transform mask, RecoveredTaskReward reward)
        {
            foreach (var n in new[] { "BFCover", "DecorCover", "NameBoxComponent", "KeepStar", "StarBooster", "BFTicket" }) { var a = P(mask, n); if (a != null) a.gameObject.SetActive(false); }
            var label = P(mask, "NameText").GetComponent<Text>(); label.text = "";
            var cache = frontend.GetComponent<RecoveredCoverCache>() ?? frontend.gameObject.AddComponent<RecoveredCoverCache>();
            switch ((RecoveredRewardType)reward.type)
            {
                case RecoveredRewardType.Diamond: // GetHintText = cantidad; sprite DiamondSpriteHelper
                    {
                        label.text = reward.quantity.ToString();
                        var cover = P(mask, "BFCover"); cover.gameObject.SetActive(true); cover.GetComponent<Image>().enabled = false;
                        foreach (var n in new[] { "RarityIcon", "UpgradeIcon" }) P(cover, n).gameObject.SetActive(false);
                        var icon = P(cover, "BFIcon"); icon.gameObject.SetActive(true); icon.GetComponent<RawImage>().enabled = false;
                        var g = new GameObject("Diamond", typeof(RectTransform), typeof(Image)); var rr = (RectTransform)g.transform; rr.SetParent(icon, false); rr.anchorMin = Vector2.zero; rr.anchorMax = Vector2.one; rr.sizeDelta = Vector2.zero;
                        var im = g.GetComponent<Image>(); im.sprite = RecoveredRewardSprites.Diamond(reward.quantity); im.preserveAspect = true;
                        break;
                    }
                case RecoveredRewardType.Role:
                    {
                        label.text = reward.role != null ? reward.role.title ?? "" : "";
                        var cover = P(mask, "BFCover"); cover.gameObject.SetActive(true); ((RectTransform)cover).sizeDelta = new Vector2(400, 520);
                        var ri = P(cover, "RarityIcon"); RecoveredRarity.Apply(data, cover.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, reward.role);
                        var up = P(cover, "UpgradeIcon"); if (up != null) up.gameObject.SetActive(false);
                        var raw = P(cover, "BFIcon").GetComponent<RawImage>(); raw.gameObject.SetActive(true);
                        if (reward.role != null && reward.role.icon != null) { var rb = cover.gameObject.AddComponent<RecoveredCoverBinding>(); rb.fitBox = new Vector2(400, 520); /* RewardDisplay.referencedSize (lightdialog6) */ rb.Bind(cache, reward.role.icon, raw, null, true, true); }
                        break;
                    }
                case RecoveredRewardType.Emoticon: // BFCoverPresenter case 7: portada = emoticon.cover, marco = qualityBgDict[0]; hint = decor?.title (null) -> ""
                    CoverOnly(mask, data, cache, reward.emoticon != null ? reward.emoticon.cover : null, 0, false); break;
                case RecoveredRewardType.EntryEffect: // case 10: UpdateTexture(cover) + UpdateQualityIcon(rarity); hint = entry_effect.title
                    label.text = reward.entry_effect != null ? reward.entry_effect.title ?? "" : "";
                    CoverOnly(mask, data, cache, reward.entry_effect != null ? reward.entry_effect.cover : null, reward.entry_effect != null ? reward.entry_effect.rarity : 0, true); break;
                case RecoveredRewardType.Border:
                    {
                        label.text = reward.name_box != null ? reward.name_box.box_title ?? "" : "";
                        var nb = P(mask, "NameBoxComponent"); nb.gameObject.SetActive(reward.name_box != null);
                        foreach (var p in new[] { "NameParent/NameText", "rankingText", "FriendOrEmoji", "GuildParent", "NameParent/GuildParent" }) { var a = P(nb, p); if (a != null) a.gameObject.SetActive(false); }
                        nb.gameObject.AddComponent<RecoveredCoverBinding>().BindLocalSprite(cache, reward.name_box != null ? reward.name_box.fore_box : null, nb.GetComponent<Image>());
                        break;
                    }
                case RecoveredRewardType.Decor:
                    {
                        label.text = reward.decor != null ? reward.decor.title ?? "" : "";
                        var dc = P(mask, "DecorCover"); dc.gameObject.SetActive(true); dc.GetComponent<Image>().enabled = false;
                        var loc = P(dc, "IconImage").GetComponent<Image>(); loc.sprite = RecoveredRewardSprites.DecorLocation(reward.decor); loc.gameObject.SetActive(true); loc.enabled = loc.sprite != null;
                        dc.gameObject.AddComponent<RecoveredCoverBinding>().BindLocalTexture(cache, reward.decor != null ? reward.decor.icon : null, P(dc, "DecorIcon").GetComponent<RawImage>(), new Vector2(400, 520));
                        break;
                    }
                case RecoveredRewardType.StarShield:
                case RecoveredRewardType.StarBooster:
                    {
                        // KeepStar/StarBooster: titulo y explicacion authored (LocalizedText); cantidad en CountText ("x2" en la captura original).
                        bool shield = reward.type == (int)RecoveredRewardType.StarShield;
                        var st = P(mask, shield ? "KeepStar" : "StarBooster"); st.gameObject.SetActive(true);
                        var title = P(st, "TitleText"); if (title != null) title.GetComponent<Text>().text = RecoveredLocalization.Text(shield ? "star_keeper" : "star_booster", shield ? "Keep Star Card" : "Star Booster Card");
                        var show = P(st, "ShowText"); if (show != null) show.GetComponent<Text>().text = RecoveredLocalization.Text(shield ? "star_keeper_explain" : "star_booster_explain", "");
                        var count = P(st, "CountText"); if (count != null) count.GetComponent<Text>().text = "x" + reward.quantity;
                        break;
                    }
                case RecoveredRewardType.BFDrawTicket:
                    {
                        var tk = P(mask, "BFTicket"); tk.gameObject.SetActive(true);
                        P(tk, "CardRawImage").GetComponent<Image>().sprite = RecoveredRewardSprites.Ticket(reward.quantity, true);
                        P(tk, "TitleText").GetComponent<Text>().text = RecoveredLocalization.Text("bf_ticket", "BF TICKET");
                        P(tk, "ShowText").GetComponent<Text>().text = RecoveredLocalization.Text("bf_ticket_desc", "");
                        P(tk, "CountText").GetComponent<Text>().text = "x" + reward.quantity;
                        break;
                    }
                default: break; // sin vista original: no se inventa texto
            }
            if (reward.cover != null && IsCoverType(reward.type)) // RewardDisplay.CheckAndUseCoverModelIfExists
            {
                var cover = P(mask, "BFCover"); cover.gameObject.SetActive(true); ((RectTransform)cover).sizeDelta = new Vector2(400, 520);
                cover.GetComponent<Image>().enabled = false;
                foreach (var n in new[] { "RarityIcon", "UpgradeIcon" }) P(cover, n).gameObject.SetActive(false);
                var icon = P(cover, "BFIcon").GetComponent<RawImage>(); var fb = icon.transform.Find("Diamond");
                cover.gameObject.AddComponent<RecoveredCoverBinding>().Bind(cache, reward.cover, icon, fb == null ? null : fb.gameObject, true, true);
            }
        }
        private static bool IsCoverType(int t) { return Array.IndexOf(new[] { 1, 2, 3, 4, 5, 7, 8, 10, 12 }, t) >= 0; }

        private static void CoverOnly(Transform mask, RecoveredUiData data, RecoveredCoverCache cache, SongImage image, int rarity, bool quality)
        {
            var cover = P(mask, "BFCover"); cover.gameObject.SetActive(true); ((RectTransform)cover).sizeDelta = new Vector2(400, 520);
            var up = P(cover, "UpgradeIcon"); if (up != null) up.gameObject.SetActive(false);
            var ri = P(cover, "RarityIcon");
            RecoveredRarity.Apply(data, cover.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, quality ? new RecoveredServerRole { rarity_v2 = rarity } : null, true);
            var raw = P(cover, "BFIcon").GetComponent<RawImage>(); raw.gameObject.SetActive(true);
            if (image != null) cover.gameObject.AddComponent<RecoveredCoverBinding>().Bind(cache, image, raw, null, true, true);
        }
    }
}
