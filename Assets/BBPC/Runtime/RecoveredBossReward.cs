using System;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // BossRewardDialog (Ghidra _global/BossRewardDialog.c; pack 0e4fa091..., bundle lightdialog26). Original: BosssfightModeInfoPresenter.GetRewardIfNeed -> GetReward(CollectionModel) -> BossFightManager.GetReward
    // (POST battle/bossfight/reward) -> RewardHelper.DealRewards -> DialogTool.TryShowBossRewardDialog -> Refresh(rewards[0], role): RefreshRole (BossCover/BossNameText) + RefreshUI (RewardDisplay: BFCover / NameBox / KeepStar / StarBooster...). GetButton cierra.
    // El port aun no tiene la pantalla de modo BossFight con la coleccion semanal ni hay respuesta grabada de bossfight/reward: el dialogo solo se muestra desde el driver (paso bossrewardsim, Dev, con un jefe de la respuesta grabada bossfight/info).
    public static class RecoveredBossReward
    {
        public const string PackMd5 = "0e4fa09100450664cc201050002a52c6";
        public static GameObject Show(RecoveredFrontend fe, RecoveredServerRole boss, RecoveredTaskReward reward, Action closed = null)
        {
            var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 }); if (data == null) { Debug.LogWarning("[BBPC.BossReward] " + RecoveredUiPacks.LastError); return null; }
            var sc = Array.Find(data.scenes, x => x.name == "BossRewardDialog"); if (sc == null) return null;
            var h = new GameObject("BBPC.BossReward", typeof(RectTransform), typeof(Canvas), typeof(RecoveredCanvasScaler), typeof(GraphicRaycaster)); h.transform.SetParent(fe.transform, false);
            var hc = h.GetComponent<Canvas>(); hc.renderMode = RenderMode.ScreenSpaceCamera; hc.worldCamera = fe.PortraitCamera; hc.planeDistance = 100; hc.overrideSorting = true; hc.sortingOrder = 1500;
            var hs = h.GetComponent<RecoveredCanvasScaler>(); hs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; hs.referenceResolution = new Vector2(828, 1792); hs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; hs.matchWidthOrHeight = 1f;
            var tree = RecoveredUiBuilder.Build(data, sc, h.transform, fe.PortraitCamera); tree.Root.SetActive(true);
            var root = tree.Find("BossRewardDialog"); // objeto authored sin RectTransform y con escala 0 (como el resto de dialogos de bundle)
            if (root != null) { if (root.transform as RectTransform == null) root.AddComponent<RectTransform>(); var r = (RectTransform)root.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0); }
            var rs = Resources.Load<TextAsset>("RecoveredSkins606/skins"); var rarity = rs != null ? JsonUtility.FromJson<RecoveredUiData>(rs.text) : null;
            var covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            // RefreshRole: BossCover (BFCoverComponent) con la ilustracion del jefe + BossNameText
            var boss0 = tree.Find("Boss"); var bn = tree.Find("BossNameText"); if (bn != null && bn.TryGetComponent<Text>(out var bnt)) bnt.text = boss != null ? (boss.title ?? "") : "";
            if (boss0 != null && boss != null)
            {
                var bc = boss0.transform.Find("BossCover"); var bi = bc != null ? bc.Find("BFIcon") : null;
                if (bi != null && bi.TryGetComponent<RawImage>(out var braw) && boss.icon != null) { bi.gameObject.SetActive(true); RecoveredVisibleBind.Defer(bi.gameObject, covers, boss.icon, braw); }
            }
            // RefreshUI: RewardDisplay (vista por tipo). Se oculta lo que no corresponde.
            var rw = tree.Find("Reward"); string title = "";
            if (rw != null && reward != null)
            {
                foreach (var n in new[] { "NameBoxComponent", "BFCover", "DecorCover", "KeepStar", "StarBooster", "IconImage" }) { var c = Deep(rw.transform, n); if (c != null) c.gameObject.SetActive(false); }
                if ((reward.type == 2 || reward.type == 7 || reward.type == 10) && reward.role != null)
                {
                    title = reward.role.title ?? ""; var cv = Deep(rw.transform, "BFCover");
                    if (cv != null)
                    {
                        cv.gameObject.SetActive(true); var ri = cv.Find("RarityIcon");
                        if (rarity != null) RecoveredRarity.Apply(rarity, cv.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, reward.role);
                        var icon = cv.Find("BFIcon"); if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && reward.role.icon != null) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, reward.role.icon, raw); }
                    }
                }
                else if (reward.type == 3 && reward.name_box != null)
                {
                    title = reward.name_box.box_title ?? ""; var nb = Deep(rw.transform, "NameBoxComponent");
                    if (nb != null) { nb.gameObject.SetActive(true); foreach (var pth in new[] { "NameParent/NameText", "rankingText", "FriendOrEmoji", "GuildParent", "NameParent/GuildParent" }) { var q = nb.Find(pth); if (q != null) q.gameObject.SetActive(false); } (nb.gameObject.GetComponent<RecoveredCoverBinding>() ?? nb.gameObject.AddComponent<RecoveredCoverBinding>()).BindLocalSprite(covers, reward.name_box.fore_box, nb.GetComponent<Image>()); }
                }
                else if (reward.type == 4 || reward.type == 8)
                {
                    var st = Deep(rw.transform, reward.type == 4 ? "KeepStar" : "StarBooster"); if (st != null) { st.gameObject.SetActive(true); var cnt = st.Find("CountText"); if (cnt != null && cnt.TryGetComponent<Text>(out var ct)) ct.text = "x" + reward.quantity; }
                }
                else { var di = Deep(rw.transform, "IconImage"); if (di != null) di.gameObject.SetActive(true); }
            }
            var rn = tree.Find("RewardNameText"); if (rn != null && rn.TryGetComponent<Text>(out var rnt)) rnt.text = title;
            var get = tree.Find("GetButton"); if (get != null && get.TryGetComponent<Button>(out var gb)) { gb.interactable = true; gb.transition = Selectable.Transition.None; gb.onClick.AddListener(() => { UnityEngine.Object.Destroy(h); if (closed != null) closed(); }); }
            Debug.Log("[BBPC.BossReward] dialogo abierto boss=" + (boss != null ? boss.rid : "-") + " reward type=" + (reward != null ? reward.type : -1));
            return h;
        }
        private static Transform Deep(Transform t, string n) { foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == n) return c; return null; }

        // Solo driver (Dev): jefe y recompensa tomados de la respuesta grabada bossfight/info (simulacion de la UI; la recompensa real viene de bossfight/reward, sin grabar).
        public class BossInfoEnv { public int status; public BossInfoData data; } public class BossInfoData { public BossFightD boss_fight; } public class BossFightD { public RecoveredServerRole[] bosses; }
        public static void ShowSim(RecoveredFrontend fe, string json)
        {
            var env = SongCatalog.Read<BossInfoEnv>(json); if (env == null || env.data == null || env.data.boss_fight == null || env.data.boss_fight.bosses == null || env.data.boss_fight.bosses.Length == 0) return;
            var b = env.data.boss_fight.bosses; Show(fe, b[0], new RecoveredTaskReward { type = 2, quantity = 1, role = b.Length > 1 ? b[1] : b[0] });
        }
    }
}
