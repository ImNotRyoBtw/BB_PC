using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // SeasonDisplayDetailDialog (DialogTool.CreateDisplayDetailDialog(content, ref); bundle heavydialog8 -> pack ac397d08, UiPackWorker). SetDetailContent(content) -> Text del Scroll View/Content.
    // LateUpdate: el Slider solo se ve si Content.rect.height > Viewport.rect.height; slider.value = 1 - scroll.verticalNormalizedPosition y viceversa (UpdateSliderValue/UpdateScrollPosition).
    public static class RecoveredDetailDialog
    {
        public const string PackMd5 = "ac397d08de14acab93cedf684cf1eef2";
        public static RecoveredUiTree Show(RecoveredFrontend f, string content, int order)
        {
            var t = RecoveredRenameDialog.Build(f, PackMd5, "SeasonDisplayDetailDialog", order); if (t == null) return null;
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            var contentGo = t.Find("Content"); var tx = contentGo != null ? contentGo.transform.Find("Text") : null;
            if (tx != null && tx.TryGetComponent<Text>(out var txt)) { txt.supportRichText = true; txt.text = content ?? ""; }
            System.Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); RecoveredRenameDialog.Close(t); };
            RecoveredRenameDialog.Wire(t.Find("OKButton"), close);
            var back = t.Find("BackButton"); if (back != null) back.SetActive(false); // DialogTool.CreateDisplayDetailDialog (0x2CEE1F4): closeButton(0x58).gameObject.SetActive(false)
            var sv = t.Find("Scroll View"); var sl = t.Find("Slider");
            if (sv != null && sl != null && sv.TryGetComponent<ScrollRect>(out var sr) && sl.TryGetComponent<Slider>(out var sd)) f.StartCoroutine(SliderSync(t, sr, sd));
            return t;
        }
        private static IEnumerator SliderSync(RecoveredUiTree t, ScrollRect sr, Slider sd)
        {
            sd.onValueChanged.AddListener(v => { if (sr != null) sr.verticalNormalizedPosition = 1f - v; });
            while (t.Root != null && sr != null && sd != null)
            {
                yield return null;
                if (t.Root == null || sr == null || sd == null) yield break;
                if (sr.content != null && sr.viewport != null) sd.gameObject.SetActive(sr.content.rect.height > sr.viewport.rect.height);
                sd.SetValueWithoutNotify(1f - sr.verticalNormalizedPosition);
            }
        }
    }
}
