using System;
using System.Collections.Generic;
namespace BBPC.UnityRuntime
{
    // Season (VS panel) data: GET /beatmusic/battle/season. Shape from LogReal606 (analysis/logreal606/season_*.json).
    // Period logic from analysis/agent-reports/season-panel-decomp.md (BasePeriodDisplayButtonStateSelector.GetPeriodState).
    public enum PeriodState { Opening = 0, Incoming = 1, IncomingNextSeason = 2, NoIncoming = 3, NeedRefresh = 4 }
    public enum SeasonButton { TeamVS, BossFight, WorldBoss, Holiday }
    public struct PeriodResult { public PeriodState State; public long DiffTs; public long? RequestingRefreshTs; }
    public sealed class RecoveredWorldBossEntry { public string id, period_id; public long start_ts, close_ts; public int remaining_plays, season_id, min_rank, play_mode; }
    public sealed class RecoveredBundleRef { public string name, url, md5; public bool Valid { get { return !string.IsNullOrEmpty(url); } } }
    public sealed class RecoveredSeasonHotfix { public RecoveredBundleRef Main, Attract, TeamVS; }
    public sealed class RecoveredSeasonData
    {
        public int season_id; public long start_ts, end_ts;
        public long bossfight_close_ts, bossfight_refresh_ts; public int bossfight_next_start_season_id; public bool bossfight_present, teamvs_present, private_room; // private_room = VSSeasonModel.PrivateRoom (Nullable<bool>): activa PrivateRoomButton
        public string title; public List<int[]> unreceived_rewards = new List<int[]>(); public int wins, fails, assault_kills, divinity_times, max_level, max_star, max_rank_num; public int player_rank = -1, rank_level = 3, rank_star, rank_bonus, max_rank = -1; public int star_boost_count, star_shield; public long star_boost_end_ts; public string keepsake_tasks_id; public bool has_rank_info; public Dictionary<int, Dictionary<int, int>> rank_stars = new Dictionary<int, Dictionary<int, int>>(); public string next_activity_id; public long next_activity_open_ts;
        public List<RecoveredWorldBossEntry> world_boss_entry; // null = clave ausente
        public string teamvs_period_id; public long teamvs_close_ts, teamvs_refresh_ts; public int teamvs_next_start_season_id;
        public string activity_id; public long activity_close_ts;
        public string raw; // JSON crudo de la respuesta
        public int rank_num = 0; public long rank_update_ts = 0; public int rank_current_heart = -1, rank_max_heart = -1; // record.rank_info.current_heart/max_heart (VSRankModel Nullable<int>); -1 = ausente

        public static RecoveredSeasonData Parse(string body)
        {
            var d = RecoveredConfiguration.Parse(body).Values;
            var s = new RecoveredSeasonData { raw = body }; { object pr; s.private_room = d.TryGetValue("private_room", out pr) && pr is bool && (bool)pr; }
            s.season_id = (int)L(d, "season_id"); s.start_ts = L(d, "start_ts"); s.end_ts = L(d, "end_ts");
            var boss = M(d, "boss_fight_entry"); s.bossfight_close_ts = L(boss, "close_ts"); s.bossfight_refresh_ts = L(boss, "refresh_ts"); s.bossfight_next_start_season_id = (int)L(boss, "next_start_season_id"); s.bossfight_present = d.ContainsKey("boss_fight_entry");
            object wb; List<object> list = d.TryGetValue("world_boss_entry", out wb) ? wb as List<object> : null;
            if (list != null) s.world_boss_entry = new List<RecoveredWorldBossEntry>();
            if (list != null) foreach (object o in list) { var e = o as Dictionary<string, object>; if (e == null) continue; s.world_boss_entry.Add(new RecoveredWorldBossEntry { id = S(e, "id"), period_id = S(e, "period_id"), start_ts = L(e, "start_ts"), close_ts = L(e, "close_ts"), remaining_plays = (int)L(e, "remaining_plays"), season_id = (int)L(e, "season_id"), min_rank = (int)L(e, "min_rank"), play_mode = (int)L(e, "play_mode") }); }
            var tv = M(d, "team_vs_entry"); s.teamvs_period_id = S(tv, "period_id"); s.teamvs_close_ts = L(tv, "close_ts"); s.teamvs_refresh_ts = L(tv, "refresh_ts"); s.teamvs_next_start_season_id = (int)L(tv, "next_start_season_id"); s.teamvs_present = d.ContainsKey("team_vs_entry");
            var act = M(d, "activity"); s.activity_id = S(act, "activity_id"); s.activity_close_ts = L(act, "close_ts");
            var ri = M(M(d, "record"), "rank_info"); if (ri.ContainsKey("rank")) s.player_rank = (int)L(ri, "rank"); if (ri.ContainsKey("current_heart")) s.rank_current_heart = (int)L(ri, "current_heart"); if (ri.ContainsKey("max_heart")) s.rank_max_heart = (int)L(ri, "max_heart"); s.rank_num = ri.ContainsKey("rank_num") ? (int)L(ri, "rank_num") : 0; s.rank_update_ts = ri.ContainsKey("update_ts") ? L(ri, "update_ts") : 0;
            // VSRankModel (RankBar.RefreshRankBar): rank 0x10, level 0x14, star 0x18, bonus_point 0x2c. Sin rank_info el original usa 100 / 3 / 0.
            s.has_rank_info = ri.ContainsKey("rank"); s.rank_level = ri.ContainsKey("level") ? (int)L(ri, "level") : 3; s.rank_star = (int)L(ri, "star"); s.rank_bonus = (int)L(ri, "bonus_point");
            s.star_shield = (int)L(d, "star_shield"); // VSSeasonModel.StarShield (0x60) -> DefendCardPresenter.Card
            s.star_boost_count = (int)L(M(d, "star_boost"), "count"); s.star_boost_end_ts = L(M(d, "star_boost"), "end_ts"); { object kid; if (d.TryGetValue("keepsake_tasks_id", out kid) && kid != null) s.keepsake_tasks_id = Convert.ToString(kid, System.Globalization.CultureInfo.InvariantCulture); } // StarBoosterPresenter: VSStarBoosterModel.count (+0x10)
            var mri = M(M(d, "record"), "max_rank_info"); if (mri.ContainsKey("rank")) s.max_rank = (int)L(mri, "rank");
            // VSRecordModel (RecordDialog.RefreshData): wins/fails/boss_assault_kills/divinity_display_times; VSSeasonModel.title; max_rank_info.rank_num (Nullable, ausente = 0).
            var rec = M(d, "record"); s.title = S(d, "title"); s.wins = (int)L(rec, "wins"); s.fails = (int)L(rec, "fails"); s.assault_kills = (int)L(rec, "boss_assault_kills"); s.divinity_times = (int)L(rec, "divinity_display_times");
            s.max_level = (int)L(mri, "level"); s.max_star = (int)L(mri, "star"); s.max_rank_num = (int)L(mri, "rank_num");
            // RankHelper.Init(rank_rewards): starRequirementForNextLevel[rango][rank_info.level] = rank_info.star (GetMaxStars).
            object rr; if (d.TryGetValue("rank_rewards", out rr) && rr is List<object>) foreach (object o in (List<object>)rr)
            {
                var e = M(o as Dictionary<string, object>, "rank_info"); if (!e.ContainsKey("rank")) continue; int rk = (int)L(e, "rank");
                Dictionary<int, int> lv; if (!s.rank_stars.TryGetValue(rk, out lv)) s.rank_stars[rk] = lv = new Dictionary<int, int>(); lv[(int)L(e, "level")] = (int)L(e, "star");
                if (L(o as Dictionary<string, object>, "status") == 1) s.unreceived_rewards.Add(new[] { rk, (int)L(e, "level") }); // VSRankRewardStatus.Unreceived
            }
            var nx = M(d, "next_activity"); s.next_activity_id = S(nx, "activity_id"); s.next_activity_open_ts = L(nx, "open_ts");
            return s;
        }

        // RankHelper.GetMaxStars(rank, level): -1 si el rango/nivel no esta en rank_rewards.
        public int GetMaxStars(int rank, int level) { Dictionary<int, int> lv; int v; return rank_stars.TryGetValue(rank, out lv) && lv.TryGetValue(level, out v) ? v : -1; }

        // now = hora de servidor corregida (RecoveredServiceClient.CurrentServerTimestamp), ms. Logica por boton: analysis/agent-reports/season-panel-periods.md (Ghidra).
        // DEFAULT original = NoIncoming. Rango = Season.Record.RankInfo.Rank (record.rank_info.rank), -1 si no hay (VSRankModel nulo).
        public PeriodResult GetPeriodState(SeasonButton button, long now, RecoveredConfiguration dynamicConfig = null)
        {
            int playerRank = player_rank;
            var r = new PeriodResult { State = PeriodState.NoIncoming };
            switch (button)
            {
                case SeasonButton.TeamVS:
                    if (!teamvs_present) return r;
                    if (now < teamvs_close_ts) { r.State = PeriodState.Opening; r.DiffTs = teamvs_close_ts - now; }
                    else if (teamvs_refresh_ts <= now) { r.State = PeriodState.NeedRefresh; if (teamvs_refresh_ts > 0) r.RequestingRefreshTs = teamvs_refresh_ts; }
                    else { r.State = teamvs_next_start_season_id == season_id ? PeriodState.Incoming : PeriodState.IncomingNextSeason; r.DiffTs = teamvs_refresh_ts - now; }
                    return r;
                case SeasonButton.BossFight:
                    if (!bossfight_present) return r;
                    if (bossfight_close_ts - now == 0 || bossfight_close_ts < now)
                    {
                        long rf = bossfight_refresh_ts;
                        if (rf < 1) return r;
                        if (now - rf != 0 && rf <= now) { r.State = PeriodState.NeedRefresh; r.DiffTs = now - rf; r.RequestingRefreshTs = rf; }
                        else if (season_id < bossfight_next_start_season_id) { r.State = PeriodState.IncomingNextSeason; r.DiffTs = rf - now; }
                        else { r.State = PeriodState.Incoming; r.DiffTs = rf - now; }
                    }
                    else { r.State = PeriodState.Opening; r.DiffTs = bossfight_close_ts - now; }
                    return r;
                case SeasonButton.WorldBoss:
                    if (world_boss_entry == null) return r;
                    RecoveredWorldBossEntry cur = null;
                    foreach (var e in world_boss_entry) if (!(e.close_ts < now || (e.start_ts <= now && e.remaining_plays < 1))) { cur = e; break; }
                    if (cur == null)
                    {
                        long last = world_boss_entry.Count > 0 ? world_boss_entry[world_boss_entry.Count - 1].close_ts : 0;
                        r.State = PeriodState.NeedRefresh; r.DiffTs = now - last; r.RequestingRefreshTs = last; return r;
                    }
                    int rel = cur.close_ts < now ? 2 : now < cur.start_ts ? 0 : cur.remaining_plays < 1 ? 2 : 1;
                    if (rel == 0) { if (playerRank < cur.min_rank) return r; r.State = season_id < cur.season_id ? PeriodState.IncomingNextSeason : PeriodState.Incoming; r.DiffTs = cur.start_ts - now; }
                    else if (rel == 1) { if (season_id < cur.season_id || playerRank < cur.min_rank) return r; r.State = PeriodState.Opening; r.DiffTs = cur.close_ts - now; }
                    return r;
                default: // Holiday
                    bool curHol = !string.IsNullOrEmpty(activity_id) && HolidayModel(dynamicConfig, activity_id) != null;
                    if (curHol && activity_close_ts != now && now <= activity_close_ts) { r.State = PeriodState.Opening; r.DiffTs = activity_close_ts - now; return r; }
                    if (string.IsNullOrEmpty(next_activity_id) || HolidayModel(dynamicConfig, next_activity_id) == null) return r;
                    if (now < next_activity_open_ts) { r.State = PeriodState.Incoming; r.DiffTs = next_activity_open_ts - now; }
                    else { r.State = PeriodState.NeedRefresh; r.DiffTs = now - next_activity_open_ts; }
                    return r;
            }
        }

        // /app_config/dynamic -> holiday_activity[activityId] (HolidayActivityModel); null si no existe.
        public static Dictionary<string, object> HolidayModel(RecoveredConfiguration dynamicConfig, string activityId)
        {
            if (dynamicConfig == null || string.IsNullOrEmpty(activityId)) return null;
            var all = M(dynamicConfig.Values, "holiday_activity"); object m;
            return all.TryGetValue(activityId, out m) ? m as Dictionary<string, object> : null;
        }
        // entry_time_color del modelo Holiday del periodo actual (o el siguiente si no hay actual); null = blanco.
        public string HolidayTimeColor(RecoveredConfiguration dynamicConfig)
        {
            var m = HolidayModel(dynamicConfig, activity_id) ?? HolidayModel(dynamicConfig, next_activity_id);
            return S(m, "entry_time_color");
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
