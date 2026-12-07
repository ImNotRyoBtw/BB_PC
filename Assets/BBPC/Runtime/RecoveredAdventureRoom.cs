using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // AdventureRoomController (escena level6 de data.unity3d; pack b055f190... generado con tools\uipack\level_to_pack.py level6 Canvas).
    // Start (Ghidra _global\AdventureRoomController._Start_d__23): Tracker adventure/chapter_end_page/enter; ChapterNameText = titulo del capitulo jugado;
    // AdvProgressSlider.LoadAllIcon(sections, 0, -1, -1) (todo encendido); RefreshNextModel(GetNextChapter); NextButton/ReturnButton; TryReport (result/report, aqui en dry-run).
    public sealed class RecoveredAdventureRoom : MonoBehaviour
    {
        public const string Pack = "b055f1901d2e3a4b5c6d7e8f9a0b1c2d";
        private RecoveredAdventure adv; private Transform root; private RecoveredUiTree tree;

        public static RecoveredAdventureRoom Show(RecoveredAdventure adventure, RecoveredAdvChapter played, RecoveredAdvChapter next)
        {
            var go = new GameObject("AdventureRoom"); go.transform.SetParent(adventure.Frontend.transform, false);
            var r = go.AddComponent<RecoveredAdventureRoom>(); r.Build(adventure, played, next); return r;
        }

        private Transform P(string path) { return root != null ? root.Find(path) : null; }
        private static void Txt(Transform t, string v) { if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; }

        private void Build(RecoveredAdventure adventure, RecoveredAdvChapter played, RecoveredAdvChapter next)
        {
            adv = adventure; var fe = adv.Frontend;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) throw new InvalidOperationException(RecoveredUiPacks.LastError);
            var sc = Array.Find(pack.scenes, s => s.name == "Canvas"); tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera);
            tree.Root.transform.SetParent(transform, false);
            var cgo = tree.Find("Canvas"); cgo.transform.SetParent(tree.Root.transform, false); root = cgo.transform;
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 950;
            var rt = (RectTransform)root; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one;
            Debug.Log("[BBPC.Adventure] Tracker adventure/chapter_end_page/enter");
            Txt(P("ChapterNameText"), played.title);
            adv.LoadAllIcons(P("AdvProgressSlider"), played.sections, 1f, -1, -1);
            // GetDiamonds (DiaText/SlidingRewardBar/GetMoreButton): depende de la respuesta de result/report + result/reward (aqui dry-run, sin recompensa confirmada) -> oculto.
            var gd = P("GetDiamonds"); if (gd != null) gd.gameObject.SetActive(false);
            // RefreshNextModel
            var nextWeek = P("DownBgImage/NextWeek"); var none = P("DownBgImage/NoMoreText");
            if (next == null) { if (nextWeek != null) nextWeek.gameObject.SetActive(false); if (none != null) none.gameObject.SetActive(true); }
            else
            {
                if (none != null) none.gameObject.SetActive(false);
                Txt(P("DownBgImage/NextWeek/NextImage/NextBossNameText"), next.title);
                var boss = P("DownBgImage/NextWeek/NextBossRawImage");
                if (boss != null && boss.TryGetComponent<RawImage>(out var raw))
                { var b = boss.GetComponent<RecoveredCoverBinding>() ?? boss.gameObject.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; b.fitBox = ((RectTransform)boss).sizeDelta; b.Bind(adv.Covers, next.cover, raw, null, false, true); }
                adv.LoadReward(next, P("DownBgImage/NextWeek/NextRewardImage"));
            }
            Hook(P("DownBgImage/NextWeek/NextButton"), () => Close("next"));
            Hook(P("ReturnButton"), () => Close("return"));
            Debug.Log("[BBPC.Adventure] sala de fin de capitulo montada cap=" + played.chapter_id + " siguiente=" + (next != null ? next.chapter_id.ToString() : "ninguno"));
        }

        private static void Hook(Transform t, Action a) { if (t != null && t.TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a()); } }

        private void Close(string why)
        {
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            // click_back/click_next_chapter (Tracker). Next sin progreso del servidor (el POST de report no se envia): se vuelve a la pestana Adventure.
            Debug.Log("[BBPC.Adventure] chapter_end_page " + why);
            var fe = adv.Frontend; Destroy(gameObject); fe.ShowMainRoom(); fe.Navigation.Select(MainPage.Adventure);
        }
    }
}
