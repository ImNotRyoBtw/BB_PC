using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Modo Trial ("Trial Of God"). Entrada: battle/season data.battle_1v1_entry.summon_entry.trial (TrialEntryModel: status 1 espera, 2 Prepare, 3 Play).
    // TrialManager.UpdateFromModel (Ghidra 0x2ABCDEC): status 3 -> PlayStateViewModel, 2 -> PrepareStateViewModel, otro -> WaitingForOpen.
    // TrialPopupRegistry (prioridad 5, VSPopupManager): estado Play, end_ts > ahora, finish < target, id distinto del ultimo (Pref.Trial.last.popup.trial.id) o pasadas 24 h
    // (Pref.Trial.last.popup.shown.timestamp) -> TrialPopupDialog (pack trialdialog e8e97c15...). NO portado: TrialPrepare (flujo God sin evidencia de red), comparacion de rango de ShouldShow.
    public sealed class RecoveredTrial : MonoBehaviour
    {
        public const string DialogPack = "e8e97c15714542e4d5ff6cb8c6aacf3e";
        public const string PrefId = "Pref.Trial.last.popup.trial.id", PrefTs = "Pref.Trial.last.popup.shown.timestamp";
        [Serializable] public class Reward { public int type, quantity; }
        [Serializable] public class Entry { public string trial_id; public int status, target, finish; public long end_ts; public Reward[] remaining_rewards; }
        public class Summon { public Entry trial; }
        public class Battle { public Summon summon_entry; }
        public class Data { public Battle battle_1v1_entry; }
        public class Env { public int status; public Data data; }

        public static RecoveredTrial Current { get; private set; }
        private RecoveredFrontend fe; private Entry entry; private RecoveredUiTree dlg;

        // Sim (Development): entrada grabada (season LOG_NET_v3 l.108, status 3) con end_ts = ahora + 2 dias; ignora las Pref de ultimo popup.
        public static void OfferSim(RecoveredFrontend f)
        {
            var e = JsonUtility.FromJson<Entry>(System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/trial_entry.json")));
            e.end_ts = (f.Services.CurrentServerTimestamp ?? 0) + 172800000L; Open(f, e);
        }

        public static Entry FromSeason(RecoveredFrontend f)
        {
            var s = f.Services; if (s.Season == null || string.IsNullOrEmpty(s.Season.raw)) return null;
            var env = SongCatalog.Read<Env>(s.Season.raw); var d = env != null ? env.data : null;
            return d != null && d.battle_1v1_entry != null && d.battle_1v1_entry.summon_entry != null ? d.battle_1v1_entry.summon_entry.trial : null;
        }

        // Enganche de VsPopupQueue (registry Trial, prioridad 5).
        public static IEnumerator PopupFlow(RecoveredFrontend f)
        {
            var e = FromSeason(f); long? now = f.Services.CurrentServerTimestamp; if (e == null || now == null) yield break;
            Debug.Log("[BBPC.Trial] season trial id=" + e.trial_id + " status=" + e.status + " end=" + e.end_ts + " finish=" + e.finish + "/" + e.target);
            if (e.status != 3 || e.end_ts <= now.Value || e.finish >= e.target) yield break;
            long last; long.TryParse(PlayerPrefs.GetString(PrefTs, "0"), out last);
            if (PlayerPrefs.GetString(PrefId, "") == e.trial_id && now.Value - last < 86400001L) yield break;
            PlayerPrefs.SetString(PrefId, e.trial_id); PlayerPrefs.SetString(PrefTs, now.Value.ToString()); PlayerPrefs.Save();
            Open(f, e); yield return null;
            while (Current != null) yield return null;
        }

        public static void Open(RecoveredFrontend f, Entry e)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.Trial"); go.transform.SetParent(f.transform, false);
            var c = go.AddComponent<RecoveredTrial>(); c.fe = f; c.entry = e; Current = c;
            try { c.ShowPopup(); } catch (Exception ex) { Debug.LogWarning("[BBPC.Trial] popup fallo: " + ex); Destroy(go); Current = null; }
        }

        private Transform Parent { get { return fe.Navigation.Pages[MainPage.Versus].Root.transform; } }

        // TrialPopupDialog.Start: Tracker god_trial_window/show; Refresh(remaining, rewards): RemainingTime = I18N("ends_in") + " " + GetRemainingTimeString(end_ts - ahora); RewardDisplay por premio.
        private void ShowPopup()
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = DialogPack }); if (pack == null) throw new InvalidOperationException("pack ausente: " + RecoveredUiPacks.LastError);
            var sc = Array.Find(pack.scenes, x => x.name == "TrialPopupDialog"); if (sc == null) throw new InvalidOperationException("escena ausente");
            dlg = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); var root = dlg.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
            RecoveredShopDialogs.Layer(root, 900);
            long now = fe.Services.CurrentServerTimestamp ?? 0;
            Text(dlg.Find("RemainingTime"), RecoveredLocalization.Text("ends_in", "Ends in") + " " + RecoveredTimeText.RemainingString(entry.end_ts - now));
            Debug.Log("[BBPC.Trial] Tracker battle_mode/god_trial_window/show; recompensas=" + (entry.remaining_rewards != null ? entry.remaining_rewards.Length : 0));
            var rp = dlg.Find("RewardParent");
            if (rp != null && entry.remaining_rewards != null)
                foreach (var rw in entry.remaining_rewards)
                {   // RewardDisplay (prefab base, no esta en el bundle trialdialog): solo diamante tiene sprite original en el port (RecoveredRewardSprites.Diamond).
                    if (rw.type != 1) { Debug.Log("[BBPC.Trial] RewardDisplay tipo " + rw.type + " x" + rw.quantity + " sin prefab RewardDisplay portado"); continue; }
                    var sp = RecoveredRewardSprites.Diamond(rw.quantity); var g = new GameObject("Reward" + rw.type, typeof(RectTransform)); g.transform.SetParent(rp.transform, false);
                    var img = g.AddComponent<RawImage>(); if (sp != null) img.texture = sp.texture; ((RectTransform)g.transform).sizeDelta = new Vector2(100f, 100f);
                    var t = new GameObject("Num", typeof(RectTransform)).AddComponent<Text>(); t.transform.SetParent(g.transform, false); t.text = "x " + rw.quantity; t.font = Font.CreateDynamicFontFromOSFont("Arial", 24); t.alignment = TextAnchor.LowerCenter; t.color = Color.white; t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one; t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
                }
            Wire("Close", Dismiss);
            Wire("OK", () => { Debug.Log("[BBPC.Trial] Tracker battle_mode/god_trial_window/click_go -> ShowPlayerSongList"); Dismiss(); RecoveredTrialList.Open(fe, entry); });
        }

        private static void Text(GameObject go, string v) { if (go != null && go.TryGetComponent<Text>(out var t)) t.text = v; }
        private void Wire(string name, Action a)
        {
            var go = dlg.Find(name);
            if (go != null && go.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a()); }
            else Debug.LogWarning("[BBPC.Trial] boton ausente: " + name);
        }
        private void Dismiss() { if (dlg != null && dlg.Root != null) { dlg.Root.SetActive(false); Destroy(dlg.Root); } dlg = null; Current = null; Destroy(gameObject); }
    }

    // Lista de niveles (escena TrialChallengeRoom / ShowPlayerSongList). Pendiente: ver ESTADO_PORT.
    public static class RecoveredTrialList
    {
        public static void Open(RecoveredFrontend f, RecoveredTrial.Entry e) { Debug.Log("[BBPC.Trial] lista de niveles: no portada aun"); }
    }
}
