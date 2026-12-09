using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // ChangeBorderDialog (lightdialog9, pack 16abc1e3...): rejilla de BorderButton (NameBoxComponent con el marco), el primero = "Sin marco" (BoxModel nulo, __DEFAULT_BOX__)
    // y despues UserNameManager.boxModels (GET /beatmusic/user/box/list). Tocar un marco solo lo SELECCIONA (useId, check GetImage); el POST type=1 {box_id,client_id}
    // sale al CERRAR (LoadData_b__5_0) si useId != caja actual (ChangeBorder). Nunca se envia en pruebas (BBPC_DRYRUN_TEAM=1 lo omite con log).
    public static class RecoveredNameFrameDialog
    {
        public const string DefaultBox = "__DEFAULT_BOX__";

        public static void Open(RecoveredFrontend f, Action changed)
        {
            var tree = RecoveredRenameDialog.Build(f, RecoveredRenameDialog.BorderMd5, "ChangeBorderDialog", 900); if (tree == null) return;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredRenameDialog.BorderMd5 });
            var cellScene = pack != null ? Array.Find(pack.scenes, s => s.name == "BorderButton") : null;
            if (cellScene == null) { Debug.LogWarning("[BBPC.NameChange] BorderButton: " + RecoveredUiPacks.LastError); RecoveredRenameDialog.Close(tree); return; }
            RecoveredRenameDialog.SetText(tree.Find("TitleText")?.transform, RecoveredLocalization.Text("change_name_frame", "Change Name Frame"));
            var content = tree.Find("Content"); var covers = f.GetComponent<RecoveredCoverCache>() ?? f.gameObject.AddComponent<RecoveredCoverCache>();
            var user = f.Account.ServerProfile != null ? f.Account.ServerProfile.user : null;
            string currentId = user != null && user.name_box != null && !string.IsNullOrEmpty(user.name_box.box_id) ? user.name_box.box_id : DefaultBox;
            string useId = currentId; var spawned = new List<GameObject>(); Action refresh = null;
            string userName = f.Account.Profile != null ? f.Account.Profile.screen_name ?? "" : "";
            refresh = () =>
            {
                foreach (var g in spawned) if (g != null) { g.SetActive(false); UnityEngine.Object.Destroy(g); }
                spawned.Clear();
                if (content == null) return;
                // BorderButton.Refresh(model, id): getImage activo si id == box_id; texto = box_title (nulo = "no_name_border"); color = GetColorByText (TryParseHtmlString, si no blanco); marco = fore_box.
                var entries = new List<RecoveredRenameDialog.RecoveredBoxItem> { null };
                if (RecoveredRenameDialog.Boxes != null) entries.AddRange(RecoveredRenameDialog.Boxes);
                foreach (var model in entries)
                {
                    var cell = RecoveredUiBuilder.Build(pack, cellScene, content.transform, f.PortraitCamera); RecoveredUiBuilder.UseAuthoredLayoutRoot(cell, "BorderButton", content.transform); spawned.Add(cell.Root); cell.Root.SetActive(true);
                    string boxId = model == null ? DefaultBox : model.box_id;
                    var get = cell.Find("GetImage"); if (get != null) get.SetActive(boxId == useId);
                    var box = cell.Find("NameBoxComponent");
                    foreach (var t in cell.Root.GetComponentsInChildren<Text>(true))
                        if (t.name == "NameText") { t.supportRichText = false; t.text = model == null ? RecoveredLocalization.Text("no_name_border", "No Frame") : model.box_title ?? ""; Color c; t.color = model != null && ColorUtility.TryParseHtmlString(model.color, out c) ? c : Color.white; }
                    foreach (var tr in cell.Root.GetComponentsInChildren<Transform>(true)) if (tr.name == "GuildParent" || tr.name == "FriendOrEmoji" || tr.name == "rankingText") tr.gameObject.SetActive(false);
                    if (box != null && box.TryGetComponent<Image>(out var img))
                    {
                        if (model != null && model.fore_box != null) { var bb = box.GetComponent<RecoveredCoverBinding>() ?? box.AddComponent<RecoveredCoverBinding>(); bb.BindSprite(covers, model.fore_box, img); }
                        else img.enabled = false;
                    }
                    var captured = boxId;
                    RecoveredRenameDialog.Wire(cell.Root, () => { useId = captured; refresh(); });
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)content.transform);
            };
            refresh();
            RecoveredRenameDialog.Wire(tree.Find("CloseButton"), () =>
            {
                RecoveredRenameDialog.Close(tree);
                if (useId != currentId) f.StartCoroutine(Change(f, useId, changed));
            });
            Debug.Log("[BBPC.NameChange] ChangeBorderDialog abierto cajas=" + (RecoveredRenameDialog.Boxes != null ? RecoveredRenameDialog.Boxes.Count : 0) + " actual=" + currentId);
        }

        // ChangeBorderDialog.ChangeBorder (d__9): UpdateNameBoxAsync -> POST profile/v2 {box_id, client_id, type:1}; luego ShowResultDialog con la misma tabla del nombre.
        private static IEnumerator Change(RecoveredFrontend f, string boxId, Action changed)
        {
            string json = "{\"box_id\":" + RecoveredRenameDialog.Quote(boxId) + ",\"client_id\":\"" + Guid.NewGuid().ToString("N") + "\",\"type\":1}";
            int? result = null;
            if ((Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_DRYRUN_TEAM") == "1")) { Debug.Log("[BBPC.Profile] DRYRUN POST profile/v2 body=" + json + " (sin POST)"); result = 6; }
            else yield return f.Services.PostProfileChange(json, r => result = r);
            RecoveredRenameDialog.Info(f, RecoveredLocalization.Text("nickname_change", "Change"), RecoveredRenameDialog.ResultText(result), false);
            if (result == 0 && changed != null) changed();
        }
    }
}
