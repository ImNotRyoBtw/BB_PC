using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // SeasonDialogWithKeepSake (RankBar.RewardButton -> RankBar.__c.<RefreshRankBar>b__30_0 -> Tracker click_show_rank_reward + DialogTool.CreateSeasonDialog(season) con
    // keepsake_tasks_id != "" + RefreshData + Show). Prefab original en heavydialog7_assets_all_33fcd04f (APK), convertido con UiPackWorker (BBPC_UI_DEPS = toastmessage_assets_all_0a2378bc,
    // que contiene los MonoScript externos) a StreamingAssets/Recovered606/UiPacks/33fcd04f...; escenas SeasonDialogWithKeepSake, RewardBar, KeepsakeRewardBar.
    // SeasonDialogWithKeepSake.RefreshData (Ghidra 0x2A3E950): titleText = "vs_season_num"[+"-"+title]; por cada VSRankRewardModel con rewards.Count>0 o rank==800 se instancia un RewardBar
    // (RewardBar.Refresh 0x272F020) bajo rewTransform y rewTransform.sizeDelta = (0, n*163). Start: SetTabActive(tab==tabInfos[index=0]).
    // No portado: pestana Keepsake (GET battle/keepsake/tasks: sin params ni respuesta capturados), MoreButton/Leaderboard de Beat God (IntroDialog), UpgradeIcon (OwnRolesManager.GetUnlockType),
    // particulas de RankEffectController, marca del rango actual (el original no la tiene: RewardBar.Refresh solo apaga borderImage).
    public sealed class RecoveredSeasonDialog : MonoBehaviour
    {
        public const string PackMd5 = "33fcd04fc9e4c4ba8f554ffe8f08e5b9";
        public sealed class RankJ { public int rank, level, star, rank_num; }
        public sealed class RewardJ { public RankJ rank_info; public RecoveredTaskReward[] rewards; public int status, highlight; public string rank_description, reward_description; }
        public sealed class ListJ { public RewardJ[] rank_rewards; public SongImage cover; } // cover = VSSeasonModel.SeasonCover

        private RecoveredFrontend frontend; private RecoveredCoverCache covers; private RecoveredUiTree tree, template; private RecoveredUiData pack; private IDisposable wheel; private bool opening;
        public bool IsOpen => tree != null || opening;

        public void Initialize(RecoveredFrontend host) { frontend = host; covers = host.GetComponent<RecoveredCoverCache>() ?? host.gameObject.AddComponent<RecoveredCoverCache>(); }

        public void Open() { if (!IsOpen) StartCoroutine(OpenRoutine()); }

        private IEnumerator OpenRoutine()
        {
            opening = true;
            var se = frontend.Services != null ? frontend.Services.Season : null;
            if (se == null || string.IsNullOrEmpty(se.raw)) { Debug.LogWarning("[BBPC.SeasonDialog] sin season: no se abre"); opening = false; yield break; }
            var page = frontend.Navigation.Pages[MainPage.Versus];
            try { wheel = RecoveredClaimLoading.Begin(page.Root.transform, frontend.PortraitCamera); } catch (Exception e) { Debug.LogWarning("[BBPC.SeasonDialog] rueda: " + e.Message); }
            yield return null; // deja pintar la rueda antes de cargar el pack
            var t0 = System.Diagnostics.Stopwatch.StartNew();
            RewardJ[] list = null; UiScene barScene = null;
            try { list = Build(page, se, out barScene); }
            catch (Exception e) { Debug.LogWarning("[BBPC.SeasonDialog] Open fallo: " + e); Destroy_(); }
            if (list != null && barScene != null)
            {
                var content = tree.Find("Content"); // el primero con GridLayoutGroup = rewTransform (Tabs/Rank/Scroll Rect/Viewport/Content)
                foreach (var go in tree.Objects.Values) if (go != null && go.name == "Content" && go.GetComponent<GridLayoutGroup>() != null) content = go;
                int n = 0; yield return null;
                var holder = new GameObject("RewardBarTemplate", typeof(RectTransform)); holder.SetActive(false); holder.transform.SetParent(tree.Root.transform, false);
                RectTransform rt = content != null ? (RectTransform)content.transform : null;
                if (rt != null)
                {
                    template = RecoveredUiBuilder.Build(pack, barScene, holder.transform, frontend.PortraitCamera); RecoveredUiBuilder.UseAuthoredLayoutRoot(template, "RewardBar", holder.transform);
                    foreach (var r in list)
                    {
                        if (tree == null) break;
                        if (!((r.rewards != null && r.rewards.Length > 0) || (r.rank_info != null && r.rank_info.rank == 800))) continue;
                        try { var bar = Instantiate(template.Root, rt, false); bar.name = "RewardBar"; bar.SetActive(true); RefreshBar(bar.transform, r); n++; } catch (Exception e) { Debug.LogWarning("[BBPC.SeasonDialog] barra: " + e.Message); }
                        yield return null; // una barra por frame (sin hitches)
                    }
                    rt.sizeDelta = new Vector2(0, n * 163f); // SetSizeDelta(0, count*163)
                }
                Debug.Log("[BBPC.SeasonDialog] abierto season=" + se.season_id + " barras=" + n + " ms=" + t0.ElapsedMilliseconds);
            }
            if (wheel != null) { wheel.Dispose(); wheel = null; }
            opening = false;
        }

        private RewardJ[] Build(RecoveredUiTree page, RecoveredSeasonData se, out UiScene barScene)
        {
            barScene = null;
            ListJ lj = null; // SongCatalog.Read (lector propio de los contratos: soporta Nullable/Dictionary que JsonUtility ignora)
            try { lj = RecoveredReadContracts.Data<ListJ>(se.raw); } catch (Exception) { try { lj = SongCatalog.Read<ListJ>(se.raw); } catch (Exception e) { Debug.LogWarning("[BBPC.SeasonDialog] rank_rewards: " + e.Message); } }
            var rr = lj != null ? lj.rank_rewards : null;
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            if (pack == null) { Debug.LogWarning("[BBPC.SeasonDialog] " + RecoveredUiPacks.LastError); return null; }
            var scene = Array.Find(pack.scenes, s => s.name == "SeasonDialogWithKeepSake"); barScene = Array.Find(pack.scenes, s => s.name == "RewardBar");
            if (scene == null || barScene == null) { Debug.LogWarning("[BBPC.SeasonDialog] escena ausente"); return null; }
            tree = RecoveredUiBuilder.Build(pack, scene, page.Root.transform, frontend.PortraitCamera);
            tree.Root.transform.SetAsLastSibling();
            // La raiz authored es un Canvas con RectTransform de tamano 0 (pantalla completa en el original): se estira sobre el contenedor.
            var cgo = tree.Find("SeasonDialogWithKeepSake");
            if (cgo != null)
            {
                cgo.transform.SetParent(tree.Root.transform, false);
                if (cgo.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = 40; }
                var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0);
            }
            var close = tree.Find("CloseButton");
            if (close != null && close.TryGetComponent<Button>(out var cb)) { cb.interactable = true; cb.onClick.RemoveAllListeners(); cb.onClick.AddListener(Destroy_); }
            // SeasonDialogWithKeepSake.Start: SetTabActive(tab, tab == tabInfos[index = 0]) -> Rank activa (contenido + backImage, boton no interactivo); Keepsake off.
            // LocalizedText de los botones de pestana (typetree heavydialog7): vs_rank_rewards / collection_tab_title.
            Label("RankButton", "vs_rank_rewards", "Rank Reward"); Label("KeepsakeButton", "collection_tab_title", "Keepsake");
            SetTab(false);
            string title = Fmt("vs_season_num", "Season _$$_", se.season_id); if (!string.IsNullOrEmpty(se.title)) title += "-" + se.title;
            foreach (var go in tree.Objects.Values) if (go != null && go.name == "TitleText" && go.TryGetComponent<Text>(out var tt)) { tt.supportRichText = false; tt.text = title; }
            return rr ?? new RewardJ[0];
        }

        // SeasonDialogWithKeepSake.SetTabActive: contenido + backImage de la pestana activa, su boton no interactuable. Keepsake: carga perezosa al activarse (SeasonDialogKeepsakeTab.OnEnable).
        private bool keepsakeLoading, keepsakeLoaded;
        private void SetTab(bool keepsake)
        {
            Tab("RankButton", "Rank", !keepsake); Tab("KeepsakeButton", "Keepsake", keepsake);
            var rb = tree.Find("RankButton"); if (rb != null && rb.TryGetComponent<Button>(out var rbt)) rbt.onClick.AddListener(() => SetTab(false));
            var kb = tree.Find("KeepsakeButton"); if (kb != null && kb.TryGetComponent<Button>(out var kbt)) kbt.onClick.AddListener(() => SetTab(true));
            if (!keepsake || keepsakeLoading || keepsakeLoaded) return;
            var se = frontend.Services.Season; string id = se != null ? se.keepsake_tasks_id : null;
            if (string.IsNullOrEmpty(id)) { Debug.Log("[BBPC.Keepsake] season sin keepsake_tasks_id"); return; }
            keepsakeLoading = true; StartCoroutine(LoadKeepsake(id));
        }

        private IEnumerator LoadKeepsake(string id)
        {
            var t = tree;
            yield return RecoveredKeepsakeTab.Load(frontend, tree, pack, covers, id, () => tree == t && t != null);
            keepsakeLoading = false; keepsakeLoaded = tree == t;
        }

        private void Label(string button, string key, string fallback)
        {
            var b = tree.Find(button); var t = b != null ? b.transform.Find("RankRewardText") : null;
            if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = RecoveredLocalization.Text(key, fallback);
        }

        private void Tab(string button, string content, bool active)
        {
            var b = tree.Find(button); var c = tree.Find(content); if (b == null || c == null) return;
            c.SetActive(active);
            var back = b.transform.Find("Image"); if (back != null) back.gameObject.SetActive(active);
            if (b.TryGetComponent<Button>(out var btn)) { btn.interactable = !active; btn.onClick.RemoveAllListeners(); }
        }

        private static string Fmt(string key, string fallback, int value) { return RecoveredLocalization.Text(key, fallback).Replace("_$$_", value.ToString(System.Globalization.CultureInfo.InvariantCulture)); }

        private static void On(Transform root, string path, bool value) { var t = root.Find(path); if (t != null) t.gameObject.SetActive(value); }

        // RankHelper.GetRankI18NText(rank, level): "rank_<nombre>" [+ " - " + romano(level) para rangos < 600]; sin level -> solo el nombre.
        private static string RankName(int rank, int level)
        {
            string key = rank == 100 ? "rank_bronze" : rank == 200 ? "rank_silver" : rank == 300 ? "rank_gold" : rank == 400 ? "rank_Platinum" : rank == 500 ? "rank_Diamond" : rank == 550 ? "rank_Crown" : rank == 600 ? "rank_Master" : rank == 700 ? "rank_Legend" : rank == 800 ? "rank_BeatGod" : null;
            if (key == null) return "";
            string name = RecoveredLocalization.Text(key, key);
            if (rank >= 600) return name;
            string[] roman = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX" };
            return level >= 1 && level <= 9 ? name + " - " + roman[level - 1] : name;
        }

        // RankImageComponent.SetSprite(sprite, rank>=800): GodImage (sprite "9-x") con HandsImage "q-s" y BallImage "9-q" (UI base, sharedassets29), padded a 500x500 (m_Rect).
        public static void ApplyGodSprites(Transform god, float particleScale3D = 0f)
        {
            if (god == null) return;
            SetSpr(god, null, "GodImage_9x"); SetSpr(god, "HandsImage", "GodImage_qs"); SetSpr(god, "BallImage", "GodImage_9q");
            // Animator BallImage (resources.assets 804), clip "ball": loop 2 s, m_AnchoredPosition.y 0->40->0 (smoothstep x40 por mitad).
            var ball = god.Find("BallImage"); if (ball != null && ball.GetComponent<RecoveredBallFloat>() == null) ball.gameObject.AddComponent<RecoveredBallFloat>();
            RecoveredParticleBuilder.ApplyGodParticles(god, particleScale3D); // BallImage/Partical (UIParticle TeXiao...ShanDian)
        }
        private sealed class RecoveredBallFloat : MonoBehaviour
        {
            private void Update()
            {
                float t = Time.unscaledTime % 2f; float u = t < 1f ? t : 2f - t; // segunda mitad: coeficientes (80,-120,0,40) = espejo
                var rt = (RectTransform)transform; var p = rt.anchoredPosition; p.y = 40f * u * u * (3f - 2f * u); rt.anchoredPosition = p;
            }
        }
        private static void SetSpr(Transform root, string path, string res)
        {
            var t = path == null ? root : root.Find(path); if (t == null) return;
            var im = t.GetComponent<Image>(); var sp = Resources.Load<Sprite>("Recovered606/Sprites/" + res);
            if (im != null && sp != null) { im.sprite = sp; im.enabled = true; }
        }

        private System.Collections.IEnumerator LogBestFit(Text t)
        {
            yield return null; yield return null;
            if (t == null) yield break;
            var g = t.cachedTextGenerator;
            Debug.Log("[BBPC.SeasonDlg] BestFit '" + t.text + "' used=" + g.fontSizeUsedForBestFit + " lines=" + g.lineCount + " fontLineH@40=" + (t.font != null ? t.font.lineHeight.ToString() : "-") + " fs=" + (t.font != null ? t.font.fontSize.ToString() : "-"));
        }

        // RewardBar.Refresh (0x272F020).
        private void RefreshBar(Transform bar, RewardJ m)
        {
            int rank = RecoveredParticleBuilder.ForcedRank(m.rank_info != null ? m.rank_info.rank : 0), level = m.rank_info != null ? m.rank_info.level : 0;
            var border = bar.Find("RankNameBorder"); if (border != null && border.TryGetComponent<Image>(out var bi)) bi.enabled = false;
            On(bar, "RankNameBorder/GetImageObj", false); On(bar, "RankNameBorder/MoreButton", false); On(bar, "RankNameBorder/ObtainingGuideText", false);
            // RankImageComponent: sprite RankIcon (Image solo < 800, GodImage >= 800) + SetText(rank_num, 500 si ausente); sin sprite -> oculta el componente.
            var ric = bar.Find("RankImageComponent");
            var sprite = rank > 0 ? Resources.Load<Sprite>("Recovered606/Sprites/RankIcon_" + RecoveredVsHome.RankIconName(rank, level)) : null;
            if (ric != null)
            {
                ric.gameObject.SetActive(sprite != null);
                if (sprite != null)
                {
                    var img = ric.GetComponent<Image>(); if (img != null) { img.sprite = sprite; img.enabled = rank < 800; }
                    var god = ric.Find("GodImage"); if (god != null) { god.gameObject.SetActive(rank >= 800); if (rank >= 800) ApplyGodSprites(god, 100f); } // UIParticle m_Scale3D de RewardBar: god 100, efectos 120
                    var nt = ric.Find("GodImage/NumText"); int num = m.rank_info != null && m.rank_info.rank_num > 0 ? m.rank_info.rank_num : 500;
                    if (nt != null) { nt.gameObject.SetActive(rank >= 800); if (nt.TryGetComponent<Text>(out var ntx)) ntx.text = num.ToString(); }
                }
            }
            // RankEffectController.TryActivityEffect (0x272A450): nodo activo + ParticleSystems (RecoveredParticleBuilder, equivalente a UIParticle).
            var rec = bar.Find("RankEffectController");
            RecoveredParticleBuilder.ApplyRankEffect(rec, rank, 120f);
            var nameT = bar.Find("RankNameBorder/RankNameText"); Text nameText = nameT != null ? nameT.GetComponent<Text>() : null;
            if (nameText != null) nameText.text = RankName(rank, level);
            if (nameText != null) StartCoroutine(LogBestFit(nameText));
            if (nameText != null) Debug.Log("[BBPC.SeasonDlg] RankNameText '" + nameText.text + "' rect=" + ((RectTransform)nameText.transform).rect.size + " border=" + (border != null ? ((RectTransform)border).rect.size.ToString() : "-") + " font=" + (nameText.font != null ? nameText.font.name : "-") + " size=" + nameText.fontSize + " best=" + nameText.resizeTextForBestFit + "/" + nameText.resizeTextMinSize + "-" + nameText.resizeTextMaxSize + " hov=" + nameText.horizontalOverflow + " vov=" + nameText.verticalOverflow + " pref=" + nameText.preferredWidth);
            var cells = new List<Transform>(); var rwt = bar.Find("RewardTranaform"); if (rwt != null) foreach (Transform c in rwt) if (c.name == "RewardDisplayCell") cells.Add(c);
            int count = m.rewards != null ? m.rewards.Length : 0;
            if (rank < 600)
            {
                if (nameText != null) nameText.alignment = TextAnchor.MiddleLeft;
                // RefreshReward: 0 -> celdas off; 1 -> celda1 off, ancho 380; >=2 -> celda1 on, ancho 265.
                if (count == 0) { foreach (var c in cells) c.gameObject.SetActive(false); }
                else
                {
                    if (cells.Count > 1) cells[1].gameObject.SetActive(count >= 2);
                    if (border != null) ((RectTransform)border).sizeDelta = new Vector2(count == 1 ? 380f : 265f, 80f);
                    Cell(cells[0], m.rewards[0]); if (count >= 2) Cell(cells[1], m.rewards[1]);
                }
                bool more = count > 2; On(bar, "MoreText", more);
                bool got = m.status == 2; // Received
                foreach (var c in cells) { On(c, "GetImage", got); if (got) { On(c, "BFCover/NumText", false); On(c, "BFCover/NameText", false); } }
            }
            else
            {
                if (nameText != null) nameText.alignment = TextAnchor.MiddleCenter;
                On(bar, "RankNameBorder/GetImageObj", m.status == 2);
                var guide = bar.Find("RankNameBorder/ObtainingGuideText");
                if (guide != null) { string d = m.rank_description ?? ""; if (guide.TryGetComponent<Text>(out var gt)) gt.text = d; if (d.Length > 0) { ((RectTransform)border).anchoredPosition = new Vector2(150f, 60f); guide.gameObject.SetActive(true); } }
                // RefreshMasterUI: celdas y "+" off; el primer reward de tipo 3 (name box) se dibuja en RankNameBorder (sprite fore_box, enabled).
                foreach (var c in cells) c.gameObject.SetActive(false); On(bar, "MoreText", false);
                if (count > 0 && m.rewards[0].type == 3 && m.rewards[0].name_box != null && border != null && border.TryGetComponent<Image>(out var bimg))
                { bimg.enabled = true; var b = border.gameObject.GetComponent<RecoveredCoverBinding>() ?? border.gameObject.AddComponent<RecoveredCoverBinding>(); b.BindSprite(covers, m.rewards[0].name_box.fore_box, bimg); }
                if (rank == 800) On(bar, "RankNameBorder/GetImageObj", false); // Beat God: getObject off (MoreButton/Leaderboard: IntroDialog no portado)
            }
        }

        // RewardDisplayCell.RefreshUI(reward, useX = true).
        private void Cell(Transform cell, RecoveredTaskReward rw)
        {
            On(cell, "NameBoxComponent", false); On(cell, "BFCover", false); On(cell, "BFCover/NumText", false); On(cell, "BFCover/NameText", false);
            var cover = cell.Find("BFCover"); if (cover == null) return;
            var num = cover.Find("NumText"); var nm = cover.Find("NameText"); var icon = cover.Find("BFIcon"); var ri = cover.Find("RarityIcon");
            foreach (var h in new[] { "UpgradeIcon" }) { var x = cover.Find(h); if (x != null) x.gameObject.SetActive(false); }
            if (rw.type == 1)
            {
                if (num != null) { num.GetComponent<Text>().text = "x " + rw.quantity; num.gameObject.SetActive(true); }
                cover.gameObject.SetActive(true); if (cover.TryGetComponent<Image>(out var ci)) ci.enabled = false; if (ri != null) ri.gameObject.SetActive(false);
                var sp = RecoveredRewardSprites.Diamond(rw.quantity);
                if (icon != null && icon.TryGetComponent<RawImage>(out var raw)) { icon.gameObject.SetActive(true); raw.enabled = sp != null; if (sp != null) raw.texture = sp.texture; }
            }
            else if (rw.type == 2 && rw.role != null)
            {
                if (nm != null) { var nt = nm.GetComponent<Text>(); nt.text = rw.role.title ?? ""; nm.gameObject.SetActive(true); Canvas.ForceUpdateCanvases(); nt.enabled = false; nt.enabled = true; nt.SetAllDirty(); /* bestFit: refit con el rect ya activo */ }
                cover.gameObject.SetActive(true);
                RecoveredRarity.Apply(pack, cover.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, rw.role);
                if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && rw.role.icon != null)
                { icon.gameObject.SetActive(true); var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.fitBox = new Vector2(120f, 120f); /* RewardDisplayCell.RefreshUI (Ghidra _global/RewardDisplayCell.c): BFCoverComponent.UpdateRole(120, 120, ...) (0x42f00000); 210 era SeasonDisplayDialog */ b.Bind(covers, rw.role.icon, raw, null, false, true); }
            }
            else if (rw.type == 3 && rw.name_box != null)
            {
                var nb = cell.Find("NameBoxComponent"); if (nb == null) return; nb.gameObject.SetActive(true);
                foreach (var p in new[] { "NameParent", "rankingText", "FriendOrEmoji", "GuildParent" }) On(nb, p, false);
                if (nb.TryGetComponent<Image>(out var nbi)) { var b = nb.gameObject.GetComponent<RecoveredCoverBinding>() ?? nb.gameObject.AddComponent<RecoveredCoverBinding>(); b.BindSprite(covers, rw.name_box.fore_box, nbi); }
            }
            else Debug.LogWarning("[BBPC.SeasonDialog] recompensa tipo " + rw.type + " no portada");
        }

        private void Destroy_()
        {
            if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); }
            tree = null; template = null; keepsakeLoading = keepsakeLoaded = false;
        }

        private void OnDestroy() { if (wheel != null) wheel.Dispose(); }
    }
}
