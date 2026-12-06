using System;
using System.Collections;
using System.Collections.Generic;
using BBPC.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // WorldBoss: IN 1040 (sala de 9 jugadores + event_detail.world_boss) -> carga del stage propio (el que trae `stage`, hit_type 2) -> HUD level19 -> 1042 GameWillStart.
    // Mensajes: LOG_NET_v4 / _mcp_data\server_replies\worldboss\ws_1040_in.json. Los otros 8 son registros de golpes (hit_type 1, match_id/process_id), pendientes (paso 3).
    public sealed class WbWinCondition { public int type, value; }
    public sealed class WbBoss { public string rid, title; }
    public sealed class WbWorldBossInfo { public WbBoss boss; public WbWinCondition[] win_conditions; }
    public sealed class WbEvent { public WbWorldBossInfo world_boss; public RecoveredBattleUdpServer udp_server; public RecoveredBattlePing ping_config; public long start_ts; }
    public sealed class WbPlayerInner { public RecoveredServerUser user; public RecoveredBattleRank rank_info; }
    public sealed class WbBossFightState { public int duty, online, hit_type, status; }
    public sealed class WbPlayer { public WbPlayerInner player; public WbBossFightState boss_fight; public string match_id, process_id; public SongMetadata stage; public int loading_progress; }
    public sealed class WbRoom { public string id, utoken; public int battle_id; public WbPlayer[] players; }
    public sealed class WbPayload { public WbRoom room; public WbEvent event_detail; }
    public sealed class WbMsg { public int type; public string auid, player_id; public WbPayload payload; }

    public sealed class RecoveredWorldBossBattle : MonoBehaviour
    {
        public enum Stage { Idle, Loading, Ready, Playing, Done }
        public const string HudPack = "b055f16e1d2e3a4b5c6d7e8f9a0b1c2d";
        public static RecoveredWorldBossBattle Current { get; private set; }
        public Stage State { get; private set; }

        private RecoveredFrontend fe; private WbMsg start; private WbPlayer me; private bool sim; private float loadStarted;
        private double ownScore; private int comboTotal = 1, fullScore = 5000; private WorldBossHud hud; private int bossNodes, bossDone;

        // Sim (Development Build): reproduce el IN 1040 grabado sin red; el jugador con `stage` hace de "yo" y 1042 se simula a +4 s.
        public static RecoveredWorldBossBattle SimFrom1040(RecoveredFrontend frontend, string json)
        {
            var b = frontend.gameObject.AddComponent<RecoveredWorldBossBattle>(); b.fe = frontend; b.sim = true; Current = b; b.StartLoading(json); return b;
        }

        private static WbMsg Parse(string json) { try { return SongCatalog.Read<WbMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.WBBattle] json ilegible: " + e.Message); return null; } }
        private long ServerNow() { var s = fe.Services != null ? fe.Services.CurrentServerTimestamp : null; return s.HasValue ? s.Value : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }

        private void StartLoading(string json)
        {
            start = Parse(json);
            if (start == null || start.payload == null || start.payload.room == null || start.payload.room.players == null || start.payload.event_detail == null) { Debug.LogWarning("[BBPC.WBBattle] 1040 sin room/event_detail"); return; }
            string self = fe.Services != null && fe.Services.Identity != null ? fe.Services.Identity.Auid : null;
            foreach (var p in start.payload.room.players) if (p != null && p.stage != null && (sim || (p.player != null && p.player.user != null && p.player.user.auid == self))) { me = p; break; }
            if (me == null) { Debug.LogWarning("[BBPC.WBBattle] 1040 sin jugador propio con stage"); return; }
            { var gc = me.stage.game_config; if (gc != null && gc.vs_asset != null && !string.IsNullOrEmpty(gc.vs_asset.url)) gc.asset = gc.vs_asset; } // GameConfigure.get_CurrentAsset
            State = Stage.Loading; loadStarted = Time.realtimeSinceStartup;
            Debug.Log("[BBPC.WBBattle] 1040 IN stage=" + me.stage.sid + "/" + me.stage.aid + " players=" + start.payload.room.players.Length + " boss=" + (start.payload.event_detail.world_boss != null && start.payload.event_detail.world_boss.boss != null ? start.payload.event_detail.world_boss.boss.rid : "?"));
            StartCoroutine(LoadFlow());
        }

        private IEnumerator LoadFlow()
        {
            RecoveredStageContent.RoomBattleStage = true;
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(new SongItem { stage = me.stage }, true));
            float t0 = Time.realtimeSinceStartup;
            while (true)
            {
                if (fe.Phase == FrontendPhase.PlayRoom && fe.PlayRoom.State == RecoveredPlayState.Prepared) break;
                if (Time.realtimeSinceStartup - t0 > 3f && (fe.Phase == FrontendPhase.MainRoom || fe.Phase == FrontendPhase.Splash)) { Debug.LogWarning("[BBPC.WBBattle] la carga fallo: " + fe.TutorialPreparationError); End(); yield break; }
                if (Time.realtimeSinceStartup - t0 > 240f) { Debug.LogWarning("[BBPC.WBBattle] carga > 240 s: aborto"); End(); yield break; }
                yield return null;
            }
            AttachSession(); State = Stage.Ready;
            Debug.Log("[BBPC.WBBattle] cargado en " + (int)((Time.realtimeSinceStartup - loadStarted) * 1000) + " ms");
            if (sim) StartCoroutine(RunMatch(ServerNow() + 4000));
        }

        // IN 1042 GameWillStart {start_ts} (WS real).
        public void OnWs(int type, string json)
        {
            if (type == 1042 && State == Stage.Ready) { var m = Parse(json); if (m != null && m.payload != null && m.payload.event_detail != null) StartCoroutine(RunMatch(m.payload.event_detail.start_ts)); }
        }

        private IEnumerator RunMatch(long startTs)
        {
            State = Stage.Playing; long wait = startTs - ServerNow(); Debug.Log("[BBPC.WBBattle] start_ts en " + wait + " ms");
            while (ServerNow() < startTs) yield return null;
            fe.PlayRoom.StartPreparedPlaybackVs(ServerNow, startTs);
            Debug.Log("[BBPC.WBBattle] partida iniciada");
        }

        private void AttachSession()
        {
            var pr = fe.PlayRoom; var s = pr.Session;
            comboTotal = Math.Max(1, s.Summary().nodeCount); fullScore = me.stage.CurrentDifficulty * 1000; ownScore = 0; // VSScoreHelper.GetTotalScore = dificultad*1000
            foreach (var n in s.Notes) if (!n.Human) bossNodes += n.Hold ? 1 + n.Checkpoints.Length : 1;
            var prevJ = s.Judged; s.Judged = (n, q) => { if (prevJ != null) prevJ(n, q); if (n.Human) ownScore += HitVs(q); };
            pr.StateChanged += OnPlayState; pr.SetVsMode(true);
            var ev = start.payload.event_detail;
            hud = WorldBossHud.Create(fe, pr, me.stage.CurrentDifficulty, s.FinishDuration, ev.world_boss != null ? ev.world_boss.win_conditions : null, start.payload.room.players, me);
        }

        private double HitVs(HitQuality q) { double one = (double)fullScore / comboTotal; switch (q) { case HitQuality.Perfect: return one; case HitQuality.Great: return one * 0.75; case HitQuality.Good: return one * 0.5; case HitQuality.Miss: return -one; default: return 0; } }

        private void Update()
        {
            if (hud == null || State != Stage.Playing || fe.PlayRoom == null || fe.PlayRoom.Session == null) return;
            var s = fe.PlayRoom.Session; int done = 0; // BossScore: cada nota del boss cuenta Perfect (CPU) sobre el total de notas del boss (BossFightMatchResult.BossScore, deducido: llega a dificultad*1000)
            foreach (var n in s.Notes) if (!n.Human && n.Complete) done += n.Hold ? 1 + n.Checkpoints.Length : 1;
            float bossScore = bossNodes > 0 ? (float)fullScore * Math.Min(done, bossNodes) / bossNodes : 0f;
            hud.SetTime(s.TimeMs); hud.Refresh(bossScore, (int)Math.Round(ownScore));
        }

        private void OnPlayState(RecoveredPlayState st) { if (st == RecoveredPlayState.Closed && State != Stage.Done) End(); }

        public void End()
        {
            if (State == Stage.Done) return; State = Stage.Done; RecoveredStageContent.RoomBattleStage = false;
            if (hud != null) { hud.Dispose(); hud = null; }
            if (fe != null && fe.PlayRoom != null) { fe.PlayRoom.StateChanged -= OnPlayState; fe.PlayRoom.SetVsMode(false); }
            if (Current == this) Current = null; Destroy(this);
        }
    }

    // Escena WorldBossPlayRoom (level19, pack b055f16e): WorldBossLifeBar (Init/CalcCoefficient/UpdateLifeBarByScore/UpdateLifeTypeA, Ghidra 0x2A8B2B0/0x2A8B834/0x2A88F24/0x2A8BE6C),
    // VSPlayTimeBar, WorldBossScoreComponent (PlayerScoreCell: RefreshName/RefreshScore). NO portado: iconos de cabeza en el slider (RawImage), NameRankInfoWorldBoss x9 (siguen a los roles), emoticonos, LifeBar (sangre), RPG.
    public sealed class WorldBossHud : MonoBehaviour
    {
        private RecoveredUiTree tree; private Transform mc; private Slider life, timeBar; private Text timeText; private float durationMs, curTime;
        private int selfIdx = -1, refScore, halfRef; private readonly Dictionary<int, float> cond = new Dictionary<int, float>();
        private readonly List<Text> scoreTexts = new List<Text>(); private int players;

        private Transform P(string path) { return mc != null ? mc.Find(path) : null; }
        private T C<T>(string path) where T : Component { var t = P(path); return t != null ? t.GetComponent<T>() : null; }
        private void Off(string path) { var t = P(path); if (t != null) t.gameObject.SetActive(false); }

        public static WorldBossHud Create(RecoveredFrontend fe, RecoveredPlayRoom pr, int difficulty, float durationMs, WbWinCondition[] conds, WbPlayer[] room, WbPlayer self)
        {
            var h = pr.gameObject.AddComponent<WorldBossHud>();
            try { h.Build(fe, pr, difficulty, durationMs, conds, room, self); } catch (Exception e) { Debug.LogWarning("[BBPC.WBHud] " + e); }
            return h;
        }

        private void Build(RecoveredFrontend fe, RecoveredPlayRoom pr, int difficulty, float dur, WbWinCondition[] conds, WbPlayer[] room, WbPlayer self)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredWorldBossBattle.HudPack }); if (pack == null) { Debug.LogWarning("[BBPC.WBHud] " + RecoveredUiPacks.LastError); return; }
            tree = RecoveredUiBuilder.Build(pack, pack.scenes[0], pr.transform, fe.PortraitCamera); tree.Root.transform.SetAsLastSibling();
            var cgo = tree.Find("MainCanvas"); mc = cgo.transform; cgo.transform.SetParent(tree.Root.transform, false);
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 100;
            var r = (RectTransform)mc; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one;
            foreach (var n in new[] { "VSTouchEffect", "UI/LagPanel", "UI/TipsMask", "UI/CoinUI", "UI/WorldBossEmoticonPresenter", "UI/Stage/HItResult", "UI/Stage/LifeBar", "UI/Stage/VocationalProgressComponent", "UI/Stage/BattlerInfo", "UI/Stage/VSNetGroup", "Notes", "RoomDecors",
                "Keys/KeysContainer/KeyBoard1", "Keys/KeysContainer/KeyBoard2", "Keys/KeysContainer/KeyBoard3", "Keys/KeysContainer/KeyBoard4", "Keys/KeysContainer/Drum1", "Keys/KeysContainer/Drum2", "Keys/KeysContainer/Drum3", "Keys/KeysContainer/Drum4" }) Off(n);
            foreach (var g in tree.Objects.Values) if (g != null && g.name == "BossHeadIcon") g.SetActive(false); // sin textura de avatar: un RawImage vacio saldria blanco
            life = C<Slider>("UI/Stage/WorldBossLifeBar/Slider"); refScore = difficulty * 250; halfRef = refScore / 2; // SetDifficulty
            timeBar = C<Slider>("UI/Stage/TimeBar/ProgressBar"); timeText = C<Text>("UI/Stage/TimeBar/TimeText"); durationMs = dur; if (timeBar != null) timeBar.value = 0; if (timeText != null) timeText.text = "00:00";
            // Init(conditions): texto + coeficiente por condicion (hasta 2); el padre del texto se activa solo si hay condicion.
            int maxScore = difficulty * 1000; string[] paths = { "UI/Stage/Conditions/ConditionText1/Text1", "UI/Stage/Conditions/ConditionText2/Text2" };
            for (int i = 0; i < 2; i++)
            {
                var t = P(paths[i]); bool has = conds != null && i < conds.Length && conds[i] != null;
                if (t != null && t.parent != null) t.parent.gameObject.SetActive(has);
                if (!has) continue;
                var c = conds[i]; var tx = t != null ? t.GetComponent<Text>() : null;
                if (tx != null) tx.text = RecoveredLocalization.Text("win_condition_type_" + c.type, "").Replace("_$$_", c.value.ToString());
                cond[c.type] = CalcCoefficient(maxScore, c);
            }
            // WorldBossScoreComponent.Init: celda `ranking` (indice de sala) <= 2 con el nombre del jugador.
            players = room != null ? room.Length : 0; if (room != null) for (int k = 0; k < room.Length; k++) if (ReferenceEquals(room[k], self)) selfIdx = k;
            for (int i = 0; i < 3; i++)
            {
                var cell = P("UI/Stage/PlayerScoreInfo/PlayerScoreCell" + (i + 1)); if (cell == null) continue;
                var nt = cell.Find("Parents/NameText"); var st = cell.Find("Parents/ScoreText");
                bool has = room != null && i < room.Length && room[i] != null && room[i].player != null && room[i].player.user != null;
                cell.gameObject.SetActive(has); scoreTexts.Add(st != null ? st.GetComponent<Text>() : null);
                if (has && nt != null) nt.GetComponent<Text>().text = room[i].player.user.screen_name;
                if (has && st != null) st.GetComponent<Text>().text = "0";
            }
            Debug.Log("[BBPC.WBHud] HUD montado dificultad=" + difficulty + " duracion=" + dur + " ms condiciones=" + cond.Count);
        }

        // WorldBossLifeBar.CalcCoefficient: tipo 1 = value/maxScore; tipo 2 = (value/maxScore)/3.
        private static float CalcCoefficient(int maxScore, WbWinCondition c)
        {
            if (c.type == 1) return c.value / (float)maxScore;
            if (c.type == 2) return c.value / (float)maxScore / 3f;
            return 0f;
        }

        // UpdateLifeBarByScore (tipos 1/2): rio1 = c1*boss vs el mejor jugador; rio2 = c2*(n*boss) vs la suma; gana el de menor "present" (GetMaxPresent). UpdateLifeTypeA: max=ref, valor=(rio-jugador)+half.
        public void Refresh(float bossScore, int ownScore)
        {
            if (selfIdx >= 0 && selfIdx < scoreTexts.Count && scoreTexts[selfIdx] != null) scoreTexts[selfIdx].text = ownScore.ToString(); // RefreshScore por ranking
            if (life == null) return;
            int sum = ownScore, max = ownScore, n = Math.Max(1, players); float c1, c2;
            cond.TryGetValue(1, out c1); cond.TryGetValue(2, out c2);
            if (!cond.ContainsKey(1) && !cond.ContainsKey(2)) return;
            int river1 = (int)(c1 * bossScore), river2 = (int)(c2 * (n * bossScore));
            float p1 = (float)((river1 - max) + halfRef) / refScore, p2 = (float)((river2 - sum) + halfRef) / refScore;
            int player, river; if (p1 <= p2) { player = max; river = river1; } else { player = sum; river = river2; }
            life.maxValue = refScore; life.value = (river - player) + halfRef;
        }

        public void SetTime(float ms)
        {
            if (ms < curTime || timeBar == null) return; curTime = ms; if (durationMs <= 0) return; timeBar.value = Mathf.Clamp01(ms / durationMs);
            var left = TimeSpan.FromMilliseconds(Math.Max(0, durationMs - ms)); if (timeText != null) timeText.text = left.Hours < 1 ? left.ToString(@"mm\:ss") : left.ToString(@"hh\:mm\:ss");
        }

        public void Dispose() { if (tree != null && tree.Root != null) Destroy(tree.Root); Destroy(this); }
    }
}
