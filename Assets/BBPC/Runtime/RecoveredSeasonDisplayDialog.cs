using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // VersusPanel.DetailButton (VersusPanel.__c.<Start>b__10_0, Ghidra 0x274C33C): Tracker click_season_notice_board + SE_Tap + DialogTool.CreateSeasonDisplayDialog -> SeasonDisplayDialog.RefreshData(VSSeasonModel).
    // Description/DescriptionDetail = PlayerPrefs "Pref.VS.Season.Description"/".Detail" (VSGameManager._RefreshSeasonInfoAsync_d__89: GET battle/season?season_id&need_description=1 cuando faltan; JSON "description"/"description_detail").
    // RefreshData(0x273C1A4): titleText = RankHelper.GetTitleI18NText; descriptionText = description; detailDialogButton activo solo si detail no vacio (abre SeasonDisplayDetailDialog);
    // endText = I18N("ends_in") + " <color=#FEC53D>" + restante + "</color>" o I18N("vs_season_end"). Prefab SeasonDisplayDialog de heavydialog8 (pack ac397d08).
    // NO portado: recompensa (RefreshReward: BFCover/RewardNameText/RewardNumText del primer rango con recompensa; aqui ocultos) y NameBox del jugador solo con nombre/marco propio.
    public sealed class RecoveredSeasonDisplayDialog : MonoBehaviour
    {
        public const string PackMd5 = "ac397d08de14acab93cedf684cf1eef2";
        private const string KeyDesc = "Pref.VS.Season.Description", KeyDetail = "Pref.VS.Season.Description.Detail";
        private RecoveredFrontend frontend; private RecoveredCoverCache covers; private RecoveredUiTree tree; private IDisposable wheel; private bool opening;
        public bool IsOpen => tree != null || opening;

        public void Initialize(RecoveredFrontend host) { frontend = host; covers = host.GetComponent<RecoveredCoverCache>() ?? host.gameObject.AddComponent<RecoveredCoverCache>(); }
        public void Open() { if (!IsOpen) StartCoroutine(OpenRoutine()); }

        private IEnumerator OpenRoutine()
        {
            opening = true;
            Debug.Log("[BBPC.SeasonDisplay] Tracker battle_mode/home/click_season_notice_board");
            var se = frontend.Services != null ? frontend.Services.Season : null;
            if (se == null) { Debug.LogWarning("[BBPC.SeasonDisplay] sin season: no se abre"); opening = false; yield break; }
            var page = frontend.Navigation.Pages[MainPage.Versus];
            try { wheel = RecoveredClaimLoading.Begin(page.Root.transform, frontend.PortraitCamera); } catch (Exception e) { Debug.LogWarning("[BBPC.SeasonDisplay] rueda: " + e.Message); }
            if (string.IsNullOrEmpty(PlayerPrefs.GetString(KeyDesc, "")))
            {
                // GET de lectura (RecoveredReadContracts.AllowsParameter permite need_description): la respuesta cruda se guarda en persistentDataPath/season_need_description.json.
                var pars = new Dictionary<string, string> { { "season_id", se.season_id.ToString(CultureInfo.InvariantCulture) }, { "need_description", "1" } };
                string body = null;
                yield return frontend.Services.FetchObserved(RecoveredReadContracts.Season, v => body = v, pars);
                if (body != null)
                {
                    try { System.IO.File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath, "season_need_description.json"), body); } catch { }
                    try
                    {
                        var d = RecoveredConfiguration.Parse(body).Values; object o;
                        if (d.TryGetValue("description", out o) && o is string) PlayerPrefs.SetString(KeyDesc, (string)o);
                        if (d.TryGetValue("description_detail", out o) && o is string) PlayerPrefs.SetString(KeyDetail, (string)o);
                        PlayerPrefs.Save();
                    }
                    catch (Exception e) { Debug.LogWarning("[BBPC.SeasonDisplay] respuesta no parseada: " + e.Message); }
                }
                else Debug.LogWarning("[BBPC.SeasonDisplay] GET battle/season need_description sin respuesta");
            }
            yield return null;
            try { Build(se); } catch (Exception e) { Debug.LogWarning("[BBPC.SeasonDisplay] Open fallo: " + e); Close(); }
            if (wheel != null) { wheel.Dispose(); wheel = null; }
            opening = false;
        }

        private void Build(RecoveredSeasonData se)
        {
            tree = RecoveredRenameDialog.Build(frontend, PackMd5, "SeasonDisplayDialog", 41); if (tree == null) return;
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            string desc = PlayerPrefs.GetString(KeyDesc, ""), detail = PlayerPrefs.GetString(KeyDetail, "");
            string title = RecoveredLocalization.Text("vs_season_num", "Season _$$_").Replace("_$$_", se.season_id.ToString(CultureInfo.InvariantCulture)); if (!string.IsNullOrEmpty(se.title)) title += "-" + se.title;
            RecoveredRenameDialog.SetText(Tx("TitleText"), title);
            RecoveredRenameDialog.SetText(Tx("DescriptionText"), desc);
            long? now = frontend.Services.CurrentServerTimestamp; string rem = now.HasValue ? RecoveredBattlePassHelpers.RemainingTime(se.end_ts - now.Value) : null;
            RecoveredRenameDialog.SetText(Tx("EndText"), string.IsNullOrEmpty(rem) ? RecoveredLocalization.Text("vs_season_end", "Season ended") : RecoveredLocalization.Text("ends_in", "Ends in") + " <color=#FEC53D>" + rem + "</color>");
            foreach (var n in new[] { "BFCover", "RewardNameText", "RewardNumText" }) { var g = tree.Find(n); if (g != null) g.SetActive(false); } // sin recompensa portada
            var pu = frontend.Account.ServerProfile != null ? frontend.Account.ServerProfile.user : null;
            RecoveredFrontend.ApplyProfileName(tree, frontend.Account.Profile != null ? frontend.Account.Profile.screen_name : "", pu != null ? pu.name_box : null, covers, pu != null && pu.guild != null ? pu.guild.guild_name : null, false);
            foreach (var go in tree.Objects.Values) if (go != null && (go.name == "EmoticonComponent" || go.name == "FriendButton")) go.SetActive(false);
            var db = tree.Find("DetailDialogButton"); if (db != null) { db.SetActive(!string.IsNullOrEmpty(detail)); RecoveredRenameDialog.Wire(db, () => RecoveredDetailDialog.Show(frontend, detail, 42)); }
            var dd = tree.Find("DetailDisplayButton"); if (dd != null) dd.SetActive(false); // sin campo en SeasonDisplayDialog (Ghidra): no se usa
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Close(); };
            RecoveredRenameDialog.Wire(tree.Find("OKButton"), close); RecoveredRenameDialog.Wire(tree.Find("Close"), close);
            Debug.Log("[BBPC.SeasonDisplay] abierto season=" + se.season_id + " desc=" + desc.Length + " detail=" + detail.Length);
        }

        private Transform Tx(string name) { var g = tree != null ? tree.Find(name) : null; return g != null ? g.transform : null; }
        private void Close() { if (tree != null) { RecoveredRenameDialog.Close(tree); tree = null; } }
    }
}
