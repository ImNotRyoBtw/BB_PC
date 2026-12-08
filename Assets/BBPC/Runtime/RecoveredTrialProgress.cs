using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // TrialPlayerProgressView.Refresh(scores, currentScore, role) (Ghidra 0x2AD82FC) + TrialScoreIndicatorView.Refresh (0x2AD87E8).
    // Pack ProgressPack: prefab TrialScoreIndicatorView de sharedassets32.assets (level_to_pack.py sharedassets32.assets ... TrialScoreIndicatorView + level_anim.py) y los Texture2D de los campos del script:
    // starOnSprite = sharedassets3.assets/bf01 (100x100), starOffSprite = sharedassets32.assets/bfh (100x100) -> Sprites/starOn_bf01.png y starOff_bfh.png.
    // Con role (primer BF del maker): textura = HeadIcon (encendido) / HeadIconDark (apagado, si falta HeadIcon) cargada por StoragedSpritesManager.LoadTextureCommon; sin role se quedan star on/off.
    public static class RecoveredTrialProgress
    {
        public const string Pack = "7a1e0c3dd4f84b6a9e3d5c7b1f2a4d60";
        private static Texture2D starOn, starOff; private static int idx;

        private static Texture2D Tex(string file)
        {
            var dir = RecoveredUiPacks.FindDirectory(Pack); if (dir == null) return null;
            var path = System.IO.Path.Combine(dir, "Sprites/" + file); if (!System.IO.File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(System.IO.File.ReadAllBytes(path)); return t;
        }

        public static void Refresh(RecoveredFrontend fe, Transform view, int[] scoresIn, int current, RecoveredServerRole role)
        {
            if (view == null || scoresIn == null) return;
            var fillT = view.Find("SliderBG/SliderProgress"); var parent = view.Find("SliderBG/Slider");
            var img = fillT != null ? fillT.GetComponent<Image>() : null; if (img == null || parent == null) return;
            foreach (var old in new List<Transform>(Children(parent))) if (old.name == "TrialScoreIndicatorView") UnityEngine.Object.Destroy(old.gameObject);
            var s = (int[])scoresIn.Clone(); Array.Sort(s); if (s.Length < 2) return; // OrderBy(x => x).ToArray(); Length < 2 -> return
            int s0 = s[0], sl = s[s.Length - 1]; int span = sl - s0;
            if (span == 0) { img.fillAmount = 0f; return; }
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) { Debug.LogWarning("[BBPC.Trial] ProgressPack ausente: " + RecoveredUiPacks.LastError); return; }
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack)); if (starOn == null) starOn = Tex("starOn_bf01.png"); if (starOff == null) starOff = Tex("starOff_bfh.png");
            var covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            float fill = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                float prop = (float)(s[i] - s0) / span; bool on = s[i] <= current;
                Indicator(fe, parent, pack, anim, covers, s[i], prop, on, role);
                if (i != 0 && current <= s[i] && s[i - 1] < current) { float f = (float)(current - s[i - 1]) / (s[i] - s[i - 1]); fill = prop * f + ((float)(s[i - 1] - s0) / span) * (1f - f); }
            }
            img.fillAmount = sl <= current ? 1f : fill;
        }

        private static System.Collections.IEnumerator Report(RecoveredCoverCache covers, RawImage ri, string url)
        {
            yield return new WaitForSecondsRealtime(6f);
            Debug.Log("[BBPC.TrialProgress] tras 6 s url=" + url + " tex=" + (ri != null && ri.texture != null ? ri.texture.name + " " + ri.texture.width + "x" + ri.texture.height : "null") + " attempts=" + covers.NetworkAttempts + " activos=" + covers.ActiveRequests + " lastError=" + covers.LastError);
        }

        private static IEnumerable<Transform> Children(Transform t) { foreach (Transform c in t) yield return c; }

        private static void Indicator(RecoveredFrontend fe, Transform parent, RecoveredUiData pack, UcData anim, RecoveredCoverCache covers, int score, float prop, bool on, RecoveredServerRole role)
        {
            var tree = RecoveredUiBuilder.Build(pack, pack.scenes[0], fe.transform, fe.PortraitCamera); var go = tree.Find("TrialScoreIndicatorView"); if (go == null) { UnityEngine.Object.Destroy(tree.Root); return; }
            go.name = "TrialScoreIndicatorView"; go.transform.SetParent(parent, false); UnityEngine.Object.Destroy(tree.Root); go.SetActive(true);
            var rt = (RectTransform)go.transform; rt.anchorMin = new Vector2(prop, rt.anchorMin.y); rt.anchorMax = new Vector2(prop, rt.anchorMax.y); rt.anchoredPosition = Vector2.zero; rt.localScale = Vector3.one;
            var tx = go.transform.Find("Text"); if (tx != null && tx.TryGetComponent<Text>(out var t)) t.text = score.ToString();
            var star = go.transform.Find("Star"); if (star == null) return;
            if (star.TryGetComponent<RawImage>(out var ri))
            {
                ri.texture = on ? starOn : starOff; ri.enabled = true; ri.color = new Color(1f, 1f, 1f, on ? 1f : 0.3f);
                if (idx++ == 0) Debug.Log("[BBPC.TrialProgress] role=" + (role != null ? role.rid : "null") + " head_icon=" + (role != null && role.head_icon != null ? (role.head_icon.urls != null && role.head_icon.urls.Length > 0 ? role.head_icon.urls[0] : "sin urls") : "null") + " dark=" + (role != null && role.head_icon_dark != null ? "si" : "null"));
                var ic = role != null ? (on ? role.head_icon : (role.head_icon_dark ?? role.head_icon)) : null; // RoleModel +0x30 HeadIcon / +0x38 HeadIconDark
                if (ic != null) { var b = star.GetComponent<RecoveredCoverBinding>() ?? star.gameObject.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, ic, ri, null); string dbgUrl = RecoveredCoverCache.PublicUrl(ic); Debug.Log("[BBPC.TrialProgress] HeadIcon " + (on ? "on" : "off") + " url=" + (dbgUrl ?? "(null/no valido)") + " remote=" + covers.AllowRemote + " tex=" + (ri.texture != null ? ri.texture.name : "null") + " enabled=" + ri.enabled); covers.StartCoroutine(Report(covers, ri, dbgUrl));
                if (ri.texture == null) { ri.texture = on ? starOn : starOff; ri.enabled = true; ri.color = new Color(1f, 1f, 1f, on ? 1f : 0.3f); } } // la estrella queda hasta que llegue el HeadIcon
            }
            if (anim != null && anim.animators != null) foreach (var a in anim.animators) { var p = RecoveredUiClipPlayer.Attach(star.gameObject, anim, a, pack); if (p != null) p.PlayState(on ? "Star_Active" : "Star_Inactive"); break; } // SetTrigger Active/Inactive
        }
    }
}
