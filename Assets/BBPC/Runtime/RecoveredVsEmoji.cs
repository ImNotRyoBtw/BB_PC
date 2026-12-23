using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Emoticonos y ojo (silenciar) de la partida 1v1: UI/EmoticonPresenters del HUD de level11 (EmoticonPresenters 0x2D84110, sobre RecoveredBattleEmoji).
    //  - Init 0x2D8422C: el prefab trae el ojo a la izquierda y la cara a la derecha; con PlayType 2 ReversalComponent invierte localScale.x de reversalList y quedan al reves.
    //  - Ojo (Awake b__8_0 0x2D8509C): solo oculta los emoticonos del rival; empieza a la vista y no se guarda entre arranques.
    //  - Envio: WS 3020 {emoticon, battle_id, play_mode = AppLocation, location = PlayRoom (3)} (EmoticonManager 0x277127C), no por UDP. Contra una repeticion no hay WS: no se envia, solo se ve en local y se graba.
    //  - Grabacion (HandleEmojiCellClick 0x2D60F2C, solo AppLocation 4): process/report.emoticon_info {eid: modelo} + emoticon_send_actions [{ts, eid}] (AddEmoticonSendAction 0x29F6E84).
    //  - Repeticion del rival (VSPlayRoomPresenter.CheckEmoticonSimSend 0x2D4AB34, cada Update): la primera accion sin mostrar con ts < tiempo de cancion.
    public sealed class RecoveredVsEmoji : MonoBehaviour
    {
        private RecoveredBattleEmoji emoji; private RecoveredPlayRoom pr; private string self, rival; private int appLocation, battleId; private Action<int, string> send; private bool dryRun;
        private WbProc record; private bool[] shown; private readonly Dictionary<string, string> sentInfo = new Dictionary<string, string>(); private readonly List<KeyValuePair<long, string>> sentActions = new List<KeyValuePair<long, string>>();
        private readonly GameObject[] bubbles = new GameObject[2]; // 0 BF, 1 Boss

        public static RecoveredVsEmoji Attach(RecoveredFrontend fe, RecoveredVsHud hud, RecoveredPlayRoom pr, int playType, string self, string rival, WbProc record, int appLocation, int battleId, Action<int, string> send, bool dryRun)
        {
            var root = hud != null && hud.Mc != null ? hud.Mc.Find("UI/EmoticonPresenters") : null; if (root == null) { Debug.LogWarning("[BBPC.VsEmoji] HUD sin UI/EmoticonPresenters"); return null; }
            var e = root.gameObject.AddComponent<RecoveredVsEmoji>(); e.pr = pr; e.self = self; e.rival = rival; e.record = record; e.appLocation = appLocation; e.battleId = battleId; e.send = send; e.dryRun = dryRun;
            root.gameObject.SetActive(true); var ec = root.Find("EmoticonComponent"); if (ec != null) ec.gameObject.SetActive(true);
            e.emoji = RecoveredBattleEmoji.Attach(fe, root, null, self, appLocation, "BBPC.VsEmoji");
            e.emoji.BubbleOf = a => e.Bubble(fe, (a == self) == (playType == 2)); e.emoji.OnSend = e.Send;
            Layout(root, playType, e.emoji, fe.PortraitCamera);
            if (Debug.isDebugBuild && dryRun && record != null && record.emoticon_send_actions == null && Environment.GetEnvironmentVariable("BBPC_SIM_EMO") == "1") // solo pruebas: las muestras no traen emoticonos grabados
            {
                record.emoticon_info = new Dictionary<string, WbEmoInfo> { { "sticker_sonic_sleeping", SongCatalog.Read<WbEmoInfo>(RecoveredBattleEmoji.SimEmoji) } }; record.emoticon_send_actions = new[] { 12000, 40000, 60000 }.Select(t => new WbEmoSend { ts = t, eid = "sticker_sonic_sleeping" }).ToArray();
            }
            if (record != null && record.emoticon_send_actions != null) e.shown = new bool[record.emoticon_send_actions.Length];
            Debug.Log("[BBPC.VsEmoji] listo playType=" + playType + " app_location=" + appLocation + " ws=" + (send != null) + " emoticonos grabados del rival=" + (e.shown != null ? e.shown.Length : 0));
            return e;
        }
        // Valores del typetree de level11. reversalList = [EmoticonPresenters, DialogImage/EmojiScrollView]; blockTouchRects = [MuteButton, EmojiButton, DialogImage]. RefreshData(modo 1, "game_room", type=false) = cajon antiguo (DialogImage).
        private static void Layout(Transform root, int playType, RecoveredBattleEmoji emoji, Camera cam)
        {
            emoji.UseDrawer(true, 1.66f);
            if (playType == 2) foreach (var n in new[] { "", "EmoticonComponent/DialogImage/EmojiScrollView" }) { var t = n.Length == 0 ? root : root.Find(n); if (t != null) { var s = t.localScale; t.localScale = new Vector3(-s.x, s.y, s.z); } }
            var l = new List<RectTransform>(); foreach (var n in new[] { "MuteButton", "EmoticonComponent/EmojiButton", "EmoticonComponent/DialogImage" }) { var t = root.Find(n) as RectTransform; if (t != null) l.Add(t); }
            emoji.BlockTouchRects = l.ToArray(); emoji.TouchCamera = cam;
        }
        // RoleDecorContainer.showEmoticonComponent: canvas de pantalla (Overlay, 828x1792) con BgImage en el centro +(140,40) el BF y +(-140,40) espejado el Boss; no sigue al rol. Aqui cuelga del canvas del HUD, por encima de todo.
        private GameObject Bubble(RecoveredFrontend fe, bool boss)
        {
            int i = boss ? 1 : 0; if (bubbles[i] != null) return bubbles[i];
            var c = MakeBubble(fe, transform, transform.parent.parent); if (c != null) PlaceBubble(c, new Vector2(boss ? -140f : 140f, 40f), boss); return bubbles[i] = c;
        }
        // SetEmojiPos (0x2D62E04): BgImage (bgImageTransform) en su sitio y espejado en el lado izquierdo de lectura; el contenido se vuelve a espejar para quedar derecho.
        public static void PlaceBubble(GameObject c, Vector2 pos, bool mirror, float scale = 1f)
        {
            var bg = c.transform.Find("BgImage") as RectTransform; if (bg != null) { bg.anchoredPosition = pos; bg.localScale = new Vector3(mirror ? -scale : scale, scale, 1f); }
            foreach (var n in new[] { "BgImage/EmojiTransform", "BgImage/SpriteLoadingIndicator" }) { var t = c.transform.Find(n); if (t != null) t.localScale = new Vector3(mirror ? -1f : 1f, 1f, 1f); }
        }
        // ShowEmoticonComponent en un canvas de toda la pantalla (tmp = padre temporal; mc = canvas del HUD), apagado.
        public static GameObject MakeBubble(RecoveredFrontend fe, Transform tmp, Transform mc)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredBattleEmoji.EmojiPack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "EmoticonShopDialog") : null; if (sc == null) return null;
            var tr = RecoveredUiBuilder.Build(pack, sc, tmp, fe.PortraitCamera); var c = tr.Find("ShowEmoticonComponent"); if (c == null) { Destroy(tr.Root); return null; }
            c.transform.SetParent(mc, false); Destroy(tr.Root); var rt = (RectTransform)c.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one;
            var cv = c.GetComponent<Canvas>() ?? c.AddComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 260;
            var bg = c.transform.Find("BgImage") as RectTransform; if (bg != null) { bg.gameObject.SetActive(true); bg.anchorMin = bg.anchorMax = bg.pivot = new Vector2(.5f, .5f); bg.sizeDelta = new Vector2(224f, 228f); }
            c.SetActive(false); return c;
        }

        private void Send(string eid, string raw)
        {
            if (send != null && !dryRun && RecoveredNetPolicy.SendVerified("BBPC_SOCIAL_REAL")) { Debug.Log("[BBPC.VsEmoji] WS 3020 " + eid + " battle_id=" + battleId); send(3020, "{\"emoticon\":" + raw + ",\"battle_id\":" + battleId + ",\"play_mode\":" + appLocation + ",\"location\":3}"); }
            else Debug.Log("[BBPC.VsEmoji] WS 3020 " + eid + (send == null ? " no enviado: la partida no tiene WS" : " (dry-run, no enviado)"));
            long ts = pr != null && pr.Session != null ? (long)pr.Session.TimeMs : 0; if (appLocation != 4 || ts <= 0) return;
            if (!sentInfo.ContainsKey(eid)) sentInfo[eid] = raw; sentActions.Add(new KeyValuePair<long, string>(ts, eid)); Debug.Log("[BBPC.VsEmoji] grabado para process/report ts=" + ts);
        }
        // Campos de process/report; sin emoticonos el original manda {} y [].
        public static string RecordJson(RecoveredVsEmoji e)
        {
            var sb = new StringBuilder("\"emoticon_info\":{"); int i = 0; if (e != null) foreach (var kv in e.sentInfo) sb.Append(i++ > 0 ? "," : "").Append('"').Append(kv.Key).Append("\":").Append(kv.Value);
            sb.Append("},\"emoticon_send_actions\":["); i = 0; if (e != null) foreach (var a in e.sentActions) sb.Append(i++ > 0 ? "," : "").Append("{\"ts\":").Append(a.Key.ToString(CultureInfo.InvariantCulture)).Append(",\"eid\":\"").Append(a.Value).Append("\"}");
            return sb.Append(']').ToString();
        }
        // "emoticon":{...} de un IN 3020 (payload.event_detail.emoticon), tal cual llega.
        public static string RawEmoticon(string json)
        {
            int i = json != null ? json.IndexOf("\"emoticon\"", StringComparison.Ordinal) : -1; if (i < 0) return null; int a = json.IndexOf('{', i); if (a < 0) return null; int depth = 0; bool str = false;
            for (int k = a; k < json.Length; k++)
            {
                char c = json[k]; if (str) { if (c == '\\') k++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true; else if (c == '{') depth++; else if (c == '}' && --depth == 0) return json.Substring(a, k - a + 1);
            }
            return null;
        }
        public void Receive(string auid, string raw) { if (emoji != null && raw != null) emoji.Receive(auid, raw); }

        private void Update()
        {
            if (shown == null || pr == null || pr.Session == null || pr.State != RecoveredPlayState.Playing) return; float now = pr.Session.TimeMs;
            for (int i = 0; i < shown.Length; i++)
            {
                var a = record.emoticon_send_actions[i]; if (shown[i] || a == null || a.ts >= now) continue; shown[i] = true; WbEmoInfo inf;
                if (record.emoticon_info == null || a.eid == null || !record.emoticon_info.TryGetValue(a.eid, out inf) || inf == null || inf.asset == null || inf.asset.android == null) { Debug.LogWarning("[BBPC.VsEmoji] emoticono grabado sin emoticon_info: " + a.eid); return; }
                Debug.Log("[BBPC.VsEmoji] emoticono grabado del rival " + a.eid + " ts=" + a.ts + " t=" + (int)now); Receive(rival, "{\"eid\":\"" + a.eid + "\",\"asset\":{\"android\":{\"url\":\"" + inf.asset.android.url + "\",\"md5\":\"" + inf.asset.android.md5 + "\"}}}"); return;
            }
        }
        private void OnDestroy() { foreach (var b in bubbles) if (b != null) Destroy(b); }
    }
}
