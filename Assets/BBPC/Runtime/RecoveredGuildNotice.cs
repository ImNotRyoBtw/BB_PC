using System;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // GuildChangeDescriptionDialog ("Edit Clan Notice"), boton Edit de GuildMainDialog (solo lider/vice: bit EditDescription). Ghidra (VersusBattle/Online/Scripts/Guild/Dialog/GuildChangeDescriptionDialog*.c):
    // Start: CanSubmit = description.text != originalDesc; OKButton.enabled = CanSubmit y su imagen = enabledSprite (dcanniu, verde) / disabledSprite (anniuhui, gris); onValueChanged -> RefreshButton.
    // Cerrar (Close, <CancelClicked>d__14): si CanSubmit abre un TIPS (CreateDialog, leave_feedback_dialog_hint, Cancel/Accept) y solo con Accept cierra; sin cambios cierra directo.
    // Confirmar (<AttemptToSubmit>d__12): GuildHelper.PostDescription -> PostProfile(editType 1 = Description) POST guild/profile {client_id, guild_id, edit_type:1, new_str}. Dry-run (no se envia).
    // Pack local e5a8b3d0... = UiPackWorker.exe sobre heavydialog8_assets_all_ac397d08... raiz GuildChangeDescriptionDialog. Fotos originales: uploads\Clan 05-30-21 / 05-30-26 / 05-30-29.
    // Preview (Text rich) muestra el mismo texto que el InputField (foto: "Nightcord at" negro / "25:00" azul claro = markup del texto, no ajustes de codigo).
    public sealed partial class RecoveredFriendsDialog
    {
        public const string GuildNoticeMd5 = "e5a8b3d0f2c94c4aa7b1d6e0c8f2a359";
        private RecoveredUiTree noticeTree;

        private void ShowEditNotice()
        {
            if (noticeTree != null || mainData == null) return;
            var np = RecoveredUiPacks.Load(new RemoteSongFile { md5 = GuildNoticeMd5 });
            if (np == null) { Debug.LogWarning("[BBPC.Guild] GuildChangeDescriptionDialog: " + RecoveredUiPacks.LastError); return; }
            var tree = BuildDialog(np, "GuildChangeDescriptionDialog", GuildOverlay(), 1520); noticeTree = tree;
            var cvo = tree.Find("Canvas"); if (cvo != null && cvo.TryGetComponent<Canvas>(out var c2)) { c2.overrideSorting = true; c2.sortingOrder = 1520; }
            EnsureRaycasters(guildHolder);
            string orig = mainData.desc ?? ""; string gid = mainGuildId;
            var df = tree.Find("Description"); InputField inp = null; if (df != null) df.TryGetComponent<InputField>(out inp);
            var pv = tree.Find("Preview"); Text pvt = pv != null ? pv.GetComponent<Text>() : null; var ok = tree.Find("OKButton"); Button okb = ok != null ? ok.GetComponent<Button>() : null; Image oki = ok != null ? ok.GetComponent<Image>() : null;
            // El pack no serializa el InputField (solo su nombre de script): se crea sobre el nodo original con Preview (Text rich) como textComponent y multilinea (el original usa Raw/Preview del mismo nodo).
            if (inp == null && df != null && pvt != null) { inp = df.gameObject.AddComponent<InputField>(); inp.targetGraphic = df.GetComponent<Image>(); inp.textComponent = pvt; inp.lineType = InputField.LineType.MultiLineNewline; }
            Sprite on = null, off = null; foreach (var a in np.assets) { if (a.name == "dcanniu") on = RecoveredUiBuilder.Asset<Sprite>(np, a.id); else if (a.name == "anniuhui") off = RecoveredUiBuilder.Asset<Sprite>(np, a.id); }
            string cur = orig; Func<bool> canSubmit = () => cur != orig; // get_CanSubmit: description.text != originalDesc
            Action refresh = () => { bool cs = canSubmit(); if (okb != null) okb.enabled = cs; var sp = cs ? on : off; if (oki != null && sp != null) oki.sprite = sp; if (pvt != null) pvt.text = cur; };
            if (inp != null) { inp.text = orig; inp.onValueChanged.RemoveAllListeners(); inp.onValueChanged.AddListener(v => { cur = v; refresh(); }); }
            refresh(); Debug.Log("[BBPC.Guild] EditNotice: desc=" + orig.Length + " chars inp=" + (inp != null) + " preview=" + (pvt != null) + " ok=" + (okb != null) + " sprites=" + (on != null) + "/" + (off != null));
            Action leave = () => { Kill(ref noticeTree); };
            Wire(noticeTree, "Close", () =>
            {
                RecoveredSoundManager.PlayOneShot("SE_Tap");
                if (!canSubmit()) { leave(); return; }
                RecoveredTipsDialog.Show(frontend, GuildOverlay(), RecoveredLocalization.Text("leave_feedback_dialog_hint", "Are you sure to leave? Your changes won't be saved."), leave, null, true, 1700);
            });
            Wire(noticeTree, "OKButton", () => { if (!canSubmit()) return; GuildDry("guild/profile", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"edit_type\":1,\"new_str\":" + Q(cur) + "}"); leave(); });
        }
    }
}
