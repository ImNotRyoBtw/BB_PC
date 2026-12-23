using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Presentacion de Legacy II (S29, season_theme 6) en VS 1v1 y 3v3: lo que pasa al resolver una fase PK. Lo propio de 3v3 esta en LaunchTeam.
    // PlayRoomPkPresenter.ExecutePk (6.1 0x28458E0) -> VSLegacyController.StopLegacySettlement (0x282E840): DismissTossing(resultado) y, 1000 ms despues, lanza sin esperar las acciones de
    // LegacyResolutionConfig (asset legacy_resolution_config del bundle resolutions[].win_animation) -> 500 ms -> fin. No hay ShowEffectByWorldFaction, ni carrera, ni espera a que acabe el efecto:
    // por eso la siguiente fase PK puede empezar con la resolucion anterior en pantalla.
    //   Attack     -> LegacyExecutionCore.Play(ganador, perdedor, S12MidEffectConfig) -> OffenseAndDefenseComponent.ShowUnderAttackEffectWithDuration en el PERDEDOR: prefab bajo UnderAttack durante animDurationMs
    //                 y el rol transformado (RoleEntryAnim) hasta GhostTime; al acabar la animacion sale el icono AttackIcon con el anillo de tiempo (SkillTimer).
    //   Background -> LegacyBackgroundObservation (0x28285xx): bgObject bajo "S29SceneEffects" durante animDurationMs + GhostTime; uno nuevo sustituye al anterior.
    //   Npc / Defense: los dos bundles observados (corrosion y madness) no los traen; no estan portados (se avisa en el log).
    // collectionAction solo entra si el rol equipado del GANADOR es de la temporada (effect_config.seasonID de su bundle == temporada actual).
    // Los dos bundles de la cache del movil van ya convertidos en StreamingAssets/Recovered606/Legacy/<md5>; cualquier otro que mande el servidor: descarga -> transport/<md5> -> EntryEffectWorker (mode=legacy) -> BBPC.Content606/legacy/<md5>-v1 {legacy.json, attack/, background/}.
    [DefaultExecutionOrder(110)] // tras Roles.Sample (RecoveredPlayRoom.LateUpdate) y RecoveredVsHud
    public sealed class RecoveredLegacyPresentation : MonoBehaviour
    {
        private const int Layer = 30; private const float DefaultGhostSec = 20f; // capa de la escena original del port; TomDefense/GhostTime: AppConfig ghost_duration, 20 s si no viene
        private sealed class Resolution { public LegacyResolutionConfig rules; public RecoveredEntryEffectPlayer.Pack attack, background; public Sprite icon; }
        private static readonly Dictionary<string, Resolution> loaded = new Dictionary<string, Resolution>();
        private static readonly Dictionary<string, int> roleSeason = new Dictionary<string, int>(); // md5 del bundle del rol -> seasonID (0 = sin effect_config)
        private static readonly HashSet<string> pending = new HashSet<string>();

        private RecoveredFrontend fe; private Transform stage; private RecoveredServerRole selfRole, rivalRole;
        private Transform sceneRoot; private RecoveredEntryEffectPlayer background; private float backgroundLeft;
        // Puesto de un jugador en el escenario. 1v1: dos fijos ([0] BF, [1] Boss). 3v3: los da TvRoles.LegacySeats.
        public sealed class Seat
        {
            public string label; public Func<GameObject> actor; public Transform effects; public Func<Transform> timer;
            public bool flipX, mirror; // flipX: x de la posicion animada del rol invertida; mirror: prefab con escala x -1
            public int order; // desplazamiento de sortingOrder del efecto (los contenedores 3v3 del port van en RoleOrderBase)
            public int position; public bool ally; public RecoveredServerRole role; // solo 3v3
        }
        private sealed class Victim { public Seat seat; public RecoveredEntryEffectPlayer player; public Sprite icon; public float ghost; public bool counting; public Transform timer; public Image fill; }
        private Victim[] victims = new Victim[2]; private IList<Seat> team;

        public static int Theme(RecoveredFrontend fe)
        {
            int forced; if (Debug.isDebugBuild && int.TryParse(Environment.GetEnvironmentVariable("BBPC_FORCE_THEME"), out forced)) return forced;
            return RecoveredLegacyRules.ThemeOf(fe != null && fe.Services != null ? fe.Services.SeasonRawJson : null);
        }
        public static RecoveredLegacyPresentation Attach(GameObject host, RecoveredFrontend fe, Transform pkRoot)
        {
            if (Theme(fe) != RecoveredLegacyRules.LegacyMixSeason) return null;
            var go = new GameObject("LegacyPresentation"); go.transform.SetParent(pkRoot.parent, false); // fuera de PKSliders: ese objeto se apaga entre fases
            var c = go.AddComponent<RecoveredLegacyPresentation>(); c.fe = fe; c.stage = pkRoot.parent; return c;
        }

        // ---- Carga (VSRoleAssets.LoadWinAsset 0x277FAB8: dentro de la carga de la partida, clave = URL; un fallo solo se registra) ----
        public static IEnumerator Preload(RecoveredVs1210Pk[] phases)
        {
            var fe = FindObjectOfType<RecoveredFrontend>(); if (phases == null || Theme(fe) != RecoveredLegacyRules.LegacyMixSeason) yield break;
            foreach (var ph in phases)
                if (ph != null && ph.resolutions != null) foreach (var r in ph.resolutions) if (r != null && r.win_animation != null) yield return Ensure(r.win_animation);
        }
        private static IEnumerator Ensure(RecoveredVs1210Remote remote)
        {
            var file = new RemoteSongFile { url = remote.url, md5 = remote.md5 }; if (!RecoveredReadContracts.ValidRemoteFile(file)) { Debug.LogWarning("[BBPC.Legacy] descriptor win_animation invalido"); yield break; }
            string md5 = remote.md5.ToLowerInvariant(); if (loaded.ContainsKey(md5)) yield break;
            string shipped = Path.Combine(Application.streamingAssetsPath, "Recovered606/Legacy/" + md5), err = null; bool have = File.Exists(Path.Combine(shipped, "legacy.json")); string dir = have ? shipped : Path.Combine(RecoveredStorage.Root, "BBPC.Content606/legacy/" + md5 + "-v1");
            if (!have) yield return Convert(file, md5, "legacy", dir, e => err = e, false);
            if (err == null) try { loaded[md5] = Load(dir, md5); } catch (Exception e) { err = e.GetType().Name + ": " + e.Message; }
            if (err != null) Debug.LogWarning("[BBPC.Legacy] win_animation " + md5 + ": " + err + " (sin resolucion)");
        }
        // Descarga (md5 verificado) y conversion. dir/result.json con success=true marca una conversion completa.
        private static IEnumerator Convert(RemoteSongFile file, string md5, string mode, string dir, Action<string> failed, bool background)
        {
            string receipt = Path.Combine(dir, "result.json"); if (File.Exists(receipt) && Regex(File.ReadAllText(receipt))) yield break;
            while (!pending.Add(dir)) yield return null;
            try
            {
                if (File.Exists(receipt) && Regex(File.ReadAllText(receipt))) yield break;
                string converter = Path.Combine(Application.streamingAssetsPath, "Recovered606/StageConverter"), exe = Path.Combine(converter, "EntryEffectWorker.exe"); if (!File.Exists(exe)) { failed("EntryEffectWorker.exe no incluido"); yield break; }
                string transport = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/transport"), bundle = Path.Combine(transport, md5);
                if (!File.Exists(bundle) || RecoveredContentBytes.Hash(File.ReadAllBytes(bundle), true) != md5)
                {
                    using (var req = UnityEngine.Networking.UnityWebRequest.Get(file.url))
                    {
                        req.timeout = 30; var op = req.SendWebRequest(); while (!op.isDone) yield return null;
                        if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success || req.responseCode != 200) { failed("descarga " + req.responseCode + " " + req.error); yield break; }
                        var bytes = req.downloadHandler.data; if (RecoveredContentBytes.Hash(bytes, true) != md5) { failed("md5 del bundle no coincide"); yield break; }
                        Directory.CreateDirectory(transport); string tmp = bundle + ".part"; File.WriteAllBytes(tmp, bytes); if (File.Exists(bundle)) File.Delete(bundle); File.Move(tmp, bundle);
                    }
                }
                string err = null; var task = System.Threading.Tasks.Task.Run(() => { try { RunWorker(converter, exe, bundle, md5, mode, dir, background); } catch (Exception e) { err = e.GetType().Name + ": " + e.Message; } });
                while (!task.IsCompleted) yield return null; if (err != null) failed(err);
            }
            finally { pending.Remove(dir); }
        }
        private static bool Regex(string receipt) { return System.Text.RegularExpressions.Regex.IsMatch(receipt, "\"success\"\\s*:\\s*true"); }
        private static void RunWorker(string converter, string exe, string bundle, string md5, string mode, string dir, bool background)
        {
            Directory.CreateDirectory(dir); string job = Path.Combine(dir, "job.json"), receipt = Path.Combine(dir, "result.json"); if (File.Exists(receipt)) File.Delete(receipt);
            File.WriteAllText(job, "{\"bundle\":\"" + bundle.Replace("\\", "/") + "\",\"md5\":\"" + md5 + "\",\"mode\":\"" + mode + "\"}");
            var start = new System.Diagnostics.ProcessStartInfo(exe, "\"" + job + "\" \"" + dir + "\" \"" + Path.Combine(converter, "schema.bundle") + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = converter, RedirectStandardError = true, RedirectStandardOutput = true };
            using (var p = System.Diagnostics.Process.Start(start))
            {
                if (background) try { p.PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal; } catch (Exception) { } // corre durante la cuenta atras
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync(); if (!p.WaitForExit(120000)) { p.Kill(); throw new TimeoutException("EntryEffectWorker " + mode + " > 120 s"); }
                System.Threading.Tasks.Task.WaitAll(o, e); if (p.ExitCode != 0) throw new NotSupportedException(File.Exists(receipt) ? File.ReadAllText(receipt) : e.Result);
            }
        }
        private static Resolution Load(string dir, string md5)
        {
            var j = RecoveredEntryEffectPlayer.ParseJson(File.ReadAllText(Path.Combine(dir, "legacy.json"))) as Dictionary<string, object>; if (RecoveredEntryEffectPlayer.Str(j, "bundleMd5") != md5) throw new InvalidDataException("legacy.json de otro bundle");
            var r = new Resolution { rules = new LegacyResolutionConfig { normalAction = Action(j, "normalAction"), collectionAction = Action(j, "collectionAction") } };
            r.attack = RecoveredEntryEffectPlayer.FromDirectory(Path.Combine(dir, "attack"), md5); r.background = RecoveredEntryEffectPlayer.FromDirectory(Path.Combine(dir, "background"), md5);
            string icon = r.attack != null ? RecoveredEntryEffectPlayer.Str(r.attack.root, "attackIcon") : null; if (icon != null) r.attack.sprites.TryGetValue(icon, out r.icon);
            Debug.Log("[BBPC.Legacy] resolucion " + md5 + ": normal=" + Kind(r.rules.normalAction) + " coleccion=" + Kind(r.rules.collectionAction) + " ataque=" + (r.attack != null) + " fondo=" + (r.background != null) + " icono=" + (r.icon != null)); return r;
        }
        private static string Kind(LegacyWinnerAction a) { return a == null ? "-" : a.type.ToString(); }
        private static LegacyWinnerAction Action(Dictionary<string, object> j, string key)
        {
            var d = RecoveredEntryEffectPlayer.Dic(j, key); if (d == null) return null; string ex = RecoveredEntryEffectPlayer.Str(d, "execution");
            return new LegacyWinnerAction { type = (LegacyActionType)(int)RecoveredEntryEffectPlayer.Num(d, "type"), npcIndex = (int)RecoveredEntryEffectPlayer.Num(d, "npcIndex"), hasBackground = RecoveredEntryEffectPlayer.Bool(d, "background"), backgroundHasPrefab = RecoveredEntryEffectPlayer.Bool(d, "backgroundHasPrefab"),
                execution = ex == null ? LegacyExecutionKind.None : ex == "S12MidEffectConfig" ? LegacyExecutionKind.S12MidEffect : ex == "HugeKillConfig" ? LegacyExecutionKind.HugeKill : LegacyExecutionKind.Other, hasDefense = RecoveredEntryEffectPlayer.Bool(d, "defense"), defensePlayType = (int)RecoveredEntryEffectPlayer.Num(d, "defensePlayType") };
        }

        // ---- Skin del ganador: VSRoleAnimationPresenter.GetBfEffect/GetBossEffect (0x2DA3DF8/0x2DA3E18) = effect_config del bundle del rol; coleccion = su seasonID es la temporada actual (0x282C6B4) ----
        public void SetRoles(RecoveredServerRole self, RecoveredServerRole rival) { if (self != null) { selfRole = self; fe.StartCoroutine(ReadSeason(self)); } if (rival != null) { rivalRole = rival; fe.StartCoroutine(ReadSeason(rival)); } }
        private static IEnumerator ReadSeason(RecoveredServerRole role)
        {
            var an = role.animation; if (!RecoveredReadContracts.ValidRemoteFile(an)) yield break; string md5 = an.md5.ToLowerInvariant(); if (roleSeason.ContainsKey(md5)) yield break;
            string dir = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/role-effects/" + md5 + "-v1"), err = null; yield return Convert(an, md5, "roleeffect", dir, e => err = e, true);
            if (err != null) { Debug.LogWarning("[BBPC.Legacy] effect_config del rol " + role.rid + ": " + err); yield break; }
            var j = RecoveredEntryEffectPlayer.ParseJson(File.ReadAllText(Path.Combine(dir, "result.json"))) as Dictionary<string, object>; roleSeason[md5] = RecoveredEntryEffectPlayer.Bool(j, "found") ? (int)RecoveredEntryEffectPlayer.Num(j, "seasonID") : 0;
            if (Debug.isDebugBuild) Debug.Log("[BBPC.Legacy] rol " + role.rid + " effect_config.seasonID=" + roleSeason[md5]);
        }
        private bool Collection(RecoveredServerRole winner)
        {
            int season, current = fe.Services != null && fe.Services.Season != null ? fe.Services.Season.season_id : 0; string md5 = winner != null && winner.animation != null ? winner.animation.md5 : null;
            return current > 0 && !string.IsNullOrEmpty(md5) && roleSeason.TryGetValue(md5.ToLowerInvariant(), out season) && season == current;
        }

        // ---- Resolucion ----
        // PKPhaseModelV2.Info (0x299BCF4): First -> la primera; ByWorldFaction -> la del bando ganador (Boss -1 / BF 1).
        private static RecoveredVs1210PkResolution Info(RecoveredVs1210Pk phase, bool winnerBoss)
        {
            if (phase == null || phase.resolutions == null) return null; if (phase.resolution_strategy == 0) return phase.resolutions.FirstOrDefault();
            return phase.resolution_strategy == 1 ? phase.resolutions.FirstOrDefault(r => r != null && (r.world_faction ?? 0) == (winnerBoss ? -1 : 1)) : null;
        }
        public void SetTeam(IList<Seat> seats) { team = seats; victims = new Victim[seats.Count]; }
        // effect_config del primer rol de cada jugador, en la carga y de uno en uno (TeamVSAnimationPresenter.GetEffectConfig 0x2B46DF8: indice 0, no el rol activo).
        public static IEnumerator PreloadSeasons(IEnumerable<RecoveredServerRole> roles)
        {
            if (Theme(FindObjectOfType<RecoveredFrontend>()) != RecoveredLegacyRules.LegacyMixSeason) yield break;
            foreach (var r in roles) if (r != null) yield return ReadSeason(r);
        }
        // TeamMidEffectController.PlayLegacyResolution (6.1 0x281F408): cada ganador resuelve sus acciones con su propia coleccion. El ataque va a la victima de su misma Position (sin pareja no hay ataque);
        // el fondo es comun (AddField): uno por fase, el del ganador de mayor position. Defense iria sobre el propio ganador.
        private void LaunchTeam(Resolution r, bool selfWins)
        {
            var fields = new List<KeyValuePair<int, LegacyWinnerAction>>();
            foreach (var w in team)
            {
                if (w.ally != selfWins) continue; bool collection = Collection(w.role); if (Debug.isDebugBuild) Debug.Log("[BBPC.Legacy] ganador " + w.label + " coleccion=" + collection);
                foreach (var a in r.rules.ActionsFor(collection, x => null, true))
                {
                    if (a.IsField) { LegacyResolutionConfig.AddField(fields, w.position, a); continue; }
                    if (a.type != LegacyActionType.Attack) { Debug.LogWarning("[BBPC.Legacy] accion sin portar: " + a.type); continue; }
                    for (int i = 0; i < team.Count; i++) if (team[i].ally != selfWins && team[i].position == w.position) { ShowAttack(r, i, team[i]); break; }
                }
            }
            foreach (var f in fields) if (f.Value.type == LegacyActionType.Background) ShowBackground(r); else Debug.LogWarning("[BBPC.Legacy] accion sin portar: " + f.Value.type);
        }
        public void Launch(RecoveredVs1210Pk phase, int result, bool selfBoss)
        {
            if (result != 0 && result != 2) return; // empate: nada
            bool selfWins = result == 2, winnerBoss = selfWins == selfBoss; var info = Info(phase, winnerBoss); Resolution r; string md5 = info != null && info.win_animation != null && info.win_animation.md5 != null ? info.win_animation.md5.ToLowerInvariant() : null;
            if (md5 == null || !loaded.TryGetValue(md5, out r)) { Debug.LogWarning("[BBPC.Legacy] fase sin resolucion cargada: " + md5); return; }
            if (team != null) { if (Debug.isDebugBuild) Debug.Log("[BBPC.Legacy] resolucion " + md5 + " gana el equipo " + (selfWins ? "propio" : "rival")); LaunchTeam(r, selfWins); return; }
            bool collection = Collection(selfWins ? selfRole : rivalRole); if (Debug.isDebugBuild) Debug.Log("[BBPC.Legacy] resolucion " + md5 + " gana " + (selfWins ? "propio" : "rival") + " (" + (winnerBoss ? "boss" : "bf") + ") coleccion=" + collection);
            foreach (var a in r.rules.ActionsFor(collection, x => null))
                switch (a.type)
                {
                    case LegacyActionType.Attack: ShowAttack(r, winnerBoss ? 0 : 1, DuelSeat(!winnerBoss, !selfWins)); break;
                    case LegacyActionType.Background: ShowBackground(r); break;
                    default: Debug.LogWarning("[BBPC.Legacy] accion sin portar: " + a.type); break;
                }
        }

        // LegacyBackgroundObservation: una sola instancia; la nueva destruye la anterior en el acto.
        private void ShowBackground(Resolution r)
        {
            var roles = Roles(); if (r.background == null || roles == null) return; if (background != null) Destroy(background.gameObject);
            if (sceneRoot == null) { sceneRoot = new GameObject("S29SceneEffects").transform; sceneRoot.SetParent(roles.SceneRoot, false); }
            background = RecoveredEntryEffectPlayer.Play(r.background, sceneRoot, false, null, Layer); background.Hold = true; background.name = "Background"; backgroundLeft = r.background.DurationSec + GhostSec();
            if (Debug.isDebugBuild) Debug.Log("[BBPC.Legacy] fondo durante " + backgroundLeft + " s");
        }

        // prefabOnLeftSide vacio: en 1v1 (switchScale) el lado izquierdo usa el normal en espejo.
        private Seat DuelSeat(bool boss, bool self)
        {
            var roles = Roles(); var slot = roles != null ? roles.Slot(boss) : null;
            return new Seat { label = (boss ? "boss" : "bf") + " (" + (self ? "propio" : "rival") + ")", effects = slot != null ? slot.effects : null, flipX = boss, mirror = boss, actor = () => { var p = Roles(); return p == null ? null : boss ? p.BossRoot : p.BfRoot; },
                timer = () => stage != null ? stage.Find("BattlerInfo/" + (self ? "Player" : "Rival") + "BattlerInfo/BattlerName/Layout/SkillTimer") : null };
        }
        private void ShowAttack(Resolution r, int i, Seat seat)
        {
            var go = seat.actor(); if (r.attack == null || seat.effects == null || go == null) { Debug.LogWarning("[BBPC.Legacy] ataque sin rol o sin pack: " + seat.label); return; }
            Dismiss(i); // DismissUnderAttackEffect: el rol recupera su aspecto antes de capturar el original para el nuevo
            var v = new Victim { seat = seat, icon = r.icon }; victims[i] = v;
            v.player = RecoveredEntryEffectPlayer.Play(r.attack, seat.effects, false, () => StartGhost(v), go.layer); v.player.name = "UnderAttackEffect"; v.player.transform.localPosition = Vector3.zero;
            if (seat.mirror) v.player.transform.localScale = new Vector3(-1f, 1f, 1f); if (seat.order != 0) ShiftOrder(v.player.transform, seat.order);
            v.player.AttachVictim(go, seat.flipX);
            if (Debug.isDebugBuild) Debug.Log("[BBPC.Legacy] ataque sobre " + seat.label + " dur=" + r.attack.DurationSec + " s, despues " + GhostSec() + " s de estado");
        }
        private static void ShiftOrder(Transform t, int by)
        {
            var g = t.GetComponent<UnityEngine.Rendering.SortingGroup>(); if (g != null) { g.sortingOrder += by; return; } // lo de dentro se ordena respecto al grupo
            var r = t.GetComponent<Renderer>(); if (r != null) r.sortingOrder += by; var m = r as SpriteMask; if (m != null && m.isCustomRangeActive) { m.frontSortingOrder += by; m.backSortingOrder += by; }
            foreach (Transform c in t) ShiftOrder(c, by);
        }
        private RecoveredRolePresentation Roles() { return fe != null && fe.PlayRoom != null ? fe.PlayRoom.Roles : null; }
        private float GhostSec()
        {
            object v; try { var c = fe.Services != null ? fe.Services.Configuration : null; if (c != null && c.Values.TryGetValue("ghost_duration", out v) && v != null) { float f = System.Convert.ToSingle(v, CultureInfo.InvariantCulture); if (f > 0f) return f; } } catch (Exception) { }
            return DefaultGhostSec;
        }

        // UnderAttackPart tras la animacion: SkillTimer.RefreshIcon(AttackIcon, JerryAttack) + RefreshTimer(restante / GhostTime) cada frame; a 0, TimerFinish -> DismissUnderAttackEffect.
        private void StartGhost(Victim v)
        {
            v.ghost = GhostSec(); v.counting = true; var t = v.seat.timer(); if (t == null) { Debug.LogWarning("[BBPC.Legacy] SkillTimer no encontrado"); return; }
            v.timer = t; var bg = t.Find("BgImage"); if (bg == null) return; var fill = bg.Find("FillImage"); v.fill = fill != null ? fill.GetComponent<Image>() : null;
            foreach (Transform c in bg) if (c != fill) c.gameObject.SetActive(c.name == "JerryImage");
            var icon = bg.Find("JerryImage"); var im = icon != null ? icon.GetComponent<Image>() : null; if (im != null && v.icon != null) { im.sprite = v.icon; im.enabled = true; }
            if (v.fill != null) { var ring = Ring(); if (ring != null) v.fill.sprite = ring; v.fill.fillAmount = 1f; } bg.gameObject.SetActive(true); t.gameObject.SetActive(true);
        }
        // SkillTimer.sliderBgSpriteDict (level11): JerryAttack_fill = shujindut (sharedassets8:264); JerryAttack_bg = maojindudinew, el mismo que ya trae el prefab. iconObjDict/deBuffIcon = JerryImage.
        private static Sprite ringSprite;
        private static Sprite Ring()
        {
            if (ringSprite != null) return ringSprite; string p = Path.Combine(Application.streamingAssetsPath, "Recovered606/Legacy/SkillTimer/shujindut_264.png"); if (!File.Exists(p)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp }; t.LoadImage(File.ReadAllBytes(p)); return ringSprite = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, .5f), 100f);
        }
        private void Dismiss(int i)
        {
            var v = victims[i]; victims[i] = null; if (v == null) return; if (v.timer != null) v.timer.gameObject.SetActive(false);
            if (v.player != null) { v.player.Stop(); Destroy(v.player.gameObject); }
        }

        private void LateUpdate()
        {
            if (background != null && (backgroundLeft -= Time.deltaTime) <= 0f) { Destroy(background.gameObject); background = null; }
            Hook(Roles());
            for (int i = 0; i < victims.Length; i++)
            {
                var v = victims[i]; if (v == null) continue; if (v.player == null) { Dismiss(i); continue; }
                if (v.counting) { v.ghost -= Time.deltaTime; if (v.fill != null) v.fill.fillAmount = Mathf.Clamp01(v.ghost / GhostSec()); if (v.ghost <= 0f) { if (Debug.isDebugBuild) Debug.Log("[BBPC.Legacy] fin del estado de " + v.seat.label); Dismiss(i); continue; } }
            }
        }
        // La transferencia al rol va justo antes de camera.Render() del stage: en LateUpdate llegaba un fotograma tarde y _UVRect era el del sprite anterior.
        private RecoveredRolePresentation hooked;
        private void Hook(RecoveredRolePresentation r) { if (r == hooked) return; if (hooked != null) hooked.BeforeRender -= ApplyVictims; hooked = r; if (hooked != null) hooked.BeforeRender += ApplyVictims; }
        private void ApplyVictims()
        {
            if (this == null || hooked == null) return;
            for (int i = 0; i < victims.Length; i++)
            {
                var v = victims[i]; if (v == null || v.player == null) continue;
                var go = v.seat.actor(); if (go != null && go != v.player.Victim) v.player.BindVictim(go); else v.player.ApplyVictim();
            }
        }
        private void OnDestroy() { Hook(null); for (int i = 0; i < victims.Length; i++) Dismiss(i); if (sceneRoot != null) Destroy(sceneRoot.gameObject); }
    }
}
