using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Pestana Keepsake de SeasonDialogWithKeepSake (SeasonDialogKeepsakeTab). StartLoadKeepsakeInfo (Ghidra 0x2A3CB14): GET /beatmusic/battle/keepsake/tasks?id=<keepsake_tasks_id>
    // -> TaskModel[][]; por cada cadena de tareas, MileStoneProgressModel(chain) (hito i: start = target anterior, end = target; progreso = finish de la ultima tarea). El filtro usa el hito
    // GetMileStoneIndexAtProgress(progress, mode 0: start < p <= end); la barra se refresca con el hito de mode 1 (start <= p < end); por defecto el ultimo.
    // KeepsakeRewardBar.Refresh (0x2A3E550): icono KeepsakeConfig[task.keepsake.id], "obtained" si status == 2, "{finish}/{target}", fillAmount finish/target, RewardDisplay.RefreshUI(rewards[0]).
    // El keepsake NO se reclama aqui: llega por el buzon (mailbox, como las recompensas de rango); este dialogo solo muestra progreso y estado.
    public sealed class RecoveredKeepsakeTab
    {
        public sealed class KeepJ { public string id; }
        public sealed class TaskJ { public string tid; public int type, target, finish, status, need_ad; public RecoveredTaskReward[] rewards; public KeepJ keepsake; }
        public sealed class ListJ { public TaskJ[][] tasks; }

        public static IEnumerator Load(RecoveredFrontend frontend, RecoveredUiTree tree, RecoveredUiData pack, RecoveredCoverCache covers, string id, Func<bool> alive)
        {
            var loading = tree.Find("LoadingIndicator"); if (loading != null) loading.SetActive(true);
            string body = null; var parameters = new Dictionary<string, string> { { "id", id } };
            Debug.Log("[BBPC.Keepsake] GET " + RecoveredReadContracts.KeepsakeTasks + "?id=" + id);
            yield return frontend.Services.FetchObserved(RecoveredReadContracts.KeepsakeTasks, b => body = b, parameters);
            if (loading != null) loading.SetActive(false);
            if (!alive()) yield break;
            if (body == null) { Debug.LogWarning("[BBPC.Keepsake] sin respuesta"); yield break; }
            Debug.Log("[BBPC.Keepsake] body=" + body);
            ListJ list = null; try { list = RecoveredReadContracts.Data<ListJ>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.Keepsake] parse: " + e.Message); }
            if (list == null || list.tasks == null) yield break;
            var content = FindContent(tree); var scene = Array.Find(pack.scenes, s => s.name == "KeepsakeRewardBar");
            if (content == null || scene == null) { Debug.LogWarning("[BBPC.Keepsake] Content/escena KeepsakeRewardBar ausente"); yield break; }
            var holder = new GameObject("KeepsakeBarTemplate", typeof(RectTransform)); holder.SetActive(false); holder.transform.SetParent(tree.Root.transform, false);
            var template = RecoveredUiBuilder.Build(pack, scene, holder.transform, frontend.PortraitCamera); RecoveredUiBuilder.UseAuthoredLayoutRoot(template, "KeepsakeRewardBar", holder.transform);
            int n = 0;
            foreach (var chain in list.tasks)
            {
                if (!alive()) yield break;
                if (chain == null || chain.Length == 0) continue;
                int progress = chain[chain.Length - 1].finish;
                var t0 = chain[Pick(chain, progress, false)];
                if (!(t0.type == 2 && t0.keepsake != null && !string.IsNullOrEmpty(t0.keepsake.id) && t0.rewards != null && t0.rewards.Length > 0))
                { Debug.Log("[BBPC.Keepsake] cadena omitida type=" + t0.type + " keepsake=" + (t0.keepsake != null ? t0.keepsake.id : "null") + " rewards=" + (t0.rewards != null ? t0.rewards.Length : -1)); continue; }
                var task = chain[Pick(chain, progress, true)];
                try { var bar = UnityEngine.Object.Instantiate(template.Root, content, false); bar.name = "KeepsakeRewardBar"; bar.SetActive(true); Refresh(bar.transform, task, pack, covers); n++; }
                catch (Exception e) { Debug.LogWarning("[BBPC.Keepsake] barra: " + e); }
                yield return null;
            }
            Debug.Log("[BBPC.Keepsake] barras=" + n);
        }

        private static Transform FindContent(RecoveredUiTree tree)
        {
            foreach (var go in tree.Objects.Values) if (go != null && go.name == "Content" && go.GetComponent<VerticalLayoutGroup>() != null) return go.transform;
            return null;
        }

        // MileStoneProgressModel.GetMileStoneIndexAtProgress (0x2969958).
        private static int Pick(TaskJ[] chain, int progress, bool second)
        {
            if (progress < 1) return 0;
            int start = 0;
            for (int i = 0; i < chain.Length; i++)
            {
                int end = chain[i].target;
                if (!second ? (start < progress && progress <= end) : (start <= progress && progress < end)) return i;
                start = end;
            }
            return chain.Length - 1;
        }

        private static void Refresh(Transform bar, TaskJ task, RecoveredUiData pack, RecoveredCoverCache covers)
        {
            var icon = bar.Find("Keepsake");
            if (icon != null)
            {
                var tex = task.keepsake != null ? Resources.Load<Texture2D>("Recovered606/Keepsake/" + task.keepsake.id) : null; // KeepsakeConfig.TryGetKeepsakeSprite
                icon.gameObject.SetActive(tex != null);
                if (tex != null && icon.TryGetComponent<Image>(out var im)) { im.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), 100f); }
            }
            var ob = bar.Find("Reward/Obtained"); if (ob != null) ob.gameObject.SetActive(task.status == 2);
            var pt = bar.Find("BarBG/Progress"); if (pt != null && pt.TryGetComponent<Text>(out var ptx)) ptx.text = task.finish + "/" + task.target;
            var fill = bar.Find("BarBG/Bar"); if (fill != null && fill.TryGetComponent<Image>(out var fi)) fi.fillAmount = task.target > 0 ? Mathf.Clamp01((float)task.finish / task.target) : 0f;
            Reward(bar.Find("Reward"), task.rewards[0], pack, covers);
        }

        private static void On(Transform root, string path, bool v) { var t = root.Find(path); if (t != null) t.gameObject.SetActive(v); }

        // RewardDisplay.RefreshUI(reward): solo el view del tipo queda activo (Diamond/StarShield/StarBooster/BFCover/DecorCover/NameBoxComponent).
        private static void Reward(Transform r, RecoveredTaskReward rw, RecoveredUiData pack, RecoveredCoverCache covers)
        {
            if (r == null) return;
            foreach (var v in new[] { "Name", "NameBoxComponent", "BFCover", "Diamond", "StarShield", "DecorCover", "StarBooster" }) On(r, v, false);
            string name = null;
            if (rw.type == 1)
            {
                var sp = RecoveredRewardSprites.Diamond(rw.quantity); var d = r.Find("Diamond");
                if (d != null) { d.gameObject.SetActive(true); if (sp != null && d.TryGetComponent<Image>(out var di)) di.sprite = sp; }
                name = "x " + rw.quantity;
            }
            else if (rw.type == 4) { On(r, "StarShield", true); name = RecoveredLocalization.Text("star_keeper", "Star Keeper") + " * " + rw.quantity; }
            else if (rw.type == 8) { On(r, "StarBooster", true); name = RecoveredLocalization.Text("star_booster", "Star Booster") + " * " + rw.quantity; }
            else if (rw.type == 2 && rw.role != null)
            {
                var cover = r.Find("BFCover");
                if (cover != null)
                {
                    cover.gameObject.SetActive(true); var ri = cover.Find("RarityIcon"); var icon = cover.Find("BFIcon");
                    RecoveredRarity.Apply(pack, cover.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, rw.role);
                    if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && rw.role.icon != null)
                    { icon.gameObject.SetActive(true); var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.fitBox = ((RectTransform)r).sizeDelta; /* RewardDisplay.referencedSize (typetree heavydialog7: 125x125) -> BFCoverComponent.UpdateRole(wi,hi) */ b.Bind(covers, rw.role.icon, raw, null, false, true); }
                }
                name = rw.role.title;
            }
            else if (rw.type == 3 && rw.name_box != null)
            {
                var nb = r.Find("NameBoxComponent");
                if (nb != null)
                {
                    nb.gameObject.SetActive(true); foreach (var p in new[] { "NameParent", "rankingText", "FriendOrEmoji", "GuildParent" }) On(nb, p, false);
                    if (nb.TryGetComponent<Image>(out var nbi)) { var b = nb.gameObject.GetComponent<RecoveredCoverBinding>() ?? nb.gameObject.AddComponent<RecoveredCoverBinding>(); b.BindSprite(covers, rw.name_box.fore_box, nbi); }
                }
            }
            else Debug.LogWarning("[BBPC.Keepsake] recompensa tipo " + rw.type + " no portada");
            var nt = r.Find("Name"); if (nt != null && name != null && nt.TryGetComponent<Text>(out var ntx)) { ntx.text = name; nt.gameObject.SetActive(true); }
        }
    }
}
