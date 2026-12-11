using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // NameBoxComponent compartido (celdas de amigos, leaderboard...). Ghidra NameBoxComponent.RefreshBorder(BoxModel) 0x2C386A4/0x2D38...:
    //  - marco por defecto (BoxModel.IsDefaultNameBox o sin modelo): borderImage.enabled=false y nameText.color=blanco.
    //  - si no: borderImage.enabled=false, nameText.color=GetColorByText(), sprite del marco + Image.type=BoxModel.GetImageType (draw_info.type);
    //    NO hay SetNativeSize ni cambio de rect: el Image ocupa el rect del NameBoxComponent authored (lo estira el Image Simple/Sliced).
    //  - NameParent (VerticalLayoutGroup): GuildParent (clan, Inside) arriba + NameText debajo (LayoutElement flexible).
    //  - RefreshGuild: GuildInfo.Refresh(nombre, shouldShow = guildDisplayType==Inside) -> GameObject.SetActive + texto.
    public static class RecoveredNameBox
    {
        public static bool IsDefault(RecoveredServerBox nb) { return nb == null || string.IsNullOrEmpty(nb.box_id) || nb.box_id == "__DEFAULT_BOX__"; }


        // RankImageComponent.SetSprite(sprite, rank) + SetText(rank_num) (Ghidra 0x2C33CF4 / 0x2C33E18): Image solo si rank<800, GodImage si >=800 (sprites en ApplyGodSprites);
        // NumText (GodImage/NumText): oculto si rank_num<1; si no texto=num, fontSize 200 (num<100) / 150, color (1,1,.7) si num<10 o (1,.85,0).
        public static void ApplyRank(Transform rg, int rank, int level, int rankNum)
        {
            if (rg == null) return;
            var sprite = rank > 0 ? Resources.Load<Sprite>("Recovered606/Sprites/RankIcon_" + RecoveredVsHome.RankIconName(rank, level)) : null;
            rg.gameObject.SetActive(sprite != null);
            if (sprite == null) return;
            var img = rg.GetComponent<Image>(); if (img != null) { img.sprite = sprite; img.enabled = rank < 800; }
            var god = rg.Find("GodImage"); if (god != null) { god.gameObject.SetActive(rank >= 800); if (rank >= 800) RecoveredSeasonDialog.ApplyGodSprites(god, 0f); }
            var nt = rg.Find("GodImage/NumText");
            if (nt != null && nt.TryGetComponent<Text>(out var tx))
            {
                if (rankNum < 1) nt.gameObject.SetActive(false);
                else { nt.gameObject.SetActive(true); tx.text = rankNum.ToString(); tx.fontSize = rankNum < 100 ? 200 : 150; tx.color = rankNum < 10 ? new Color(1f, 1f, 0.7f, 1f) : new Color(1f, 0.85f, 0f, 1f); }
            }
        }

        // inside=true: clan dentro del marco (guildDisplayType 1, el de las celdas de amigos/leaderboard en las fotos); false: GuildParent exterior.
        public static void Bind(Transform box, RecoveredCoverCache covers, RecoveredServerBox nb, string screenName, string guild, bool inside)
        {
            if (box == null) return;
            // FriendOrEmojiComponent.Awake (Ghidra 0x2D884F0): friendButton y emoticonComponent se desactivan al instanciar; solo RefreshFriendOrEmoji (no llamado en intro/BFNamebox) los reactiva.
            var foe = box.Find("FriendOrEmoji");
            if (foe != null) { var fbt = foe.Find("FriendButton"); if (fbt != null) fbt.gameObject.SetActive(false); var emo = foe.Find("EmoticonComponent"); if (emo != null) emo.gameObject.SetActive(false); }
            var nameT = box.Find("NameParent/NameText");
            // RefreshNameText: el texto se activa solo si el nombre no esta vacio; color = GetColorByText (blanco sin modelo).
            if (nameT != null && nameT.TryGetComponent<Text>(out var nt)) { nt.text = screenName ?? ""; nt.gameObject.SetActive(!string.IsNullOrEmpty(screenName)); nt.color = nb == null ? Color.white : nb.NameColor(); }
            if (box.TryGetComponent<Image>(out var img))
            {
                if (IsDefault(nb) || nb.fore_box == null) { var bb0 = box.GetComponent<RecoveredCoverBinding>() ?? box.gameObject.AddComponent<RecoveredCoverBinding>(); bb0.BindSprite(covers, null, img); img.enabled = false; img.sprite = null; } // BindSprite(null) invalida descargas pendientes de un bind anterior
                else { var bb = box.GetComponent<RecoveredCoverBinding>() ?? box.gameObject.AddComponent<RecoveredCoverBinding>(); bb.BindSprite(covers, nb.fore_box, img); }
            }
            bool has = !string.IsNullOrEmpty(guild);
            var gi = box.Find("NameParent/GuildParent/Horizontal"); var go = box.Find("GuildParent/Horizontal");
            if (gi != null) { gi.gameObject.SetActive(inside && has); var t = gi.Find("GuildTextInside"); if (t != null && t.TryGetComponent<Text>(out var g)) g.text = guild ?? ""; }
            if (go != null) { go.gameObject.SetActive(!inside && has); var t = go.Find("GuildTextOutside"); if (t != null && t.TryGetComponent<Text>(out var g)) g.text = guild ?? ""; }
            var np = box.Find("NameParent") as RectTransform; if (np != null) LayoutRebuilder.ForceRebuildLayoutImmediate(np);
        }
    }
}
