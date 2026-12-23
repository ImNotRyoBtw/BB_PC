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
            // Description = FixSizedScrollerSlider: la barra solo aparece si el texto no cabe.
            var area = Tx("Description"); var sc = area != null ? area.GetComponentInChildren<ScrollRect>(true) : null; var sl = area != null ? area.Find("Slider") : null;
            if (sc != null && sl != null && sl.TryGetComponent<Slider>(out var bar)) area.gameObject.AddComponent<RecoveredScrollerSlider>().Init(sc, bar);
            long? now = frontend.Services.CurrentServerTimestamp; string rem = now.HasValue ? RecoveredTimeText.RemainingString(se.end_ts - now.Value) : null;
            RecoveredRenameDialog.SetText(Tx("EndText"), string.IsNullOrEmpty(rem) ? RecoveredLocalization.Text("vs_season_end", "Season ended") : RecoveredLocalization.Text("ends_in", "Ends in") + " <color=#FEC53D>" + rem + "</color>");
            // RefreshData(VSSeasonModel) 0x273C1A4 recorre todos los rank_rewards: rModel = rewards[0] de la entrada con highlight == 1 (gana la ultima); marco = ultimo rewards[0].name_box; portada = SeasonCover (JSON "cover").
            RecoveredServerBox previewBox = null; RecoveredTaskReward shown = null; SongImage seasonCover = null;
            try
            {
                var lj = RecoveredReadContracts.Data<RecoveredSeasonDialog.ListJ>(se.raw);
                if (lj != null) seasonCover = lj.cover;
                if (lj != null && lj.rank_rewards != null)
                    foreach (var rw in lj.rank_rewards)
                    {
                        var first = rw != null && rw.rewards != null && rw.rewards.Length > 0 ? rw.rewards[0] : null; if (first == null) continue;
                        if (rw.highlight == 1) shown = first;
                        if (first.name_box != null) previewBox = first.name_box;
                    }
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.SeasonDisplay] rank_rewards: " + e.Message); }
            RefreshReward(shown, seasonCover);
            var pu = frontend.Account.ServerProfile != null ? frontend.Account.ServerProfile.user : null;
            RecoveredFrontend.ApplyProfileName(tree, frontend.Account.Profile != null ? frontend.Account.Profile.screen_name : "", previewBox ?? (pu != null ? pu.name_box : null), covers, pu != null && pu.guild != null ? pu.guild.guild_name : null, false);
            foreach (var go in tree.Objects.Values) if (go != null && (go.name == "EmoticonComponent" || go.name == "FriendButton")) go.SetActive(false);
            var db = tree.Find("DetailDialogButton"); if (db != null) { db.SetActive(!string.IsNullOrEmpty(detail)); RecoveredRenameDialog.Wire(db, () => RecoveredDetailDialog.Show(frontend, detail, 42)); }
            // detailDisplayButton (0xB8): activo si AppDynamicConfigManager.TryGetSeasonGuideModel(season actual) != null; click = IntroduceVideoManager.LoadVideoWithLoadingDialog(SeasonIntroductionLoader.TryShowCurrentSeasonIntroduction).
            var dd = tree.Find("DetailDisplayButton"); if (dd != null) { bool has = RecoveredSeasonIntroduction.HasGuide(frontend, se.season_id); dd.SetActive(has); if (has) { int sid = se.season_id; RecoveredRenameDialog.Wire(dd, () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); RecoveredSeasonIntroduction.Get(frontend).Open(sid, true); }); } }
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Close(); };
            RecoveredRenameDialog.Wire(tree.Find("OKButton"), close); RecoveredRenameDialog.Wire(tree.Find("Close"), close);
            Debug.Log("[BBPC.SeasonDisplay] abierto season=" + se.season_id + " desc=" + desc.Length + " detail=" + detail.Length);
        }

        // SeasonDisplayDialog.RefreshReward (0x273C554): tipo 5 (decor) y 2 (rol) muestran el nombre; el resto "x N" y la gema; con SeasonCover la imagen es la portada (280x280) sin calidad. Sin rModel ni portada, BFCover queda oculto.
        private void RefreshReward(RecoveredTaskReward reward, SongImage seasonCover)
        {
            var cover = tree.Find("BFCover"); var name = tree.Find("RewardNameText"); var num = tree.Find("RewardNumText");
            if (name != null) name.SetActive(false); if (num != null) num.SetActive(false);
            if (cover == null) return;
            bool portrait = seasonCover != null && (seasonCover.urls != null && seasonCover.urls.Length > 0 || !string.IsNullOrEmpty(seasonCover.uri));
            cover.SetActive(reward != null || portrait); if (reward == null && !portrait) return;
            var up = tree.Find("UpgradeIcon"); if (up != null) up.SetActive(false); // GetUnlockType = 0 salvo EX ya poseido (sin portar)
            SongImage image = portrait ? seasonCover : null; RecoveredServerRole role = null; float size = 280f; Texture gem = null;
            if (reward != null && reward.type == 5 && reward.decor != null) { Label(name, reward.decor.title); if (!portrait) image = reward.decor.cover; }
            else if (reward != null && reward.type == 2 && reward.role != null) { Label(name, reward.role.title); if (!portrait) { role = reward.role; image = role.icon; size = 210f; } }
            else if (reward != null)
            {
                Label(num, "x " + reward.quantity);
                if (!portrait) { var sprite = Resources.Load<Sprite>("RecoveredRewards606/Sprites/" + RecoveredRewardsDialog.GemSpriteName(reward.quantity)); if (sprite != null) gem = sprite.texture; }
            }
            var rarity = tree.Find("RarityIcon"); var source = Resources.Load<TextAsset>("RecoveredShop606/shop");
            if (source != null) RecoveredRarity.Apply(JsonUtility.FromJson<RecoveredUiData>(source.text), cover.GetComponent<Image>(), rarity != null ? rarity.GetComponent<Image>() : null, role, true);
            else if (rarity != null) rarity.SetActive(role != null);
            var icon = tree.Find("BFIcon"); if (icon == null || !icon.TryGetComponent<RawImage>(out var raw)) return;
            icon.SetActive(image != null || gem != null); if (gem != null) { raw.texture = gem; raw.enabled = true; return; }
            if (image == null) return;
            ((RectTransform)icon.transform).sizeDelta = new Vector2(size, size);
            var binding = icon.GetComponent<RecoveredCoverBinding>() ?? icon.AddComponent<RecoveredCoverBinding>(); binding.useAuthoredBox = true; binding.Bind(covers, image, raw, null, false, true);
        }
        private static void Label(GameObject go, string text) { if (go == null) return; go.SetActive(true); RecoveredRenameDialog.SetText(go.transform, text ?? ""); }

        private Transform Tx(string name) { var g = tree != null ? tree.Find(name) : null; return g != null ? g.transform : null; }
        private void Close() { if (tree != null) { RecoveredRenameDialog.Close(tree); tree = null; } }
    }
}
