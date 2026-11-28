using System;
using System.Collections.Generic;
namespace BBPC.UnityRuntime
{
    // Season (VS panel) data: GET /beatmusic/battle/season. Shape from LogReal606 (analysis/logreal606/season_*.json).
    // Period logic from analysis/agent-reports/season-panel-decomp.md (BasePeriodDisplayButtonStateSelector.GetPeriodState).
    public enum PeriodState { Opening = 0, Incoming = 1, IncomingNextSeason = 2, NoIncoming = 3, NeedRefresh = 4 }
    public enum SeasonButton { TeamVS, BossFight, WorldBoss, Holiday }
    public struct PeriodResult { public PeriodState State; public long DiffTs; public long? RequestingRefreshTs; }
    public sealed class RecoveredWorldBossEntry { public string id, period_id; public long start_ts, close_ts; }
    public sealed class RecoveredBundleRef { public string name, url, md5; public bool Valid { get { return !string.IsNullOrEmpty(url); } } }
    public sealed class RecoveredSeasonHotfix { public RecoveredBundleRef Main, Attract, TeamVS; }
    public sealed class RecoveredSeasonData
    {
        public int season_id; public long start_ts, end_ts;
        public long bossfight_close_ts, bossfight_refresh_ts;
        public List<RecoveredWorldBossEntry> world_boss_entry = new List<RecoveredWorldBossEntry>();
        public string teamvs_period_id; public long teamvs_close_ts, teamvs_refresh_ts; public int teamvs_next_start_season_id;
        public string activity_id; public long activity_close_ts;
        public string raw; // JSON crudo de la respuesta

        public static RecoveredSeasonData Parse(string body)
        {
            var d = RecoveredConfiguration.Parse(body).Values;
            var s = new RecoveredSeasonData { raw = body };
            s.season_id = (int)L(d, "season_id"); s.start_ts = L(d, "start_ts"); s.end_ts = L(d, "end_ts");
            var boss = M(d, "boss_fight_entry"); s.bossfight_close_ts = L(boss, "close_ts"); s.bossfight_refresh_ts = L(boss, "refresh_ts");
            object wb; List<object> list = d.TryGetValue("world_boss_entry", out wb) ? wb as List<object> : null;
            if (list != null) foreach (object o in list) { var e = o as Dictionary<string, object>; if (e == null) continue; s.world_boss_entry.Add(new RecoveredWorldBossEntry { id = S(e, "id"), period_id = S(e, "period_id"), start_ts = L(e, "start_ts"), close_ts = L(e, "close_ts") }); }
            var tv = M(d, "team_vs_entry"); s.teamvs_period_id = S(tv, "period_id"); s.teamvs_close_ts = L(tv, "close_ts"); s.teamvs_refresh_ts = L(tv, "refresh_ts"); s.teamvs_next_start_season_id = (int)L(tv, "next_start_season_id");
            var act = M(d, "activity"); s.activity_id = S(act, "activity_id"); s.activity_close_ts = L(act, "close_ts");
            return s;
        }

        // now = hora de servidor corregida (RecoveredServiceClient.CurrentServerTimestamp), ms.
        public PeriodResult GetPeriodState(SeasonButton button, long now)
        {
            var r = new PeriodResult { State = PeriodState.NoIncoming };
            switch (button)
            {
                case SeasonButton.TeamVS:
                    // Decomp TeamVSButtonStateSelector (0x29094DC): GetRelationOfClosePeriod(now): 0 Opening(diff=close-now), 1 Incoming*(diff=refresh-now), 2 NeedRefresh, otro NoIncoming.
                    // TODO(RE): umbrales de GetRelationOfClosePeriod no verificados (offsets +0x18=close_ts, +0x28=refresh_ts, +0x38=next_start_season_id inferidos).
                    if (teamvs_close_ts <= 0) return r;
                    if (now < teamvs_close_ts) { r.State = PeriodState.Opening; r.DiffTs = teamvs_close_ts - now; }
                    else if (teamvs_refresh_ts > now) { r.State = teamvs_next_start_season_id == season_id ? PeriodState.Incoming : PeriodState.IncomingNextSeason; r.DiffTs = teamvs_refresh_ts - now; }
                    else if (teamvs_refresh_ts > 0) { r.State = PeriodState.NeedRefresh; r.RequestingRefreshTs = teamvs_refresh_ts; }
                    return r;
                case SeasonButton.BossFight:
                    // TODO(RE): semantica exacta (VSGameManager+0x48 -> +0xc0, +0x10/+0x20/+0x3c) pendiente; solo Opening mientras no pase close_ts, si no NoIncoming.
                    if (bossfight_close_ts > now) { r.State = PeriodState.Opening; r.DiffTs = bossfight_close_ts - now; }
                    return r;
                case SeasonButton.Holiday:
                    // TODO(RE): TryGetHolidayActivityModel y campos +0x18/+0x40 sin mapear; se usa activity.close_ts como fin.
                    if (!string.IsNullOrEmpty(activity_id) && activity_close_ts > now) { r.State = PeriodState.Opening; r.DiffTs = activity_close_ts - now; }
                    return r;
                default:
                    // TODO(RE): WorldBoss (GetCurrentDisplayingWorldBoss / WorldBossEntryModel.GetRelation) pendiente: NoIncoming.
                    return r;
            }
        }

        // /app_config/dynamic -> season_hotfix_bundle[season].{main,attract,teamvs}.android{url,md5}; null si no hay modelo (original: NoBundleException).
        public static RecoveredSeasonHotfix ReadHotfix(RecoveredConfiguration dynamicConfig, int seasonId)
        {
            if (dynamicConfig == null) return null;
            var all = M(dynamicConfig.Values, "season_hotfix_bundle");
            object m; if (!all.TryGetValue(seasonId.ToString(), out m) || !(m is Dictionary<string, object>)) return null;
            var d = (Dictionary<string, object>)m;
            return new RecoveredSeasonHotfix { Main = Bundle(d, "main"), Attract = Bundle(d, "attract"), TeamVS = Bundle(d, "teamvs") };
        }
        private static RecoveredBundleRef Bundle(Dictionary<string, object> d, string key)
        {
            var b = M(d, key); var a = M(b, "android");
            return new RecoveredBundleRef { name = S(b, "name"), url = S(a, "url"), md5 = S(a, "md5") };
        }
        private static long L(Dictionary<string, object> d, string k) { object v; if (d == null || !d.TryGetValue(k, out v)) return 0; if (v is long) return (long)v; if (v is double) return (long)(double)v; return 0; }
        private static string S(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v as string : null; }
        private static Dictionary<string, object> M(Dictionary<string, object> d, string k) { object v; return (d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null) ?? new Dictionary<string, object>(); }
    }
}
