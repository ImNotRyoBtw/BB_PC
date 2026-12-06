using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // HUD de la partida VS (escena OnlineVSPlayRoom = level11 de data.unity3d; pack generado con tools\uipack\level_to_pack.py + level_anim.py).
    // Logica del original (Ghidra): VSScoreGroup.SetScore/SetRivalName/SetPlayerPlayType, VSLifeBar.UpdateLifeTypeA (max = dificultad*250, valor = rival-propio+max/2; 0 puntos o empate -> max 1, valor .5),
    // VSPlayTimeBar.UpdatePlayTime (slider = t/duracion, texto = restante mm:ss o hh:mm:ss, solo avanza), VSBattlerInfoText.SetName/SetStatus/RefreshNetIcon, VSRivalClickKeyEffect.Play (trigger "Play").
    // NO portado: seguimiento de posicion sobre el role (los roles del port van a textura), iconos de cabeza (RawImage), VSTouchEffect (anima UIGradient), emoticonos, monedas, PK.
    public sealed class RecoveredVsHud : MonoBehaviour
    {
        public const string Pack = "3b5a1d0e7c2f4a96b8d1e0c4f7a29b13";
        private RecoveredUiTree tree; private Transform mc; private Slider life, timeBar; private Text timeText, ownScore, rivalScore;
        private int refScore, halfRef; private float durationMs, curTime; private GameObject[] hi = new GameObject[2], disc = new GameObject[2]; private int[] netState = { 99, 99 };
        private readonly Dictionary<int, RecoveredUiClipPlayer> keyFx = new Dictionary<int, RecoveredUiClipPlayer>();
        private int selfPlayType; private bool rivalLeft; public Action OnQuit;
        private static readonly string[] KeyNames = { "Left", "Down", "Up", "Right" };

        private Transform P(string path) { return mc != null ? mc.Find(path) : null; }
        private T C<T>(string path) where T : Component { var t = P(path); return t != null ? t.GetComponent<T>() : null; }
        private void Off(string path) { var t = P(path); if (t != null) t.gameObject.SetActive(false); }

        public static RecoveredVsHud Create(RecoveredFrontend fe, RecoveredPlayRoom pr, int playType, string rivalName, string selfGuild, string rivalGuild, int difficulty, float durationMs)
        {
            var h = pr.gameObject.AddComponent<RecoveredVsHud>();
            try { h.Build(fe, pr, playType, rivalName, selfGuild, rivalGuild, difficulty, durationMs); }
            catch (Exception e) { Debug.LogWarning("[BBPC.VsHud] " + e); }
            return h;
        }

        private void Build(RecoveredFrontend fe, RecoveredPlayRoom pr, int playType, string rivalName, string selfGuild, string rivalGuild, int difficulty, float dur)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) { Debug.LogWarning("[BBPC.VsHud] " + RecoveredUiPacks.LastError); return; }
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack));
            tree = RecoveredUiBuilder.Build(pack, pack.scenes[0], pr.transform, fe.PortraitCamera); tree.Root.transform.SetAsLastSibling();
            var cgo = tree.Find("MainCanvas"); mc = cgo.transform; cgo.transform.SetParent(tree.Root.transform, false);
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 100;
            var r = (RectTransform)mc; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one;
            foreach (var n in new[] { "VSTouchEffect", "UI/LagPanel", "UI/TomJerryProgressComponent", "UI/TipsMask", "UI/CoinUI", "UI/EmoticonPresenters", "UI/Stage/PKSliders", "UI/Stage/HItResult", "Notes",
                "Keys/KeysContainer/KeyBoard1", "Keys/KeysContainer/KeyBoard2", "Keys/KeysContainer/KeyBoard3", "Keys/KeysContainer/KeyBoard4", "Keys/KeysContainer/Drum1", "Keys/KeysContainer/Drum2", "Keys/KeysContainer/Drum3", "Keys/KeysContainer/Drum4" }) Off(n);
            foreach (var g in tree.Objects.Values) if (g != null && (g.name == "BossHeadIcon" || g.name == "BFHeadIcon")) g.SetActive(false); // sin textura de avatar: un RawImage vacio saldria blanco
            selfPlayType = playType;
            // PlayType 2: VSScoreGroup / VSLifeBar / OnlineVSNetGroup se reflejan (localScale.x = -1) y los textos se contra-reflejan.
            if (playType == 2)
            {
                Flip(P("UI/Stage/ScoreGroup")); Flip(P("UI/Stage/LifeBar")); Flip(P("UI/Stage/VSNetGroup/Reversible"));
                foreach (var n in new[] { "BossScore/ScoreTitleLabel", "BossScore/ScoreNumText", "BossScore/ScoreComboText", "BFScore/ScoreTitleLabel", "BFScore/ScoreNumText", "BFScore/ScoreComboText" }) Flip(P("UI/Stage/ScoreGroup/" + n));
            }
            ownScore = C<Text>("UI/Stage/ScoreGroup/BFScore/ScoreNumText"); rivalScore = C<Text>("UI/Stage/ScoreGroup/BossScore/ScoreNumText");
            var rt = C<Text>("UI/Stage/ScoreGroup/BossScore/ScoreTitleLabel"); if (rt != null) rt.text = rivalName; // SetRivalName
            life = C<Slider>("UI/Stage/LifeBar/Slider"); refScore = difficulty * 250; halfRef = refScore / 2; // SetDifficulty
            timeBar = C<Slider>("UI/Stage/TimeBar/ProgressBar"); timeText = C<Text>("UI/Stage/TimeBar/TimeText"); durationMs = dur; if (timeBar != null) timeBar.value = 0; if (timeText != null) timeText.text = "00:00";
            SetInfo(0, "UI/Stage/BattlerInfo/PlayerBattlerInfo", "YOU", selfGuild); SetInfo(1, "UI/Stage/BattlerInfo/RivalBattlerInfo", rivalName, rivalGuild);
            SetScores(0, 0);
            if (anim != null && anim.animators != null)
                for (int k = 0; k < 4; k++)
                {
                    var t = P("Keys/KeysContainer/RivalCllickEffect/" + KeyNames[k] + "/KeyEffect"); if (t == null) continue;
                    string oid = null; foreach (var kv in tree.Objects) if (kv.Value == t.gameObject) oid = kv.Key;
                    foreach (var a in anim.animators) if (a.owner == oid) keyFx[k] = RecoveredUiClipPlayer.Attach(t.gameObject, anim, a, pack);
                }
            Debug.Log("[BBPC.VsHud] HUD montado playType=" + playType + " rival=" + rivalName + " dificultad=" + difficulty + " duracion=" + dur + " ms, efectos de tecla=" + keyFx.Count);
        }

        private static void Flip(Transform t) { if (t != null) t.localScale = new Vector3(-1, 1, 1); }

        private void SetInfo(int i, string path, string name, string guild)
        {
            var info = P(path); if (info == null) return; info.gameObject.SetActive(true);
            var nt = info.Find("BattlerName/Text"); if (nt != null) { nt.GetComponent<Text>().text = name; ((RectTransform)nt).anchoredPosition = new Vector2(0, 58); } // SetName + SetStatus (anchoredPosition (0,58))
            var arrow = info.Find("BattlerName/Arrow"); if (arrow != null) arrow.gameObject.SetActive(true); var knife = info.Find("BattlerName/Knife"); if (knife != null) knife.gameObject.SetActive(false);
            var cu = info.Find("BattlerName/ConnectUI"); if (cu != null) ((RectTransform)cu).anchoredPosition = new Vector2(name.Length < 6 ? -100f : -160f, -5f);
            var gh = info.Find("BattlerName/Layout/Horizontal"); if (gh != null) { bool has = !string.IsNullOrEmpty(guild); gh.gameObject.SetActive(has); var gt = gh.Find("GuildText"); if (has && gt != null) gt.GetComponent<Text>().text = guild; }
            var hl = info.Find("BattlerName/ConnectUI/HighLatency"); var dc = info.Find("BattlerName/ConnectUI/Disconnect"); hi[i] = hl != null ? hl.gameObject : null; disc[i] = dc != null ? dc.gameObject : null;
        }

        public void SetScores(int own, int rival)
        {
            if (ownScore != null) ownScore.text = own.ToString(); if (rivalScore != null) rivalScore.text = rival.ToString();
            if (life == null) return;
            if (own + rival == 0 || rival - own == 0) { life.maxValue = 1; life.value = 0.5f; } else { life.maxValue = refScore; life.value = (rival - own) + halfRef; } // UpdateLifeTypeA
        }

        public void SetTime(float ms)
        {
            if (ms < curTime || timeBar == null) return; curTime = ms; if (durationMs <= 0) return; timeBar.value = Mathf.Clamp01(ms / durationMs);
            var left = TimeSpan.FromMilliseconds(Math.Max(0, durationMs - ms)); if (timeText != null) timeText.text = left.Hours < 1 ? left.ToString(@"mm\:ss") : left.ToString(@"hh\:mm\:ss");
        }

        // RefreshNetIcon: Disconnect si -1, HighLatency si 1.
        public void SetNet(int self, int rival)
        {
            if (rivalLeft) rival = -1; // GetOtherNetState -1: el rival ya no esta en la sala
            int[] s = { self, rival };
            for (int i = 0; i < 2; i++) { if (netState[i] == s[i]) continue; netState[i] = s[i]; if (disc[i] != null) disc[i].SetActive(s[i] == -1); if (hi[i] != null) hi[i].SetActive(s[i] == 1); }
        }

        // OnlineVSPlayRoomPresenter.UpdateWeakNetTip con IsRivalDisconnectNet: SetRivalLeaveTextVisible (selfPlayType 2 -> BFLeaveText, 1 -> BossLeaveText: "vs_online_leaved_game") + SetQuitButtonVisible.
                public void SetRivalLeft()
        {
            if (rivalLeft) return; rivalLeft = true; SetNet(0, -1);
            string lbl = selfPlayType == 2 ? "UI/Stage/VSNetGroup/BFLeaveGameLabel" : "UI/Stage/VSNetGroup/BossLeaveGameLabel";
            var t = P(lbl); if (t != null) { t.gameObject.SetActive(true); var x = t.GetComponent<Text>(); if (x != null) x.text = RecoveredLocalization.Text("vs_online_leaved_game", "Has left the game"); }
            var q = P("UI/Stage/VSNetGroup/Reversible/QuitButton");
            if (q != null) { q.gameObject.SetActive(true); var qb = q.GetComponent<Button>(); if (qb != null) { qb.interactable = true; qb.onClick.RemoveAllListeners(); qb.onClick.AddListener(() => { qb.interactable = false; if (OnQuit != null) OnQuit(); }); } } // _Awake_b__11_0: desactiva el boton y lanza QuitAction
            Debug.Log("[BBPC.VsHud] rival desconectado: Disconnect + " + lbl);
        }

        public void RivalKey(int key, bool emptyTouch) { RecoveredUiClipPlayer p; if (keyFx.TryGetValue(key, out p) && p != null) p.PlayState("LeftKey"); } // el estado del Animator tras el trigger "Play"

        // OnlineVSPlayRoomPresenter.SetCanvasEnable(bool): mainCanvas.enabled (HUD VS); devuelve los canvas que apago para restaurarlos.
        public System.Collections.Generic.List<Canvas> SetCanvasEnable(bool on, System.Collections.Generic.List<Canvas> restore)
        {
            if (on) { foreach (var c in restore) if (c != null) c.enabled = true; return restore; }
            var l = new System.Collections.Generic.List<Canvas>(); if (tree != null && tree.Root != null) foreach (var c in tree.Root.GetComponentsInChildren<Canvas>()) if (c.enabled) { c.enabled = false; l.Add(c); } return l;
        }

        public void Dispose() { if (tree != null && tree.Root != null) Destroy(tree.Root); Destroy(this); }
    }
}
