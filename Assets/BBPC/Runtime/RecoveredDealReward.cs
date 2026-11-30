using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // RewardHelper.DealReward (VA 0x26B4EDC): aplica en local cada reward reclamado. 6/9 se suman pero no se muestran (TaskCenter, sin runtime en el port).
    // 7, 10, 11, 13-17: default del original (no suman nada).
    public static class RecoveredDealReward
    {
        public static void Apply(RecoveredServiceClient svc, IEnumerable<RecoveredTaskReward> rewards)
        {
            if (svc == null || rewards == null) return;
            var list = new List<RecoveredTaskReward>();
            foreach (var rw in rewards) if (rw != null) list.Add(rw);
            RecoveredVsPassState.DealRewards(svc.Season, list); // 4 StarShield, 8 StarBooster
            var acc = svc.Account;
            foreach (var rw in list)
            {
                switch ((RecoveredRewardType)rw.type)
                {
                    case RecoveredRewardType.Diamond: if (acc.Wealth != null) acc.Wealth.diamond += rw.quantity; break;
                    case RecoveredRewardType.BFDrawTicket: if (acc.Wealth != null) acc.Wealth.bf_draw_ticket += rw.quantity; break;
                    case RecoveredRewardType.Role: AddRole(acc, rw.role); break;
                    case RecoveredRewardType.Decor: AddDecor(acc, rw.decor); break;
                    case RecoveredRewardType.Border: break; // UserNameManager.LoadProfileModelFromServer: lo cubre Reconcile (no hay lista local de nameframes)
                }
            }
        }

        // Tras Apply: refresco real (wealth + roles/decors propios + perfil) para persistir y que Skins muestre lo nuevo sin reiniciar.
        public static IEnumerator Reconcile(RecoveredServiceClient svc)
        {
            yield return svc.RefreshWealth(WealthRefreshTrigger.Reward, v => { });
            yield return svc.RefreshOwnRoles(v => { });
        }

        // OwnRolesManager.AddRewardRole. RoleModel.RoleType: 0 Bf, 1 Revive, 2 Gf.
        private static void AddRole(RecoveredLocalAccountState acc, RecoveredServerRole role)
        {
            if (role == null || string.IsNullOrEmpty(role.rid)) return;
            var sr = acc.ServerRoles;
            switch (role.type)
            {
                case 0: acc.Roles.own_bfs = Add(acc.Roles.own_bfs, role.rid); if (sr != null) sr.bfs = Wrap(sr.bfs, role); break;
                case 1: acc.Roles.own_revives = Add(acc.Roles.own_revives, role.rid); if (sr != null) sr.revives = Wrap(sr.revives, role); break;
                case 2: acc.Roles.own_gfs = Add(acc.Roles.own_gfs, role.rid); if (sr != null) sr.gfs = Wrap(sr.gfs, role); break;
                default: return;
            }
            Debug.Log("[BBPC.Reward] DealReward role " + role.rid + " type=" + role.type + " -> propio");
        }
        private static string[] Add(string[] a, string rid)
        {
            a = a ?? new string[0];
            if (System.Array.IndexOf(a, rid) >= 0) return a;
            var r = new string[a.Length + 1]; a.CopyTo(r, 0); r[a.Length] = rid; return r;
        }
        private static RecoveredCustomRole[] Wrap(RecoveredCustomRole[] a, RecoveredServerRole role)
        {
            a = a ?? new RecoveredCustomRole[0];
            foreach (var c in a)
                if (c != null && c.role != null && c.role.rid == role.rid)
                {
                    if (c.restriction == null) c.restriction = new SongRestriction();
                    c.restriction.unlock_status = true; return a;
                }
            var r = new RecoveredCustomRole[a.Length + 1]; a.CopyTo(r, 0);
            r[a.Length] = new RecoveredCustomRole { role = role, restriction = new SongRestriction { unlock_status = true } }; return r;
        }
        // case 5: OwnRolesManager + DecorInfo + HintTagHelper.AddNewDecor
        private static void AddDecor(RecoveredLocalAccountState acc, RecoveredServerDecor decor)
        {
            var sr = acc.ServerRoles; if (sr == null || decor == null || string.IsNullOrEmpty(decor.did)) return;
            var a = sr.decors ?? new RecoveredOwnedDecor[0];
            foreach (var d in a)
                if (d != null && d.decor != null && d.decor.did == decor.did) { if (d.restriction == null) d.restriction = new SongRestriction(); d.restriction.unlock_status = true; return; }
            var r = new RecoveredOwnedDecor[a.Length + 1]; a.CopyTo(r, 0);
            r[a.Length] = new RecoveredOwnedDecor { decor = decor, restriction = new SongRestriction { unlock_status = true } };
            sr.decors = r;
            Debug.Log("[BBPC.Reward] DealReward decor " + decor.did + " -> propio");
        }
    }
}
