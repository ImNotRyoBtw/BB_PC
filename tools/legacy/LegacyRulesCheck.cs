using System;
using System.Collections.Generic;
using System.Linq;
using BBPC.Gameplay;
using BBPC.UnityRuntime;

// Casos derivados a mano del decompilado 6.1 (analysis\m0\ghidra-6.1). Cada caso cita la direccion (VA) de la funcion original que lo justifica.
static class LegacyRulesCheck
{
    static int total, bad;
    static void Eq(string va, string what, object got, object want) { total++; bool ok = Equals(got, want); if (!ok) bad++; Console.WriteLine((ok ? "ok    " : "FALLO ") + va + "  " + what + (ok ? "" : "  obtenido=" + (got ?? "null") + " esperado=" + (want ?? "null"))); }

    static LegacyNpcLevel Level(object attack = null, object all = null, bool bg = false, object prefab = null) { return new LegacyNpcLevel { prefab = prefab ?? "prefab", s15 = new LegacyNpcS15 { attack = attack, attackAll = all, isBgNpc = bg } }; }
    static readonly LegacyWinnerAction Npc = new LegacyWinnerAction { type = LegacyActionType.Npc };
    static readonly LegacyWinnerAction Bg = new LegacyWinnerAction { type = LegacyActionType.Background, hasBackground = true, backgroundHasPrefab = true };
    static readonly LegacyWinnerAction Atk = new LegacyWinnerAction { type = LegacyActionType.Attack, execution = LegacyExecutionKind.S12MidEffect };
    static string Actions(LegacyWinnerAction n, LegacyWinnerAction c, bool collection, LegacyNpcLevel level = null, bool team = false)
    { return string.Join("+", new LegacyResolutionConfig { normalAction = n, collectionAction = c }.ActionsFor(collection, a => level, team).Select(a => a.type.ToString()).ToArray()); }

    static int Main()
    {
        // ResolveSlots 0x26D1C6C
        Eq("0x26D1C6C", "Npc sin nivel -> 0", Npc.ResolveSlots(a => null), LegacySlot.None);
        Eq("0x26D1C6C", "Npc con nivel y S15 null -> Npc", Npc.ResolveSlots(a => new LegacyNpcLevel { prefab = "p" }), LegacySlot.Npc);
        Eq("0x26D1C6C", "Npc sin ataque -> Npc", Npc.ResolveSlots(a => Level()), LegacySlot.Npc);
        Eq("0x26D1C6C", "Npc con Attack -> Npc|Attack", Npc.ResolveSlots(a => Level("atk")), LegacySlot.Npc | LegacySlot.Attack);
        Eq("0x2A68F98", "AttackAll solo cuenta en equipo (1v1)", Npc.ResolveSlots(a => Level(null, "all")), LegacySlot.Npc);
        Eq("0x2A68F98", "AttackAll solo cuenta en equipo (3v3)", Npc.ResolveSlots(a => Level(null, "all"), true), LegacySlot.Npc | LegacySlot.Attack);
        Eq("0x2A68F98", "equipo: AttackAll antes que Attack", new LegacyNpcS15 { attack = "a", attackAll = "b" }.GetAttack(true), "b");
        Eq("0x2A68F98", "equipo sin AttackAll -> Attack", new LegacyNpcS15 { attack = "a" }.GetAttack(true), "a");
        Eq("0x26D1C6C", "Background con bgObject -> 4", Bg.ResolveSlots(null), LegacySlot.Background);
        Eq("0x26D1C6C", "Background sin bgObject -> 0", new LegacyWinnerAction { type = LegacyActionType.Background, hasBackground = true }.ResolveSlots(null), LegacySlot.None);
        Eq("0x26D1C6C", "Attack S12MidEffectConfig -> 2", Atk.ResolveSlots(null), LegacySlot.Attack);
        Eq("0x26D1C6C", "Attack HugeKillConfig -> 2", new LegacyWinnerAction { type = LegacyActionType.Attack, execution = LegacyExecutionKind.HugeKill }.ResolveSlots(null), LegacySlot.Attack);
        Eq("0x26D1C6C", "Attack de otra clase -> 0", new LegacyWinnerAction { type = LegacyActionType.Attack, execution = LegacyExecutionKind.Other }.ResolveSlots(null), LegacySlot.None);
        Eq("0x26D1C6C", "Defense playType Tom(1) -> 8", new LegacyWinnerAction { type = LegacyActionType.Defense, hasDefense = true, defensePlayType = 1 }.ResolveSlots(null), LegacySlot.Defense);
        Eq("0x26D1C6C", "Defense playType Jerry(2) -> 0", new LegacyWinnerAction { type = LegacyActionType.Defense, hasDefense = true, defensePlayType = 2 }.ResolveSlots(null), LegacySlot.None);
        Eq("0x26D1C6C", "None -> 0", new LegacyWinnerAction().ResolveSlots(null), LegacySlot.None);
        Eq("0x26D1BFC", "IsField: Npc/Background si, Attack/Defense/None no", string.Join(",", new[] { 0, 1, 3, 4, 5 }.Select(t => new LegacyWinnerAction { type = (LegacyActionType)t }.IsField ? "1" : "0").ToArray()), "0,1,1,0,0");

        // ActionsFor 0x26D2200
        Eq("0x26D2200", "sin coleccion: solo normal", Actions(Bg, Atk, false), "Background");
        Eq("0x26D2200", "huecos distintos: normal y luego coleccion", Actions(Bg, Atk, true), "Background+Attack");
        Eq("0x26D2200", "mismo hueco: solo coleccion", Actions(Atk, new LegacyWinnerAction { type = LegacyActionType.Attack, execution = LegacyExecutionKind.HugeKill }, true), "Attack");
        Eq("0x26D2200", "NPC con ataque pisa Attack normal", Actions(Atk, Npc, true, Level("atk")), "Npc");
        Eq("0x26D2200", "NPC sin ataque convive con Attack normal", Actions(Atk, Npc, true, Level()), "Attack+Npc");
        Eq("0x26D2200", "coleccion sin huecos no quita la normal", Actions(Atk, Npc, true, null), "Attack");
        Eq("0x26D2200", "config vacia -> nada", Actions(null, null, true), "");

        // AddField 0x26D1F88
        var fields = new List<KeyValuePair<int, LegacyWinnerAction>>(); Action<int, LegacyWinnerAction> add = (p, a) => LegacyResolutionConfig.AddField(fields, p, a);
        add(3, Npc); add(1, Bg); add(5, Atk); add(2, new LegacyWinnerAction { type = LegacyActionType.Npc, npcIndex = 7 }); add(3, new LegacyWinnerAction { type = LegacyActionType.Npc, npcIndex = 8 }); add(4, new LegacyWinnerAction { type = LegacyActionType.Background }); add(9, null);
        Eq("0x26D1F88", "un campo por clase, mayor position, empate conserva el primero", string.Join(",", fields.Select(f => f.Key + ":" + f.Value.type + f.Value.npcIndex).ToArray()), "3:Npc0,4:Background0");

        // ComputeHitResult 0x29F5C74
        Eq("0x29F5C74", "grabado 4 manda", RecoveredLegacyRules.RecordedHitResult(4, 1000, 1000, 0), 4); Eq("0x29F5C74", "ausente, tap a 90 ms", RecoveredLegacyRules.RecordedHitResult(-1, 1000, 1090, 0), 4);
        Eq("0x29F5C74", "None, hold a 150 ms", RecoveredLegacyRules.RecordedHitResult(1, 1000, 850, 1200), 5); Eq("0x29F5C74", "ausente, tap a 151 ms", RecoveredLegacyRules.RecordedHitResult(-1, 1000, 1151, 0), 2);

        // GetNpc 0x26D1C10
        var n0 = new RecoveredVsNpcInfo { npc_id = "n0", animation = new RecoveredVs1210Remote { url = "u0" } }; var n1 = new RecoveredVsNpcInfo { npc_id = "n1", animation = new RecoveredVs1210Remote { url = "u1" } };
        var res = new RecoveredVs1210PkResolution { npcs = new[] { n0, n1 }, npc_level = 2 };
        Eq("0x26D1C10", "npcIndex 1", new LegacyWinnerAction { type = LegacyActionType.Npc, npcIndex = 1 }.GetNpc(res), n1);
        Eq("0x26D1C10", "npcIndex fuera de rango -> null", new LegacyWinnerAction { type = LegacyActionType.Npc, npcIndex = 2 }.GetNpc(res), null);
        Eq("0x26D1C10", "npcIndex -1 -> null", new LegacyWinnerAction { type = LegacyActionType.Npc, npcIndex = -1 }.GetNpc(res), null);
        Eq("0x26D1C10", "tipo distinto de Npc -> null", Atk.GetNpc(res), null);
        Eq("0x26D1C10", "resolucion sin npcs -> null", Npc.GetNpc(new RecoveredVs1210PkResolution()), null);

        // GetLegacySingingLevel 0x2A59774
        var l0 = Level(); var l1 = Level("atk"); var asset = new LegacyNpcAsset { levels = new[] { l0, l1, Level(null, null, true), new LegacyNpcLevel { prefab = "p" }, new LegacyNpcLevel { s15 = new LegacyNpcS15() } } };
        Eq("0x2A59774", "nivel 1 valido", asset.GetLegacySingingLevel(1), l1);
        Eq("0x2A59774", "indice -1 -> null", asset.GetLegacySingingLevel(-1), null);
        Eq("0x2A59774", "indice == Count -> null", asset.GetLegacySingingLevel(5), null);
        Eq("0x2A59774", "S15.IsBgNpc -> null", asset.GetLegacySingingLevel(2), null);
        Eq("0x2A59774", "sin S15 -> null", asset.GetLegacySingingLevel(3), null);
        Eq("0x2A59774", "sin prefab -> null", asset.GetLegacySingingLevel(4), null);
        Eq("0x2A59774", "dependencias remotas incompletas -> null", new LegacyNpcAsset { remoteDependenciesComplete = false, levels = new[] { l0 } }.GetLegacySingingLevel(0), null);

        // LegacyNpcPlayback.Resolve 0x2829298
        var assets = new Dictionary<string, LegacyNpcAsset> { { "u0", asset } }; var ctx = new object();
        var pb = LegacyNpcPlayback.Resolve(Npc, ctx, res, assets);
        Eq("0x2829298", "npc_level 2 -> LevelIndex 1", pb != null ? (object)pb.LevelIndex : null, 1);
        Eq("0x28291E8", "Level = levels[LevelIndex]", pb != null ? pb.Level : null, l1);
        Eq("0x2829298", "conserva npc, asset y contexto", pb != null && pb.Npc == n0 && pb.Asset == asset && pb.Context == ctx, true);
        Eq("0x2829298", "sin npc_level -> LevelIndex 0", LegacyNpcPlayback.Resolve(Npc, ctx, new RecoveredVs1210PkResolution { npcs = new[] { n0 } }, assets).LevelIndex, 0);
        Eq("0x2829298", "npc_level 0 -> indice -1 -> null", LegacyNpcPlayback.Resolve(Npc, ctx, new RecoveredVs1210PkResolution { npcs = new[] { n0 }, npc_level = 0 }, assets), null);
        Eq("0x2829298", "URL sin asset cargado -> null", LegacyNpcPlayback.Resolve(new LegacyWinnerAction { type = LegacyActionType.Npc, npcIndex = 1 }, ctx, res, assets), null);
        Eq("0x2829298", "assets null -> null", LegacyNpcPlayback.Resolve(Npc, ctx, res, null), null);

        // JudgeTimedHit 0x2A27794 + HitAfterDelta 0x2D3878C
        Func<int, bool, string> j = (d, h) => RecoveredLegacyRules.JudgeTimedHit(1000, 1000 + d, h).ToString();
        Eq("0x2A27794", "tap 0/75/76/100/101/150/151", string.Join(",", new[] { 0, 75, 76, 100, 101, 150, 151 }.Select(d => j(d, false)).ToArray()), "Perfect,Perfect,Great,Great,Good,Good,Miss");
        Eq("0x2A27794", "tap adelantado -75/-76/-151", string.Join(",", new[] { -75, -76, -151 }.Select(d => j(d, false)).ToArray()), "Perfect,Great,Miss");
        Eq("0x2A27794", "hold 0/76/150/151", string.Join(",", new[] { 0, 76, 150, 151 }.Select(d => j(d, true)).ToArray()), "Perfect,Perfect,Perfect,Miss");

        // PKPhaseVideoModel.GetSelfResult 0x2A71D48
        Func<int?, bool, bool, string> g = (r, right, npc) => { var v = new RecoveredPkPhaseVideo { result_left = r }.GetSelfResult(right, npc); return v.HasValue ? v.Value.ToString() : "null"; };
        Eq("0x2A71D48", "sin npcSing, izquierda: -1,0,1,2,null", string.Join(",", new[] { g(-1, false, false), g(0, false, false), g(1, false, false), g(2, false, false), g(null, false, false) }), "-1,0,0,2,0");
        Eq("0x2A71D48", "sin npcSing, derecha: -1,0,1,2,null", string.Join(",", new[] { g(-1, true, false), g(0, true, false), g(1, true, false), g(2, true, false), g(null, true, false) }), "-1,2,2,0,2");
        Eq("0x2A71D48", "npcSing, izquierda: -1,0,1,2,null", string.Join(",", new[] { g(-1, false, true), g(0, false, true), g(1, false, true), g(2, false, true), g(null, false, true) }), "null,0,1,2,null");
        Eq("0x2A71D48", "npcSing, derecha: 0,1,2", string.Join(",", new[] { g(0, true, true), g(1, true, true), g(2, true, true) }), "2,1,0");

        // IsLegacyMixSeason 0x2A3FDB0
        Eq("0x2A3FDB0", "season_theme 6 / 2 / ausente / json null", string.Join(",", new[] { "{\"data\":{\"season_theme\":6}}", "{\"season_theme\" : 2}", "{}", null }.Select(s => RecoveredLegacyRules.IsLegacyMixSeason(s) ? "1" : "0").ToArray()), "1,0,0,0");
        Console.WriteLine(total + " casos, " + bad + " fallos"); return bad == 0 ? 0 : 1;
    }
}
