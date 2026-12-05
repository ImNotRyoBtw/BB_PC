using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // BossFight (modo cooperativo, 3 jugadores vs jefe). Fase 1: BossFightButtonEventHandler -> OnlineGameHelper.CreateOnlineGame(GameStartInfo.BossFight.Room)
    // -> BossFightManager.TryHostGameRoomAsync (POST bossfight/create {client_id,season_id}) -> TryInitBossFightRoomFromServerResponse (WSConnect room_id+battle_id, WSConfirm)
    // -> Transition (ArenaTransition) -> escena BossFightPrepare (= level13 de data.unity3d, pack b055f16b... generado con tools\uipack\level_to_pack.py).
    // Salir: ReturnButton -> POST bossfight/quit {client_id,season_id,room_id,is_invite:false}. Respuestas reales grabadas en _mcp_data\server_replies\.
    public sealed class RecoveredBossFight : MonoBehaviour
    {
        public const string Pack = "b055f16b7a01c3d9e2840f5a6b7c8d9e";
        public const string RouteCreate = "/beatmusic/battle/bossfight/create", RouteInfo = "/beatmusic/battle/bossfight/info", RouteJoin = "/beatmusic/battle/bossfight/join",
            RouteQuit = "/beatmusic/battle/bossfight/quit", RouteReward = "/beatmusic/battle/bossfight/reward";
        private const int SceneOrder = 40, HudOrder = 46;
        public static RecoveredBossFight Current { get; private set; }
        // Lista blanca de escrituras del modo (la usa RecoveredServiceClient.PostJson junto a RecoveredReadContracts.IsAllowedWrite).
        public static bool IsAllowed(string route) { return route == RouteCreate || route == RouteInfo || route == RouteQuit; }

        [Serializable] public class Img { public string[] urls; public string uri; }
        [Serializable] public class Anim { public string url; public string md5; }
        [Serializable] public class Boss { public string rid; public int type; public int rarity; public int rarity_v2; public string title; public Img icon, head_icon, head_icon_dark; public Anim animation; }
        [Serializable] public class Info { public Boss[] bosses; public string description; public long refresh_ts; }
        [Serializable] public class Room { public string id; public int battle_id; public string utoken; public int version; }
        [Serializable] public class Udp { public string host, ip; public int port; }
        [Serializable] public class Data { public Room room; public string ws_url; public Info boss_fight; public Udp[] udp_servers; public int udp_timeout, sync_timeout; }
        [Serializable] public class Env { public int status, err_code; public Data data; }

        private RecoveredFrontend fe; private RecoveredUiTree scene, bg, hud; private RecoveredRoomSocket sock; private Env env; private bool leaving;
        private Transform Parent { get { return fe.Navigation.Pages[MainPage.Versus].Root.transform; } }

        // Clic en BossFightButton (SeasonPanel).
        public static void Open(RecoveredFrontend frontend)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.BossFight"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredBossFight>(); c.fe = frontend; Current = c; c.StartCoroutine(c.Create());
        }

        private IEnumerator Create()
        {
            var s = fe.Services;
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + (s.Season != null ? s.Season.season_id : 0) + "}";
            string resp = null; yield return s.PostBossAction(RouteCreate, body, v => resp = v);
            try { if (resp != null) env = JsonUtility.FromJson<Env>(resp); } catch (Exception e) { Debug.LogWarning("[BBPC.Boss] respuesta ilegible: " + e.Message); }
            if (resp != null) { try { File.WriteAllText(Path.Combine(Application.persistentDataPath, "bossfight_create.json"), resp); } catch { } }
            if (env == null || env.status != 1 || env.err_code != 0 || env.data == null || env.data.room == null || string.IsNullOrEmpty(env.data.room.id))
            {
                Debug.LogWarning("[BBPC.Boss] create fallo err_code=" + (env == null ? -1 : env.err_code));
                RecoveredErrorDialog.Show(fe, Parent, "vs_network_error", "Network error"); Destroy(gameObject); yield break;
            }
            Debug.Log("[BBPC.Boss] sala " + env.data.room.id + " battle_id=" + env.data.room.battle_id + " bosses=" + (env.data.boss_fight != null && env.data.boss_fight.bosses != null ? env.data.boss_fight.bosses.Length : 0));
            RecoveredWebSocket.SetLocation(5, 1, env.data.room.id);
            var u = env.data.udp_servers != null && env.data.udp_servers.Length > 0 ? env.data.udp_servers[0] : null;
            sock = RecoveredRoomSocket.Open(s, env.data.ws_url, env.data.room.id, env.data.room.battle_id, u != null ? u.ip : null, u != null ? u.port : 0);
            if (sock != null) sock.Received += OnWs;
            RecoveredArenaTransition.Play(fe, Parent, () => { try { OpenPrepare(); } catch (Exception ex) { Debug.LogWarning("[BBPC.Boss] Prepare fallo: " + ex); StartCoroutine(Leave()); } });
        }

        // Mensajes IN del WS de modo: se registran completos (evidencia para el parseo por tipo; no hay log real del original para bossfight).
        private void OnWs(string m)
        {
            Debug.Log("[BBPC.Boss] WS IN " + (m != null && m.Length > 600 ? m.Substring(0, 600) : m));
            try { File.AppendAllText(Path.Combine(Application.persistentDataPath, "bossfight_ws.log"), m + "\n"); } catch { }
        }

        private RecoveredUiTree Build(string sceneName, int order)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack });
            if (pack == null) throw new InvalidOperationException("pack BossFightPrepare ausente: " + RecoveredUiPacks.LastError);
            var sc = Array.Find(pack.scenes, x => x.name == sceneName);
            if (sc == null) throw new InvalidOperationException("escena " + sceneName + " ausente");
            var tree = RecoveredUiBuilder.Build(pack, sc, Parent, fe.PortraitCamera); tree.Root.transform.SetAsLastSibling();
            var cgo = tree.Find(sceneName);
            if (cgo != null)
            {
                cgo.transform.SetParent(tree.Root.transform, false);
                if (cgo.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = order; }
                var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            }
            return tree;
        }

        private void OpenPrepare()
        {
            scene = Build("Main Canvas", SceneOrder); bg = Build("BG Canvas", SceneOrder + 1); hud = Build("UI Canvas", HudOrder);
            Wire(hud, "ReturnButton", () => StartCoroutine(Leave()));
            Wire(hud, "ExplainButton", () => Debug.Log("[BBPC.Boss] ExplainButton descripcion=" + (env.data.boss_fight != null ? env.data.boss_fight.description : "")));
            Debug.Log("[BBPC.Boss] Prepare abierto");
        }

        private static void Wire(RecoveredUiTree t, string name, Action a)
        {
            var go = t != null ? t.Find(name) : null;
            if (go != null && go.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a()); }
            else Debug.LogWarning("[BBPC.Boss] boton ausente: " + name);
        }

        public IEnumerator Leave()
        {
            if (leaving || env == null) yield break; leaving = true;
            var s = fe.Services; string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + (s.Season != null ? s.Season.season_id : 0) + ",\"room_id\":\"" + env.data.room.id + "\",\"is_invite\":false}";
            string resp = null; yield return s.PostBossAction(RouteQuit, body, v => resp = v);
            Debug.Log("[BBPC.Boss] quit -> " + (resp == null ? "null" : resp.Length > 200 ? resp.Substring(0, 200) : resp));
            try { File.WriteAllText(Path.Combine(Application.persistentDataPath, "bossfight_quit.json"), resp ?? ""); } catch { }
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null; if (sock != null) sock.Close();
            foreach (var t in new[] { scene, bg, hud }) if (t != null && t.Root != null) { t.Root.SetActive(false); Destroy(t.Root); }
        }
    }
}
