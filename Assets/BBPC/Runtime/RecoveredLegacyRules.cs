using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using BBPC.Gameplay;

namespace BBPC.UnityRuntime
{
    // ---- Fases PK de red (PKPhaseModelV2 / PKPhaseResultResolutionModel / NPCInfoModel, dump 6.1:101523/101668/123116). Todos los campos son opcionales: ausente o null = null/0. ----
    public sealed class RecoveredVs1210PkPhase { public int type, start, end; }
    public sealed class RecoveredVs1210Remote { public string url, md5; }
    public sealed class RecoveredVsNpcInfo { public string npc_id; public RecoveredVs1210Remote animation; } // emoticons (NPCEmoticonType -> EmoticonInfoModel[]) se ignora: el port no tiene los emoticonos del NPC
    public sealed class RecoveredVs1210PkResolution
    {
        public int display_type, action_type; public string box_id, keepsake_id; public RecoveredVs1210Remote win_animation;
        public RecoveredVsNpcInfo[] npcs; public int? npc_level, world_faction; // NPCLevel Nullable<int> 1..n; WorldFaction Nullable (Boss -1, None 0, BF 1)
    }
    public sealed class RecoveredVs1210Pk
    {
        public RecoveredVs1210Remote pk_bar; public RecoveredVs1210PkPhase phase; public RecoveredVs1210PkResolution[] resolutions;
        public int resolution_strategy; public RecoveredVsNpcInfo[] npcs; // PKResultResolutionStrategy First 0 / ByWorldFaction 1
    }

    // VersusBattle.Scrpits.IntroduceVideo.PKPhaseVideoModel (dump 6.1:124898): result_left pasa a Nullable<PkResultType> en 6.1.
    public sealed class RecoveredPkPhaseVideo
    {
        public RecoveredVs1210Pk pk_phase; public int? result_left; // PkResultType UnKnown -1 / Fail 0 / Draw 1 / Win 2
        // GetSelfResult 0x2A71D48. Sin npcSing: -1 se devuelve tal cual y todo lo que no sea Win (tambien null y Draw) cuenta como Fail. Con npcSing: null/-1 -> null y Draw se conserva. selfRight invierte Win/Fail.
        public int? GetSelfResult(bool selfRight, bool npcSingSeason)
        {
            int? r = result_left;
            if (!npcSingSeason) { if (r == -1) return -1; if (r != 2) r = 0; }
            if (!r.HasValue) return null;
            switch (r.Value) { case 0: return selfRight ? 2 : 0; case 1: return 1; case 2: return selfRight ? 0 : 2; default: return null; }
        }
    }

    // ---- Reglas puras del modo Legacy (S29, season_theme 6), portadas del decompilado 6.1 (analysis\m0\ghidra-6.1\*.c). Sin Unity: comprobables fuera del Player con tools\legacy\run_rules_check.ps1. ----
    public enum LegacyActionType { None = 0, Npc = 1, Background = 3, Attack = 4, Defense = 5 } // dump 6.1:29413
    [Flags] public enum LegacySlot { None = 0, Npc = 1, Attack = 2, Background = 4, Defense = 8 } // LegacyWinnerAction.Slot, dump 6.1:29426
    public enum LegacyExecutionKind { None, S12MidEffect, HugeKill, Other } // clase concreta del BaseKillConfig de LegacyWinnerAction.execution

    // S15NPCInfo: los ataques son referencias a NPCAttackConfig; aqui el objeto que las represente (null = PPtr vacio).
    public sealed class LegacyNpcS15
    {
        public bool isBgNpc; public object attack, attackAll;
        public object GetAttack(bool team) { return team && attackAll != null ? attackAll : attack; } // 0x2A68F98
    }
    public sealed class LegacyNpcLevel { public object prefab; public LegacyNpcS15 s15; } // NPCLevelInfo: Prefab +0x10, S15 +0x40
    public sealed class LegacyNpcAsset
    {
        public bool remoteDependenciesComplete = true; public IList<LegacyNpcLevel> levels;
        // NPCAsset.GetLegacySingingLevel 0x2A59774
        public LegacyNpcLevel GetLegacySingingLevel(int index)
        {
            if (!remoteDependenciesComplete || index < 0 || levels == null || levels.Count <= index) return null;
            var level = levels[index]; if (level == null || level.prefab == null) return null;
            return level.s15 == null || level.s15.isBgNpc ? null : level;
        }
    }

    public sealed class LegacyWinnerAction
    {
        public LegacyActionType type; public int npcIndex;
        public bool hasBackground, backgroundHasPrefab; // background (MidEffectConfig) y su bgObject +0x90
        public LegacyExecutionKind execution;
        public bool hasDefense; public int defensePlayType; // defense (S12MidEffectConfig).playType +0xB0: RolePlayType Other 0 / Tom 1 / Jerry 2
        public bool IsNpc { get { return type == LegacyActionType.Npc; } } // 0x26D1BEC
        public bool IsField { get { return ((int)type & ~2) == 1; } } // 0x26D1BFC: (type & 0xFFFFFFFD) == 1 -> Npc o Background
        // GetNpc 0x26D1C10
        public RecoveredVsNpcInfo GetNpc(RecoveredVs1210PkResolution resolution)
        {
            if (resolution == null || resolution.npcs == null || type != LegacyActionType.Npc) return null;
            return npcIndex >= 0 && npcIndex < resolution.npcs.Length ? resolution.npcs[npcIndex] : null;
        }
        // ResolveSlots 0x26D1C6C. El ataque del NPC (Attack o AttackAll en equipo) ocupa tambien el hueco Attack.
        internal LegacySlot ResolveSlots(Func<LegacyWinnerAction, LegacyNpcLevel> npcLevel, bool team = false)
        {
            switch (type)
            {
                case LegacyActionType.Npc:
                    var level = npcLevel != null ? npcLevel(this) : null; if (level == null) return LegacySlot.None;
                    return level.s15 != null && level.s15.GetAttack(team) != null ? LegacySlot.Npc | LegacySlot.Attack : LegacySlot.Npc;
                case LegacyActionType.Background: return hasBackground && backgroundHasPrefab ? LegacySlot.Background : LegacySlot.None;
                case LegacyActionType.Attack: return execution == LegacyExecutionKind.S12MidEffect || execution == LegacyExecutionKind.HugeKill ? LegacySlot.Attack : LegacySlot.None;
                case LegacyActionType.Defense: return hasDefense && defensePlayType == 1 ? LegacySlot.Defense : LegacySlot.None;
                default: return LegacySlot.None;
            }
        }
    }

    public sealed class LegacyResolutionConfig
    {
        public LegacyWinnerAction normalAction, collectionAction;
        // ActionsFor 0x26D1E9C / <ActionsFor>d__2.MoveNext 0x26D2200: la accion de coleccion quita la normal si comparten algun hueco; si no comparten salen las dos (normal primero).
        public IEnumerable<LegacyWinnerAction> ActionsFor(bool collection, Func<LegacyWinnerAction, LegacyNpcLevel> npcLevel, bool team = false)
        {
            var normal = normalAction != null ? normalAction.ResolveSlots(npcLevel, team) : LegacySlot.None;
            var extra = collection && collectionAction != null ? collectionAction.ResolveSlots(npcLevel, team) : LegacySlot.None;
            if (normal != LegacySlot.None && (extra & normal) == LegacySlot.None) yield return normalAction;
            if (extra != LegacySlot.None) yield return collectionAction;
        }
        // AddField 0x26D1F88 (predicado <AddField>b__0 0x26D21C4): solo acciones de escenario (IsField); a lo sumo una de NPC y una de fondo, y gana la de mayor position.
        public static void AddField(List<KeyValuePair<int, LegacyWinnerAction>> fields, int position, LegacyWinnerAction action)
        {
            if (action == null || !action.IsField) return;
            int i = fields.FindIndex(f => f.Value.IsNpc == action.IsNpc); var field = new KeyValuePair<int, LegacyWinnerAction>(position, action);
            if (i < 0) fields.Add(field); else if (fields[i].Key < position) fields[i] = field;
        }
    }

    public sealed class LegacyNpcPlayback
    {
        public readonly RecoveredVsNpcInfo Npc; public readonly LegacyNpcAsset Asset; public readonly int LevelIndex; public readonly object Context;
        public LegacyNpcPlayback(RecoveredVsNpcInfo npc, LegacyNpcAsset asset, int levelIndex, object context) { Npc = npc; Asset = asset; LevelIndex = levelIndex; Context = context; }
        public LegacyNpcLevel Level { get { return Asset.levels[LevelIndex]; } } // 0x28291E8
        // Resolve 0x2829298: assets va por la URL de npc.animation; npc_level es 1..n y sin valor equivale al nivel 0.
        public static LegacyNpcPlayback Resolve(LegacyWinnerAction action, object context, RecoveredVs1210PkResolution resolution, IDictionary<string, LegacyNpcAsset> assets)
        {
            var npc = action.GetNpc(resolution); string url = npc != null && npc.animation != null ? npc.animation.url : null;
            LegacyNpcAsset asset; if (assets == null || string.IsNullOrEmpty(url) || !assets.TryGetValue(url, out asset)) return null;
            int index = resolution.npc_level.HasValue ? resolution.npc_level.Value - 1 : 0;
            return asset == null || asset.GetLegacySingingLevel(index) == null ? null : new LegacyNpcPlayback(npc, asset, index, context);
        }
    }

    public static class RecoveredLegacyRules
    {
        public const int LegacyMixSeason = 6; // VSSeasonModel.ThemeType
        private static readonly Regex Theme = new Regex("\"season_theme\"\\s*:\\s*(-?\\d+)", RegexOptions.CultureInvariant);
        // season_theme de battle/season (JSON crudo); -1 si no viene.
        public static int ThemeOf(string seasonJson) { if (string.IsNullOrEmpty(seasonJson)) return -1; var m = Theme.Match(seasonJson); int v; return m.Success && int.TryParse(m.Groups[1].Value, out v) ? v : -1; }
        // VSGameManager.IsLegacyMixSeason 0x2A3FDB0: CurrentSeasonModel.Theme == 6
        public static bool IsLegacyMixSeason(string seasonJson) { return ThemeOf(seasonJson) == LegacyMixSeason; }

        // VSHitRecordHelper.ComputeHitResult (6.0.6 0x29F5C74): el resultado grabado manda salvo None (1) o ausente (-1), que se juzga por tiempo.
        public static int RecordedHitResult(int recorded, int ts, int tsHitOffset, int tsHitEnd) { return recorded != 1 && recorded != -1 ? recorded : (int)JudgeTimedHit(ts, tsHitOffset, tsHitEnd >= 1); }

        // VSHitRecordHelper.JudgeTimedHit 0x2A27794 con la tabla GameDetailConstant.HitAfterDelta (0x2D3878C). hold: solo Perfect dentro de la ventana Good, si no Miss.
        public static HitQuality JudgeTimedHit(int noteTime, int touchTime, bool hold)
        {
            int d = Math.Abs(noteTime - touchTime);
            if (hold) return d <= NoteJudgement.HitAfterDelta(HitQuality.Good) ? HitQuality.Perfect : HitQuality.Miss;
            if (d <= NoteJudgement.HitAfterDelta(HitQuality.Perfect)) return HitQuality.Perfect;
            if (d <= NoteJudgement.HitAfterDelta(HitQuality.Great)) return HitQuality.Great;
            return d <= NoteJudgement.HitAfterDelta(HitQuality.Good) ? HitQuality.Good : HitQuality.Miss;
        }
    }
}
