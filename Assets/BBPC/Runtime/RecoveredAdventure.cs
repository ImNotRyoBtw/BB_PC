using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // GET /beatmusic/adventure/info?chapter_ids=1,2,.. (AdventureManager.GetChapterModelByIndex): data.chapters = {"<id>": AdvChapterModel}.
    public sealed class RecoveredAdvData { public Dictionary<string, RecoveredAdvChapter> chapters; }
    public sealed class RecoveredAdvChapter { public int chapter_id; public string title; public SongImage cover; public RecoveredAdvSection[] sections; public RecoveredAdvReward[] rewards; }
    // AdvStageModel: SectionId, Stage, Cover, I18NKey, I18NWords, StartText, BeginAnimation, EndAnimation.
    public sealed class RecoveredAdvSection { public int section_id; public SongMetadata stage; public SongImage cover; public string i18n_key, start_text; public string[] i18n_words; public RemoteSongFile begin_animation, end_animation; }
    public sealed class RecoveredAdvReward { public int type, quantity; public SongImage cover; public RecoveredServerRole role; }

    // Pestana Adventure (NewNavigationBarController.JumpToAdventurePage -> AdventurePanel + SectionDialog + AdvProgressSlider; Ghidra Pages\MainRoom\AdventurePanel*, _global\SectionDialog*, AdvProgressSlider*).
    public sealed class RecoveredAdventure : MonoBehaviour
    {
        // AdventureManager.ChapterIndex / SectionIndex (statics): vienen de profile/v2 adventure_progress {chapter_id, section_id}.
        public static int ChapterIndex = 1, SectionIndex = 1;
        // Partida de Adventure en curso (AdventureManager.TryReportAdv/ReportResultWithAdventure): el reporte de resultado lleva "adventure":{chapter_id,section_id,clear,final} y game_mode "adventure".
        public static RecoveredAdventure Instance; public static RecoveredReportResultData LastReport;
        public static bool Pending; public static int PendingChapter, PendingSection, PendingFinal;
        // Ghidra AdventureManager._ReportResultWithAdventure_d__26: igual que el reporte de freeplay + "adventure" tras decors; sin rsids. clear=isFinish (cancion terminada); final=numero de secciones del capitulo (no confirmado).
        public static string AdventureBody(string freeplayBody, bool clear)
        {
            string b = freeplayBody.Replace("\"game_mode\":\"free\"", "\"game_mode\":\"adventure\"");
            b = System.Text.RegularExpressions.Regex.Replace(b, @",""rsids"":\[[^\]]*\]", "");
            string adv = ",\"adventure\":{\"chapter_id\":" + PendingChapter + ",\"section_id\":" + PendingSection + ",\"clear\":" + (clear ? "true" : "false") + ",\"final\":" + PendingFinal + "}";
            return b.Replace(",\"decors\":{}", ",\"decors\":{}" + adv);
        }
        public static string LastResponse;
        public static void SaveClaimDryRun(string body)
        {
            Debug.Log("[BBPC.Adventure] POST /beatmusic/result/reward (DRY-RUN, NO enviado) body=" + body);
            try { string dir = System.IO.Path.Combine(RecoveredStorage.Root, "BBPC.Adventure"); System.IO.Directory.CreateDirectory(dir); System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "reward_dryrun.json"), body); } catch (Exception) { }
        }
        public static void SaveReal(string body, string rjm, string response)
        {
            LastResponse = response; Pending = false;
            Debug.Log("[BBPC.Adventure] respuesta result/report REAL: " + (response ?? "(null)"));
            try
            {
                string dir = System.IO.Path.Combine(RecoveredStorage.Root, "BBPC.Adventure"); System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "adventure_report_real.json"), "{\"request\":" + body + ",\"rjm\":\"" + rjm + "\",\"response\":" + (response ?? "null") + "}");
            }
            catch (Exception e) { Debug.Log("[BBPC.Adventure] no se pudo guardar: " + e.Message); }
        }
        public static void SaveReport(string body, string rjm)
        {
            try
            {
                string dir = System.IO.Path.Combine(RecoveredStorage.Root, "BBPC.Adventure"); System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "report_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + ".json"), body);
            }
            catch (Exception e) { Debug.Log("[BBPC.Adventure] no se pudo guardar el reporte: " + e.Message); }
            Debug.Log("[BBPC.Adventure] POST /beatmusic/result/report (DRY-RUN, NO enviado) rjm=" + rjm + " body=" + body);
            Pending = false;
        }
        public static void SetProgress(int chapter, int section) { if (chapter > 0) ChapterIndex = chapter; if (section > 0) SectionIndex = section; }

        private RecoveredFrontend fe; private RecoveredUiTree tree; private Transform panel, detail, bgImage;
        private readonly Dictionary<int, RecoveredAdvChapter> chapters = new Dictionary<int, RecoveredAdvChapter>();
        private int maxChapterIndex; // AdventureManager.maxChapterIndex = ultima clave + 1
        private int currentIndex;    // SectionDialog.currentIndex
        private bool adventureOpen, wired, fetching, expanded, moving; private RecoveredCoverCache covers; private float endValue = 1592f; private Shader grayShader;
        private RecoveredRolePresentation pres; private GameObject sceneHost; private string sceneKey; private int sceneToken;
        private const float GoValue = 300f, SliderOpenY = 586f; private float sliderAuthoredY;

        public void Initialize(RecoveredFrontend host)
        {
            Instance = this; fe = host; tree = fe.Navigation.Pages[MainPage.Adventure];
            var root = tree.Find("AdventurePanel"); panel = root != null ? root.transform : null;
            if (panel == null) throw new InvalidOperationException("AdventurePanel ausente en la pagina Adventure");
            detail = panel.Find("DetailDisplayPanel"); bgImage = detail != null ? detail.Find("BgImage") : null;
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            grayShader = Shader.Find("BBPC/UIGrayscale");
        }

        public void SetOpen(bool open)
        {
            if (panel == null) return;
            // SoundManager.PlayAdvBGM: pausa la BGM del lobby (advAudioBGM sin clip ni advBGMPath en el SoundManager original); al salir se reanuda.
            if (open) RecoveredSoundManager.StopBGM(); else if (adventureOpen) RecoveredSoundManager.ApplyBgmSetting();
            adventureOpen = open;
            if (!open) return;
            if (!wired) Wire();
            StartCoroutine(Open());
        }

        private static Transform P(Transform root, string path) { return root == null ? null : root.Find(path); }
        private static void Active(Transform t, bool v) { if (t != null) t.gameObject.SetActive(v); }
        private static void SetText(Transform t, string v) { if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; }
        private void Hook(Transform t, Action a)
        {
            if (t == null || !t.TryGetComponent<Button>(out var b)) return;
            b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a());
        }

        private void Wire()
        {
            wired = true;
            // Navigation deja DetailDisplayPanel inactivo (lleva un modelo, SectionDialog) y todos los botones sin accion: aqui se activa con datos reales.
            Active(detail, true); Active(P(detail, "MaskImage"), false);
            var slider = P(bgImage, "AdvProgressSlider"); if (slider != null) sliderAuthoredY = ((RectTransform)slider).anchoredPosition.y;
            // SectionDialog.Start: endValue = alto del contenedor - 200; BgImage.anchoredPosition.y = endValue (estado cerrado: solo asoma la franja superior).
            float h = detail != null ? ((RectTransform)detail).rect.height : 0f; if (h <= 0f) h = 1792f; endValue = h - 200f;
            var rt = (RectTransform)bgImage; if (rt != null) rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, endValue);
            expanded = false;
            Hook(P(bgImage, "OffButton"), ToggleDialog);
            Hook(P(slider, "GiftButton"), () => { if (!expanded) ToggleDialog(); });
            Hook(P(bgImage, "NameBg/PreButton"), () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); StartCoroutine(Step(-1)); });
            Hook(P(bgImage, "NameBg/NextButton"), () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); StartCoroutine(Step(1)); });
            Hook(P(panel, "StartButton"), OnStart);
            // ScreenWipePresenter.FadeOut al terminar de cargar: el velo desaparece.
            Active(P(panel, "ScreenWipe"), false);
            // CharacterPresenter.LoadRoles (BF/GF/boss del stage) no portado: requiere el pipeline de roles (zona MCP).
            Active(P(panel, "CharacterPresenter"), false);
        }

        // ---- datos ----
        private IEnumerator EnsureChapters(int center, int count)
        {
            var need = new List<int>();
            for (int i = center - count; i <= center + count; i++) if (i >= 1 && !chapters.ContainsKey(i)) need.Add(i); // NeedContinue(index<1)
            if (need.Count == 0) yield break;
            if (fe.Services == null) yield break;
            string body = null;
            yield return fe.Services.FetchObserved(RecoveredReadContracts.AdventureInfo, v => body = v, new Dictionary<string, string> { { "chapter_ids", string.Join(",", need.Select(x => x.ToString()).ToArray()) } });
            if (body == null) { Debug.Log("[BBPC.Adventure] adventure/info sin respuesta (identidad/hora sin verificar o error de red)"); yield break; }
            RecoveredReadEnvelope<RecoveredAdvData> env = null;
            try { env = SongCatalog.Read<RecoveredReadEnvelope<RecoveredAdvData>>(body); } catch (Exception e) { Debug.Log("[BBPC.Adventure] parse: " + e.Message); }
            if (env == null || env.status != 1 || env.data == null || env.data.chapters == null) { Debug.Log("[BBPC.Adventure] adventure/info rechazado"); yield break; }
            foreach (var pair in env.data.chapters) { int id; if (pair.Value != null && int.TryParse(pair.Key, out id) && pair.Value.sections != null && pair.Value.sections.Length > 0) chapters[id] = pair.Value; }
            if (chapters.Count > 0) maxChapterIndex = chapters.Keys.Max() + 1;
            Debug.Log("[BBPC.Adventure] GET adventure/info ids=" + string.Join(",", need.Select(x => x.ToString()).ToArray()) + " -> capitulos=" + chapters.Count + " max=" + maxChapterIndex);
        }

        internal RecoveredAdvChapter Chapter(int i) { RecoveredAdvChapter c; return chapters.TryGetValue(i, out c) ? c : null; }
        private RecoveredAdvSection CurrentSection()
        {
            var c = Chapter(ChapterIndex); if (c == null) return null;
            int s = Math.Max(1, Math.Min(SectionIndex, c.sections.Length)); return c.sections[s - 1];
        }

        private IEnumerator Open()
        {
            if (fetching) yield break; fetching = true;
            // UserNameManager._TryLoadAdventureAsset / RefreshDialog: GetNearChapterByCount(ChapterIndex, 9) y luego (3).
            yield return EnsureChapters(ChapterIndex, 9);
            fetching = false;
            PanelOpen();
        }

        // AdventurePanel.PanelOpen
        private void PanelOpen()
        {
            var sec = CurrentSection();
            var startBtn = P(panel, "StartButton"); var tbc = P(panel, "TitleBgImage/ToBeContinueText");
            if (sec == null)
            {
                SetText(P(panel, "TitleBgImage/TitleText"), ""); SetText(P(panel, "TitleBgImage/SubTitleText"), "");
                Active(tbc, true); Active(startBtn, false); RefreshNoData(); return;
            }
            string label;
            bool hasWords = sec.i18n_words != null && sec.i18n_words.Length > 0 && !string.IsNullOrEmpty(sec.i18n_key);
            if (hasWords) label = WithArgs(sec.i18n_key, sec.i18n_words);
            else if (!string.IsNullOrEmpty(sec.i18n_key)) label = RecoveredLocalization.Text(sec.i18n_key, sec.i18n_key);
            else if (!string.IsNullOrEmpty(sec.start_text)) label = sec.start_text;
            else label = RecoveredLocalization.Text("start_game", "Play");
            SetText(P(startBtn, "Text"), label);
            SetText(P(panel, "TitleBgImage/TitleText"), sec.stage != null ? sec.stage.title : "");
            SetText(P(panel, "TitleBgImage/SubTitleText"), sec.stage != null ? sec.stage.artist : "");
            Active(tbc, false); Active(startBtn, true);
            RefreshUI(ChapterIndex);
            StartCoroutine(LoadScene(sec));
            Debug.Log("[BBPC.Adventure] panel cap=" + ChapterIndex + " sec=" + SectionIndex + " titulo='" + (sec.stage != null ? sec.stage.title : "") + "' boton='" + label + "'");
        }

        // AdventureManager.LoadCurrentChapterResources/LoadAdvRolesByMetaModel: bundle game_config.asset del stage (transport) -> pack del conversor -> BF_Default/GF_Default/boss + bg.
        // Se reutiliza RecoveredRolePresentation (API publica de la PlayRoom) sobre un RecoveredUiTree propio; el CharacterPresenter/RoleDecorContainer original queda oculto.
        private IEnumerator LoadScene(RecoveredAdvSection sec)
        {
            var asset = sec.stage != null && sec.stage.game_config != null ? sec.stage.game_config.asset : null;
            if (asset == null || string.IsNullOrEmpty(asset.md5)) yield break;
            string key = sec.stage.sid + "/" + sec.stage.aid; if (key == sceneKey && pres != null && pres.Available) yield break;
            int token = ++sceneToken; byte[] bundle = null; string err = null;
            yield return RecoveredStageContent.Fetch(asset, 64 * 1024 * 1024, b => bundle = b, e => err = e, () => token != sceneToken, true);
            if (token != sceneToken) yield break;
            if (bundle == null) { Debug.Log("[BBPC.Adventure] bundle del stage no disponible: " + err); yield break; }
            string path = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/transport", asset.md5.ToLowerInvariant());
            if (!File.Exists(path)) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, bundle); }
            var item = new SongItem { stage = sec.stage };
            yield return RecoveredDynamicRoles.Prepare(item, path, e => err = e, x => { }, () => token != sceneToken, true);
            if (token != sceneToken) yield break;
            if (err != null) { Debug.Log("[BBPC.Adventure] conversor de roles: " + err); yield break; }
            if (pres == null)
            {
                sceneHost = new GameObject("AdventureScene", typeof(RectTransform)); sceneHost.layer = panel.gameObject.layer; sceneHost.transform.SetParent(panel, false);
                var rt = (RectTransform)sceneHost.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.sizeDelta = Vector2.zero; sceneHost.transform.SetSiblingIndex(1);
                var vt = new RecoveredUiTree { Root = panel.gameObject }; vt.Objects["adv-canvas"] = sceneHost;
                sceneHost.name = "Canvas"; pres = new RecoveredRolePresentation(vt, fe.PortraitCamera);
            }
            pres.Open(sec.stage.sid, sec.stage.aid, sec.stage.bpm > 0 ? sec.stage.bpm : 120f); sceneKey = key;
            Active(P(panel, "RawImage"), false);
            Debug.Log("[BBPC.Adventure] escena del stage " + key + " bf=" + pres.BfName + " boss=" + pres.BossName + " gf=" + pres.GfName + " bg=" + pres.BackgroundIndex);
        }

        private Vector2 dragFirst;
        private void Update()
        {
            if (pres != null && pres.Available && panel != null && panel.gameObject.activeInHierarchy) pres.Sample(Time.unscaledTime * 1000f);
            // DragItem.OnGUI (slidingDistance 80): al soltar, |dy| < |dx| y |dx| > 80 -> dx<=0: RightAction (siguiente), dx>0: LeftAction (anterior); solo con el panel abierto y quieto (isReadyToMove).
            if (adventureOpen && expanded && !moving && panel != null && panel.gameObject.activeInHierarchy)
            {
                if (Input.GetMouseButtonDown(0)) dragFirst = Input.mousePosition;
                else if (Input.GetMouseButtonUp(0))
                {
                    var d = (Vector2)Input.mousePosition - dragFirst;
                    if (Mathf.Abs(d.y) < Mathf.Abs(d.x) && Mathf.Abs(d.x) > 80f) { RecoveredSoundManager.PlayOneShot("SE_Tap"); StartCoroutine(Step(d.x <= 0f ? 1 : -1)); }
                }
            }
        }

        private static string WithArgs(string key, string[] words)
        {
            string t = RecoveredLocalization.Text(key, key);
            foreach (var w in words) { int i = t.IndexOf("_$$_", StringComparison.Ordinal); if (i < 0) break; t = t.Substring(0, i) + w + t.Substring(i + 4); }
            return t;
        }

        // SectionDialog.RefreshUIWithNoData
        private void RefreshNoData() { Active(P(bgImage, "NoMoreText"), true); Active(P(bgImage, "AdvProgressSlider"), false); Active(P(bgImage, "OffButton"), false); }

        private IEnumerator Step(int d)
        {
            int next = currentIndex + d; if (next < 1) yield break;
            yield return EnsureChapters(next, 3); // GetNearChapterByCount(idx, 3)
            if (Chapter(next) == null) yield break;
            Debug.Log("[BBPC.Adventure] chapter_window_click_" + (d > 0 ? "right" : "left") + " -> " + next);
            RefreshUI(next);
        }

        // SectionDialog.RefreshUI(chapterModel, current)
        private void RefreshUI(int current)
        {
            var ch = Chapter(current); if (ch == null) { RefreshNoData(); return; }
            currentIndex = current;
            Active(P(bgImage, "NameBg/PreButton"), current > 1); // SHMS()==false
            Active(P(bgImage, "NameBg/NextButton"), current < maxChapterIndex - 1);
            Active(P(bgImage, "RewardBgImage/GetImage"), current < ChapterIndex);
            Active(P(bgImage, "NoMoreText"), false); Active(P(bgImage, "AdvProgressSlider"), true); Active(P(bgImage, "OffButton"), true);
            SetText(P(bgImage, "NameBg/BossNameText"), ch.title);
            LoadBoss(ch);
            LoadReward(ch);
            // progreso (SectionDialog.RefreshUI): value=(Section-1)/(n-1) si current==progreso; 1 si ya completado; 0 si futuro.
            int n = ch.sections.Length; int den = n - 1 == 0 ? 1 : n - 1; float value; int light, hidden;
            if (current < ChapterIndex) { value = 1f; light = -1; hidden = -1; }
            else if (current > ChapterIndex) { value = 0f; light = 0; hidden = 1; }
            else { value = (float)(SectionIndex - 1) / den; light = SectionIndex - 1; hidden = 0; }
            LoadAllIcons(ch.sections, value, light, hidden);
        }

        private void LoadBoss(RecoveredAdvChapter ch)
        {
            var boss = P(bgImage, "BossRawImage"); if (boss == null) return;
            // SectionDialog.RefreshUI: por proporcion de pantalla (alto/ancho) posicion y y caja (<=1.61: 955/390, >2.0: 1100/600, resto 1000/440).
            var cam = fe.PortraitCamera; float ratio = cam != null && cam.pixelRect.width > 0 ? cam.pixelRect.height / cam.pixelRect.width : (float)Screen.height / Screen.width;
            float y, box; if (ratio <= 1.61f) { y = 955f; box = 390f; } else if (ratio > 2.0f) { y = 1100f; box = 600f; } else { y = 1000f; box = 440f; }
            var rt = (RectTransform)boss; rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y); rt.sizeDelta = new Vector2(box, box);
            boss.gameObject.SetActive(false);
            if (boss.TryGetComponent<RawImage>(out var raw))
            {
                var b = boss.GetComponent<RecoveredCoverBinding>() ?? boss.gameObject.AddComponent<RecoveredCoverBinding>();
                b.useAuthoredBox = true; b.fitBox = new Vector2(box, box); b.Bind(covers, ch.cover, raw, null, false, true);
            }
            boss.gameObject.SetActive(true); // LoadTexture b__0 lo activa al llegar la textura; el binding oculta/muestra el RawImage segun carga
        }

        private void LoadReward(RecoveredAdvChapter ch) { LoadReward(ch, P(bgImage, "RewardBgImage")); }
        internal void LoadReward(RecoveredAdvChapter ch, Transform rb)
        {
            var cover = P(rb, "BFCover"); var textR = P(rb, "RewardTextR"); var textD = P(rb, "RewardTextD");
            var icon = P(cover, "BFIcon"); var rarity = P(cover, "RarityIcon");
            Active(textR, false); Active(textD, false);
            if (ch.rewards == null || ch.rewards.Length == 0) return;
            var rw = ch.rewards[0]; var pack = fe.Navigation.Data; var rbImg = rb != null ? rb.GetComponent<Image>() : null;
            foreach (var n in new[] { "UpgradeIcon" }) Active(P(cover, n), false);
            if (rw.type == 2 && rw.role != null)
            {
                SetText(textR, rw.role.title); Active(textR, true);
                // qualitySprites[0]=siwk (RoleType != 0, GF), [1]=sbfk (BF)
                var bg = RecoveredRarity.Find(pack, rw.role.type != 0 ? "siwk" : "sbfk");
                if (rbImg != null) { if (bg != null) rbImg.sprite = bg; rbImg.enabled = true; }
                RecoveredRarity.Apply(pack, cover != null ? cover.GetComponent<Image>() : null, rarity != null ? rarity.GetComponent<Image>() : null, rw.role);
                if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && rw.role.icon != null)
                {
                    icon.gameObject.SetActive(true); var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>();
                    b.useAuthoredBox = false; b.fitBox = new Vector2(350f, 270f); b.Bind(covers, rw.role.icon, raw, null, false, true); // BFCoverComponent.UpdateRole(350,270,...)
                }
                // OwnRolesManager.GetUnlockType -> UpgradeIcon: no se consulta (sin inventario de roles propios cargado aqui).
            }
            else if (rw.type == 1)
            {
                SetText(textD, rw.quantity.ToString()); Active(textD, true);
                if (rbImg != null) rbImg.enabled = false;
                Active(rarity, false);
                var sp = RecoveredRewardSprites.Diamond(rw.quantity);
                if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && sp != null)
                {
                    icon.gameObject.SetActive(true); var old = icon.GetComponent<RecoveredCoverBinding>(); if (old != null) Destroy(old);
                    raw.texture = sp.texture; var r = sp.textureRect; raw.uvRect = new Rect(r.x / sp.texture.width, r.y / sp.texture.height, r.width / sp.texture.width, r.height / sp.texture.height);
                    raw.enabled = true;
                }
            }
            else Debug.Log("[BBPC.Adventure] recompensa tipo " + rw.type + " sin vista portada");
        }

        // AdvProgressSlider.LoadAllIcon: iconRawImages = RawImage 0/25/33/50/66/75/100; n=3 -> {0,3,6}; n=4 -> {0,2,4,6}; n=5 -> {0,1,3,5,6}.
        private void LoadAllIcons(RecoveredAdvSection[] s, float value, int light, int hidden) { LoadAllIcons(P(bgImage, "AdvProgressSlider"), s, value, light, hidden); }
        internal void LoadAllIcons(Transform slider, RecoveredAdvSection[] s, float value, int light, int hidden)
        {
            if (slider == null) return;
            if (slider.TryGetComponent<Slider>(out var sl)) sl.value = value;
            var hand = P(slider, "Handle Slide Area/Handle"); if (hand != null && hand.TryGetComponent<Image>(out var hi)) hi.enabled = hidden == 0;
            Active(P(slider, "GiftButton"), hidden != -1);
            string[] names = { "0", "25", "33", "50", "66", "75", "100" };
            var trans = P(slider, "IconTrans");
            for (int i = 0; i < 7; i++) { var bgI = P(trans, "BgImage" + names[i]); Active(bgI, false); Active(P(bgI, "RawImage" + names[i]), false); }
            int n = s.Length; int[] map = n == 3 ? new[] { 0, 3, 6 } : n == 4 ? new[] { 0, 2, 4, 6 } : n == 5 ? new[] { 0, 1, 3, 5, 6 } : new[] { 0, 6 };
            for (int k = 0; k < map.Length && k < n; k++)
            {
                var sec = s[k == map.Length - 1 ? n - 1 : k]; int idx = map[k]; var bgI = P(trans, "BgImage" + names[idx]); var ri = P(bgI, "RawImage" + names[idx]);
                if (bgI == null || ri == null) continue;
                bgI.gameObject.SetActive(true);
                if (ri.TryGetComponent<RawImage>(out var raw))
                {
                    var b = ri.GetComponent<RecoveredCoverBinding>() ?? ri.gameObject.AddComponent<RecoveredCoverBinding>();
                    b.useAuthoredBox = true; b.fitBox = new Vector2(90f, 90f); b.Bind(covers, sec.cover, raw, null, false, true);
                    // UIEffect(Grayscale) activo = seccion aun no superada: light != -1 && light <= s (inicio: light==0).
                    bool gray = light != -1 && light <= (k == map.Length - 1 ? n - 1 : k);
                    if (gray && grayShader != null) { if (raw.material == null || raw.material.shader != grayShader) raw.material = new Material(grayShader); }
                    else raw.material = null;
                }
                ri.gameObject.SetActive(true);
            }
        }

        // ---- interaccion ----
        private void ToggleDialog()
        {
            if (moving) return;
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            if (!expanded)
            {
                Debug.Log("[BBPC.Adventure] click_chapter_window (abrir)");
                var slider = P(bgImage, "AdvProgressSlider"); if (slider != null) { var r = (RectTransform)slider; r.anchoredPosition = new Vector2(r.anchoredPosition.x, SliderOpenY); }
                Active(P(detail, "MaskImage"), true);
                StartCoroutine(Slide(GoValue, true));
            }
            else StartCoroutine(Slide(endValue, false));
        }

        private IEnumerator Slide(float to, bool open)
        {
            moving = true; var rt = (RectTransform)bgImage; float from = rt.anchoredPosition.y, t = 0f;
            while (t < 0.4f) { t += Time.unscaledDeltaTime; rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, Mathf.Lerp(from, to, Mathf.Clamp01(t / 0.4f))); yield return null; }
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, to); moving = false; expanded = open;
            if (!open)
            {
                var slider = P(bgImage, "AdvProgressSlider"); if (slider != null) { var r = (RectTransform)slider; r.anchoredPosition = new Vector2(r.anchoredPosition.x, sliderAuthoredY); }
                Active(P(detail, "MaskImage"), false);
            }
        }

        // AdventurePanel.GetAdvModel: Tracker click_play, SoundManager.Play(1), ChangeLocation(3,2) + ScreenWipe -> TryShowPlayRoomWithLoading con el stage de la seccion.
        // AdventureRoomController (begin/end .bpma, texto de historia, result/report de Adventure) NO esta portado: se juega el stage por el flujo normal.
        private void OnStart()
        {
            var sec = CurrentSection(); if (sec == null || sec.stage == null) return;
            Debug.Log("[BBPC.Adventure] click_play cap=" + ChapterIndex + " sec=" + SectionIndex + " sid=" + sec.stage.sid + " aid=" + sec.stage.aid + (Environment.GetEnvironmentVariable("BBPC_ADV_DRYRUN") == "1" ? " (dry-run: no se inicia)" : ""));
            if (Environment.GetEnvironmentVariable("BBPC_ADV_DRYRUN") == "1") return;
            RecoveredSoundManager.PlayOneShot("SE_Confirm");
            BeginSection(sec);
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(new SongItem { stage = sec.stage, restriction = new SongRestriction { unlock_status = true } }, true, null, true));
        }

        private void BeginSection(RecoveredAdvSection sec)
        {
            var ch = Chapter(ChapterIndex); Pending = true; PendingChapter = ChapterIndex; PendingSection = SectionIndex; PendingFinal = ch != null ? ch.sections.Length : 0;
        }
        public void DebugRoom(string json) { Pending = true; PendingChapter = 1; PendingSection = 3; PendingFinal = 3; OnReported(RecoveredReadContracts.ReadReportResult(json)); }
        public void DebugStart() { var sec = CurrentSection(); if (sec == null) return; BeginSection(sec); fe.StartCoroutine(fe.PrepareRemoteStageFlow(new SongItem { stage = sec.stage, restriction = new SongRestriction { unlock_status = true } }, true, null, true)); }
        internal RecoveredFrontend Frontend { get { return fe; } }
        internal RecoveredCoverCache Covers { get { return covers; } }
        // AdventureRoomController (fin de capitulo): se muestra tras el reporte de la partida de Adventure.
        // Tras el reporte (TryReportAdv/ReportResultWithAdventure): en la ultima seccion del capitulo se muestra AdventureRoomController; en las demas empieza sola la cancion siguiente del capitulo (GameStageController.TryProcessToNext 0x2D1D574 -> DealAdvFinishedWithoutVideo 0x2D1DD24 -> NextStageModelForSid). Con progreso < 100 (muerte) no avanza: panel de resultado normal (0x2D1D718 -> DealTryGoToResultRoom).
        public void OnReported(RecoveredReportResultData answer)
        {
            LastReport = answer; var ch = Chapter(PendingChapter);
            if (room != null) { Destroy(room.gameObject); room = null; }
            var played = fe.PlayRoom != null ? fe.PlayRoom.Result : null; if (played != null && played.progress < 100) return;
            if (ch != null && PendingSection >= ch.sections.Length) room = RecoveredAdventureRoom.Show(this, ch, Chapter(PendingChapter + 1), answer);
            else if (ch != null && ch.sections[PendingSection].stage != null) StartSection(ch, PendingSection + 1);
            else { fe.ShowMainRoom(); fe.Navigation.Select(MainPage.Adventure); }
        }
        // Siguiente capitulo (NextButton de la sala): ScreenWipe -> TryShowPlayRoomWithLoading con la primera seccion del capitulo.
        internal void StartChapter(RecoveredAdvChapter ch)
        {
            if (ch == null || ch.sections == null || ch.sections.Length == 0 || ch.sections[0].stage == null) return;
            Debug.Log("[BBPC.Adventure] click_next_chapter -> cap=" + ch.chapter_id); StartSection(ch, 1);
        }
        private void StartSection(RecoveredAdvChapter ch, int section)
        {
            Pending = true; PendingChapter = ch.chapter_id; PendingSection = section; PendingFinal = ch.sections.Length; Debug.Log("[BBPC.Adventure] empieza cap=" + ch.chapter_id + " sec=" + section);
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(new SongItem { stage = ch.sections[section - 1].stage, restriction = new SongRestriction { unlock_status = true } }, true, null, true));
        }
        private RecoveredAdventureRoom room;
        // Para el driver de pruebas.
        public string DebugState() { return "cap=" + ChapterIndex + " sec=" + SectionIndex + " idx=" + currentIndex + " cargados=" + chapters.Count + " expanded=" + expanded; }
        public void DebugToggle() { ToggleDialog(); }
        public void DebugStep(int d) { StartCoroutine(Step(d)); }
    }
}
