using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // ArenaTransitionDialog (Ghidra 0x268F448 Show/PlayAnimation): maskObj escala 60 -> 0 (1 s, OutCirc), callback (cambio de pantalla), 0,5 s, 0 -> 60 (1 s, InCirc), callback final.
    // Prefab del bundle heavydialog6 (pack 180d8d18...): MaskImage (sprite FIGHT, material mask_material: stencil ref1 Replace, ColorMask 0, alpha clip) e Image negra (masked_material: stencil comp Equal, ref 2, readmask 1).
    public sealed class RecoveredArenaTransition : MonoBehaviour
    {
        public const string PackMd5 = "180d8d18557c1be29e75ad808dcde99a";
        public static void Play(RecoveredFrontend fe, Transform parent, Action onMid, Action onDone = null)
        {
            if (parent == null || !parent.gameObject.activeInHierarchy) { Debug.LogWarning("[BBPC.Arena] padre inactivo: sin transicion, callbacks directos"); if (onMid != null) onMid(); if (onDone != null) onDone(); return; } // StartCoroutine falla en un GameObject inactivo y dejaria la sala a medias
            var host = new GameObject("ArenaTransition"); host.transform.SetParent(parent, false);
            host.AddComponent<RecoveredArenaTransition>().Run(fe, parent, host, onMid, onDone);
        }

        private void Run(RecoveredFrontend fe, Transform parent, GameObject host, Action onMid, Action onDone) { StartCoroutine(Co(fe, parent, host, onMid, onDone)); }

        private static Material Mat(Shader sh, float colorMask, float stencil, float comp, float op, float read, float write, float clip)
        {
            var m = new Material(sh);
            m.SetFloat("_ColorMask", colorMask); m.SetFloat("_Stencil", stencil); m.SetFloat("_StencilComp", comp); m.SetFloat("_StencilOp", op);
            m.SetFloat("_StencilReadMask", read); m.SetFloat("_StencilWriteMask", write); m.SetFloat("_UseUIAlphaClip", clip);
            if (clip > 0f) m.EnableKeyword("UNITY_UI_ALPHACLIP");
            return m;
        }

        private IEnumerator Co(RecoveredFrontend fe, Transform parent, GameObject host, Action onMid, Action onDone)
        {
            RecoveredUiTree tree = null; Transform mask = null;
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                var sc = pack != null ? Array.Find(pack.scenes, s => s.name == "ArenaTransitionDialog") : null;
                if (sc == null) throw new InvalidOperationException("pack ArenaTransitionDialog ausente: " + RecoveredUiPacks.LastError);
                tree = RecoveredUiBuilder.Build(pack, sc, parent, fe.PortraitCamera);
                tree.Root.transform.SetAsLastSibling();
                var cgo = tree.Find("Canvas");
                cgo.transform.SetParent(tree.Root.transform, false);
                var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 200;
                var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
                var sh = Canvas.GetDefaultCanvasMaterial().shader;
                var mi = tree.Find("MaskImage"); var bi = tree.Find("Image");
                mi.GetComponent<Image>().material = Mat(sh, 0f, 1f, 8f, 2f, 255f, 255f, 1f);   // mask_material
                bi.GetComponent<Image>().material = Mat(sh, 15f, 2f, 3f, 0f, 1f, 0f, 0f);       // masked_material
                mask = mi.transform;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Arena] transicion no disponible: " + e.Message); if (onMid != null) onMid(); if (onDone != null) onDone(); if (tree != null && tree.Root != null) Destroy(tree.Root); Destroy(host); yield break; }
            mask.localScale = Vector3.one * 60f;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime) { float k = Mathf.Sqrt(1f - (t - 1f) * (t - 1f)); mask.localScale = Vector3.one * (60f * (1f - k)); yield return null; } // OutCirc 60 -> 0
            mask.localScale = Vector3.zero;
            try { if (onMid != null) onMid(); } catch (Exception e) { Debug.LogWarning("[BBPC.Arena] mid: " + e); }
            yield return new WaitForSecondsRealtime(0.5f);
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime) { float k = 1f - Mathf.Sqrt(1f - t * t); mask.localScale = Vector3.one * (60f * k); yield return null; } // InCirc 0 -> 60
            try { if (onDone != null) onDone(); } catch (Exception e) { Debug.LogWarning("[BBPC.Arena] done: " + e); }
            Destroy(tree.Root); Destroy(host);
        }
    }
}
