using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.Video;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // AttractDialog (Ghidra _global/AttractDialog.c, AttractPopupRegistry, AttractDialogEffectSelector). Popup de inicio de temporada (prioridad 0 de MainRoomPopupManager).
    // ShouldShow (0x29110D0): StartTs < ahora, OpenCondition nula o NeedRound <= CurrentRound, existe season_guides[season], !IsIntroduceDialogShowed(season) (csid) y !SHMS.
    // Tarea: SeasonHotfixManager.LoadAttractAsync (season_hotfix_bundle[season].attract -> SeasonHotfixAttractSo.attractEffectOverride) y CreateAttractDialog + WaitForDismiss.
    // Dialogo: Awake -> InitUI (bgImage off, close/battle desactivados), EffectSelector.Select (el override reemplaza al efecto S25 de la escena), seasonText = I18N "vs_season_num" con el numero (color del guide);
    // Show -> bgImage on, 1 s, close/battle activados. Cerrar = SetShowedDialogSeason + cerrar; BattleButton = idem + TryShowCurrentSeasonIntroduction.
    // Pack del dialogo: UiPacks/a77ac7d1... (AttractDialog del bundle lightdialog27 con UiPackWorker); override: bundle remoto + raices <prefab> + av:all (VideoClip -> mp4, AudioClip -> wav).
    public static class RecoveredAttractDialog
    {
        public const string DialogPack = "a77ac7d1a3c04e5b9d2f6e8b1c3a5d71";

        private static bool IsShowed(int season) { return RecoveredHintTag.GetLong("csid", -1) == season; }

        public static bool ShouldShow(RecoveredFrontend f)
        {
            var s = f == null ? null : f.Services; if (s == null || s.Season == null || s.Season.season_id <= 0) return false;
            long? now = s.CurrentServerTimestamp; if (!now.HasValue || s.Season.start_ts - now.Value >= 0) return false;
            if (!RecoveredSeasonIntroduction.HasGuide(f, s.Season.season_id) || IsShowed(s.Season.season_id)) return false;
            return true;
        }

        // Tarea del registry: devuelve un ancla que sigue activa mientras el dialogo este abierto (WaitForDismiss).
        public static Func<GameObject> Pick(RecoveredFrontend f, bool force)
        {
            if (!force && !ShouldShow(f)) { Debug.Log("[BBPC.Attract] ShouldShow=false"); return null; }
            Debug.Log("[BBPC.Attract] ShouldShow=true season=" + f.Services.Season.season_id);
            return () =>
            {
                var anchor = new GameObject("AttractPopupAnchor"); anchor.transform.SetParent(f.transform, false);
                f.StartCoroutine(Run(f, anchor));
                return anchor;
            };
        }

        private static IEnumerator Run(RecoveredFrontend f, GameObject anchor)
        {
            int season = f.Services.Season.season_id; var hot = f.Services.SeasonHotfix;
            string packDir = null, videoPath = null, audioPath = null; string sceneName = null;
            if (hot != null && hot.Attract != null && hot.Attract.Valid)
            {
                string name = hot.Attract.name; sceneName = "S" + season + "_ATTRACT"; // prefab raiz del bundle (SeasonHotfixAttractSo.attractEffectOverride)
                var remote = new RemoteSongFile { url = hot.Attract.url, md5 = hot.Attract.md5 };
                { string old = RecoveredUiPacks.FindDirectory(remote.md5); if (old != null && !Directory.Exists(Path.Combine(old, "videos")) && old.StartsWith(Application.persistentDataPath, StringComparison.OrdinalIgnoreCase)) { try { Directory.Delete(old, true); } catch (Exception) { } } }
                yield return RecoveredUiPacks.Ensure(remote, new[] { sceneName, "av:all" });
                packDir = RecoveredUiPacks.FindDirectory(remote.md5);
                if (packDir == null) Debug.LogWarning("[BBPC.Attract] override " + name + " no disponible: " + RecoveredUiPacks.LastError + " (se muestra el efecto por defecto)");
                else
                {
                    string[] mp4 = Directory.Exists(Path.Combine(packDir, "videos")) ? Directory.GetFiles(Path.Combine(packDir, "videos"), "*.mp4") : new string[0];
                    string[] wav = Directory.Exists(Path.Combine(packDir, "audio")) ? Directory.GetFiles(Path.Combine(packDir, "audio"), "*.wav") : new string[0];
                    if (mp4.Length > 0) videoPath = mp4[0]; if (wav.Length > 0) audioPath = wav[0];
                }
            }
            AudioClip clip = null;
            if (audioPath != null)
                using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(audioPath).AbsoluteUri, AudioType.WAV))
                {
                    var op = req.SendWebRequest(); while (!op.isDone) yield return null;
                    if (req.result == UnityWebRequest.Result.Success) clip = DownloadHandlerAudioClip.GetContent(req); else Debug.LogWarning("[BBPC.Attract] audio: " + req.error);
                }
            if (anchor == null) { if (clip != null) UnityEngine.Object.Destroy(clip); yield break; } // se salio a jugar mientras descargaba: la cola ya lo cerro
            RecoveredUiTree tree = null;
            try { tree = Build(f, season, packDir, hot != null && hot.Attract != null ? hot.Attract.md5 : null, sceneName, videoPath, clip); }
            catch (Exception e) { Debug.LogWarning("[BBPC.Attract] dialogo: " + e); }
            if (tree == null) { if (anchor != null) UnityEngine.Object.Destroy(anchor); yield break; }
            var bg = tree.Find("Mask"); var close = tree.Find("CloseButton"); var battle = tree.Find("BattleButton");
            // AttractDialog.Awake/InitUI.
            if (bg != null) bg.SetActive(false);
            SetButton(close, false); SetButton(battle, false);
            bool done = false;
            Action finish = () => { RecoveredHintTag.SetLong("csid", season); done = true; };
            RecoveredRenameDialog.Wire(close, finish);
            RecoveredRenameDialog.Wire(battle, () =>
            {
                Debug.Log("[BBPC.Attract] Tracker battle_mode/home/season_notice_board_click_opening_video");
                finish(); RecoveredSeasonIntroduction.Get(f).Open(season, true);
            });
            SetButton(close, false); SetButton(battle, false);
            // Show/ShowAnimations.
            if (bg != null) bg.SetActive(true);
            float ready = Time.realtimeSinceStartup + 1f; while (Time.realtimeSinceStartup < ready && anchor != null) yield return null;
            SetButton(close, true); SetButton(battle, true);
            while (!done && tree.Root != null && anchor != null) yield return null;
            RecoveredRenameDialog.Close(tree);
            if (clip != null) UnityEngine.Object.Destroy(clip);
            if (anchor != null) UnityEngine.Object.Destroy(anchor);
        }

        private static void SetButton(GameObject go, bool on) { if (go == null) return; var b = go.GetComponent<Button>(); if (b != null) b.enabled = on; }

        private static RecoveredUiTree Build(RecoveredFrontend f, int season, string packDir, string packMd5, string sceneName, string videoPath, AudioClip clip)
        {
            var tree = RecoveredRenameDialog.Build(f, DialogPack, "AttractDialog", 1000);
            if (tree == null) return null;
            // seasonText: I18N "vs_season_num" (_$$_ = numero, coloreado con dialog.color de season_guides).
            var st = tree.Find("SeasonText");
            if (st != null) { var t = st.GetComponent<Text>(); if (t != null) { t.supportRichText = true; string n = season.ToString(); string c = GuideColor(f, season); if (!string.IsNullOrEmpty(c)) n = "<color='" + c + "'>" + n + "</color>"; t.text = RecoveredLocalization.Text("vs_season_num", "Season _$$_").Replace("_$$_", n); } }
            if (packDir == null || packMd5 == null) return tree;
            // EffectSelector.Select: el override reemplaza al efecto por defecto (S25 desactivado) dentro de Dynamic.
            var s25 = tree.Find("S25"); if (s25 != null) s25.SetActive(false);
            var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = packMd5 });
            var scene = data == null ? null : Array.Find(data.scenes, x => x.name == sceneName);
            var dyn = tree.Find("Dynamic");
            if (scene == null || dyn == null) { Debug.LogWarning("[BBPC.Attract] override sin escena " + sceneName); return tree; }
            var eff = RecoveredUiBuilder.Build(data, scene, dyn.transform, f.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(eff, sceneName, dyn.transform);
            var rt = eff.Root.transform as RectTransform; if (rt != null) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one; }
            eff.Root.transform.SetAsFirstSibling(); eff.Root.SetActive(true);
            var anim = RecoveredUiAnim.Load(packDir);
            if (anim != null) foreach (var a in anim.animators) { GameObject go; if (eff.Objects.TryGetValue(a.owner, out go)) RecoveredUiClipPlayer.Attach(go, anim, a, data); }
            var video = eff.Find("Video");
            if (video != null && videoPath != null)
            {
                var raw = video.GetComponent<RawImage>();
                var fit = video.GetComponent<AspectRatioFitter>() ?? video.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight; fit.aspectRatio = 1.33333337f;
                var tex = new RenderTexture(1024, 768, 0); var vp = video.AddComponent<VideoPlayer>();
                vp.playOnAwake = false; vp.source = VideoSource.Url; vp.url = new Uri(videoPath).AbsoluteUri; vp.renderMode = VideoRenderMode.RenderTexture; vp.targetTexture = tex;
                vp.audioOutputMode = VideoAudioOutputMode.None; vp.isLooping = true; vp.errorReceived += (pl, m) => Debug.LogWarning("[BBPC.Attract] video: " + m); vp.Play(); // VideoRepeatController: reinicia al terminar
                f.StartCoroutine(LogVideo(vp, raw, fit));
                if (raw != null) { raw.texture = tex; raw.color = Color.white; raw.enabled = true; }
            }
            var bgm = eff.Find("BGM");
            if (bgm != null && clip != null) { var au = bgm.GetComponent<AudioSource>() ?? bgm.AddComponent<AudioSource>(); au.clip = clip; au.playOnAwake = false; au.loop = false; au.volume = 1f; au.Play(); }
            Debug.Log("[BBPC.Attract] override " + sceneName + " video=" + (videoPath != null) + " bgm=" + (clip != null));
            return tree;
        }

        private static IEnumerator LogVideo(VideoPlayer vp, RawImage raw, AspectRatioFitter fit)
        {
            yield return new WaitForSecondsRealtime(2f); if (vp == null || raw == null) yield break;
            var r = (RectTransform)raw.transform;
            if (r.rect.height < 1f && r.rect.width > 1f) { r.sizeDelta = new Vector2(r.sizeDelta.x, r.rect.width / 1.33333337f); Debug.Log("[BBPC.Attract] video sin altura: ajustada a ratio 4:3"); }
            Debug.Log("[BBPC.Attract] video prepared=" + vp.isPrepared + " playing=" + vp.isPlaying + " frame=" + vp.frame + " rect=" + r.rect + " fit=" + (fit != null && fit.enabled) + " rawEnabled=" + raw.enabled + " active=" + raw.gameObject.activeInHierarchy);
        }

        private static string GuideColor(RecoveredFrontend f, int season)
        {
            try
            {
                var dyn = f.Services.DynamicConfiguration.Values; object o;
                if (!dyn.TryGetValue("season_guides", out o)) return null; var all = o as System.Collections.Generic.Dictionary<string, object>; if (all == null || !all.TryGetValue(season.ToString(), out o)) return null;
                var m = o as System.Collections.Generic.Dictionary<string, object>; if (m == null || !m.TryGetValue("dialog", out o)) return null;
                var d = o as System.Collections.Generic.Dictionary<string, object>; if (d == null || !d.TryGetValue("color", out o)) return null; return o as string;
            }
            catch (Exception) { return null; }
        }
    }
}
