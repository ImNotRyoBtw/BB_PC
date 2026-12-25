using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // HUD de la partida VS (escena OnlineVSPlayRoom = level11 de data.unity3d; pack generado con tools\uipack\level_to_pack.py + level_anim.py).
    // Logica del original (Ghidra): VSScoreGroup.SetScore/SetRivalName/SetPlayerPlayType, VSLifeBar.UpdateLifeTypeA (max = dificultad*250, valor = rival-propio+max/2; 0 puntos o empate -> max 1, valor .5),
    // VSPlayTimeBar.UpdatePlayTime (slider = t/duracion, texto = restante mm:ss o hh:mm:ss, solo avanza), VSBattlerInfoText.SetName/SetStatus/RefreshNetIcon, VSRivalClickKeyEffect.Play (trigger "Play").
    // NO portado: iconos de cabeza (RawImage), monedas, PK. Emoticonos y ojo: RecoveredVsEmoji.
    [DefaultExecutionOrder(100)]
    public sealed class RecoveredVsHud : MonoBehaviour
    {
        public const string Pack = "3b5a1d0e7c2f4a96b8d1e0c4f7a29b13";
        private RecoveredUiTree tree; private RecoveredUiData packData; private UcData animData; private Transform mc; private Slider life, timeBar; private Text timeText, ownScore, rivalScore;
        private int refScore, halfRef; private float durationMs, curTime; private GameObject[] hi = new GameObject[2], disc = new GameObject[2]; private int[] netState = { 99, 99 };
        private Action<int, bool> rivalKeys;
        private int selfPlayType; private bool rivalLeft; public Action OnQuit;
        private int[] condScores; private int condProgress, condPrev = -1; private GameObject condGo; private Text condText; // TrialConditionPresenter (escena TrialChallengeRoom, level36)
        private static readonly string[] KeyNames = { "Left", "Down", "Up", "Right" };

        private Transform P(string path) { return mc != null ? mc.Find(path) : null; }
        private T C<T>(string path) where T : Component { var t = P(path); return t != null ? t.GetComponent<T>() : null; }
        private void Off(string path) { var t = P(path); if (t != null) t.gameObject.SetActive(false); }

        public static RecoveredVsHud Create(RecoveredFrontend fe, RecoveredPlayRoom pr, int playType, string rivalName, string selfGuild, string rivalGuild, int difficulty, float durationMs, string packId = null, int[] condition = null, int progress = 0)
        {
            var h = pr.gameObject.AddComponent<RecoveredVsHud>(); h.condScores = condition; h.condProgress = progress;
            try { h.Build(fe, pr, playType, rivalName, selfGuild, rivalGuild, difficulty, durationMs, packId ?? Pack); }
            catch (Exception e) { Debug.LogWarning("[BBPC.VsHud] " + e); }
            return h;
        }

        private void Build(RecoveredFrontend fe, RecoveredPlayRoom pr, int playType, string rivalName, string selfGuild, string rivalGuild, int difficulty, float dur, string packId)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = packId }); if (pack == null) { Debug.LogWarning("[BBPC.VsHud] " + RecoveredUiPacks.LastError); return; }
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(packId));
            packData = pack; animData = anim;
            tree = RecoveredUiBuilder.Build(pack, pack.scenes[0], pr.transform, fe.PortraitCamera); tree.Root.transform.SetAsLastSibling();
            var cgo = tree.Find("MainCanvas"); mc = cgo.transform; cgo.transform.SetParent(tree.Root.transform, false);
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 100;
            var r = (RectTransform)mc; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one;
            foreach (var n in new[] { "VSTouchEffect", "UI/LagPanel", "UI/TomJerryProgressComponent", "UI/TipsMask", "UI/CoinUI", "UI/EmoticonPresenters" /* lo enciende RecoveredVsEmoji */, "UI/Stage/PKSliders", "UI/Stage/HItResult", "Notes",
                "Keys/KeysContainer/KeyBoard1", "Keys/KeysContainer/KeyBoard2", "Keys/KeysContainer/KeyBoard3", "Keys/KeysContainer/KeyBoard4", "Keys/KeysContainer/Drum1", "Keys/KeysContainer/Drum2", "Keys/KeysContainer/Drum3", "Keys/KeysContainer/Drum4" }) Off(n);
            foreach (var g in tree.Objects.Values) if (g != null && (g.name == "BossHeadIcon" || g.name == "BFHeadIcon")) g.SetActive(false); // sin textura de avatar: un RawImage vacio saldria blanco
            selfPlayType = playType;
            // PlayType 2: VSScoreGroup / VSLifeBar / OnlineVSNetGroup se reflejan (localScale.x = -1) y los textos se contra-reflejan.
            if (playType == 2)
            {
                Flip(P("UI/Stage/ScoreGroup")); Flip(P("UI/Stage/LifeBar")); Flip(P("UI/Stage/VSNetGroup/Reversible"));
                // OnlineVSNetGroup.SetPlayerPlayType (0x26BF840, ensamblador): Reversible = (-1,1,1), LagText = (-1,1,1), QuitButtonText = Vector3.one. En el prefab QuitButton y su Text ya van a -1: con PlayType 1 se anulan entre si.
                Flip(P("UI/Stage/VSNetGroup/Reversible/LagText")); var quitText = P("UI/Stage/VSNetGroup/Reversible/QuitButton/Text"); if (quitText != null) quitText.localScale = Vector3.one;
                foreach (var n in new[] { "BossScore/ScoreTitleLabel", "BossScore/ScoreNumText", "BossScore/ScoreComboText", "BFScore/ScoreTitleLabel", "BFScore/ScoreNumText", "BFScore/ScoreComboText" }) Flip(P("UI/Stage/ScoreGroup/" + n));
            }
            ownScore = C<Text>("UI/Stage/ScoreGroup/BFScore/ScoreNumText"); rivalScore = C<Text>("UI/Stage/ScoreGroup/BossScore/ScoreNumText");
            var rt = C<Text>("UI/Stage/ScoreGroup/BossScore/ScoreTitleLabel"); if (rt != null) rt.text = rivalName; // SetRivalName
            life = C<Slider>("UI/Stage/LifeBar/Slider"); refScore = difficulty * 250; halfRef = refScore / 2; // SetDifficulty
            timeBar = C<Slider>("UI/Stage/TimeBar/ProgressBar"); timeText = C<Text>("UI/Stage/TimeBar/TimeText"); durationMs = dur; if (timeBar != null) timeBar.value = 0; if (timeText != null) timeText.text = "00:00";
            SetInfo(0, "UI/Stage/BattlerInfo/PlayerBattlerInfo", "YOU", selfGuild); SetInfo(1, "UI/Stage/BattlerInfo/RivalBattlerInfo", rivalName, rivalGuild);
            var ct = P("UI/Stage/TrialCondition"); if (ct != null) { condGo = ct.gameObject; condText = ct.GetComponentInChildren<Text>(true); if (condScores == null) condGo.SetActive(false); }
            SetScores(0, 0);
            rivalKeys = RecoveredRivalKeys.Attach(pr, mc, playType == 2);
            Debug.Log("[BBPC.VsHud] HUD montado playType=" + playType + " rival=" + rivalName + " dificultad=" + difficulty + " duracion=" + dur + " ms");
            RecoveredHitTips.Attach(pr, mc);
        }

        // PkSliders (RecoveredPkSliders): raiz del prefab UI/Stage/PKSliders (apagado hasta ShowSlider) y datos del pack
        public Transform Mc { get { return mc; } }
        public Transform PkRoot { get { return P("UI/Stage/PKSliders"); } }
        public RecoveredUiTree Tree { get { return tree; } } public RecoveredUiData PackData { get { return packData; } } public UcData AnimData { get { return animData; } }

        // VSBattlerInfoText. ResetPosition 0x2A1FA64 (tras cada instanciacion de rol y al acabar SwitchPosition) guarda fixPosition en MUNDO: x del pivote del rol, borde superior del sprite + ortho de la camara principal/5*0,4.
        // PlayType 2 intercambia bfInfoText/bossInfoText (InitPrefabList). LateUpdate 0x2A1FD44: RootContainer.position = GetPositionWithCamera (0x2A1FCA0, ensamblador) = (fix.x/(ortho/5), fix.y); solo x va dividida.
        // bfObject (+0x78) nunca se asigna en la clase (SetName no lo escribe y no esta serializado): su rama no se ejecuta. La camara de MainCanvas (UICamera, level11) es hija de Main Camera: la sigue al moverse, pero su ortho es fijo, 5
        // (6,5 en la temporada de carrera: RacePresenter.cameras = [Main Camera, UICamera]); los zooms y ambients solo cambian el de Main Camera.
        public float UiCameraSize = 5f; private readonly Transform[] infoRoot = new Transform[2]; private readonly Vector3[] infoFix = new Vector3[2]; private RecoveredRolePresentation infoRoles;
        public void PlaceInfos(RecoveredRolePresentation roles, int only = -1)
        {
            if (mc == null || roles == null || roles.SceneCamera == null) return; infoRoles = roles;
            for (int i = 0; i < 2; i++)
            {
                Vector3 w; if ((only >= 0 && i != only) || !roles.VsInfoPosition((i == 0) == (selfPlayType == 2), out w)) continue;
                w.y += roles.SceneCamera.orthographicSize / 5f * 0.4f; infoFix[i] = w; infoRoot[i] = P("UI/Stage/BattlerInfo/" + (i == 0 ? "PlayerBattlerInfo" : "RivalBattlerInfo") + "/BattlerName");
                if (Debug.isDebugBuild) Debug.Log("[BBPC.VsHud] etiqueta " + (i == 0 ? "propia" : "rival") + " fix x=" + w.x.ToString("0.00") + " y=" + w.y.ToString("0.00"));
            }
        }
        // Tras RecoveredPlayRoom.LateUpdate (Roles.Sample mueve la camara) y RecoveredVsRace.
        private void LateUpdate()
        {
            if (infoRoles == null || infoRoles.SceneCamera == null || mc == null) return; var cam = infoRoles.SceneCamera; var c = cam.transform.position; var r = ((RectTransform)mc).rect;
            for (int i = 0; i < 2; i++)
            {
                var label = infoRoot[i]; if (label == null) continue; float x = infoFix[i].x / (cam.orthographicSize / 5f) - c.x, y = infoFix[i].y - c.y;
                var p = mc.TransformPoint(new Vector3(r.center.x + x / (2f * UiCameraSize * cam.aspect) * r.width, r.center.y + y / (2f * UiCameraSize) * r.height, 0f)); label.position = new Vector3(p.x, p.y, label.position.z);
            }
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

        // TrialConditionPresenter.UpdateCondition: id = max(umbrales alcanzados, progreso previo); fuera de rango oculta; id 0 -> trial_win_condition_0, resto -> _1 (arg = umbral[id]).
        private void UpdateCondition(int score)
        {
            if (condScores == null || condGo == null) return;
            int id = 0; for (int i = 0; i < condScores.Length; i++) if (condScores[i] <= score) id = i + 1;
            id = Math.Max(id, Math.Max(0, condProgress)); if (id == condPrev) return; condPrev = id;
            if (id < 0 || id >= condScores.Length) { condGo.SetActive(false); return; }
            condGo.SetActive(true);
            if (condText != null) condText.text = RecoveredLocalization.Text(id == 0 ? "trial_win_condition_0" : "trial_win_condition_1", id == 0 ? "Reach Score _$$_" : "Reach Score _$$_ For More Rewards").Replace("_$$_", condScores[id].ToString());
        }

        // VSLifeBar.SetHeadIcon (0x27539E0): propio -> BFImage = RawImage "BFHeadIcon" del pack (SetRightHeadIcon), rival -> BossImage = "BossHeadIcon" (SetLeftHeadIcon); textura = HeadIcon del primer rol (OnlineVSGameManager roles[0], VSRoleAsset.LoadHeadIconTextures). Sin icono (rol sin head_icon): se deja vacio.
        public void SetHeadIcons(RecoveredCoverCache covers, RecoveredServerRole self, RecoveredServerRole rivalRole)
        {
            Bind1(covers, "BFHeadIcon", self); Bind1(covers, "BossHeadIcon", rivalRole);
        }
        // LoadAllHeadIcons (VSRoleAssets, TrialRoleAsset d__50): sin rol o sin icono propio, Resources "VersusBattle/DefaultPlayerHeadIcon" (textura original del APK).
        public void DefaultHeadIcon(string name)
        {
            var lb = P("UI/Stage/LifeBar"); var tex = Resources.Load<Texture2D>("VersusBattle/DefaultPlayerHeadIcon"); if (lb == null || tex == null) return;
            foreach (var ri in lb.GetComponentsInChildren<RawImage>(true)) if (ri.name == name) { ri.texture = tex; ri.enabled = true; ri.gameObject.SetActive(true); Debug.Log("[BBPC.VsHud] HeadIcon " + name + " por defecto"); return; }
        }
        private void Bind1(RecoveredCoverCache covers, string name, RecoveredServerRole role)
        {
            var lb = P("UI/Stage/LifeBar"); if (lb == null || role == null) return; if (role.head_icon == null) { DefaultHeadIcon(name); return; }
            foreach (var ri in lb.GetComponentsInChildren<RawImage>(true)) if (ri.name == name) { var b = ri.GetComponent<RecoveredCoverBinding>() ?? ri.gameObject.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, role.head_icon, ri, null, true); ri.enabled = true; ri.gameObject.SetActive(true); Debug.Log("[BBPC.VsHud] HeadIcon " + name + " rol=" + role.rid); return; }
            Debug.LogWarning("[BBPC.VsHud] LifeBar sin RawImage " + name);
        }

        public void SetScores(int own, int rival)
        {
            UpdateCondition(own);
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
            if ((netState[0] == -1) != (self == -1)) { var sl = P(selfPlayType == 2 ? "UI/Stage/VSNetGroup/BossLeaveGameLabel" : "UI/Stage/VSNetGroup/BFLeaveGameLabel"); if (sl != null) sl.gameObject.SetActive(self == -1); } // UpdateWeakNetTip 0x2D37450: SetSelfLeaveTextVisible con la red propia caida
            int[] s = { self, rival };
            for (int i = 0; i < 2; i++) { if (netState[i] == s[i]) continue; netState[i] = s[i]; if (disc[i] != null) disc[i].SetActive(s[i] == -1); if (hi[i] != null) hi[i].SetActive(s[i] == 1); }
        }

        // OnlineVSPlayRoomPresenter.UpdateWeakNetTip con IsRivalDisconnectNet: SetRivalLeaveTextVisible (selfPlayType 2 -> BFLeaveText, 1 -> BossLeaveText) + SetQuitButtonVisible.
                public void SetRivalLeft()
        {
            if (rivalLeft) return; rivalLeft = true; SetNet(0, -1);
            string lbl = selfPlayType == 2 ? "UI/Stage/VSNetGroup/BFLeaveGameLabel" : "UI/Stage/VSNetGroup/BossLeaveGameLabel";
            var t = P(lbl); if (t != null) { t.gameObject.SetActive(true); } // texto del prefab, "Has left the game": la clase no lo cambia ni lleva componente de idioma (vs_online_leaved_game = "You have left the room" es de OnlineRoomStatePresenter)
            var q = P("UI/Stage/VSNetGroup/Reversible/QuitButton");
            if (q != null) { q.gameObject.SetActive(true); var qb = q.GetComponent<Button>(); if (qb != null) { qb.interactable = true; qb.onClick.RemoveAllListeners(); qb.onClick.AddListener(() => { qb.interactable = false; if (OnQuit != null) OnQuit(); }); } } // _Awake_b__11_0: desactiva el boton y lanza QuitAction
            Debug.Log("[BBPC.VsHud] rival desconectado: Disconnect + " + lbl);
        }

        // VSLifeBar.UpdateLife 0x2753E14: cada golpe valido hace latir el icono de la barra de vida (AC_VS_HeadIcon, 1 -> 1,5 -> 1 en 0,17 s): propio = BFAnimator "Play_Reverse", rival = BossAnimator "Play".
        private RecoveredUiClipPlayer ownHead, rivalHead;
        public void HitHead(bool own)
        {
            string name = own ? "BFHeadIcon" : "BossHeadIcon"; var p = own ? ownHead : rivalHead;
            if (p == null)
            {
                var t = P("UI/Stage/LifeBar/Slider/Handle Slide Area/Handle/" + name); if (t == null || animData == null || animData.animators == null) return;
                foreach (var a in animData.animators) { GameObject go; if (tree.Objects.TryGetValue(a.owner, out go) && go == t.gameObject) { p = RecoveredUiClipPlayer.Attach(go, animData, a, packData); break; } }
                if (p == null) return; if (own) ownHead = p; else rivalHead = p;
            }
            p.PlayState(own ? "Play_Reverse" : "Play");
        }
        public void RivalKey(int key, bool emptyTouch) { if (rivalKeys != null) rivalKeys(key, emptyTouch); if (!emptyTouch) HitHead(false); } // el estado del Animator tras el trigger "Play"

        // OnlineVSPlayRoomPresenter.SetCanvasEnable(bool): mainCanvas.enabled (HUD VS); devuelve los canvas que apago para restaurarlos.
        public System.Collections.Generic.List<Canvas> SetCanvasEnable(bool on, System.Collections.Generic.List<Canvas> restore)
        {
            if (on) { RecoveredHitTips.TurnOn(mc, restore); return restore; }
            return RecoveredHitTips.TurnOff(mc, tree != null && tree.Root != null ? tree.Root.GetComponentsInChildren<Canvas>() : new Canvas[0]);
        }

        // CoinUIPresenter.Awake (Ghidra 0x26A20C4): con actividad, CoinUI queda activo y los iconos BFIcon/BossIcon llevan GetSpriteWithDefault(icono, light=true) = lightSprite del PlayRoomConfig.
        // El texto propio es BFText si PlayType==1, BossText si no (Awake_b__1); suscrito a selfCoinCount. El del rival sale de rivalCoinCount (no portado: sin recuento de monedas del rival).
        public bool CoinUiShow(Sprite icon)
        {
            var ui = P("UI/CoinUI"); if (ui == null) return false; ui.gameObject.SetActive(true);
            foreach (var n in new[] { "UI/CoinUI/BFLayout/BFCoin/BFIcon", "UI/CoinUI/BossLayout/BossCoin/BossIcon" }) { var im = C<Image>(n); if (im != null && icon != null) im.sprite = icon; }
            Off(selfPlayType == 2 ? "UI/CoinUI/BFLayout" : "UI/CoinUI/BossLayout"); // rival: sin contador hasta portar sus monedas
            return true;
        }
        public void CoinUiSelf(int count) { var t = C<Text>(selfPlayType == 2 ? "UI/CoinUI/BossLayout/BossCoin/BossText" : "UI/CoinUI/BFLayout/BFCoin/BFText"); if (t != null) t.text = count.ToString(); }
        public void Dispose() { if (tree != null && tree.Root != null) Destroy(tree.Root); Destroy(this); }
    }
}
