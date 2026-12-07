using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace BBPC.UnityRuntime
{
    [Flags] public enum RecoveredProfileFlag : long
    {Default=0,BF=1,GF=2,Revive=4,BattleBFs=8,RoleDecor=16,RoomDecor=32,EntryEffect=64}

    // POST /beatmusic/role/config body.
    //
    // BF + empty-decor is DEMONSTRATED: two Android captures (LogF.txt) send
    // {"client_id":"<32hex>","mflag":1,"bf":{"rid":"bf_s28_bird","decors":{}}} and answer {"result":0}.
    //
    // GF (mflag 2) and Revive (mflag 4) are INFERRED, never captured:
    //   * the native MFlag enum (dump.cs TypeDefIndex 5205, NMNH.Game) defines exactly BF=1, GF=2,
    //     Revive=4, Battle_BFs=8, Role_Decor=16, Room_Decor=32, Entry_Effect=64, so the mflag values
    //     are the enum's own constants, not invented;
    //   * /beatmusic/role/own returns gfs and revives as the SAME CustomBfModel wrapper as bfs
    //     (RecoveredOwnRolesPayload.bfs/gfs/revives, each {role:RoleModel, restriction, arrange_state}),
    //     so the {"rid","decors":{}} shape is carried over from the BF capture.
    // No role/config body for GF/Revive was ever observed. LogReal606.txt contains zero role/config
    // POSTs (the test account owns no GF or Revive, so tab switching makes no request).
    public sealed class RecoveredBfOperation
    {
        public const string Route="/beatmusic/role/config";
        [DataContract] private sealed class EmptyDecor {}
        [DataContract] private sealed class Role
        {[DataMember(Order=0)] public string rid;[DataMember(Order=1)] public EmptyDecor decors=new EmptyDecor();[DataMember(Order=2,EmitDefaultValue=false)] public int? ex_level;} // RoleModel.ConvertBFToPostInfo: "ex_level" solo si el rol previsualizado es EX
        [DataContract] private sealed class Payload
        {
            [DataMember(Order=0)] public string client_id;
            [DataMember(Order=1)] public long mflag;
            [DataMember(Order=2,EmitDefaultValue=false)] public Role bf;
            [DataMember(Order=3,EmitDefaultValue=false)] public Role gf;
            [DataMember(Order=4,EmitDefaultValue=false)] public Role revive;
        }
        public sealed class ResultData {public int? result=null;}
        public string ClientId {get;}
        public RecoveredProfileFlag Flag {get;}
        public string Key {get;}        // "bf" | "gf" | "revive" — the JSON key under which the role sits
        public string Rid {get;}
        public string Json {get;}
        public RecoveredBfOperation(string rid):this(RecoveredProfileFlag.BF,rid){}
        public RecoveredBfOperation(RecoveredProfileFlag flag,string rid):this(flag,rid,null){}
        public RecoveredBfOperation(RecoveredProfileFlag flag,string rid,int? exLevel)
        {
            if(string.IsNullOrWhiteSpace(rid)||rid.Length>256)throw new ArgumentException("Role RID required");
            if(flag!=RecoveredProfileFlag.BF&&flag!=RecoveredProfileFlag.GF&&flag!=RecoveredProfileFlag.Revive)
                throw new NotSupportedException("Only BF, GF and Revive equip is reconstructed; decor and entry-effect flags need their own controller");
            Rid=rid;Flag=flag;Key=flag.ToString().ToLowerInvariant();
            ClientId=Guid.NewGuid().ToString("N");
            using(var stream=new MemoryStream())
            {
                var payload=new Payload{client_id=ClientId,mflag=(long)flag};
                var role=new Role{rid=rid,ex_level=flag==RecoveredProfileFlag.BF?exLevel:null};
                if(flag==RecoveredProfileFlag.BF)payload.bf=role;
                else if(flag==RecoveredProfileFlag.GF)payload.gf=role;
                else payload.revive=role;
                new DataContractJsonSerializer(typeof(Payload)).WriteObject(stream,payload);
                Json=Encoding.UTF8.GetString(stream.ToArray());
            }
        }
        public static bool Succeeded(string body)
        {
            var result=RecoveredReadContracts.Data<ResultData>(body);
            if(!result.result.HasValue)throw new FormatException("Missing PostHttpResult");
            return result.result.Value==0; // PostHttpResult.Succeed, not Boolean true or UpdateProfileResult.
        }
    }

    // POST /beatmusic/role/config for the VS team (UserProfileManager.UpdateVSBattleBFsAsync, Ghidra _d__24.c): body
    // {"client_id":"<32hex>","mflag":8,"battle_bfs":[<info>|null,<info>|null,<info>|null]} where <info> is
    // RoleModel.ConvertBFToPostInfo (RoleModel.c:896) = {"rid":..,"decors":{"<DecorLocation>":{"type":N,"did"|"rid":..}},"ex_level":N (only when set)}.
    // decors: one entry per location of the role's decor_info that has an equipped decor (RoleDecorModel type 1 -> did, 2 -> rid), so the save keeps them.
    // Never captured on the wire (the test account owns no decors, so its decors are {}).
    public sealed class RecoveredBattleTeamOperation
    {
        public string ClientId {get;}
        public string[] Rids {get;}
        public string Json {get;}
        // decorSources[i]: role object (profile battle_bfs entry or own role) whose decor_info carries the equipped decors of slot i; may be null.
        public RecoveredBattleTeamOperation(string[] rids,int?[] exLevels,RecoveredServerRole[] decorSources=null)
        {
            if(rids==null||rids.Length!=3)throw new ArgumentException("3 team slots required");
            Rids=(string[])rids.Clone();ClientId=Guid.NewGuid().ToString("N");
            var sb=new StringBuilder();sb.Append("{\"client_id\":\"").Append(ClientId).Append("\",\"mflag\":").Append((long)RecoveredProfileFlag.BattleBFs).Append(",\"battle_bfs\":[");
            for(int i=0;i<3;i++)
            {
                if(i>0)sb.Append(',');
                if(string.IsNullOrEmpty(rids[i])){sb.Append("null");continue;}
                if(rids[i].Length>256)throw new ArgumentException("Role RID too long");
                sb.Append("{\"rid\":").Append(Quote(rids[i])).Append(",\"decors\":{");
                var src=decorSources!=null&&i<decorSources.Length?decorSources[i]:null;bool first=true;
                if(src!=null&&src.decor_info!=null)foreach(var kv in src.decor_info)
                {
                    var d=kv.Value!=null?kv.Value.decor:null;if(d==null)continue;string id=d.type==1?(d.decor!=null?d.decor.did:null):d.type==2?(d.role!=null?d.role.rid:null):null;
                    if(string.IsNullOrEmpty(id))continue;
                    if(!first)sb.Append(',');first=false;
                    sb.Append(Quote(kv.Key)).Append(":{\"type\":").Append(d.type).Append(d.type==1?",\"did\":":",\"rid\":").Append(Quote(id)).Append('}');
                }
                sb.Append('}');
                if(exLevels!=null&&i<exLevels.Length&&exLevels[i].HasValue)sb.Append(",\"ex_level\":").Append(exLevels[i].Value);
                sb.Append('}');
            }
            sb.Append("]}");Json=sb.ToString();
        }
        private static string Quote(string v){return "\""+v.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";}
    }

    // POST /beatmusic/battle/reward for one rank reward (RankBar.RequestAllRankRewards -> RankHelper.GetRewardModels(seasonID, rank, level, null, RequireRewardType.Rank=0), Ghidra
    // RankHelper._GetRewardModels_d__8): body {client_id (Guid N), season_id, type, rank, level [, receive_id]}. Response data.rewards = List<RewardModel> (captura real con type 1 / receive_id del VS Pass).
    public sealed class RecoveredRankRewardOperation
    {
        public const string Route="/beatmusic/battle/reward";
        public string ClientId {get;}
        public string Json {get;}
        public RecoveredRankRewardOperation(int seasonId,int rank,int level)
        {
            ClientId=Guid.NewGuid().ToString("N");
            Json="{\"client_id\":\""+ClientId+"\",\"season_id\":"+seasonId+",\"type\":0,\"rank\":"+rank+",\"level\":"+level+"}";
        }
    }
}
