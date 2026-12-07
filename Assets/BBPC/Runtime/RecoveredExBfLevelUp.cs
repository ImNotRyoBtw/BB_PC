using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // EXBFLevelUpDialog (Assets/Dialog/EXBFLevelUpDialog.prefab, bundle lightdialog6 -> pack UiPacks/cb204098...). Se muestra tras el sorteo por cada recompensa con
    // RewardModel.UnlockedEXLevel > 1 (LotteryPresenter._ShowEXBFUpgrades b__19_1: 1 < unlocked_ex_level), en orden, esperando a que se cierre cada una.
    // Refresh(reward) (0x28C3640): newLv = unlocked_ex_level, oldLv = newLv-1; oldCover/newCover = BFCoverComponent.UpdateRole(referencedSize) del rol en esos niveles (TryConstructRoleModelForEXLevel, si falla el rol base).
    // Flujo: UpgradeButton -> upgradeBegin (el boton se oculta); con ambas portadas cargadas se activa el Animator y tras Delay(2000) aparece el boton de cierre.
    // Los clips del pack (anim.json) los reproduce RecoveredUiClipPlayer. Difiere: los EXBFRarityIconMotion (levelMotionPrefabs en AnimContainer) no estan portados.
    public static class RecoveredExBfLevelUp
    {
        public static bool NeedsDialog(RecoveredRewardModel r) { return r != null && r.role != null && r.unlocked_ex_level.HasValue && r.unlocked_ex_level.Value > 1; }

        public static IEnumerator ShowAll(RecoveredFrontend fe, Transform parent, RecoveredRewardModel[] rewards)
        {
            if (rewards == null) yield break;
            foreach (var r in rewards)
            {
                if (!NeedsDialog(r)) continue;
                bool closed = false;
                try { Build(fe, parent, r, () => closed = true); }
                catch (Exception e) { Debug.LogWarning("[BBPC.ExBf] LevelUp: " + e.Message); continue; }
                while (!closed) yield return null;
            }
        }

        private static void Build(RecoveredFrontend fe, Transform parent, RecoveredRewardModel reward, Action onClose)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = "cb2040981c85178dc96946922f1607f7" });
            var scene = pack != null ? Array.Find(pack.scenes, s => s.name == "EXBFLevelUpDialog") : null;
            if (scene == null) throw new InvalidOperationException("escena EXBFLevelUpDialog ausente: " + RecoveredUiPacks.LastError);
            var rs = Resources.Load<TextAsset>("RecoveredSkins606/skins"); var rarity = rs != null ? JsonUtility.FromJson<RecoveredUiData>(rs.text) : pack;
            var covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            int newLv = reward.unlocked_ex_level.Value, oldLv = newLv - 1;
            var oldRole = RecoveredExBf.TryConstruct(reward.role, oldLv) ?? reward.role; var newRole = RecoveredExBf.TryConstruct(reward.role, newLv) ?? reward.role;
            var t = RecoveredUiBuilder.Build(pack, scene, parent, fe.PortraitCamera);
            var root = t.Root; root.transform.SetAsLastSibling();
            var dlg = t.Find("EXBFLevelUpDialog") ?? root; dlg.SetActive(true);
            if (dlg != root) dlg.transform.SetParent(root.transform, false);
            var cv = dlg.GetComponent<Canvas>() ?? dlg.AddComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 1000; /* por encima de la barra superior/inferior de la tienda */ if (dlg.GetComponent<GraphicRaycaster>() == null) dlg.AddComponent<GraphicRaycaster>();
            var rt = (RectTransform)dlg.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one; rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, 0);
            var hrt = root.transform as RectTransform; if (hrt != null) { hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one; hrt.offsetMin = hrt.offsetMax = Vector2.zero; hrt.localScale = Vector3.one; }
            // Animators del prefab (anim.json): Lighting / TransposeEff / OverlayEff arrancan solos; el del dialogo raiz ("BF", 2,4 s: pulso de BFCover_new, cambio de BFIcon old->new a 1,2 s, TransposeEff y OverlayEff) solo al pulsar Upgrade (PlayAnimWhenFinish: animator.enabled = true).
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory("cb2040981c85178dc96946922f1607f7")); UcAnimator rootAnim = null; GameObject rootGo = null;
            if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (!t.Objects.TryGetValue(a.owner, out go) || go == null) continue; if (go.name == "EXBFLevelUpDialog") { rootAnim = a; rootGo = go; } else RecoveredUiClipPlayer.Attach(go, anim, a, pack); }
            var cOld = t.Find("BFCover_old"); var cNew = t.Find("BFCover_new");
            Bind(cOld, oldRole, rarity, covers); Bind(cNew, newRole, rarity, covers);
            if (cNew != null) cNew.SetActive(false);
            var up = t.Find("UpgradeButton"); var get = t.Find("GetButton");
            if (get != null) get.SetActive(false);
            Action close = () => { if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } onClose(); };
            if (up != null && up.TryGetComponent<Button>(out var ub))
            {
                ub.interactable = true; ub.transition = Selectable.Transition.None; ub.onClick.RemoveAllListeners();
                ub.onClick.AddListener(() =>
                {
                    up.SetActive(false); if (cNew != null) cNew.SetActive(true);
                    if (rootAnim != null && rootGo != null) RecoveredUiClipPlayer.Attach(rootGo, anim, rootAnim, pack); else { if (cOld != null) cOld.SetActive(false); }
                    fe.StartCoroutine(Later(2f, () => { if (get != null) get.SetActive(true); })); // Delay(2000) y aparece el boton de cierre
                });
            }
            if (get != null && get.TryGetComponent<Button>(out var gb)) { gb.interactable = true; gb.transition = Selectable.Transition.None; gb.onClick.RemoveAllListeners(); gb.onClick.AddListener(() => close()); }
            Debug.Log("[BBPC.ExBf] LevelUp " + reward.role.rid + " " + oldLv + " -> " + newLv);
        }

        private static IEnumerator Later(float s, Action a) { yield return new WaitForSecondsRealtime(s); a(); }

        private static void Bind(GameObject cover, RecoveredServerRole role, RecoveredUiData rarity, RecoveredCoverCache covers)
        {
            if (cover == null || role == null) return;
            var ri = cover.transform.Find("RarityIcon"); var icon = cover.transform.Find("BFIcon");
            RecoveredRarity.Apply(rarity, cover.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, role);
            if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && role.icon != null) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, role.icon, raw, new Vector2(400f, 400f)); }
        }
    }
}
