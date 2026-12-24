using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    // Decoraciones equipadas de un rol (RoleModel.decor_info: "2" CenterTop, "7" LeftBottom, "9" RightBottom). VSRoleAsset._LoadDecorAsset_d__54 y TrialRoleAsset._LoadBfDecorAsset_d__6 las cargan con el rol.
    // Tipo 1 (DecorManager.LoadPrefabAsync d__36): bundle de la decoracion, prefab "Decor". Tipo 2, GF como decoracion (OwnRolesManager.LoadPrefabAsync asDecor): bundle as_decor_info.animation, prefab "gf_play".
    // En 3v3 el original no las carga: TeamVSAnimationPresenter solo llama a UpdateRoleFromPrefab.
    public static class RecoveredRoleDecors
    {
        public sealed class Part { public string id, md5, url, prefab; public int location, order; public bool girl; public Vector2 anchor; }
        // RoleDecorDecorPart.sortingOrder / decorLocation (typetree level11 y level36)
        private static readonly int[] Locations = { 2, 7, 9 }, Orders = { -120, -110, 160 };

        public static IEnumerator Prepare(RecoveredFrontend fe, RecoveredServerRole role, List<Part> parts, Func<bool> cancelled, bool finishCurrent = false)
        {
            var cfg = fe.Account != null ? fe.Account.Config : null; if (cfg == null || !cfg.decor_enable) yield break; // AppConfigManager.DecorEnable
            if (role == null || role.decor_info == null) yield break;
            foreach (int l in Locations)
            {
                var part = PartAt(role, l); if (part == null) continue;
                string err = null; yield return Fetch(part, e => err = e, finishCurrent ? () => false : cancelled); if (cancelled()) yield break;
                if (err != null) { Debug.LogWarning("[BBPC.Decor] " + part.id + " no cargada: " + err); continue; }
                parts.Add(part); Debug.Log("[BBPC.Decor] " + role.rid + " lugar " + l + " = " + part.id);
            }
        }
        public static IEnumerator Fetch(Part part, Action<string> error, Func<bool> cancelled) { return RecoveredDynamicRoles.PrepareRole(part.id, part.url, part.md5, null, error, cancelled, part.girl ? "GF" : "PREFAB:Decor"); }
        // Lo que el rol lleva en un lugar, sin cargarlo; null = nada (tambien type 0, "sin decoracion").
        public static Part PartAt(RecoveredServerRole role, int location)
        {
            RecoveredRoleDecorLocation at; int i = Array.IndexOf(Locations, location);
            if (i < 0 || role == null || role.decor_info == null || !role.decor_info.TryGetValue(location.ToString(), out at) || at == null || at.decor == null) return null;
            bool girl = at.decor.type == 2; var d = at.decor.decor; var g = at.decor.role != null ? at.decor.role.as_decor_info : null;
            string id = Id(at.decor); var file = girl ? (g != null ? g.animation : null) : d != null ? d.animation : null;
            if (id == None || file == null || string.IsNullOrEmpty(file.md5)) return null;
            // UpdateLocalPosition 0x26348FC: ancla del rol en ese lugar + ancla de la decoracion para ese lugar (FindDecorAnchor 0x2634700; sin entrada, cero)
            return new Part { id = id, md5 = file.md5, url = file.url, prefab = girl ? "gf_play" : "Decor", girl = girl, location = location, order = Orders[i], anchor = V(at.anchor) + Anchor(girl ? g.locations : d.locations, location) };
        }

        public const string None = "__NO_ORNAMENTS__";
        public static string Id(RecoveredRoleDecorEquip e) { string id = e == null ? null : e.type == 2 ? (e.role != null ? e.role.rid : null) : e.type == 1 && e.decor != null ? e.decor.did : null; return string.IsNullOrEmpty(id) ? None : id; }
        // DecorManager.CommonBFDecorLocationDict: lo puesto es de la CUENTA, no de cada BF. RefreshProfileModel 0x298D74C lo llena con el decor_info del BF equipado cada vez que llega el perfil;
        // equipar lo cambia antes de enviar (RespondCellAction 0x2C3ECD8) y si el envio falla no se deshace hasta el siguiente perfil.
        private static Dictionary<int, RecoveredRoleDecorEquip> common = new Dictionary<int, RecoveredRoleDecorEquip>(); private static RecoveredServerRole commonFrom;
        public static Dictionary<int, RecoveredRoleDecorEquip> Common(RecoveredServerRole equipped)
        {
            if (SimOn) equipped = SimOwnBf();
            if (!ReferenceEquals(equipped, commonFrom))
            {
                commonFrom = equipped; common = new Dictionary<int, RecoveredRoleDecorEquip>();
                if (equipped != null && equipped.decor_info != null) foreach (int l in Locations) { RecoveredRoleDecorLocation at; if (equipped.decor_info.TryGetValue(l.ToString(), out at) && at != null && at.decor != null) common[l] = at.decor; }
            }
            return common;
        }
        // Copia del rol con sus propios lugares y anclas y las decoraciones de un diccionario: CustomBfPanel.LoadRoleWithDecor 0x28B915C (vista previa) y RoleModel.ConvertBFToPostInfo 0x28B3D30 (envio).
        public static RecoveredServerRole Wearing(RecoveredServerRole role, Dictionary<int, RecoveredRoleDecorEquip> dict)
        {
            if (role == null) return null; var copy = role.ShallowCopy(); if (role.decor_info == null) return copy;
            copy.decor_info = new Dictionary<string, RecoveredRoleDecorLocation>();
            foreach (var kv in role.decor_info) { int l; RecoveredRoleDecorEquip e = null; if (int.TryParse(kv.Key, out l)) dict.TryGetValue(l, out e); copy.decor_info[kv.Key] = new RecoveredRoleDecorLocation { mflag = kv.Value != null ? kv.Value.mflag : 0, anchor = kv.Value != null ? kv.Value.anchor : null, decor = e }; }
            return copy;
        }
        public sealed class OwnBf { public string rid, md5; public List<Part> decors = new List<Part>(); }
        // Cancion normal y Adventure: LoadingPresenter._StartLoadPlayRoom_d__20 / _StartLoadAdventurePlayRoom_d__24 = OwnRolesManager.TryLoadSelectedPrefabAsync + PlayRoomDecorAsset(Profile.User.Bf).LoadPrefabs, durante la carga.
        // Solo cuenta si la cancion trae asset_flag & 1 (AssertFlag.SupportCustomBF) y el BF equipado no es el de por defecto (IsDefaultBfUsing).
        public static IEnumerator PrepareOwnBf(RecoveredFrontend fe, SongItem song, Action<OwnBf> done, Func<bool> cancelled)
        {
            if (song == null || song.stage == null || (song.stage.asset_flag & 1) == 0) yield break;
            var user = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null; var r = user != null ? user.bf : null;
            if (SimOn) r = SimOwnBf();
            if (r == null || r.rid == "__DEFAULT_BF__" || r.animation == null || string.IsNullOrEmpty(r.animation.md5))
            {
                // MatchTs 0x2D0EB90: con user_ts impar el BF por defecto no sustituye al de la cancion; con user_ts par (o sin perfil) si: roleObject = RolePrefabs/BF/BF_Default.
                if (MatchTs(fe)) yield break;
                var def = new OwnBf { rid = "__DEFAULT_BF__" }; yield return Prepare(fe, r, def.decors, cancelled); if (cancelled()) yield break;
                Debug.Log("[BBPC.OwnBf] BF por defecto (user_ts par) con " + def.decors.Count + " decoraciones"); done(def); yield break;
            }
            string err = null; yield return RecoveredDynamicRoles.PrepareRole(r.rid, r.animation.url, r.animation.md5, null, e => err = e, cancelled, "BF"); if (cancelled()) yield break;
            if (err != null) { Debug.LogWarning("[BBPC.OwnBf] " + r.rid + " no cargado, se queda el BF de la cancion: " + err); yield break; }
            var own = new OwnBf { rid = r.rid, md5 = r.animation.md5 }; yield return Prepare(fe, r, own.decors, cancelled); if (cancelled()) yield break;
            Debug.Log("[BBPC.OwnBf] " + r.rid + " con " + own.decors.Count + " decoraciones"); done(own);
        }
        private static bool MatchTs(RecoveredFrontend fe) { var p = fe.Account != null ? fe.Account.ServerProfile : null; return p != null && p.user_ts % 2 == 1; }
        // GameRoleAnimationPresenter.InstantiateGfByIndex 0x2D0F56C: con asset_flag & 2 (SupportCustomGF) la GF es OwnRolesManager.gfObject (user.gf, prefab "gf_play" de su bundle; por defecto RolePrefabs/GF/GF_Default),
        // salvo la de por defecto con user_ts impar. Se instancia suelta, sin contenedor ni decoraciones.
        public static IEnumerator PrepareOwnGf(RecoveredFrontend fe, SongItem song, Action<OwnBf> done, Func<bool> cancelled)
        {
            if (song == null || song.stage == null || (song.stage.asset_flag & 2) == 0) yield break;
            var user = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null; var g = user != null ? user.gf : null;
            if (g == null || g.rid == "__DEFAULT_GF__" || g.animation == null || string.IsNullOrEmpty(g.animation.md5)) { if (!MatchTs(fe)) { Debug.Log("[BBPC.OwnGf] GF por defecto (user_ts par)"); done(new OwnBf { rid = "__DEFAULT_GF__" }); } yield break; }
            string err = null; yield return RecoveredDynamicRoles.PrepareRole(g.rid, g.animation.url, g.animation.md5, null, e => err = e, cancelled, "GF"); if (cancelled()) yield break;
            if (err != null) { Debug.LogWarning("[BBPC.OwnGf] " + g.rid + " no cargada, se queda la GF de la cancion: " + err); yield break; }
            Debug.Log("[BBPC.OwnGf] " + g.rid); done(new OwnBf { rid = g.rid, md5 = g.animation.md5 });
        }
        // RoulettePresenter.ShowRewardByModel 0x268A054, premio de tipo 5: se ensena sobre OwnRolesManager.DisplayBfModel ("__DESPLAY_BF__" = RolePrefabs/BF/BF_Default; anclas del ctor 0x2780F38).
        // El lugar sale de DecorModel.GetDecorLocationInfo: contiene "R" -> 9, si no "L" -> 7, si no 2.
        public static Part ForDisplay(RecoveredServerDecor d)
        {
            if (d == null || d.animation == null || string.IsNullOrEmpty(d.animation.md5)) return null;
            string key = RecoveredRewardSprites.DecorLocationKey(d.locations); int i = key.Contains("R") ? 2 : key.Contains("L") ? 1 : 0;
            var role = i == 2 ? new Vector2(0.62f, -0.51f) : i == 1 ? new Vector2(-0.834f, 0.076f) : new Vector2(0f, 0.98f);
            return new Part { id = d.did, md5 = d.animation.md5, prefab = "Decor", location = Locations[i], order = Orders[i], anchor = role + Anchor(d.locations, Locations[i]) };
        }
        private static Vector2 V(float[] a) { return a != null && a.Length > 1 ? new Vector2(a[0], a[1]) : Vector2.zero; }
        private static Vector2 Anchor(RecoveredDecorLocation[] l, int location) { if (l != null) foreach (var x in l) if (x != null && x.location == location) return V(x.anchor); return Vector2.zero; }

        // CheckGameSyncStart 0x2D36EE0: al llegar a CurrentMatchStartTs (inicio de la cuenta atras) SetCanvasEnable(true) -> SetRoleDecorsEnable(true), aunque no haya habido efecto de entrada.
        public static IEnumerator ShowOnStart(RecoveredPlayRoom pr)
        {
            while (pr != null && pr.State == RecoveredPlayState.Prepared) yield return null;
            if (pr != null && pr.Roles != null) pr.Roles.ShowVsDecors(true);
        }

        public static bool SimOn { get { return Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_SIM_DECOR") == "1"; } }
        private static string SimText(string file) { return System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/" + file)); }
        private static RecoveredServerRole simBf;
        public static RecoveredServerRole SimOwnBf() { if (simBf == null) { simBf = SongCatalog.Read<RecoveredServerRole>(SimText("own_bf_sim.json")); SimEquip(new[] { simBf }); } return simBf; }
        // Decoraciones reales grabadas en los premios de Navidad (tipo 5), como si fueran propias.
        public static IEnumerable<RecoveredServerDecor> SimOwned()
        {
            foreach (var x in SongCatalog.Read<RecoveredHolidayEvent.SimDecorEnv>(SimText("holiday_rewards_christmaseve2026.json")).data.exchange) if (x.reward != null && x.reward.type == 5 && x.reward.decor != null) yield return x.reward.decor;
            // las equipadas en la simulacion, para ver sus celdas (no traen titulo ni icono)
            foreach (var at in SimOwnBf().decor_info.Values) if (at != null && at.decor != null && at.decor.type == 1 && at.decor.decor != null) yield return new RecoveredServerDecor { did = at.decor.decor.did, title = at.decor.decor.did, animation = at.decor.decor.animation, locations = at.decor.decor.locations };
        }
        // Solo pruebas (Development Build, BBPC_SIM_DECOR=1): decoraciones reales grabadas en Sim/role_decors_sim.json sobre los roles de la simulacion; su ancla de rol se conserva.
        public static void SimEquip(IEnumerable<RecoveredServerRole> roles)
        {
            if (!Debug.isDebugBuild || Environment.GetEnvironmentVariable("BBPC_SIM_DECOR") != "1") return;
            var sim = SongCatalog.Read<Dictionary<string, RecoveredRoleDecorEquip>>(System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/role_decors_sim.json")));
            foreach (var r in roles) if (r != null && r.decor_info == null) // rol grabado sin anclas: las de DisplayBfModel
                r.decor_info = new Dictionary<string, RecoveredRoleDecorLocation> { { "2", new RecoveredRoleDecorLocation { anchor = new[] { 0f, 0.98f } } }, { "7", new RecoveredRoleDecorLocation { anchor = new[] { -0.834f, 0.076f } } }, { "9", new RecoveredRoleDecorLocation { anchor = new[] { 0.62f, -0.51f } } } };
            foreach (var r in roles) if (r != null && r.decor_info != null) foreach (var kv in r.decor_info) { RecoveredRoleDecorEquip e; if (kv.Value != null && kv.Value.decor == null && sim.TryGetValue(kv.Key, out e)) kv.Value.decor = e; }
        }
    }
}
