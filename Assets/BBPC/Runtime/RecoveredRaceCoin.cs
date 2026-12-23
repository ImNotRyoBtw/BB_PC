using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using BBPC.Gameplay;

namespace BBPC.UnityRuntime
{
    // Race Coin de VS con evento activo (VSPlayRoomCoinManager + VSRaceCoinManager + CoinUIPresenter, Ghidra 0x26A2D60 InitCoinModel / 0x26A7430 CombineCoinConfigToBeatMap / 0x26A36C4 CheckAsCoin / 0x2D0B93C RefreshHeadSpriteToCoin).
    //  - Datos: game_config.race_coin del stage (JSON del servidor, 1040 de la sala; GameConfigure [JsonProperty("race_coin")]). Sin actividad (NoActivity) no hay monedas.
    //  - Notas: Combine marca la accion cuyo (ts,key) coincide EXACTO con un NoteConfig; esa celda lleva la moneda: Image del HeadNode = GetSpriteWithDefault(coinLight, isPlayerCell): lightSprite ("coin") propio, darkSprite ("coin-h") rival.
    //  - Recogida (GameStageViewModel.DealRecord -> DealCoinCell): nota moneda propia con acierto (no Miss), una vez por nota: selfCoinCount+1 (ReactiveProperty -> CoinUI texto) y PlayCoinSound(self): PlayOneShot(audioClip del PlayRoomConfig, vol 1). La moneda no cambia el score.
    //  - PlayRoomConfig = MonoBehaviour del bundle holiday_activity[id].playroom_config (*26Config: Sprite coin / coin-h + AudioClip SE) -> pack "config:all" (UiPackWorker).
    //  - Rival: DealCoinCell(isCPU) sin Miss -> RivalNormalCoin+1 (rivalCoinCount; sin sonido: PlayCoinSound solo suena si isSelf). CoinUIPresenter.Awake en VS 1v1 solo se suscribe a selfCoinCount y oculta el layout del otro lado: no hay contador rival en pantalla.
    //  - Sprite: GetSpriteWithDefault(default, light) = lightSprite/darkSprite (PlayRoomConfig) o Resources "Texture/<id>" / "Texture/<id>_dark" (base: christmas_2023, winter_2023; PNG exportados a StreamingAssets/Recovered606/RaceCoin) o HitCell.coinLight del prefab (coinLight.png/coinLight_dark.png).
    //  - Fever: VSRaceCoinManager.LoadBeatMap carga el .bpm de fever (game_config.race_coin.fever.beatmap, mismo cifrado que los charts) al preparar; DealRaceCoin solo lo juega tras el reporte si fever_hit!=0 (servidor), IsSeasonIndex(16) (season_id==16) y CoinFrenzy existe (FeverGate). CoinFrenzy (nodo de level11) no se porta: la season 16 no existe hoy.
    // NO portado: CoinFrenzyPresenter (ronda de fever), VSScoreChangePresenter (sync de monedas por red).
    public sealed class RecoveredRaceCoin
    {
        private static Dictionary<string, object> D(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
        private static string S(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : null; }

        // activityID de la partida: en el original VSGameManager.ActivityModel.id (battle/season activity); BBPC_SIM_HOLIDAY lo fuerza (diagnostico).
        public static string ActivityId(RecoveredFrontend fe)
        {
            string id = Environment.GetEnvironmentVariable("BBPC_SIM_HOLIDAY"); if (!string.IsNullOrEmpty(id)) return id;
            var s = fe != null ? fe.Services : null; if (s == null || s.Season == null) return null;
            long? now = s.CurrentServerTimestamp; id = s.Season.activity_id;
            return string.IsNullOrEmpty(id) || now == null || now.Value > s.Season.activity_close_ts ? null : id;
        }
        private static RemoteSongFile ConfigPack(RecoveredFrontend fe, string id)
        {
            var s = fe.Services; if (s == null || s.DynamicConfiguration == null) return null;
            var a = D(D(RecoveredSeasonData.HolidayModel(s.DynamicConfiguration, id), "playroom_config"), "android");
            var f = a == null ? null : new RemoteSongFile { url = S(a, "url"), md5 = S(a, "md5") };
            return f != null && RecoveredReadContracts.ValidRemoteFile(f) ? f : null;
        }

        private readonly RecoveredFrontend fe; private readonly RecoveredPlayRoom pr; private readonly RecoveredVsHud hud;
        private readonly HashSet<long> coins = new HashSet<long>(); private readonly HashSet<RecoveredStageNote> got = new HashSet<RecoveredStageNote>();
        private readonly Dictionary<RecoveredStageNote, RecoveredUiTree> live = new Dictionary<RecoveredStageNote, RecoveredUiTree>();
        private Sprite light, dark; private AudioClip clip; private int rivalCoins; private SongRaceFever fever; private RecoveredBeatmap feverChart; private AudioSource src; private bool loaded; private int selfCoins; private string activity; private Action<RecoveredStageNote, HitQuality> prevJudged;
        private static long Key(int ts, int key) { return ((long)ts << 3) | (uint)key; }

        // Precarga del pack durante la carga de la partida (la conversion tarda >10 s la primera vez).
        public static void Prefetch(RecoveredFrontend fe, SongGameConfig gc)
        {
            string id; RemoteSongFile f;
            if (fe == null || gc == null || gc.race_coin == null || (id = ActivityId(fe)) == null || (f = ConfigPack(fe, id)) == null) return;
            fe.StartCoroutine(RecoveredUiPacks.Ensure(f, new[] { "config:all" }));
        }

        public static RecoveredRaceCoin Attach(RecoveredFrontend fe, RecoveredPlayRoom pr, RecoveredVsHud hud, SongGameConfig gc, int playType)
        {
            var m = gc != null ? gc.race_coin : null; string id = ActivityId(fe);
            if (m == null) { Debug.Log("[BBPC.RaceCoin] stage sin race_coin: partida sin monedas"); return null; }
            if (id == null) { Debug.Log("[BBPC.RaceCoin] sin activityID (NoActivity): sin monedas"); return null; }
            if (m.note_config == null || m.note_config.Length == 0) { Debug.Log("[BBPC.RaceCoin] race_coin sin note_config"); return null; }
            var r = new RecoveredRaceCoin(fe, pr, hud) { activity = id };
            foreach (var c in m.note_config) if (c != null) r.coins.Add(Key(c.ts, c.key));
            var fever = m.fever; if (fever == null && m.fevers != null) foreach (var kv in m.fevers) { fever = kv.Value; break; }
            Debug.Log("[BBPC.RaceCoin] actividad=" + id + " monedas=" + r.coins.Count + " check_offset=" + m.check_offset + " fever=" + (fever != null ? fever.id + " " + fever.duration + "ms" : "ninguno"));
            r.fever = fever; r.Begin(playType, ConfigPack(fe, id)); if (fever != null && fever.beatmap != null) fe.StartCoroutine(r.LoadFever()); return r;
        }

        private RecoveredRaceCoin(RecoveredFrontend fe, RecoveredPlayRoom pr, RecoveredVsHud hud) { this.fe = fe; this.pr = pr; this.hud = hud; }

        private void Begin(int playType, RemoteSongFile pack)
        {
            pr.NoteSpawned += OnSpawn;
            var s = pr.Session; prevJudged = s.Judged; s.Judged = (n, q) => { if (prevJudged != null) prevJudged(n, q); OnJudged(n, q); };
            if (hud != null) hud.CoinUiShow(null);
            if (pack == null) { Debug.LogWarning("[BBPC.RaceCoin] " + activity + ": sin playroom_config en /app_config/dynamic: GetSpriteWithDefault -> Texture/<id> (RaceCoin)"); ResourceFallback(); loaded = true; if (hud != null) hud.CoinUiShow(light); return; }
            fe.StartCoroutine(LoadConfig(pack));
        }

        private IEnumerator LoadConfig(RemoteSongFile pack)
        {
            yield return RecoveredUiPacks.Ensure(pack, new[] { "config:all" });
            var data = RecoveredUiPacks.Load(pack);
            if (data == null) { Debug.LogWarning("[BBPC.RaceCoin] playroom_config: " + RecoveredUiPacks.LastError); loaded = true; yield break; }
            foreach (var a in data.assets) if (a.type == "Sprite") { var sp = RecoveredUiBuilder.Asset<Sprite>(data, a.id); if (a.name == "coin" || a.name == activity || a.name == "winter_2023") light = sp; else if (a.name == "coin-h" || a.name == activity + "_dark" || a.name == "winter_2023_dark") dark = sp; } // Christmas23_1_Re_26_Config: lightSprite = winter_2023, darkSprite = winter_2023_dark
            string adir = Path.Combine(RecoveredUiPacks.FindDirectory(pack.md5) ?? "", "audio"); string[] wavs = Directory.Exists(adir) ? Directory.GetFiles(adir, "*.wav") : new string[0]; // el bundle trae un unico AudioClip (PlayRoomConfig.audioClip; "SE" en School26, valentine_tap en BlackFriday26)
            if (wavs.Length > 0) clip = LoadWav(wavs[0], Path.GetFileNameWithoutExtension(wavs[0])); else Debug.LogWarning("[BBPC.RaceCoin] sin audio SE en el pack");
            ResourceFallback(); loaded = true; Debug.Log("[BBPC.RaceCoin] PlayRoomConfig " + pack.md5 + " coin=" + (light != null) + " coin-h=" + (dark != null) + " SE=" + (clip != null ? clip.length.ToString("0.00") + "s" : "no"));
            if (hud != null) hud.CoinUiShow(light);
            foreach (var kv in live) if (!kv.Key.Recycled) Apply(kv.Key, kv.Value);
        }

        // GetSpriteWithDefault: lightSprite/darkSprite nulos -> Resources.Load<Sprite>("Texture/<id>[_dark]"). Existen en la base solo christmas_2023 y winter_2023; si no, queda el sprite del prefab (HitCell.coinLight).
        private void ResourceFallback()
        {
            bool l = light == null, d = dark == null;
            if (l) light = ResSprite(activity); if (d) dark = ResSprite(activity + "_dark");
            if ((l && light != null) || (d && dark != null)) Debug.Log("[BBPC.RaceCoin] fallback Texture/" + activity + " (StreamingAssets/Recovered606/RaceCoin): coin=" + (l && light != null) + " coin-h=" + (d && dark != null));
            // Ultimo fallback: HitCell/SingleHitBeatmapCell.coinLight del prefab de nota (resources.assets MB 5874 -> Sprite huobi01 dorado; MB 5873 -> huobi02 gris = celda rival; asignacion propia/rival inferida).
            bool pl = false, pd = false; if (light == null) { light = ResSprite("coinLight"); pl = light != null; } if (dark == null) { dark = ResSprite("coinLight_dark"); pd = dark != null; }
            if (pl || pd) Debug.Log("[BBPC.RaceCoin] fallback coinLight del prefab (StreamingAssets/Recovered606/RaceCoin): coin=" + pl + " coin-h=" + pd + " (activity " + activity + ")");
        }
        private static Sprite ResSprite(string name)
        {
            string f = Path.Combine(Application.streamingAssetsPath, "Recovered606", "RaceCoin", name + ".png"); if (!File.Exists(f)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); if (!t.LoadImage(File.ReadAllBytes(f))) return null;
            return Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
        }

        // VSRaceCoinManager.LoadBeatMap (0x26A6E34): BeatmapFetcher.FetchBeatmap del .bpm de fever (transporte md5 + basename/AES/XOR como los charts).
        private IEnumerator LoadFever()
        {
            byte[] data = null; string err = null;
            var it = RecoveredStageContent.Fetch(fever.beatmap, 2 * 1024 * 1024, b => data = b, e => err = e, () => false, true);
            while (it.MoveNext()) yield return it.Current;
            if (data == null) { Debug.LogWarning("[BBPC.RaceCoin] fever " + fever.id + ": " + err); yield break; }
            try
            {
                feverChart = RecoveredBeatmap.Parse(new System.Text.UTF8Encoding(false, false).GetString(RecoveredContentBytes.Decode(fever.beatmap, data)));
                Debug.Log("[BBPC.RaceCoin] fever " + fever.id + " .bpm ok: notas=" + feverChart.actions.Length + " total_time=" + feverChart.total_time + " bpm=" + feverChart.bpm + " PlayFinishDuration=" + FeverFinishMs + "ms");
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.RaceCoin] fever " + fever.id + " .bpm: " + e.Message); }
        }
        // CoinFrenzyPresenter.PlayFinishDuration (0x2D2799C): RaceCoinBeatMapModel.TotalTime si >0, si no fever.Duration si >0, si no 1000 (IsPlayFinish = tiempo > esto + 3000).
        public float FeverFinishMs { get { if (feverChart != null && feverChart.total_time > 0) return feverChart.total_time; return fever != null && fever.duration > 0 ? fever.duration : 1000f; } }
        public bool HasFever { get { return fever != null; } }
        // VSPlayRoomCoinManager.DealRaceCoin (0x26A4F2C), llamado desde OnReportResultFinish tras el reporte: sin .bpm de fever / fever_hit==0 (ShowFrenzyType.NotShow) / season_id!=16 no hay ronda (se sigue a ArenaTransition -> resultado).
        public bool FeverGate(int feverHit, long feverStartTs, int seasonId)
        {
            bool go = feverChart != null && feverHit != 0 && seasonId == 16;
            Debug.Log("[BBPC.RaceCoin] fever gate: fever_hit=" + feverHit + " fever_start_ts=" + feverStartTs + " season_id=" + seasonId + " .bpm=" + (feverChart != null) + " -> " + (go ? "ronda CoinFrenzy (NO portada: sin nodo CoinFrenzy)" : "sin ronda (SendFeverResultIfNeed + finish)") + " monedas propias=" + selfCoins + " rival=" + rivalCoins);
            return go;
        }

        private static AudioClip LoadWav(string path, string name)
        {
            try
            {
                var b = File.ReadAllBytes(path); int ch = 2, rate = 44100, bits = 16, pos = 12, dataAt = -1, dataLen = 0;
                while (pos + 8 <= b.Length)
                {
                    string tag = System.Text.Encoding.ASCII.GetString(b, pos, 4); int len = BitConverter.ToInt32(b, pos + 4);
                    if (tag == "fmt ") { ch = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); }
                    else if (tag == "data") { dataAt = pos + 8; dataLen = Math.Min(len, b.Length - dataAt); break; }
                    pos += 8 + len + (len & 1);
                }
                if (dataAt < 0 || bits != 16) { Debug.LogWarning("[BBPC.RaceCoin] WAV no PCM16: " + path); return null; }
                var f = new float[dataLen / 2]; for (int i = 0; i < f.Length; i++) f[i] = BitConverter.ToInt16(b, dataAt + i * 2) / 32768f;
                var c = AudioClip.Create(name, f.Length / ch, ch, rate, false); c.SetData(f, 0); return c;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.RaceCoin] WAV: " + e.Message); return null; }
        }

        private bool IsCoin(RecoveredStageNote n) { return coins.Contains(Key(n.Action.ts, n.Action.key)); }
        private void OnSpawn(RecoveredStageNote n, RecoveredUiTree tree)
        {
            if (!IsCoin(n)) return; live[n] = tree; if (loaded) Apply(n, tree);
        }
        // SingleHitBeatmapCell.RefreshHeadSpriteToCoin: headNodeImage.sprite = GetSpriteWithDefault(coinLight, isPlayerCell).
        private void Apply(RecoveredStageNote n, RecoveredUiTree tree)
        {
            var sp = n.Human ? light : dark; var head = tree.Find("HeadNode"); var im = head != null ? head.GetComponent<Image>() : null;
            if (sp != null && im != null) { im.sprite = sp; Debug.Log("[BBPC.RaceCoin] sprite de moneda ts=" + n.Action.ts + " key=" + n.Action.key + " " + (n.Human ? "propia coin" : "rival coin-h") + " size=" + ((RectTransform)im.transform).sizeDelta); }
        }
        private void OnJudged(RecoveredStageNote n, HitQuality q)
        {
            live.Remove(n);
            if (!n.Human && q != HitQuality.Miss && IsCoin(n) && got.Add(n)) { rivalCoins++; Debug.Log("[BBPC.RaceCoin] moneda rival " + rivalCoins + " ts=" + n.Action.ts + " key=" + n.Action.key); return; } // DealCoinCell(isCPU): RivalNormalCoin+1, sin sonido
            if (!n.Human || q == HitQuality.Miss || !IsCoin(n) || !got.Add(n)) return; // DealCoinCell(miss=true) sale sin contar; una vez por nota (recordedValidIDs)
            selfCoins++; if (hud != null) hud.CoinUiSelf(selfCoins);
            if (clip != null) { if (src == null) { src = fe.gameObject.AddComponent<AudioSource>(); src.playOnAwake = false; } src.PlayOneShot(clip, 1f); }
            Debug.Log("[BBPC.RaceCoin] moneda " + selfCoins + " ts=" + n.Action.ts + " key=" + n.Action.key + " q=" + q);
        }

        public Sprite LightSprite { get { return light; } } // GetSpriteWithDefault(default, light=true): icono de la actividad
        public int SelfCoins { get { return selfCoins; } } public int RivalCoins { get { return rivalCoins; } }
        public void Dispose() { if (pr != null) { pr.NoteSpawned -= OnSpawn; } Debug.Log("[BBPC.RaceCoin] fin: monedas propias=" + selfCoins + " rival=" + rivalCoins); }
    }
}
