using System;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Animators de RankBar de la pagina VS (sharedassets3: StarLight0..4 con controller StarsChange {None, Demotion, Promotion}, Defence0..4 {DefendStar}, estrella master...). La pagina del port (Resources/Recovered606/navigation.json) no los traia:
    // se exportaron con tools\uipack\level_anim.py (sharedassets3.assets RankBar) a UiPacks/5a1c0b7e... y se enlazan por id de objeto ("sharedassets3.assets:<pathid>"). RankBar.ProStars/DeStars (Ghidra) usan el estado
    // "Promotion"/"Demotion" de la estrella que cambia (hash promotion/demotion); el resto de estados quedan en su clip por defecto (None).
    public static class RecoveredRankBarAnim
    {
        public const string Pack = "5a1c0b7e4d2f4896b3a1c7e9d0f24b68";
        public static void Attach(RecoveredUiTree page)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) { Debug.LogWarning("[BBPC.RankBar] " + RecoveredUiPacks.LastError); return; }
                var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack)); int n = 0;
                if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (page.Objects.TryGetValue(a.owner, out go) && go != null) { RecoveredUiClipPlayer.Attach(go, anim, a, pack); n++; } }
                Debug.Log("[BBPC.RankBar] animators enlazados: " + n + "/" + (anim != null && anim.animators != null ? anim.animators.Length : 0));
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.RankBar] " + e.Message); }
        }
        public static void PlayStar(GameObject starLight, bool promotion)
        {
            var p = starLight != null ? starLight.GetComponent<RecoveredUiClipPlayer>() : null; if (p == null) return;
            starLight.SetActive(true); p.PlayState(promotion ? "Promotion" : "Demotion");
        }
        // DisplayShieldDecreaseAnimation -> DefendCardPresenter.ShowDefendAnimationByIndex(i): clip DefendStar del Animator Defence<i> (escudo que protege la estrella i). Disparo real (escudos guardados vs actuales) sin portar: sin semantica evidenciada.
        public static void PlayDefend(GameObject defence)
        {
            var p = defence != null ? defence.GetComponent<RecoveredUiClipPlayer>() : null; if (p == null) return; defence.SetActive(true); p.PlayState("DefendStar");
        }
    }
}
