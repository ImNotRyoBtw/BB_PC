using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;

namespace BBPC.UnityRuntime
{
    // Observed GET envelopes only. These DTOs do not create accounts or grant ownership/rewards.
    public sealed class RecoveredReadEnvelope<T> { public int status; public int? err_code; public T data; }
    public sealed class RecoveredProfilePayload
    {public RecoveredServerUser user;public int? change_name_price;public RecoveredAdventureProgress adventure_progress;public int play_count;public long user_ts;public RemoteSongFile user_skin;}
    public sealed class RecoveredAdventureProgress {public int chapter_id,section_id;}
    public sealed class RecoveredServerUser
    {
        public string auid,screen_name,player_id;public long account_expiration;
        public SongImage avatar;public RecoveredServerBox name_box;public string guild_id;public RecoveredFriendGuild guild;
        public RecoveredServerRole bf,gf,revive;public RecoveredServerRole[] battle_bfs;
        public RecoveredServerEntryEffect[] entry_effects;
        public RecoveredServerArrow arrow;public RecoveredServerClickEffect click_effect;
    }
    // FriendListRespModel / PlayerInfoModel / FriendRequestModel (Ghidra + muestra real analysis/agent-reports/friend-list-sample.json).
    public sealed class RecoveredFriendGuild { public string guild_id,guild_name;public int guild_duty; }
    public sealed class RecoveredFriendRank { public int rank,min_star,level,star,bonus_point,rank_num; }
    public sealed class RecoveredFriendInfo { public RecoveredServerUser user;public RecoveredFriendRank rank_info;public int game_state,relation;public long interact_ts,active_ts;public RecoveredFriendGuild guild;public RecoveredGuildGameStatus status; }
    // GuildPlayerGameStatusModel (guild/detail incremental: Status): AppLocation 5 sala privada, 7 boss fight, 8 world boss, 9 3v3, 12 god slaying; Token = room token; Faction (3v3). Nombres JSON snake_case (sin evidencia grabada de una sala de clan activa).
    public sealed class RecoveredGuildGameStatus { public int app_location,max_players,current_players;public string token;public int? faction; }
    public sealed class RecoveredFriendExtra { public int app_location,game_location,battle_id;public string room_id; }
    public sealed class RecoveredFriendRequest { public RecoveredFriendInfo player;public int refer,state;public RecoveredFriendExtra extra; }
    public sealed class RecoveredFriendItems { public RecoveredFriendRequest[] items; }
    public sealed class RecoveredFriendListData { public int pending_count,type;public string vtag;public RecoveredFriendInfo[] friends;public RecoveredFriendRequest[] recent_players; }
    public sealed class RecoveredServerRole
    {public string rid,title;public int type,rarity;public int? rarity_v2,ex_level;public SongImage icon,head_icon,head_icon_dark;public RemoteSongFile animation;public Dictionary<string,RecoveredRoleDecorLocation> decor_info;
     public RecoveredServerRole[] ex_roles; // RoleModel.exRoles (JsonProperty ex_roles): niveles 2..N de un BF EX (el rol base es el nivel 1)
     public RecoveredServerRole ShallowCopy(){return (RecoveredServerRole)MemberwiseClone();}}
    public sealed class RecoveredRoleDecorLocation {public long mflag;public float[] anchor;public RecoveredRoleDecorEquip decor;}
    // RoleLocationDecorInfo."decor" = RoleDecorModel {type (RoleDecorType: 1 decor, 2 role/GF), decor{did}, role{rid}}; present only when something is equipped at that location.
    public sealed class RecoveredRoleDecorEquip {public int type;public RecoveredDecorId decor;public RecoveredDecorRid role;}
    public sealed class RecoveredDecorId {public string did;public RemoteSongFile animation;public RecoveredDecorLocation[] locations;}
    public sealed class RecoveredDecorRid {public string rid;public RecoveredAsDecorInfo as_decor_info;}
    public sealed class RecoveredAsDecorInfo {public RemoteSongFile animation;public RecoveredDecorLocation[] locations;} // RoleModel.as_decor_info: la GF usada como decoracion trae su propio bundle
    public sealed class RecoveredServerEntryEffect {public string efid,title;public int type,rarity;public SongImage cover;public RemoteSongFile animation;}
    public sealed class RecoveredServerArrow {public string arr_id;public RemoteSongFile animation;}
    public sealed class RecoveredServerClickEffect {public string ceff_id;public RemoteSongFile animation;}
    public sealed class RecoveredDrawInfo { public int type;public float[] border; } // draw_info.border llega como array [l,b,r,t] (observado: [30,30,30,30], [27,42,62,47]); como clase RecoveredVec4 nunca se leia y el sliced quedaba sin borde (marcos deformes)
    public sealed class RecoveredVec4 { public float x,y,z,w; }
    public sealed class RecoveredServerBox
    {
        public string box_id,box_title,color,unlock_text;public bool unlock_status;public long unlock_ts;
        // BoxModel: Image.type = draw_info.type (0 Simple, 1 Sliced, 2 Tiled) y borde del sprite = draw_info.border; el JSON trae draw_info antes que fore_box, por eso ambos setters sincronizan.
        private SongImage fore;private RecoveredDrawInfo draw;
        public SongImage fore_box{get{return fore;}set{fore=value;Sync();}}
        public RecoveredDrawInfo draw_info{get{return draw;}set{draw=value;Sync();}}
        private void Sync(){if(fore==null)return;if(draw==null){fore.drawBorder=new UnityEngine.Vector4(30f,30f,30f,30f);return;} /* GetBorderWithDefault: sin draw_info -> 30 */ fore.drawType=draw.type;if(draw.border!=null&&draw.border.Length>=4)fore.drawBorder=new UnityEngine.Vector4(draw.border[0],draw.border[1],draw.border[2],draw.border[3]);}
        // NameBoxComponent.RefreshBorder: nameText.color = BoxModel.GetColorByText() (ColorUtility.TryParseHtmlString(color), blanco si falla).
        public UnityEngine.Color NameColor(){UnityEngine.Color c;return !string.IsNullOrEmpty(color)&&UnityEngine.ColorUtility.TryParseHtmlString(color,out c)?c:UnityEngine.Color.white;}
    }
    public sealed class RecoveredWealthPayload
    {
        public int? diamond;
        public int bf_draw_ticket,challenge_prize,vip;
        public long expiration,pass_expiration,role_ts;
        // OBSERVED: the server keeps its own record of paid entitlements (no-ads, extra health).
        public Dictionary<string,int> purchases;
    }
    // Observed 6.0.6 favorite list model: CollectionFavListRespModel.items -> List<StageModel>.
    public sealed class RecoveredFavoritePayload { public SongItem[] items; }
    // Observed 6.0.6 favorite change model: CollectionChangeFavStatusRespModel.sids -> string[].
    public sealed class RecoveredFavoriteChangePayload { public string[] sids; }
    // OBSERVED (user LogF.txt 2026-10-30): GET /beatmusic/leaderboard/{region,world} answers
    // {id,title,items:[{auid,avatar,screen_name,score,rank}]}. Other players' auid is never
    // read into a DTO, so it can neither be displayed nor written to a log or receipt.
    public sealed class RecoveredLeaderboardPayload { public string id,title; public RecoveredLeaderboardItem[] items; public RecoveredLeaderboardItem me; public long expiration,update_time; public int timezone,seats; public string region_name; public RecoveredLeaderboardOpenCondition open_condition; public RecoveredLeaderboardPrize prize; public RecoveredLeaderboardSection[] section; }
    // Observed 6.0.6 ChallengeModel fields; no prize claim request is implied by this read model.
    public sealed class RecoveredLeaderboardOpenCondition { public int need_round,current_round,need_score,current_score,status; }
    public sealed class RecoveredLeaderboardPrize { public string id; public int rank; public RecoveredTaskReward[] rewards; }
    public sealed class RecoveredLeaderboardSection { public int rank,diamond; }
    // 6.0.6 Pages.MainRoom.LeaderModel (2447), GuildPlayerIntroModel (4432).
    // Keep only public presentation data; guild/player identifiers are deliberately omitted.
    public sealed class RecoveredLeaderboardGuild { public string guild_name; }
    public sealed class RecoveredLeaderboardItem { public string screen_name; public int rank; public long score; public double percent; public SongImage avatar; public RecoveredServerBox name_box; public RecoveredLeaderboardGuild guild; }
    public sealed class RecoveredLeaderboardRules { public string content; }
    // OBSERVED (user LogReport.txt 2026-10-30): POST /beatmusic/result/report envelope.
    public sealed class RecoveredReportResultData { public bool? new_record; public int? gain_diamond, point, multiple_factor; public float[] multiple_factors; public RecoveredRewardModel[] rewards; }
    // OBSERVED: POST /beatmusic/result/reward envelope.
    public sealed class RecoveredRewardResultData { public int? gain_diamond; }
    // OBSERVED (user purchase log): POST /beatmusic/shop/goods/purchase envelope.
    public sealed class RecoveredPurchaseResultData { public int? cost; public string[] rids; public RecoveredRewardModel[] rewards; }
    public sealed class RecoveredRewardModel { public int type, quantity; public RecoveredServerRole role; public RecoveredServerDecor decor; public int? unlocked_ex_level; /* RewardModel.UnlockedEXLevel: >1 = subida de nivel EX (EXBFLevelUpDialog) */ }
    // OBSERVED (user own shop response 6.0.6): GET /beatmusic/shop/goods envelope.
    public sealed class RecoveredShopPayload
    {
        public RecoveredRaffleZone[] lottery_zone_v2;
        public RecoveredBanner[] banners;
        public RecoveredRaffleZone[] themed_lottery_zone;
        public RecoveredRaffleZone[] vs_legacy_zone;
        public RecoveredRaffleZone[] vs_legacy_premium_zone;
        public RecoveredShopStore bf_store;
        public RecoveredDiamondSku[] diamond_zone;
    }
    public sealed class RecoveredShopStore { public RecoveredRoleGoods[] role_goods_list; public RecoveredShopDiscount discount; }
    public sealed class RecoveredShopDiscount { public int? off, available; public long expiration, refresh_ts; }
    public sealed class RecoveredRoleGoods { public RecoveredServerRole role; public int original_price; public int? discount_price; public bool owned; }
    public sealed class RecoveredRaffleZone { public string id, title, desc; public int type, pop_type; public long expiration; public RemoteSongFile cover_res_pack, resource_pack; public RecoveredZoneColors config; public bool can_use_bf_ticket; public RecoveredProbability[] probabilities; public string display_probability_up; public int probability_up_style; public RecoveredPayment[] payments; public RecoveredRotateInfo rotate; public RecoveredProgressInfo[] progresses; public RecoveredPidInfo[] pid_infos; }
    public sealed class RecoveredZoneColors { public string bg_color, edge_color, title_color; }
    public sealed class RecoveredProbability { public string pid, display_probability, title; public SongImage cover; public int pos; public double probability; public RecoveredRewardModel[] rewards; }
    public sealed class RecoveredPayment { public int guess, ptype, quantity; public long? last_ts, interval; }
    public sealed class RecoveredRotateInfo { public string rotate_id; public long? expiration; public RecoveredLotteryReward[] all_rewards; public string[] wins; public string[] display_rewards; }
    public sealed class RecoveredLotteryReward { public string reward_id; public int category, tag; public RecoveredRewardModel reward; }
    public sealed class RecoveredProgressInfo { public int guarantee, progress, status; public SongImage icon; }
    public sealed class RecoveredBanner { public string id; public int type; public string title; public SongImage background; public long expiration, s_ts; public int enable, review_enable; public RecoveredRoleGoods[] role_goods_list; }
    public sealed class RecoveredDiamondSku { public string id, product_id; public int ptype, quantity; }
    // The report body is assembled from a finished stage result and the own profile. Every field name
    // below matches the observed LogReport.txt body; values come from recovered types only.
    public sealed class RecoveredReportInput
    {
        public string client_id, sid, aid, role, bf, gf, revive, arrow, click_effect, actual_bf, actual_gf, game_mode;
        public int progress, score, perfect, great, good, miss, blood, full_score, c_count;
        public bool has_full_combo;
        public string[] rsids;
        public int? exbf_level; // OwnRolesManager.SelectedEXLevel (-1 / null = not sent)
        // OBSERVED (user LogReport.txt vs LogAll.txt 2026-10-31): extra_blood is entitlement-driven.
        // The account that owns +2/+5/+10 extra health sends all four keys; an account that owns none
        // sends only {"ab_extra_hp":0}. The map is rebuilt from Wealth.purchases, never hardcoded.
        public RecoveredWealthData wealth;
    }
    // OBSERVED (user LogShopown.txt 2026-10-31): POST /beatmusic/shop/goods/lottery body and answer.
    // {"client_id":"<32hex>","id":"<lottery id>","guess":1,"ptype":1} -> {rewards[],progresses[],need_refresh}.
    // OBSERVED (sorteo tematico real x1, themed_lottery_x1_real.json): data.pid_rewards[{pid, reward{type,quantity,...}}] (la loteria Legacy trae data.rewards), pid_wins{pid:{count,max}}, progresses, need_refresh.
    public sealed class RecoveredPidReward { public string pid; public RecoveredRewardModel reward; }
    public sealed class RecoveredLotteryResultData { public RecoveredRewardModel[] rewards; public RecoveredPidReward[] pid_rewards; public RecoveredProgressInfo[] progresses; public bool need_refresh; public string[] pids; }
    // OBSERVED (user LogAll.txt 2026-10-31): POST /beatmusic/task/period/reward body and answer.
    // {"client_id":"<32hex>","tid":"<task id>","type":"1"|"2"} -> {rewards:[{type,quantity}]}.
    // type "1" = sign-in task (reward type 1 = diamond). BattlePass has its own native claim route.
    public sealed class RecoveredTaskRewardResultData { public RecoveredTaskReward[] rewards; }
    public sealed class RecoveredBattlePassRewardData { public RecoveredTaskReward reward; }
    // Observed local task/battle response; historical task IDs never establish current eligibility.
    public sealed class RecoveredBattlePassData
    { public string bid; public int point,point_by_diamond; public long expiration; public bool has_purchased; public RecoveredBattlePassLevel[] level_tasks; public RecoveredTaskPeriodItem[] bonus; }
    public sealed class RecoveredBattlePassExchangeData { public int cost,point; }
    public sealed class RecoveredBattlePassLevel { public int level; public RecoveredTaskPeriodItem free,vip; }
    public sealed class RecoveredTaskPeriodList { public RecoveredSignInBlock signin; public RecoveredTaskPeriodBlock daily,weekly; public long refresh_ts; }
    public sealed class RecoveredSignInBlock { public int signin_task_type; public RecoveredTaskPeriodItem[] tasks; }
    public sealed class RecoveredTaskPeriodBlock { public long expiration; public RecoveredTaskPeriodItem[] reward,point; }
    public sealed class RecoveredTaskPeriodItem { public string tid,desc; public int type,target,finish,status,need_ad; public bool need_progress; public RecoveredTaskReward[] rewards; }
    public sealed class RecoveredRewardKeepsake { public string id; }
    public sealed class RecoveredTaskReward { public int type,quantity; public RecoveredRewardKeepsake keepsake; public SongImage cover; public RecoveredServerRole role; public RecoveredServerBox name_box; public RecoveredServerDecor decor; public RecoveredServerEmoticon emoticon; public RecoveredServerEntryEffect entry_effect; }
    public sealed class RecoveredServerEmoticon { public string eid; public SongImage cover; }
    // OBSERVED: GET /beatmusic/task/period/list answers {signin:{tasks:[{tid,type,target,finish,status}]}}.
    public sealed class RecoveredSignInPayload { public RecoveredSignInTask[] tasks; }
    public sealed class RecoveredSignInTask { public string tid,desc; public int type,target,finish,status,need_ad; public bool need_progress; public RecoveredTaskReward[] rewards; }
    // OBSERVED: GET /beatmusic/stage/free answers {stage:{sid,aid,cover,difficulty,...}}.
    public sealed class RecoveredFreeStagePayload { public SongMetadata stage; }
    public static class RecoveredReadContracts
    {
        public const string Identity="/common/unique_device_id",Time="/common/time/sync",Catalog="/beatmusic/stage/list";
        public const string Profile="/beatmusic/user/profile/v2",Wealth="/beatmusic/user/wealth",StageInfo="/beatmusic/stage/info";
        public const string Config="/app_config",DynamicConfig="/app_config/dynamic",Advertise="/app_config/advertise",OwnRoles="/beatmusic/role/own";
        // Routes recovered from the 6.0.6 APIConst table (end.txt / analysis/m0/dumps/6.0.6/dump.cs).
        // AppConfigManager stores one flat key->value dictionary; /common/init/config shares that shape.
        public const string InitConfig="/common/init/config";
        // PromptManager.VerifyAppAvailable (0x2C23E4C, desde MainViewController.Start): GET /common/prompt sin parametros extra; data = AlertModel {id,title,content,buttons[{type,name,open_url,local_open_url}],is_repeat,force,type}.
        public const string CommonPrompt="/common/prompt";
        public const string Season="/beatmusic/battle/season",Mailbox="/beatmusic/battle/mailbox/mail",ActivityTasks="/beatmusic/battle/activity/tasks",ActivityRewards="/beatmusic/battle/activity/rewards",ActivityReward="/beatmusic/battle/activity/reward",KeepsakeTasks="/beatmusic/battle/keepsake/tasks",ItemOperation="/beatmusic/battle/item/operation";
        public const string FavoriteList="/beatmusic/favorite/list";
        public const string LeaderboardRegion="/beatmusic/leaderboard/region",LeaderboardWorld="/beatmusic/leaderboard/world",LeaderboardRules="/beatmusic/leaderboard/rules",LeaderboardChallenge="/beatmusic/leaderboard/challenge";
        public const string TaskPeriodList="/beatmusic/task/period/list",TaskBattle="/beatmusic/task/battle",SignIn="/beatmusic/task/signin";
        public const string ShopGoods="/beatmusic/shop/goods",StageFree="/beatmusic/stage/free",StageUnlocking="/beatmusic/stage/unlocking",UserBoxList="/beatmusic/user/box/list",ShopEntryEffect="/beatmusic/shop/goods/entryeffect";
        public const string RoleCollection="/beatmusic/role/collection",RoleConfig="/beatmusic/role/config";
        public const string WorldBossLeaderboard="/beatmusic/battle/worldboss/leaderboard",WorldBossLeaderboardGuild="/beatmusic/battle/worldboss/leaderboard/guild"; // lectura (WorldBossHelper.TryGetLeaderBoardInfo): ?season_id&id&period_id
        public const string GuildIntro="/beatmusic/guild/intro",GuildRecommend="/beatmusic/guild/recommend",GuildSearch="/beatmusic/guild/search",GuildApplyPending="/beatmusic/guild/apply/pending",GuildInvitePending="/beatmusic/guild/invite/pending"; // lecturas de clan (GuildHelper._Get*Impl): intro sin parametros, search {query}, detail {guild_id,vtag}
        public const string GuildDetail="/beatmusic/guild/detail"; // lectura (GuildHelper.GetDetailImpl): miembros del clan para la pestana de invitacion
        public const string EmoticonList="/beatmusic/emoticon/list",EmoticonSync="/beatmusic/emoticon/sync",ShopGoodsEmoticon="/beatmusic/shop/goods/emoticon",GamepadList="/beatmusic/gamepad/list",GamepadConfig="/beatmusic/gamepad/config",AdventureInfo="/beatmusic/adventure/info";
        public const string TrialList="/beatmusic/battle/trial/list",TrialProcessResource="/beatmusic/battle/trial/process/resource",TrialReport="/beatmusic/battle/trial/report",TeamVsInfo="/beatmusic/battle/teamvs/info"; // LOG_NET_v3 #153/#212: ?season_id&trial_id / ?season_id&process_id
        public const string StoryList="/beatmusic/story/list",StoryInfo="/beatmusic/story/info";
        // OBSERVED (user LogReport.txt / purchase log 2026-10-30): write routes. Each is user-initiated only.
        public const string ResultReport="/beatmusic/result/report",ResultReward="/beatmusic/result/reward";
        // ShopGoodsLottery is DEMONSTRATED: user LogShopown.txt 2026-10-31 captured the body
        // {"client_id":"<32hex>","id":"<lottery id>","guess":1,"ptype":1} and its answer
        // {rewards[],progresses[],need_refresh}. The route itself was already in the 6.0.6 APIConst table.
        public const string ShopGoodsPurchase="/beatmusic/shop/goods/purchase",ShopGoodsLottery="/beatmusic/shop/goods/lottery";
        // OBSERVED (live capture RealLoguwu 2026-11): POST shop/goods/discount {"client_id"} -> {discount:{off,available,expiration,refresh_ts}};
        // POST role/action {"action":1,"state":0|1|2,"ids":[rid]} (no client_id; state 1 pinned, 2 hidden; verified against role/own.arrange_state).
        public const string ShopGoodsDiscount="/beatmusic/shop/goods/discount",RoleAction="/beatmusic/role/action",RolePreview="/beatmusic/role/preview";
        // POST /beatmusic/task/period/reward. Body {"client_id","tid","type"} is DEMONSTRATED by user
        // LogAll.txt 2026-10-31. The GET sibling TaskPeriodList is a read route; this is a write route.
        public const string TaskPeriodReward="/beatmusic/task/period/reward";
        // The only observed write used here: the player's own favorite list. Purchases, rewards and
        // battle endpoints stay out of this allowlist.
        public const string FavoriteAdd="/beatmusic/favorite/add",FavoriteDelete="/beatmusic/favorite/delete";
        private static readonly HashSet<string> ReadRoutes=new HashSet<string>
        {
            WorldBossLeaderboard,WorldBossLeaderboardGuild,TeamVsInfo,TrialList,TrialProcessResource,VsMatchV2,VsProcessResourceV2,SummonLeaderboard,SummonTasks,TrialComment,
            Identity,Time,Catalog,Profile,Wealth,StageInfo,Config,DynamicConfig,Advertise,OwnRoles,InitConfig,CommonPrompt,
            FavoriteList,LeaderboardRegion,LeaderboardWorld,LeaderboardRules,LeaderboardChallenge,TaskPeriodList,TaskBattle,SignIn,
            ShopGoods,ShopEntryEffect,StageFree,UserBoxList,RoomConfig,RoleCollection,RoleConfig,EmoticonList,ShopGoodsEmoticon,GamepadList,AdventureInfo,StoryList,StoryInfo,Season,KeepsakeTasks,FriendList,FriendSearch,FriendPending,GuildDetail,GuildIntro,GuildRecommend,GuildSearch,GuildApplyPending,GuildInvitePending,Mailbox,ActivityTasks,ActivityRewards
        };
        public static bool IsAllowed(string route)=>route!=null&&ReadRoutes.Contains(route);
        // Player-initiated writes only. Every route here has a captured body; none is ever called
        // automatically and no reward/ownership is granted locally.
        public static bool IsAllowedWrite(string route)=>route==TrialReport||route==ActivityReward||route==FavoriteAdd||route==FavoriteDelete||route==ResultReport||route==ResultReward||route==ShopGoodsPurchase||route==ShopGoodsLottery||route==ShopGoodsDiscount||route==RoleAction||route==RolePreview||route==TaskPeriodReward||route==BattlePassReward||route==BattlePassExchange||route==Profile||route==StageUnlocking||route==LeaderboardPrize||route==FriendApply||route==FriendProcess||route==FriendRemove||route==Feedback||route==RoomCreate||route==RoomJoin||route==RoomQuit||route==RoomConfig||route==RoleConfig||route==EmoticonSync||route==GamepadConfig; // Profile: POST (rename/nameframe) solo por clic del usuario
        // RankPanel.IntroduceButtonOnClick passes the selected leaderboard ID to rules.
        public const string SummonTasks="/beatmusic/battle/summon/tasks",TrialComment="/beatmusic/battle/trial/comment"; // LOG_NET_udp_V4_2 #918 (?season_id=28) y #587 (?season_id&level_id)
        public const string SummonLeaderboard="/beatmusic/battle/summon/leaderboard"; // LOG_NET_uddp_2 #51: ?season_id&vtag=
        public const string VsMatchV2="/beatmusic/battle/match/v2",VsProcessResourceV2="/beatmusic/battle/process/resource/v2"; // LOG_NET_uddp (Logs_frida_v3) #104/#110: ?season_id&stoken= / ?process_ids&season_id
        public static bool AllowsParameter(string route,string key)=>(route==VsMatchV2&&(key=="season_id"||key=="stoken"))||(route==SummonLeaderboard&&(key=="season_id"||key=="vtag"))||(route==SummonTasks&&key=="season_id")||(route==TeamVsInfo&&key=="season_id")||(route==TrialComment&&(key=="season_id"||key=="level_id"||key=="cursor_id"))||(route==VsProcessResourceV2&&(key=="season_id"||key=="process_ids"))||(route==TrialList&&(key=="season_id"||key=="trial_id"))||(route==TrialProcessResource&&(key=="season_id"||key=="process_id"))||(route==AdventureInfo&&key=="chapter_ids")||(( route==WorldBossLeaderboard||route==WorldBossLeaderboardGuild)&&(key=="season_id"||key=="id"||key=="period_id"))||(route==StageInfo&&(key=="sid"||key=="aid"||key=="game_mode"))||(route==LeaderboardRules&&key=="id")||(route==Season&&(key=="season_id"||key=="need_description"))||(route==RoleCollection&&(key=="season_id"||key=="collection_id"))||(route==KeepsakeTasks&&key=="id")||((route==ActivityTasks||route==ActivityRewards)&&(key=="season_id"||key=="activity_id"||key=="type"))||(route==FriendList&&key=="vtag")||(route==FriendSearch&&key=="query")||(route==GuildSearch&&key=="query")||(route==GuildDetail&&(key=="guild_id"||key=="vtag"))||(route==RoomConfig&&key=="room_id");

        // OBSERVED (user LogReport.txt 2026-10-30, two captures): POST /beatmusic/result/report body.
        // Field order, names and the decors/extra_blood constants below are byte-for-byte the captured body.
        // The report client_id is a dashed UUID generated once per song completion; result/reward reuses it.
        public static string ReportBody(RecoveredReportInput input)
        {
            if(input==null)throw new ArgumentNullException("input");
            if(string.IsNullOrEmpty(input.client_id)||input.client_id.Length!=36)throw new FormatException("Report client_id must be a dashed UUID");
            RequireToken(input.sid);RequireToken(input.aid);
            var sb=new StringBuilder(640);
            sb.Append('{');
            AppendString(sb,"client_id",input.client_id);
            AppendString(sb,"sid",input.sid);
            AppendString(sb,"aid",input.aid);
            AppendString(sb,"role",input.role);
            AppendInt(sb,"progress",input.progress);
            AppendInt(sb,"score",input.score);
            AppendInt(sb,"perfect",input.perfect);
            AppendInt(sb,"great",input.great);
            AppendInt(sb,"good",input.good);
            AppendInt(sb,"miss",input.miss);
            AppendBool(sb,"has_full_combo",input.has_full_combo);
            AppendInt(sb,"blood",input.blood);
            AppendInt(sb,"full_score",input.full_score);
            AppendInt(sb,"c_count",input.c_count);
            AppendString(sb,"game_mode",input.game_mode);
            AppendString(sb,"bf",input.bf);
            AppendString(sb,"arrow",input.arrow);
            AppendString(sb,"click_effect",input.click_effect);
            if(input.exbf_level.HasValue&&input.exbf_level.Value>=0)AppendInt(sb,"exbf_level",input.exbf_level.Value); // SingleplayerResultReporterBase.Init 0x2879830: only when SelectedEXLevel>=0
            AppendString(sb,"gf",input.gf);
            AppendString(sb,"actual_bf",input.actual_bf);
            AppendString(sb,"actual_gf",input.actual_gf);
            AppendString(sb,"revive",input.revive);
            sb.Append(",\"decors\":{}");   // OBSERVED constant in both captures.
            AppendStrings(sb,"rsids",input.rsids);
            sb.Append(',').Append(ExtraBloodBody(input.wealth));
            sb.Append('}');
            return sb.ToString();
        }
        // OBSERVED (user LogReport.txt owns +2/+5/+10; LogAll.txt owns none): extra_blood is rebuilt
        // from the paid entitlements the server recorded in Wealth.purchases. ab_extra_hp is always 0
        // (the A/B experiment flag); each permanent extra-health tier is emitted only when owned.
        public static string ExtraBloodBody(RecoveredWealthData wealth)
        {
            int owned2 = 0, owned5 = 0, owned10 = 0;
            if (wealth != null && wealth.purchases != null)
                foreach (var pair in wealth.purchases)
                    if (pair.Value > 0)
                    {
                        int tier = ExtraHealthTier(pair.Key);
                        if (tier == 2) owned2 = 2; else if (tier == 5) owned5 = 5; else if (tier == 10) owned10 = 10;
                    }
            var sb = new StringBuilder("\"extra_blood\":{\"ab_extra_hp\":0");
            if (owned2 > 0) sb.Append(",\"extra_hp2\":2");
            if (owned5 > 0) sb.Append(",\"extra_hp5\":5");
            if (owned10 > 0) sb.Append(",\"extra_hp10\":10");
            sb.Append('}');
            return sb.ToString();
        }
        private static int ExtraHealthTier(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            if (key.Contains("_10_extra_health_")) return 10;
            if (key.Contains("_5_extra_health_")) return 5;
            if (key.Contains("_2_extra_health_")) return 2;
            return 0;
        }
        // OBSERVED (user LogReport.txt 2026-10-30): POST /beatmusic/result/reward reuses the report client_id.
        public static string RewardBody(string clientId,string sid,string aid,int factorIndex)
        {
            if(string.IsNullOrEmpty(clientId)||clientId.Length!=36)throw new FormatException("Reward client_id must be the report client_id");
            RequireToken(sid);RequireToken(aid);
            var sb=new StringBuilder(160);
            sb.Append('{');
            AppendString(sb,"client_id",clientId);
            AppendString(sb,"sid",sid);
            AppendString(sb,"aid",aid);
            AppendInt(sb,"factor_index",factorIndex);
            sb.Append('}');
            return sb.ToString();
        }
        // OBSERVED (user LogShopown.txt 2026-10-31): POST /beatmusic/shop/goods/lottery body.
// {"client_id":"<32hex>","id":"<lottery id>","guess":1,"ptype":1}. client_id is a GuidN.
public sealed class RecoveredDiscountResult { public RecoveredShopDiscount discount; }
        public static string DiscountBody(string clientId)
        {
            if(string.IsNullOrEmpty(clientId)||clientId.Length!=32)throw new FormatException("Discount client_id must be a GuidN");
            return "{\"client_id\":\""+clientId+"\"}";
        }
        public static RecoveredShopDiscount ReadDiscountResult(string body)=>Data<RecoveredDiscountResult>(body).discount;
        // OwnRolesManager.PostBFPreviewStateAsync (0x2788328): POST /beatmusic/role/preview {"client_id":<Guid N>,"rid":..,"ex_level":N,"type":0 (BF) | 1 (battle BF)}. Sin captura de red real.
        public static string PreviewBody(string clientId,string rid,int exLevel,int type)
        {
            RequireToken(rid);
            return "{\"client_id\":\""+clientId+"\",\"rid\":\""+rid+"\",\"ex_level\":"+exLevel.ToString(System.Globalization.CultureInfo.InvariantCulture)+",\"type\":"+type.ToString(System.Globalization.CultureInfo.InvariantCulture)+"}";
        }
        public static string ArrangeBody(int state,string rid)
        {
            if(state<0||state>2)throw new FormatException("Arrange state must be 0, 1 or 2");
            RequireToken(rid);
            return "{\"action\":1,\"state\":"+state.ToString(System.Globalization.CultureInfo.InvariantCulture)+",\"ids\":[\""+rid+"\"]}";
        }
        public static string LotteryBody(string clientId,string id,int guess,int ptype)
        {
            if(string.IsNullOrEmpty(clientId)||clientId.Length!=32)throw new FormatException("Lottery client_id must be a GuidN");
            if(string.IsNullOrEmpty(id))throw new FormatException("Lottery id required");
            var sb=new StringBuilder(128);
            sb.Append('{');
            AppendString(sb,"client_id",clientId);
            AppendString(sb,"id",id);
            AppendInt(sb,"guess",guess);
            AppendInt(sb,"ptype",ptype);
            sb.Append('}');
            return sb.ToString();
        }
        public static RecoveredLotteryResultData ReadLotteryResult(string body)
        {
            var r=Data<RecoveredLotteryResultData>(body);
            if(r!=null&&(r.rewards==null||r.rewards.Length==0)&&r.pid_rewards!=null&&r.pid_rewards.Length>0)
            { r.rewards=new RecoveredRewardModel[r.pid_rewards.Length]; r.pids=new string[r.pid_rewards.Length]; for(int i=0;i<r.pid_rewards.Length;i++){ r.rewards[i]=r.pid_rewards[i]!=null?r.pid_rewards[i].reward:null; r.pids[i]=r.pid_rewards[i]!=null?r.pid_rewards[i].pid:null; } }
            return r;
        }
        // OBSERVED (user LogAll.txt 2026-10-31): POST /beatmusic/task/period/reward body.
        // {"client_id":"<32hex>","tid":"<task id>","type":"1"|"2"}. type is a string, not an int.
        public static string TaskRewardBody(string clientId,string tid,string type)
        {
            if(string.IsNullOrEmpty(clientId)||clientId.Length!=32)throw new FormatException("Task reward client_id must be a GuidN");
            if(string.IsNullOrEmpty(tid))throw new FormatException("Task tid required");
            if(string.IsNullOrEmpty(type))throw new FormatException("Task type required");
            var sb=new StringBuilder(128);
            sb.Append('{');
            AppendString(sb,"client_id",clientId);
            AppendString(sb,"tid",tid);
            AppendString(sb,"type",type);
            sb.Append('}');
            return sb.ToString();
        }
        // Native BattlePassManager async 0x276F87C; GOT relocations resolved against ScriptString.
        public const string BattlePassReward="/beatmusic/task/battle/reward";
        // BattlePassManager.TryExchangeDiamondForNextLevel async (b__28_0_d): {client_id GuidN, bid, cost=DiamondForNextRank, point=battlePassData.Point}; data {cost,point}.
        public const string BattlePassExchange="/beatmusic/task/battle/exchange";
        public static string BattlePassExchangeBody(string clientId,string bid,int cost,int point)
        {
            if(!Guid.TryParseExact(clientId,"N",out _))throw new FormatException("BattlePass client_id must be GuidN");
            var sb=new StringBuilder(160);sb.Append('{');
            AppendString(sb,"client_id",clientId);AppendString(sb,"bid",bid??"");AppendInt(sb,"cost",cost);AppendInt(sb,"point",point);
            sb.Append('}');return sb.ToString();
        }
        public static RecoveredBattlePassExchangeData ReadBattlePassExchange(string body)=>Data<RecoveredBattlePassExchangeData>(body);
        public static string BattlePassRewardBody(string clientId,string bid,string tid,int receiveType)
        {
            if(!Guid.TryParseExact(clientId,"N",out _))throw new FormatException("BattlePass client_id must be GuidN");
            if(string.IsNullOrWhiteSpace(bid)||string.IsNullOrWhiteSpace(tid))throw new FormatException("BattlePass bid/tid required");
            if(receiveType!=0&&receiveType!=1)throw new ArgumentOutOfRangeException(nameof(receiveType));
            var sb=new StringBuilder(160);sb.Append('{');
            AppendString(sb,"client_id",clientId);AppendString(sb,"bid",bid);AppendString(sb,"tid",tid);AppendInt(sb,"type",receiveType);
            sb.Append('}');return sb.ToString();
        }
        // Native GetRankRewarded MoveNext (RVA 0x28D0A1C): POST JSON client_id/id.
        // Serialization only: no write-route authorization or live competition claim.
        public const string LeaderboardPrize="/beatmusic/leaderboard/challenge/prize";
        // FriendManager (Ghidra): list/search/pending = SimpleGetRequestAsync (query vtag / query); apply/process/remove = SimplePostRequestAsync (solo por clic del usuario).
        // Sala privada (OnlineVSGameManager._TryPost{Create,Join,Exit}GameRoomRequest): create {client_id,season_id[,guild_id]}; join {client_id,season_id,room_id}; quit {client_id,room_id,is_invite}.
        public const string RoomConfig="/beatmusic/battle/room/config",RoomCreate="/beatmusic/battle/room/create",RoomJoin="/beatmusic/battle/room/join",RoomQuit="/beatmusic/battle/room/quit";
        public const string FriendList="/beatmusic/friend/list",FriendSearch="/beatmusic/friend/search",FriendPending="/beatmusic/friend/pending",FriendApply="/beatmusic/friend/apply",FriendProcess="/beatmusic/friend/process",FriendRemove="/beatmusic/friend/remove";
        public static RecoveredFriendListData ReadFriendList(string body){var e=TryRead<RecoveredReadEnvelope<RecoveredFriendListData>>(body);if(e==null||e.data==null)throw new FormatException("friend/list sin data");return e.data;}
        public static RecoveredFriendRequest[] ReadFriendRequests(string body){var e=TryRead<RecoveredReadEnvelope<RecoveredFriendItems>>(body);if(e==null)throw new FormatException("friend sin data");return e.data!=null&&e.data.items!=null?e.data.items:new RecoveredFriendRequest[0];} // observado: data={items:[FriendRequestModel]}
        // FriendManager.RequestFriendApply: {client_id,player_id,refer,extra{...},immediate}; process: {client_id,player_ids,reply(1 aceptar,2 rechazar)}; remove: {client_id,player_id}.
        public static string FriendApplyBody(string clientId,string playerId,int refer,RecoveredFriendExtra extra,bool immediate=false){return "{\"client_id\":\""+clientId+"\",\"player_id\":\""+Esc(playerId)+"\",\"refer\":"+refer+",\"extra\":{\"app_location\":"+(extra!=null?extra.app_location:0)+",\"game_location\":"+(extra!=null?extra.game_location:0)+",\"room_id\":\""+Esc(extra!=null?extra.room_id:"")+"\",\"battle_id\":"+(extra!=null?extra.battle_id:0)+"},\"immediate\":"+(immediate?"true":"false")+"}";}
        // FeedbackHelper._PostFeedbackRequest_d__0 (0x2C897E8): SimplePostRequestAsync("/common/feedback", {client_id (Guid), content, email (solo si no es blanco)}); solo por clic del usuario.
        public const string Feedback="/common/feedback";
        public static string FeedbackBody(string clientId,string content,string email){return "{\"client_id\":\""+clientId+"\",\"content\":\""+Esc(content).Replace("\r","\\r").Replace("\n","\\n").Replace("\t","\\t")+"\""+(string.IsNullOrWhiteSpace(email)?"":",\"email\":\""+Esc(email)+"\"")+"}";}
        public static string FriendProcessBody(string clientId,string[] playerIds,int reply){var ids=new System.Text.StringBuilder();for(int i=0;i<playerIds.Length;i++){if(i>0)ids.Append(',');ids.Append('"').Append(Esc(playerIds[i])).Append('"');}return "{\"client_id\":\""+clientId+"\",\"player_ids\":["+ids+"],\"reply\":"+reply+"}";}
        public static string FriendRemoveBody(string clientId,string playerId){return "{\"client_id\":\""+clientId+"\",\"player_id\":\""+Esc(playerId)+"\"}";}
        private static string Esc(string v){return (v??"").Replace("\\","\\\\").Replace("\"","\\\"");}
        public static string LeaderboardPrizeBody(string clientId,string id)
        {
            if(!Guid.TryParseExact(clientId,"N",out _))throw new FormatException("Leaderboard client_id must be GuidN");
            if(string.IsNullOrWhiteSpace(id))throw new FormatException("Leaderboard prize id required");
            var sb=new StringBuilder(100);sb.Append('{');
            AppendString(sb,"client_id",clientId);AppendString(sb,"id",id);sb.Append('}');return sb.ToString();
        }
        public static RecoveredTaskRewardResultData ReadTaskRewardResult(string body)
        {
            var value=Data<RecoveredTaskRewardResultData>(body);
            if(value.rewards==null)throw new FormatException("Task reward response missing rewards");
            foreach(var reward in value.rewards)
                if(reward==null||reward.type<=0||reward.quantity<0)throw new FormatException("Invalid task reward");
            return value;
        }
        public static RecoveredTaskRewardResultData ReadBattlePassRewardResult(string body)
        {
            try{var many=Data<RecoveredTaskRewardResultData>(body);if(many!=null&&many.rewards!=null&&many.rewards.Length>0)return many;}catch(FormatException){} // variante {rewards:[...]} como /task/reward
            // Respuesta real (Player.log 4-dic): {"status":1,"data":{"reward":{"type":1,"quantity":100}}}
            var wrapped=Data<RecoveredBattlePassRewardData>(body);
            var reward=wrapped.reward;
            if(reward==null||reward.type<=0)reward=Data<RecoveredTaskReward>(body); // forma plana {type,quantity} (fixtures antiguos)
            if(reward==null||reward.type<=0||reward.quantity<0)throw new FormatException("Invalid battle pass reward");
            return new RecoveredTaskRewardResultData{rewards=new[]{reward}};
        }
        public static RecoveredBattlePassData ReadBattlePass(string body)
        {
            var pass=Data<RecoveredBattlePassData>(body);
            if(string.IsNullOrWhiteSpace(pass.bid)||pass.level_tasks==null||pass.point<0||pass.point_by_diamond<0)
                throw new FormatException("Battle pass fields missing or invalid");
            return pass;
        }
        // OBSERVED (user LogReport.txt 2026-10-30): POST /beatmusic/shop/goods/purchase body.
        // {"client_id":"<32hex>","type":2,"id":"<rid>","rids":["<rid>"],"diamond":7800}.
        // client_id is a GuidN here, unlike the dashed UUID of result/report and result/reward.
        public static string PurchaseBody(string clientId,int type,string id,string[] rids,int diamond)
        {
            if(string.IsNullOrEmpty(clientId)||clientId.Length!=32)throw new FormatException("Purchase client_id must be a GuidN");
            var sb=new StringBuilder(160);
            sb.Append('{');
            AppendString(sb,"client_id",clientId);
            AppendInt(sb,"type",type);
            AppendString(sb,"id",id);
            AppendStrings(sb,"rids",rids);
            AppendInt(sb,"diamond",diamond);
            sb.Append('}');
            return sb.ToString();
        }
        // OBSERVED write/read envelopes. result/report and result/reward are the only confirmed write routes.
        public static RecoveredReportResultData ReadReportResult(string body)
        {
            var value=Data<RecoveredReportResultData>(body);
            if(!value.gain_diamond.HasValue||value.gain_diamond.Value<0)throw new FormatException("Report missing gain_diamond");
            if(value.multiple_factors!=null)
            {
                if(value.multiple_factors.Length!=7)throw new FormatException("Report requires seven factors");
                foreach(var factor in value.multiple_factors)if(float.IsNaN(factor)||float.IsInfinity(factor)||factor<=0)throw new FormatException("Invalid reward factor");
            }
            return value;
        }
        public static RecoveredRewardResultData ReadRewardResult(string body)
        {
            var value=Data<RecoveredRewardResultData>(body);
            if(!value.gain_diamond.HasValue||value.gain_diamond.Value<0)throw new FormatException("Reward missing gain_diamond");
            return value;
        }
        public static RecoveredPurchaseResultData ReadPurchaseResult(string body)=>Data<RecoveredPurchaseResultData>(body);
        public static RecoveredShopPayload ReadShopPayload(string body){var payload=Data<RecoveredShopPayload>(body);RecoveredPidWins.Attach(payload,body);return payload;}
        // OBSERVED client_id formats differ per route: dashed UUID for result/report and result/reward,
        // GuidN for favorite/add, role/config and shop/goods/purchase.
        public static string NewReportClientId()=>Guid.NewGuid().ToString();
        public static string NewClientId()=>Guid.NewGuid().ToString("N");
        private static void RequireToken(string value)
        {
            if(string.IsNullOrEmpty(value))throw new FormatException("Missing token");
            foreach(char c in value)if(!char.IsLetterOrDigit(c)&&c!='_'&&c!='-')throw new FormatException("Unexpected token encoding");
        }
        private static void AppendString(StringBuilder sb,string key,string value)
        {
            if(sb.Length>0&&sb[sb.Length-1]!='{')sb.Append(',');
            sb.Append('"').Append(Escape(key)).Append("\":\"").Append(Escape(value??string.Empty)).Append('"');
        }
        private static void AppendInt(StringBuilder sb,string key,int value)
        {
            if(sb.Length>0&&sb[sb.Length-1]!='{')sb.Append(',');
            sb.Append('"').Append(Escape(key)).Append("\":").Append(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        private static void AppendBool(StringBuilder sb,string key,bool value)
        {
            if(sb.Length>0&&sb[sb.Length-1]!='{')sb.Append(',');
            sb.Append('"').Append(Escape(key)).Append("\":").Append(value?"true":"false");
        }
        private static void AppendStrings(StringBuilder sb,string key,IEnumerable<string> values)
        {
            if(sb.Length>0&&sb[sb.Length-1]!='{')sb.Append(',');
            sb.Append('"').Append(Escape(key)).Append("\":[");
            bool first=true;
            if(values!=null)foreach(var v in values){if(!first)sb.Append(',');first=false;sb.Append('"').Append(Escape(v)).Append('"');}
            sb.Append(']');
        }
        private static string Escape(string value)
        {
            if(string.IsNullOrEmpty(value))return string.Empty;
            var sb=new StringBuilder(value.Length+8);
            foreach(char c in value)
            {
                switch(c)
                {
                    case '"':sb.Append("\\\"");break;
                    case '\\':sb.Append("\\\\");break;
                    case '\n':sb.Append("\n");break;
                    case '\r':sb.Append("\r");break;
                    case '\t':sb.Append("\t");break;
                    case '\b':sb.Append("\b");break;
                    case '\f':sb.Append("\f");break;
                    default:
                        if(c<0x20)sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
        public static T Data<T>(string body) where T:class
        {
            var envelope=SongCatalog.Read<RecoveredReadEnvelope<T>>(body);
            if(envelope==null||envelope.status!=1||envelope.err_code.GetValueOrDefault()!=0||envelope.data==null)throw new FormatException("Read envelope rejected");
            return envelope.data;
        }
        public static RecoveredProfilePayload ReadProfile(string body,string ownAuid)
        {
            var payload=Data<RecoveredProfilePayload>(body);var user=payload.user;
            if(string.IsNullOrEmpty(ownAuid)||user==null||user.auid!=ownAuid||(payload.change_name_price.HasValue&&payload.change_name_price.Value<0))
                throw new FormatException("Profile does not match the current installation");
            foreach(var role in new[]{user.bf,user.gf,user.revive})if(role!=null&&string.IsNullOrEmpty(role.rid))throw new FormatException("Incomplete role descriptor");
            return payload;
        }
        public static RecoveredWealthData ReadWealth(string body)
        {
            var value=Data<RecoveredWealthPayload>(body);
            if(!value.diamond.HasValue||value.diamond.Value<0||value.bf_draw_ticket<0||value.challenge_prize<0)
                throw new FormatException("Incomplete/invalid wealth");
            return new RecoveredWealthData{diamond=value.diamond.Value,bf_draw_ticket=value.bf_draw_ticket,challenge_prize=value.challenge_prize,vip=value.vip,expiration=value.expiration,pass_expiration=value.pass_expiration,purchases=value.purchases};
        }
        private static T TryRead<T>(string body) where T:class
        {
            try{return SongCatalog.Read<T>(body);}catch(FormatException){return null;}
        }
        // Observed: /beatmusic/favorite/list answers CollectionFavListRespModel{items:[StageModel]}.
        public static string[] ReadFavoriteList(string body)
        {
            var envelope=TryRead<RecoveredReadEnvelope<RecoveredFavoritePayload>>(body);
            var items=envelope!=null&&envelope.data!=null&&envelope.data.items!=null
                ?envelope.data.items
                :TryRead<RecoveredFavoritePayload>(body)?.items;
            if(items==null)throw new FormatException("Favorite list has no items");
            var sids=new List<string>();
            foreach(var item in items)
            {
                if(item?.stage==null||string.IsNullOrEmpty(item.stage.sid))throw new FormatException("Favorite item without SID");
                sids.Add(item.stage.sid);
            }
            return sids.ToArray();
        }
        // Observed: /beatmusic/favorite/add and /delete answer CollectionChangeFavStatusRespModel{sids}.
        public static string[] ReadFavoriteChange(string body)
        {
            var envelope=TryRead<RecoveredReadEnvelope<RecoveredFavoriteChangePayload>>(body);
            var sids=envelope!=null&&envelope.data!=null&&envelope.data.sids!=null
                ?envelope.data.sids
                :TryRead<RecoveredFavoriteChangePayload>(body)?.sids;
            if(sids==null)throw new FormatException("Favorite change has no sids");
            foreach(var sid in sids)if(string.IsNullOrEmpty(sid))throw new FormatException("Favorite change contains an empty SID");
            return sids;
        }
        // Observed leaderboard list. Only screen_name/rank/score are kept; other players' auid is dropped.
        public static RecoveredLeaderboardPayload ReadLeaderboard(string body)
        {
            var envelope=TryRead<RecoveredReadEnvelope<RecoveredLeaderboardPayload>>(body);
            var payload=envelope!=null&&envelope.data!=null?envelope.data:TryRead<RecoveredLeaderboardPayload>(body);
            if(payload==null||payload.items==null)throw new FormatException("Leaderboard has no items");
            return payload;
        }
        public static string ReadLeaderboardRules(string body)
        {
            var envelope=TryRead<RecoveredReadEnvelope<RecoveredLeaderboardRules>>(body);
            var payload=envelope!=null&&envelope.data!=null?envelope.data:TryRead<RecoveredLeaderboardRules>(body);
            if(payload==null||string.IsNullOrEmpty(payload.content))throw new FormatException("Leaderboard rules missing");
            return payload.content;
        }
        // GET /beatmusic/task/signin, observed in the supplied local response. Read-only until
        // /task/signin/reward request and response contracts are verified.
        public static RecoveredSignInTask[] ReadLegacySignInTasks(string body)
        {
            var payload=Data<RecoveredSignInPayload>(body);
            if(payload.tasks==null)throw new FormatException("Sign-in tasks missing");
            return payload.tasks;
        }
        public static RecoveredTaskPeriodList ReadTaskPeriodList(string body)
        {
            var period=Data<RecoveredTaskPeriodList>(body);
            if(period.signin==null||period.signin.tasks==null||period.daily==null||period.weekly==null)
                throw new FormatException("Periodic task sections missing");
            return period;
        }
        public static RecoveredTaskPeriodItem[] ReadSignInTasks(string body)
        {
            var period=ReadTaskPeriodList(body);
            return period.signin.tasks;
        }
        public static SongMetadata ReadStageFree(string body)
        {
            var envelope=TryRead<RecoveredReadEnvelope<RecoveredFreeStagePayload>>(body);
            var payload=envelope!=null&&envelope.data!=null?envelope.data:TryRead<RecoveredFreeStagePayload>(body);
            if(payload?.stage==null||string.IsNullOrEmpty(payload.stage.sid))throw new FormatException("Free stage missing");
            return payload.stage;
        }
        // OBSERVED (user LogF.txt 2026-10-30): POST /beatmusic/favorite/{add,delete} sends
        // {"client_id":"<32hex>","sids":["<sid>"]}; the server answers {"status":1,"data":{"sids":[...]}}.
        // client_id is a per-operation GuidN, as proven by RecoveredBfOperation.ClientId.
        public static string FavoriteBody(string sid)
        {
            if(string.IsNullOrEmpty(sid)||sid.Length>128)throw new ArgumentException("Favorite SID required");
            foreach(char c in sid)if(!char.IsLetterOrDigit(c)&&c!='_'&&c!='-')throw new ArgumentException("Unexpected SID encoding");
            return "{\"client_id\":\""+Guid.NewGuid().ToString("N")+"\",\"sids\":[\""+sid+"\"]}";
        }
        public static SongItem ReadStageInfo(string body,string sid,string aid)
        {
            if(string.IsNullOrWhiteSpace(sid))throw new ArgumentException("Selected SID required");
            var item=Data<SongItem>(body);
            if(item.stage==null||item.stage.sid!=sid||(item.stage.aid??"")!=(aid??""))throw new FormatException("stage/info does not match the selected SID/AID");
            foreach(var location in new[]{item.stage.beatmap,item.stage.beatmap_data,item.stage.game_config?.asset})
                if(location!=null&&!ValidRemoteFile(location))throw new FormatException("Invalid remote content descriptor");
            return item;
        }
        public static bool ValidRemoteFile(RemoteSongFile file)
        {
            // The original descriptors include HTTP CDN locations. Preserve their URL and require
            // the exact host and transport MD5; this is not authentication or a substitute for TLS.
            Uri uri;if(file==null||!Uri.TryCreate(file.url,UriKind.Absolute,out uri)||(uri.Scheme!="https"&&uri.Scheme!="http")||!string.IsNullOrEmpty(uri.UserInfo)||!uri.IsDefaultPort||uri.Host!="cdn.makeawesomeapps.com"||file.md5==null||file.md5.Length!=32)return false;
            foreach(char c in file.md5)if(!Uri.IsHexDigit(c))return false;return true;
        }
    }

    // Cache policy belongs to the Windows adapter: no invented native TTL, no stale success on network failure.
    // The ETag is used only with an intact body validated for this route and the current own identity.
    public sealed class RecoveredReadCache
    {
        public sealed class Tag { public string etag,bodySha256,ownerSha256; }
        public sealed class Entry { public string Body,Etag; }
        private readonly string directory;
        public RecoveredReadCache(string directory){this.directory=directory??throw new ArgumentNullException(nameof(directory));}
        private static string Hash(string text){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();}
        private string Stem(string route)=>route==RecoveredReadContracts.Catalog?"nnwc_stages":Hash(route);
        private static void Replace(string path,string text)
        {File.WriteAllText(path+".tmp",text,new UTF8Encoding(false));if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);}
        public Entry Load(string route,string ownIdentity,Action<string> validate)
        {
            if(string.IsNullOrEmpty(ownIdentity))return null;
            var path=Path.Combine(directory,Stem(route));
            if(!File.Exists(path+".json")||!File.Exists(path+"-tag.json"))return null;
            try
            {
                if(new FileInfo(path+".json").Length>16*1024*1024||new FileInfo(path+"-tag.json").Length>16384)return null;
                var body=File.ReadAllText(path+".json");var tag=SongCatalog.Read<Tag>(File.ReadAllText(path+"-tag.json"));
                if(tag==null||tag.ownerSha256!=Hash(ownIdentity)||tag.bodySha256!=Hash(body))return null;
                validate(body);return new Entry{Body=body,Etag=tag.etag};
            }
            catch(FormatException){return null;}catch(ArgumentException){return null;}
            // IO/permission failures are reported by the caller; they are not parser errors.
        }
        public void Store(string route,string ownIdentity,string body,string etag,Action<string> validate)
        {
            if(string.IsNullOrEmpty(ownIdentity))throw new ArgumentException("Own identity required for cache");
            validate(body);Directory.CreateDirectory(directory);var path=Path.Combine(directory,Stem(route));
            Replace(path+".json",body);
            var tag=new Tag{etag=etag,bodySha256=Hash(body),ownerSha256=Hash(ownIdentity)};
            using(var stream=new MemoryStream())
            {new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(Tag)).WriteObject(stream,tag);Replace(path+"-tag.json",Encoding.UTF8.GetString(stream.ToArray()));}
        }
    }
}
