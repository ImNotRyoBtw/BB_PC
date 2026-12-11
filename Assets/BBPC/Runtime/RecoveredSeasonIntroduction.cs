using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.Video;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // SeasonIntroductionDialog / SeasonIntroductionPage (Ghidra VersusBattle/SeasonIntroduction/*).
    // Datos: app_config/dynamic.season_guides[season] (SeasonGuideModel: dialog{color,background_music,remote_background_prefab_override}, pages[SingleDisplayPages]).
    // Prefabs: dialogo = lightdialog27 (pack local 22eadc...), presets compartidos = seasonintroductionpresetshared (pack local ab45d9...),
    // overrides remotos = bundles android del CDN (RecoveredUiPacks.Ensure). Video/musica = .bpma/.bpmd cifrados (mismo esquema que .bpm, RecoveredContentBytes.Decode).
    // Flujo (SeasonIntroductionLoader.TryShowCurrentSeasonIntroduction -> Builder -> Dialog): fade del dialogo 1 s (FadeIn/FadeOut(1)), cada pagina DissoveIn/Out (CanvasGroup 0.4 s),
    // BGM del dialogo en bucle con fade 0.5 s segun mute_bgm de pagina actual/siguiente, boton Skip solo en paginas intermedias, boton de pagina tras button_delay_ts.
    public sealed class RecoveredSeasonIntroduction : MonoBehaviour
    {
        public const string DialogPack = "22eadc200c64fa8db6d11656792b68dc", SharedPack = "ab45d97be11860767b4e29af8ffd1496";
        private const string HintKey = "BM.HTH.HTM"; // HintTagHelper.Save: PlayerPrefs.SetString("BM.HTH.HTM", JSON(HintTagModel)); campo csiv (0x64) = ShowedIntroduceVideo, csid (0x68) = ShowedIntroduceDialog
        // IsIntroduceVideoShowed(season) = model.csiv == season; SetShowedVideoSeason(id) escribe csiv. Se edita solo ese campo del JSON para no tocar el resto del modelo.
        private static bool IsVideoShowed(int season) { var m = System.Text.RegularExpressions.Regex.Match(PlayerPrefs.GetString(HintKey, "{}"), "\"csiv\"\\s*:\\s*(-?\\d+)"); return m.Success && m.Groups[1].Value == season.ToString(); }
        private static void SetVideoShowed(int season)
        {
            string j = PlayerPrefs.GetString(HintKey, ""); if (string.IsNullOrEmpty(j)) j = "{}"; var re = new System.Text.RegularExpressions.Regex("\"csiv\"\\s*:\\s*-?\\d+");
            j = re.IsMatch(j) ? re.Replace(j, "\"csiv\":" + season, 1) : (j.Trim() == "{}" ? "{\"csiv\":" + season + "}" : "{\"csiv\":" + season + "," + j.Substring(j.IndexOf('{') + 1));
            PlayerPrefs.SetString(HintKey, j); PlayerPrefs.Save();
        }
        private const float DialogFade = 1f, PageFade = 0.4f, BgmFade = 0.5f; // Loader.FadeIn/FadeOut(1.0), DissoveIn/Out(0.4), BGMPlayer.fadeTime (prefab)
        private const float BgOrtho = 7.2f; // Camera.orthographic size de BGS<season> (typetree)

        private sealed class Bundle { public string name, url, md5; }
        private sealed class GPage { public int type; public RemoteSongFile resource; public string colorTitle, title, button; public int delay; public bool loop, mute; public Bundle prefab; public List<object> nameBoxes; }
        private sealed class Guide { public int season; public RemoteSongFile bgm; public Bundle bg; public List<GPage> pages = new List<GPage>(); }

        private sealed class IntroPage
        {
            public GPage info; public int index; public RecoveredUiTree tree; public UiScene scene; public RecoveredUiData pack; public string packDir;
            public GameObject root, nextButton; public CanvasGroup cg; public RenderTexture rt; public VideoPlayer vp; public string videoPath;
            public readonly List<Action> onVisible = new List<Action>(); public GameObject nbWorld; public RenderTexture nbRt;
            public readonly List<GameObject> enableAfterVisible = new List<GameObject>(); public UcData animData; public readonly List<KeyValuePair<GameObject, UcAnimator>> animList = new List<KeyValuePair<GameObject, UcAnimator>>();
        }

        private static RecoveredSeasonIntroduction instance;
        private RecoveredFrontend frontend;
        private bool running; private int action; // 1 siguiente, 2 saltar
        public bool IsOpen => running;

        public static RecoveredSeasonIntroduction Get(RecoveredFrontend f)
        {
            if (instance == null) { instance = f.GetComponent<RecoveredSeasonIntroduction>() ?? f.gameObject.AddComponent<RecoveredSeasonIntroduction>(); instance.frontend = f; }
            return instance;
        }

        // AppDynamicConfigManager.TryGetSeasonGuideModel(season) != null
        public static bool HasGuide(RecoveredFrontend f, int season) { return Parse(f, season) != null; }

        // VersusPanel.LoadData: guia de la temporada y !IsIntroduceVideoShowed -> LoadVideoWithLoadingDialog(TryShowCurrentSeasonIntroduction).
        public static void TryAutoShow(RecoveredFrontend f, int season)
        {
            if (f == null || season <= 0 || IsVideoShowed(season)) return;
            var s = Get(f); if (s.running) return;
            if (Parse(f, season) == null) return;
            s.Open(season, true);
        }

        // SeasonDisplayDialog.detailDisplayButton / AttractDialog: TryShowCurrentSeasonIntroduction.
        public void Open(int season, bool markShown)
        {
            if (running) return;
            var g = Parse(frontend, season); if (g == null) { Debug.LogWarning("[BBPC.SeasonIntro] sin season_guides para " + season); return; }
            running = true; StartCoroutine(Run(g, markShown));
        }

        // Paso de driver: avanzar de pagina sin esperar al retardo del boton.
        public void DebugNext() { action = 1; }

        private static Guide Parse(RecoveredFrontend f, int season)
        {
            var dyn = f != null && f.Services != null && f.Services.DynamicConfiguration != null ? f.Services.DynamicConfiguration.Values : null; if (dyn == null) return null;
            var all = Map(dyn, "season_guides"); var m = Map(all, season.ToString()); if (m.Count == 0) return null;
            var g = new Guide { season = season };
            var dlg = Map(m, "dialog"); g.bgm = Remote(Map(dlg, "background_music")); g.bg = BundleOf(Map(dlg, "remote_background_prefab_override"));
            object pages; if (m.TryGetValue("pages", out pages) && pages is List<object>)
                foreach (var po in (List<object>)pages)
                {
                    var p = po as Dictionary<string, object>; if (p == null) continue;
                    var gp = new GPage { type = (int)Num(p, "display_type"), resource = Remote(Map(p, "resource")), colorTitle = Str(p, "color_title"), title = Str(p, "title"), button = Str(p, "button_text"), delay = (int)Num(p, "button_delay_ts"), loop = Bool(p, "is_loop"), mute = Bool(p, "mute_bgm"), prefab = BundleOf(Map(p, "remote_prefab_override")) };
                    object nb; if (p.TryGetValue("name_boxes", out nb)) gp.nameBoxes = nb as List<object>;
                    g.pages.Add(gp);
                }
            return g.pages.Count == 0 ? null : g;
        }
        private static Dictionary<string, object> Map(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v is Dictionary<string, object> ? (Dictionary<string, object>)v : new Dictionary<string, object>(); }
        private static string Str(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v as string : null; }
        private static long Num(Dictionary<string, object> d, string k) { object v; if (d == null || !d.TryGetValue(k, out v)) return 0; if (v is long) return (long)v; if (v is double) return (long)(double)v; return 0; }
        private static bool Bool(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v is bool && (bool)v; }
        private static RemoteSongFile Remote(Dictionary<string, object> d) { var u = Str(d, "url"); return string.IsNullOrEmpty(u) ? null : new RemoteSongFile { url = u, md5 = Str(d, "md5") }; }
        private static Bundle BundleOf(Dictionary<string, object> d) { var a = Map(d, "android"); var u = Str(a, "url"); return string.IsNullOrEmpty(u) ? null : new Bundle { name = Str(d, "name"), url = u, md5 = Str(a, "md5") }; }

        // ---------------------------------------------------------------------------------------------------------------------------------------------
        private RecoveredUiTree dlg; private Transform pageParent, bgParent; private AudioSource bgm; private GameObject bgWorld; private RenderTexture bgRt; private CanvasGroup content; private GameObject skip;
        private readonly List<string> files = new List<string>();

        private IEnumerator Run(Guide g, bool markShown)
        {
            IDisposable wheel = null; try { wheel = RecoveredClaimLoading.Begin(frontend.transform, frontend.PortraitCamera); } catch (Exception e) { Debug.LogWarning("[BBPC.SeasonIntro] rueda: " + e.Message); }
            if (markShown) SetVideoShowed(g.season); // SetShowedVideoSeason/SetShowedDialogSeason al abrir
            Debug.Log("[BBPC.SeasonIntro] abrir season=" + g.season + " paginas=" + g.pages.Count);
            // 1) bundles remotos (fondo + presets de pagina) -> packs
            var wanted = new List<Bundle>(); var seen = new HashSet<string>();
            if (g.bg != null) wanted.Add(g.bg);
            foreach (var p in g.pages) if (p.prefab != null) wanted.Add(p.prefab);
            foreach (var b in wanted)
            {
                if (!seen.Add(b.md5)) continue;
                { string old = RecoveredUiPacks.FindDirectory(b.md5); bool nbStale = false; if (old != null && b.name != null && b.name.Contains("PageNameBoxPreset")) { try { nbStale = !File.ReadAllText(Path.Combine(old, "pack.json")).Contains("SeasonIntroductionNameboxCamera"); } catch (Exception) { } } if (old != null && ((b == g.bg && !File.Exists(Path.Combine(old, "bg_flat.json"))) || nbStale) && old.StartsWith(Application.persistentDataPath, StringComparison.OrdinalIgnoreCase)) { try { Directory.Delete(old, true); } catch (Exception) { } } }
                string[] roots = b.name != null && b.name.Contains("PageTitlePreset") ? new[] { b.name, "LogoS" + g.season + "?" } : b.name != null && b.name.Contains("PageNameBoxPreset") ? new[] { b.name, "SeasonIntroductionNameboxCameraS" + g.season + "?" } : new[] { b.name };
                yield return RecoveredUiPacks.Ensure(new RemoteSongFile { url = b.url, md5 = b.md5 }, roots);
                if (RecoveredUiPacks.FindDirectory(b.md5) == null) { Debug.LogWarning("[BBPC.SeasonIntro] pack no disponible " + b.name + ": " + RecoveredUiPacks.LastError); }
            }
            // 2) media: musica del dialogo y videos (cifrados)
            AudioClip clip = null; var videoFiles = new Dictionary<GPage, string>();
            if (g.bgm != null) { string path = null; yield return FetchMedia(g.bgm, "mp3", r => path = r); if (path != null) yield return LoadClip(path, c => clip = c); }
            foreach (var p in g.pages) if (p.type == 1 || p.type == 2) { if (p.resource == null) continue; string path = null; yield return FetchMedia(p.resource, "mp4", r => path = r); if (path != null) videoFiles[p] = path; }
            // 3) dialogo
            try { BuildDialog(g, clip); } catch (Exception e) { Debug.LogWarning("[BBPC.SeasonIntro] dialogo: " + e); Cleanup(); if (wheel != null) wheel.Dispose(); running = false; yield break; }
            if (wheel != null) wheel.Dispose();
            yield return null;
            yield return Fade(content, 0, 1, DialogFade);
            if (bgm != null && clip != null) { bgm.volume = 1; bgm.Play(); Debug.Log("[BBPC.SeasonIntro] bgm clip=" + clip.name + " len=" + clip.length.ToString("F1") + " playing=" + bgm.isPlaying + " mute=" + bgm.mute + " listenerPause=" + AudioListener.pause); } else Debug.LogWarning("[BBPC.SeasonIntro] sin bgm clip=" + (clip != null));
            // 4) paginas
            int index = 0, last = g.pages.Count - 1; IntroPage cur = CreatePage(g, index, videoFiles); if (cur == null) { yield return Finish(null, g); yield break; }
            UpdateSkip(index, last);
            yield return PageIn(cur);
            while (true)
            {
                action = 0; while (action == 0 && running) yield return null;
                if (!running) yield break;
                if (action == 2 || index >= last) { if (action == 2) Debug.Log("[BBPC.SeasonIntro] Tracker battle_mode/open_video/click_skip"); yield return Finish(cur, g); yield break; }
                var next = CreatePage(g, index + 1, videoFiles);
                // BGMPlayer.FadeBasedOnMuteOptions(curr.mute, next.mute): none->mute = FadeOut, mute->none = FadeIn
                bool c = g.pages[index].mute, n = g.pages[index + 1].mute; if (!c && n) StartCoroutine(FadeAudio(bgm, 0, BgmFade)); else if (c && !n) StartCoroutine(FadeAudio(bgm, 1, BgmFade));
                if (cur.nextButton != null) cur.nextButton.SetActive(false);
                yield return PageOut(cur); DestroyPage(cur); cur = next; index++; UpdateSkip(index, last);
                if (cur == null) { yield return Finish(null, g); yield break; }
                yield return PageIn(cur);
            }
        }

        private IEnumerator Finish(IntroPage cur, Guide g)
        {
            Debug.Log("[BBPC.SeasonIntro] finish");
            if (bgm != null) StartCoroutine(FadeAudio(bgm, 0, BgmFade));
            if (cur != null) { if (cur.nextButton != null) cur.nextButton.SetActive(false); yield return PageOut(cur); DestroyPage(cur); }
            yield return Fade(content, 1, 0, DialogFade);
            Cleanup(); running = false;
        }

        private void Cleanup()
        {
            if (dlg != null) { RecoveredRenameDialog.Close(dlg); dlg = null; }
            if (bgWorld != null) { Destroy(bgWorld); bgWorld = null; }
            if (bgRt != null) { bgRt.Release(); Destroy(bgRt); bgRt = null; }
            try { RecoveredSoundManager.ApplyBgmSetting(); } catch (Exception) { }
        }

        private void BuildDialog(Guide g, AudioClip clip)
        {
            dlg = RecoveredRenameDialog.Build(frontend, DialogPack, "SeasonIntroductionDialog", 1000);
            if (dlg == null) throw new InvalidOperationException("pack del dialogo no disponible");
            try { RecoveredSoundManager.StopBGM(); } catch (Exception) { } // AcquireMuteSection
            var cp = dlg.Find("ContentParent"); pageParent = dlg.Find("PageParent").transform; bgParent = dlg.Find("BackgroundParent").transform;
            content = cp.GetComponent<CanvasGroup>() ?? cp.AddComponent<CanvasGroup>(); content.alpha = 0;
            skip = dlg.Find("Skip"); RecoveredRenameDialog.Wire(skip, () => { if (action == 0) action = 2; });
            var li = dlg.Find("LoadingIndicator"); if (li != null) li.SetActive(false); // Show(): loadingIndicator.SetActive(false)
            var mask = dlg.Find("Mask"); if (mask != null) { var im = mask.GetComponent<Image>(); if (im != null) { im.raycastTarget = false; } }
            var au = new GameObject("BGM"); au.transform.SetParent(dlg.Root.transform, false); bgm = au.AddComponent<AudioSource>(); bgm.playOnAwake = false; bgm.loop = true; bgm.clip = clip; bgm.volume = 1;
            if (g.bg != null) BuildBackground(g);
        }

        // SeasonIntroductionBackgroundRenderTexture: prefab de sprites con camara ortografica -> RenderTexture (1536x2048) mostrada en un RawImage (AspectRatioFitter 0.75).
        private void BuildBackground(Guide g)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = g.bg.md5 }); if (pack == null) { Debug.LogWarning("[BBPC.SeasonIntro] fondo sin pack"); return; }
            var scene = Array.Find(pack.scenes, s => s.name == g.bg.name); if (scene == null) { Debug.LogWarning("[BBPC.SeasonIntro] fondo sin escena " + g.bg.name + " en " + string.Join(",", Array.ConvertAll(pack.scenes, x => x.name))); return; }
            var tree = RecoveredUiBuilder.Build(pack, scene, bgParent, frontend.PortraitCamera); tree.Root.SetActive(true);
            bgRt = new RenderTexture(1536, 2048, 24, RenderTextureFormat.ARGB32); bgRt.name = "SeasonIntroductionBackgroundTexture";
            var raw = tree.Root.GetComponentInChildren<RawImage>(true); if (raw == null) { var gr = tree.Find(g.bg.name); if (gr != null) raw = gr.GetComponent<RawImage>() ?? gr.AddComponent<RawImage>(); } Debug.Log("[BBPC.SeasonIntro] fondo root=" + tree.Root.name + " raw=" + (raw != null)); if (raw != null) { raw.texture = bgRt; raw.color = Color.white; raw.enabled = true; FitHeight(raw.gameObject, 1536f / 2048f); StartCoroutine(LogRect(raw, "bg")); } else Debug.LogWarning("[BBPC.SeasonIntro] fondo sin RawImage"); // el builder deja desactivado el RawImage sin textura (se asigna en runtime)
            string dir = RecoveredUiPacks.FindDirectory(g.bg.md5); var anim = RecoveredUiAnim.Load(dir); string flatFile = dir != null ? Path.Combine(dir, "bg_flat.json") : null;
            if (anim == null || flatFile == null || !File.Exists(flatFile)) { Debug.LogWarning("[BBPC.SeasonIntro] fondo sin bg_flat.json"); return; }
            var flat = JsonUtility.FromJson<FlatBg>(File.ReadAllText(flatFile));
            bgWorld = new GameObject("SeasonIntroBg " + flat.nodes[0].name); bgWorld.transform.position = new Vector3(40000f, 0f, 0f);
            BuildFlat(flat, bgWorld.transform, anim, pack);
            var cam = bgWorld.AddComponent<Camera>(); cam.orthographic = true; cam.orthographicSize = BgOrtho; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1, 1, 1, 0);
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 50f; cam.targetTexture = bgRt; cam.depth = -50; cam.allowHDR = false;
        }

        [Serializable] private sealed class FlatNode { public string name, animator; public bool active; public int parent; public float[] position, rotation, scale; public UcRenderer renderer; }
        [Serializable] private sealed class FlatBg { public FlatNode[] nodes; }

        // bg_flat.json (UiPackWorker): arbol plano con padre por indice (JsonUtility no deserializa mas de ~7 niveles de recursion).
        private static void BuildFlat(FlatBg flat, Transform root, UcData anim, RecoveredUiData ui)
        {
            var gos = new GameObject[flat.nodes.Length];
            for (int i = 0; i < flat.nodes.Length; i++)
            {
                var n = flat.nodes[i]; var go = i == 0 ? root.gameObject : new GameObject(n.name); gos[i] = go;
                if (i > 0)
                {
                    go.transform.SetParent(gos[n.parent].transform, false);
                    go.transform.localPosition = new Vector3(n.position[0], n.position[1], n.position[2]);
                    go.transform.localRotation = new Quaternion(n.rotation[0], n.rotation[1], n.rotation[2], n.rotation[3]);
                    go.transform.localScale = new Vector3(n.scale[0], n.scale[1], n.scale[2]);
                }
                var r = n.renderer;
                if (r != null && !string.IsNullOrEmpty(r.sprite) && r.color != null && r.color.Length == 4)
                {
                    var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = RecoveredUiBuilder.Asset<Sprite>(ui, r.sprite); sr.color = new Color(r.color[0], r.color[1], r.color[2], r.color[3]);
                    sr.flipX = r.flipX; sr.flipY = r.flipY; sr.enabled = r.enabled; sr.sortingOrder = r.sortingOrder;
                }
                if (!string.IsNullOrEmpty(n.animator)) foreach (var a in anim.animators) if (a.owner == n.animator) RecoveredUiClipPlayer.Attach(go, anim, a, ui);
            }
            for (int i = 1; i < gos.Length; i++) gos[i].SetActive(flat.nodes[i].active);
        }

        private void UpdateSkip(int index, int last)
        {
            // ToggleTitlePageButtonActive (false) / ToggleMediumPagesButtonActive (true) / ToggleLastPageButtonActive (false)
            if (skip != null) skip.SetActive(index > 0 && index < last);
        }

        // ---------------------------------------------------------------------------------------------------------------------------------------------
        private IntroPage CreatePage(Guide g, int index, Dictionary<GPage, string> videos)
        {
            var info = g.pages[index]; string md5, sceneName;
            if (info.prefab != null && RecoveredUiPacks.FindDirectory(info.prefab.md5) != null) { md5 = info.prefab.md5; sceneName = info.prefab.name; }
            else
            {
                md5 = SharedPack;
                switch (info.type) { case 0: sceneName = "SeasonIntroductionPageTitlePreset"; break; case 1: sceneName = "SeasonIntroductionPageVideoDownPreset"; break; case 2: sceneName = "SeasonIntroductionPageVideoUpPreset"; break; case 3: sceneName = "SeasonIntroductionPageNameBoxPreset"; break; default: sceneName = "SeasonIntroductionPageHeroImagePreset"; break; }
            }
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = md5 }); var scene = pack != null ? Array.Find(pack.scenes, s => s.name == sceneName) : null;
            if (scene == null) { Debug.LogWarning("[BBPC.SeasonIntro] pagina " + index + " sin escena " + sceneName); return null; }
            var p = new IntroPage { info = info, index = index, pack = pack, scene = scene, packDir = RecoveredUiPacks.FindDirectory(md5) };
            p.tree = RecoveredUiBuilder.Build(pack, scene, pageParent, frontend.PortraitCamera); p.root = p.tree.Root; p.root.SetActive(true);
            var rt = p.root.transform as RectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one;
            p.cg = p.root.GetComponent<CanvasGroup>() ?? p.root.AddComponent<CanvasGroup>(); p.cg.alpha = 0;
            var anim = RecoveredUiAnim.Load(p.packDir);
            Color col = Color.white; bool hasCol = !string.IsNullOrEmpty(info.colorTitle) && ColorUtility.TryParseHtmlString(info.colorTitle, out col);
            foreach (var o in scene.objects)
            {
                GameObject go; if (o.scripts == null || !p.tree.Objects.TryGetValue(o.id, out go) || go == null) continue;
                foreach (var sc in o.scripts)
                {
                    string n = sc.Substring(sc.LastIndexOf('.') + 1); var t = go.GetComponent<Text>();
                    switch (n)
                    {
                        case "IntroductionPageTitle": case "IntroductionPageTitleTimeline": if (t != null) { t.supportRichText = true; t.text = info.title ?? ""; if (hasCol) t.color = col; } break; // Title.SetTextContent (title_timeline ausente en los datos)
                        case "IntroductionPageSeasonTitle": if (t != null) { t.supportRichText = true; t.text = (info.title ?? "").Replace("_$$_", g.season.ToString()); if (hasCol) t.color = col; } break; // GetLocalizedValueWithArgs(title, season)
                        case "IntroductionPageButtonText": if (t != null) { t.supportRichText = true; t.text = info.button ?? ""; } break;
                        case "IntroductionPageDisplaySuspendedButton": p.nextButton = go; go.SetActive(false); break;
                        case "IntroductionPageSeasonLogo": AttachLogo(p, go, g.season, anim); break;
                        case "IntroductionPageHeroImage": SelectHero(go, g.season); break;
                        case "IntroductionPageElementEnableAfterVisible": p.enableAfterVisible.Add(go); break;
                        case "IntroductionPageVideoLocator": SetupVideo(p, go, videos); break;
                        case "IntroductionPageBFNameboxContainerS8": SetupNamebox(p, go, anim); break;
                        case "AudioSource": if (go.name == "SE1" || go.name == "SE2") SetupHeroSe(p, go, anim); break; // AudioSource SE1/SE2 del Hero: clip SE_Intro_Namebox (typetree), playOnAwake
                        case "SeasonIntroductionPageNameboxEffectSelector": break; // seasonalNameBoxes[28] -> ShowcaseS28 (unico hijo del pack)
                    }
                }
            }
            // Animators: los de EnableAfterVisible arrancan tras hacerse visible; el resto de la pagina (logo) desde el inicio.
            if (anim != null && anim.animators != null) foreach (var a in anim.animators)
                {
                    GameObject go; if (!p.tree.Objects.TryGetValue(a.owner, out go) || go == null) continue;
                    if (p.enableAfterVisible.Contains(go)) { var host = go; var an = a; p.enableAfterVisible.Remove(go); p.animList.Add(new KeyValuePair<GameObject, UcAnimator>(host, an)); }
                    else if (go.GetComponent<RecoveredUiClipPlayer>() == null) RecoveredUiClipPlayer.Attach(go, anim, a, pack);
                }
            p.animData = anim;
            return p;
        }

        private void AttachLogo(IntroPage p, GameObject container, int season, UcData anim)
        {
            // SeasonLogo.Start: seasonalLogos.TryGetValue(season) -> Instantiate(logo, container)
            var scene = Array.Find(p.pack.scenes, s => s.name == "LogoS" + season); if (scene == null) { Debug.LogWarning("[BBPC.SeasonIntro] sin logo de temporada " + season); return; }
            var lt = RecoveredUiBuilder.Build(p.pack, scene, container.transform, frontend.PortraitCamera); lt.Root.SetActive(true);
            var rt = lt.Root.transform as RectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one;
            if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (lt.Objects.TryGetValue(a.owner, out go) && go != null && go.GetComponent<RecoveredUiClipPlayer>() == null) RecoveredUiClipPlayer.Attach(go, anim, a, p.pack); }
            foreach (var kv in lt.Objects) p.tree.Objects[kv.Key] = kv.Value;
        }

        // ---- Hero: SE1/SE2 (AudioSource sin clip en el pack; typetree: ambos m_audioClip=SE_Intro_Namebox, playOnAwake). El clip RolePageS16 anima AudioSource.m_Enabled
        // (SE1: 0->1 a 2.0 s, SE2: 0->1 a 3.5 s); al habilitarse suena (playOnAwake): se reproduce en cada flanco 0->1 del track, contado desde que arrancan los animators.
        private void SetupHeroSe(IntroPage p, GameObject go, UcData anim)
        {
            var a = go.AddComponent<AudioSource>(); a.playOnAwake = false; a.clip = LoadSeWav("SE_Intro_Namebox");
            if (a.clip == null) { Debug.LogWarning("[BBPC.SeasonIntro] sin clip SE_Intro_Namebox"); return; }
            var times = new List<float>();
            if (anim != null && anim.clips != null) foreach (var c in anim.clips) if (c.tracks != null) foreach (var tr in c.tracks)
                        if (tr.type == 82 && tr.path == go.name && tr.prop == "m_Enabled" && tr.t != null && tr.v != null)
                            for (int j = 0; j < tr.t.Length && j < tr.v.Length; j++) if (tr.v[j] > 0.5f && (j == 0 || tr.v[j - 1] <= 0.5f)) times.Add(tr.t[j]);
            p.onVisible.Add(() => StartCoroutine(PlayAt(a, times, go.name)));
        }

        private IEnumerator PlayAt(AudioSource a, List<float> times, string label)
        {
            float t = 0; foreach (float at in times) { while (t < at) { t += Time.unscaledDeltaTime; yield return null; } if (a == null) yield break; a.Play(); Debug.Log("[BBPC.SeasonIntro] SE " + label + " @" + at.ToString("0.0")); }
        }

        // WAV PCM16 extraido del bundle original (UnityPy) a StreamingAssets/Recovered606/SeasonIntro.
        private static AudioClip LoadSeWav(string name)
        {
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, "Recovered606", "SeasonIntro", name + ".wav"); if (!File.Exists(path)) return null;
                var b = File.ReadAllBytes(path); int ch = 0, hz = 0, bits = 0, off = -1, len = 0;
                for (int i = 12; i + 8 <= b.Length;)
                {
                    string id = System.Text.Encoding.ASCII.GetString(b, i, 4); int size = BitConverter.ToInt32(b, i + 4);
                    if (id == "fmt ") { ch = BitConverter.ToInt16(b, i + 10); hz = BitConverter.ToInt32(b, i + 12); bits = BitConverter.ToInt16(b, i + 22); }
                    else if (id == "data") { off = i + 8; len = Math.Min(size, b.Length - off); break; }
                    i += 8 + size + (size & 1);
                }
                if (off < 0 || bits != 16 || ch < 1) return null;
                var f = new float[len / 2]; for (int i = 0; i < f.Length; i++) f[i] = BitConverter.ToInt16(b, off + i * 2) / 32768f;
                var clip = AudioClip.Create(name, f.Length / ch, ch, hz, false); clip.SetData(f, 0); return clip;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.SeasonIntro] wav " + name + ": " + e.Message); return null; }
        }

        // ---- NameBox showcase: IntroductionPageBFNameboxContainerS8 (Ghidra 0x2A00DD8..) + IntroductionPageNameboxCaptureCamera + IntroductionPageBFNamebox.Set ----
        // PreInit: instancia compositePrefab (camara de captura ortografica 7.2 -> RenderTexture 1440x1440 en el RawImage 2048) y por cada rol i: BFNamebox.Set(name_boxes[i]).
        // roles (typetree CaptureCamera.roles) = [3, 2, 1]. AfterBecomeVisible: rol i -> x=-12 (.cctor 0xc1400000), activo, espera 0.7*i+0.4 (.cctor 0x3f333333), SE audioClips[i], DOMoveX(x original, 0.7).
        private const float NbSlideX = -12f, NbSlideTime = 0.7f, NbDelayBase = 0.4f, NbHostX = 45000f;
        private static readonly string[] NbRoleNames = { "3", "2", "1" };
        private static readonly string[] NbClipNames = { "master", "legendarymaster", "beatgod", "beatgod" }; // audioClips (typetree)

        private static RecoveredServerBox NbBox(Dictionary<string, object> d)
        {
            if (d == null || d.Count == 0) return null;
            var box = new RecoveredServerBox { box_id = Str(d, "box_id"), box_title = Str(d, "box_title"), color = Str(d, "color") };
            var di = Map(d, "draw_info"); var dinfo = new RecoveredDrawInfo { type = (int)Num(di, "type") }; object bo; if (di.TryGetValue("border", out bo) && bo is List<object> && ((List<object>)bo).Count >= 4) { var bl = (List<object>)bo; dinfo.border = new float[4]; for (int bi = 0; bi < 4; bi++) dinfo.border[bi] = Convert.ToSingle(bl[bi], System.Globalization.CultureInfo.InvariantCulture); } box.draw_info = dinfo; // BoxModel.GetBorderWithDefault: draw_info.border [l,b,r,t]
            var fb = Map(d, "fore_box"); if (fb.Count > 0) { var si = new SongImage { uri = Str(fb, "uri") }; object us; if (fb.TryGetValue("urls", out us) && us is List<object>) { var l = new List<string>(); foreach (var u in (List<object>)us) if (u is string) l.Add((string)u); si.urls = l.ToArray(); } box.fore_box = si; }
            return box;
        }

        private void SetupNamebox(IntroPage p, GameObject go, UcData anim)
        {
            var camScene = Array.Find(p.pack.scenes, s => s.name.StartsWith("SeasonIntroductionNameboxCamera")); var raw = go.GetComponent<RawImage>();
            if (camScene == null || raw == null) { Debug.LogWarning("[BBPC.SeasonIntro] NameBox: sin escena de camara de captura (" + (camScene == null) + ") o RawImage (" + (raw == null) + ")"); return; }
            var host = new GameObject("SeasonIntroNameboxWorld", typeof(RectTransform), typeof(Canvas)); host.transform.position = new Vector3(NbHostX, 0f, 0f);
            var hc = host.GetComponent<Canvas>(); hc.renderMode = RenderMode.WorldSpace; p.nbWorld = host;
            var tree = RecoveredUiBuilder.Build(p.pack, camScene, host.transform, null);
            var rootItem = Array.Find(camScene.objects, o => o.name == camScene.name); GameObject camGo;
            if (rootItem == null || !tree.Objects.TryGetValue(rootItem.id, out camGo) || camGo == null) { Debug.LogWarning("[BBPC.SeasonIntro] NameBox: sin raiz de camara"); return; }
            p.nbRt = new RenderTexture(1440, 1440, 24, RenderTextureFormat.ARGB32); p.nbRt.name = "SeasonIntroductionNameboxTexture";
            var cam = camGo.AddComponent<Camera>(); cam.orthographic = true; cam.orthographicSize = 7.2f; cam.nearClipPlane = 0.3f; cam.farClipPlane = 50f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1, 1, 1, 0);
            cam.targetTexture = p.nbRt; cam.depth = -49; cam.allowHDR = false; hc.worldCamera = cam;
            raw.texture = p.nbRt; raw.enabled = true;
            var covers = frontend.GetComponent<RecoveredCoverCache>() ?? frontend.gameObject.AddComponent<RecoveredCoverCache>();
            var roles = new Transform[NbRoleNames.Length];
            for (int i = 0; i < roles.Length; i++)
            {
                var role = camGo.transform.Find(NbRoleNames[i]); roles[i] = role; if (role == null) continue;
                var list = p.info.nameBoxes; var e = list != null && i < list.Count ? list[i] as Dictionary<string, object> : null;
                if (e != null)
                {
                    var user = Map(e, "user"); var ri = Map(e, "rank_info");
                    RecoveredNameBox.Bind(role.Find("Name&Rank/NameBoxComponent"), covers, NbBox(Map(user, "name_box")), Str(user, "screen_name"), null, false);
                    RecoveredNameBox.ApplyRank(role.Find("Name&Rank/RankImageComponent"), (int)Num(ri, "rank"), (int)Num(ri, "level"), (int)Num(ri, "rank_num"));
                }
                role.gameObject.SetActive(false); // PreInit: GameObject.SetActive(false) hasta AfterBecomeVisible
            }
            if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject ago; if (tree.Objects.TryGetValue(a.owner, out ago) && ago != null && ago.GetComponent<RecoveredUiClipPlayer>() == null) RecoveredUiClipPlayer.Attach(ago, anim, a, p.pack); }
            var clips = new AudioClip[NbClipNames.Length]; for (int i = 0; i < clips.Length; i++) clips[i] = LoadSeWav(NbClipNames[i]);
            var src = go.AddComponent<AudioSource>(); src.playOnAwake = false;
            p.onVisible.Add(() => StartCoroutine(NbSlide(roles, clips, src)));
            Debug.Log("[BBPC.SeasonIntro] NameBox showcase construido (roles=" + roles.Length + ")");
        }

        private IEnumerator NbSlide(Transform[] roles, AudioClip[] clips, AudioSource src)
        {
            int n = roles.Length; var x0 = new float[n]; var played = new bool[n];
            for (int i = 0; i < n; i++) { if (roles[i] == null) continue; var pos = roles[i].position; x0[i] = pos.x; pos.x = NbHostX + NbSlideX; roles[i].position = pos; roles[i].gameObject.SetActive(true); }
            float total = NbSlideTime * (n - 1) + NbDelayBase + NbSlideTime, t = 0;
            while (t < total + 0.05f)
            {
                t += Time.unscaledDeltaTime;
                for (int i = 0; i < n; i++)
                {
                    if (roles[i] == null) continue; float start = NbSlideTime * i + NbDelayBase; if (t < start) continue;
                    if (!played[i]) { played[i] = true; if (i < clips.Length && clips[i] != null && src != null) src.PlayOneShot(clips[i]); }
                    float k = Mathf.Clamp01((t - start) / NbSlideTime), e = 1f - (1f - k) * (1f - k); // DOTween por defecto: OutQuad
                    var pos = roles[i].position; pos.x = Mathf.Lerp(NbHostX + NbSlideX, x0[i], e); roles[i].position = pos;
                }
                yield return null;
            }
        }

        // HeroImage.Start: seasonalHeroImages.TryGetValue(season) -> activa ese; si no existe, el resto se desactiva y se activa el ultimo (S28 solo trae la entrada 27).
        private static void SelectHero(GameObject parent, int season)
        {
            Transform exact = null, fallback = null; int best = -1;
            foreach (Transform c in parent.transform)
            {
                int id; if (c.name.Length < 2 || c.name[0] != 'S' || !int.TryParse(c.name.Substring(1), out id)) continue;
                if (id == season) exact = c; if (id <= season && id > best) { best = id; fallback = c; }
            }
            var pick = exact ?? fallback; foreach (Transform c in parent.transform) { int id; if (c.name.Length >= 2 && c.name[0] == 'S' && int.TryParse(c.name.Substring(1), out id)) c.gameObject.SetActive(c == pick); }
        }

        private void SetupVideo(IntroPage p, GameObject go, Dictionary<GPage, string> videos)
        {
            string path; if (!videos.TryGetValue(p.info, out path)) { Debug.LogWarning("[BBPC.SeasonIntro] pagina " + p.index + " sin video"); return; }
            p.rt = new RenderTexture(768, 1024, 0, RenderTextureFormat.ARGB32); p.rt.name = "IntroductionVideo" + (p.index % 2 + 1); // RenderTextureSwapChain: 768x1024
            var raw = go.GetComponent<RawImage>(); if (raw != null) { raw.texture = p.rt; raw.enabled = true; FitHeight(go, 768f / 1024f); StartCoroutine(LogRect(raw, "video" + p.index)); }
            var vp = go.GetComponent<VideoPlayer>() ?? go.AddComponent<VideoPlayer>(); vp.playOnAwake = false; vp.source = VideoSource.Url; vp.url = new Uri(path).AbsoluteUri;
            vp.renderMode = VideoRenderMode.RenderTexture; vp.targetTexture = p.rt; vp.isLooping = p.info.loop; vp.audioOutputMode = VideoAudioOutputMode.Direct; vp.Prepare(); p.vp = vp; p.videoPath = path;
        }

        private IEnumerator PageIn(IntroPage p)
        {
            // Loader.DissoveIn: OnBecomeVisible, DOFade(1, 0.4); luego AfterBecomeVisible (boton con retardo, animators, video).
            if (p.vp != null) StartCoroutine(PlayWhenReady(p));
            yield return Fade(p.cg, 0, 1, PageFade);
            if (p.animList != null) foreach (var kv in p.animList) if (kv.Key != null && kv.Key.GetComponent<RecoveredUiClipPlayer>() == null) RecoveredUiClipPlayer.Attach(kv.Key, p.animData, kv.Value, p.pack);
            foreach (var act in p.onVisible) { try { act(); } catch (Exception e) { Debug.LogWarning("[BBPC.SeasonIntro] onVisible: " + e.Message); } }
            if (p.nextButton != null) StartCoroutine(ShowButton(p));
        }

        private IEnumerator PlayWhenReady(IntroPage p)
        {
            float t = 0; while (p.vp != null && !p.vp.isPrepared && t < 20f) { t += Time.unscaledDeltaTime; yield return null; }
            if (p.vp != null && p.vp.isPrepared) { p.vp.Play(); Debug.Log("[BBPC.SeasonIntro] video " + p.index + " play"); } else Debug.LogWarning("[BBPC.SeasonIntro] video " + p.index + " no preparado");
        }

        // IntroductionPageSuspendedButton: tras button_delay_ts se activa el boton (Display: GameObject.SetActive) y se registra el click -> Next.
        private IEnumerator ShowButton(IntroPage p)
        {
            float d = p.info.delay > 0 ? p.info.delay / 1000f : 0f; float t = 0; while (t < d) { t += Time.unscaledDeltaTime; yield return null; }
            if (p.nextButton == null) yield break;
            p.nextButton.SetActive(true);
            var b = p.nextButton.GetComponent<Button>(); if (b != null) { b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { if (action == 0) action = 1; }); }
        }

        private IEnumerator PageOut(IntroPage p) { yield return Fade(p.cg, 1, 0, PageFade); }

        private void DestroyPage(IntroPage p)
        {
            if (p == null) return;
            if (p.vp != null) { p.vp.Stop(); p.vp.targetTexture = null; }
            if (p.rt != null) { p.rt.Release(); Destroy(p.rt); }
            if (p.nbRt != null) { p.nbRt.Release(); Destroy(p.nbRt); }
            if (p.nbWorld != null) Destroy(p.nbWorld);
            if (p.root != null) Destroy(p.root);
        }

        // El AspectRatioFitter del prefab llega sin datos en el pack (mode None): HeightControlsWidth con la proporcion de la RenderTexture original (video 768x1024, fondo 1536x2048).
        private static void FitHeight(GameObject go, float ratio) { var a = go.GetComponent<AspectRatioFitter>() ?? go.AddComponent<AspectRatioFitter>(); a.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth; a.aspectRatio = ratio; a.enabled = true; }

        private static IEnumerator LogRect(RawImage r, string tag) { yield return null; yield return null; if (r != null) Debug.Log("[BBPC.SeasonIntro] rect " + tag + " " + ((RectTransform)r.transform).rect + " tex=" + (r.texture != null ? r.texture.width + "x" + r.texture.height : "null") + " enabled=" + r.enabled + " active=" + r.gameObject.activeInHierarchy); }

        private static IEnumerator Fade(CanvasGroup cg, float from, float to, float time)
        {
            if (cg == null) yield break; float t = 0; cg.alpha = from;
            while (t < time) { t += Time.unscaledDeltaTime; cg.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / time)); yield return null; }
            cg.alpha = to;
        }
        private static IEnumerator FadeAudio(AudioSource a, float to, float time)
        {
            if (a == null) yield break; float from = a.volume, t = 0;
            while (t < time && a != null) { t += Time.unscaledDeltaTime; a.volume = Mathf.Lerp(from, to, Mathf.Clamp01(t / time)); yield return null; }
            if (a != null) a.volume = to;
        }

        // ---------------------------------------------------------------------------------------------------------------------------------------------
        // IntroduceVideoManager: descarga + descifrado del recurso (.bpma video, .bpmd musica) a un archivo local verificado por md5.
        private IEnumerator FetchMedia(RemoteSongFile f, string ext, Action<string> done)
        {
            string dir = Path.Combine(Application.persistentDataPath, "BBPC.Content606", "season-intro"), path = Path.Combine(dir, f.md5.ToLowerInvariant() + "." + ext);
            if (File.Exists(path)) { done(path); yield break; }
            byte[] bytes = null;
            using (var req = UnityWebRequest.Get(f.url)) { req.timeout = 120; var op = req.SendWebRequest(); while (!op.isDone) yield return null; if (req.result == UnityWebRequest.Result.Success && req.responseCode == 200) bytes = req.downloadHandler.data; else Debug.LogWarning("[BBPC.SeasonIntro] descarga " + f.url + ": HTTP " + req.responseCode + " " + req.error); }
            if (bytes == null) yield break;
            var task = Task.Run(() => { var plain = RecoveredContentBytes.Decode(f, bytes); Directory.CreateDirectory(dir); File.WriteAllBytes(path + ".tmp", plain); if (File.Exists(path)) File.Delete(path); File.Move(path + ".tmp", path); return path; });
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) { Debug.LogWarning("[BBPC.SeasonIntro] media " + f.md5 + ": " + task.Exception.GetBaseException().Message); yield break; }
            done(path);
        }

        private IEnumerator LoadClip(string path, Action<AudioClip> done)
        {
            using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.MPEG))
            {
                var op = req.SendWebRequest(); while (!op.isDone) yield return null;
                if (req.result == UnityWebRequest.Result.Success) done(DownloadHandlerAudioClip.GetContent(req)); else Debug.LogWarning("[BBPC.SeasonIntro] audio: " + req.error);
            }
        }
    }
}
