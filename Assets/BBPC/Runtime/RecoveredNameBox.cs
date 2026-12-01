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

        // inside=true: clan dentro del marco (guildDisplayType 1, el de las celdas de amigos/leaderboard en las fotos); false: GuildParent exterior.
        public static void Bind(Transform box, RecoveredCoverCache covers, RecoveredServerBox nb, string screenName, string guild, bool inside)
        {
            if (box == null) return;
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
