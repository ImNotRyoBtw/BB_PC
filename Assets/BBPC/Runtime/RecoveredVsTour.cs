using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    // Cambios de fondo de una partida VS: switches[] {ts, next_bg{name,type,resource}} del 1210 / 1040. Original: PlayRoom.S16Effect.TourPhase (0x280B86C..0x280C480) y su hija del 1v1 VSTourPresenter (0x280FC74);
    // la del 3v3 es TeamTourPresenter (0x280AA00), con la misma base y los mismos cierres.
    //   InitData: solo si VSGameManager.IsSeason22 (Theme 2 = RunSeason; el 1210 de S29, theme 6, no trae switches). Cada SwitchModel -> TourInfo si su bundle existe; el prefab se instancia desactivado.
    //   Update: PlayingTime (ms de cancion) -> ultima fase con ts <= tiempo; si cambia y no hay otro cambio en marcha, SwitchBg. No mira las fases PK: si el ts coincide con el fin de una, ambas cosas corren a la vez.
    //   SwitchBg: TransitionEffect.Show; su clip "move" (2 s) lanza ChangeBg en 1,0 s y Finish en 2,0 s. ChangeBg = DoCameraSizeEffect (solo la camara del escenario: espera 0,5 s, orto 5,652 en 0,5 s y 6,5 en 0,15 s) + fondo nuevo.
    // NO portado: SetFlying(type == 2) de los roles (hijos "accessory" de los prefabs con tag Parkour; el conversor no exporta los tags) y NPCS16AnimationController.
    public sealed class RecoveredVsTour : MonoBehaviour
    {
        private const string TransitionPack = "57bc4c36d702fb96e1aed260f01cc7be"; // level11 RacePresenter.transitionEffect (tools\uipack\level_to_pack.py + level_anim.py, raiz TransitionEffect)
        private sealed class Info { public int ts, type; public string name, md5; public GameObject go; }
        private readonly List<Info> infos = new List<Info>(); private RecoveredFrontend fe; private int current = -1; private bool changing; private GameObject fx;

        // Durante la carga (TryLoadCommonModeAssets): descarga y convierte los fondos.
        public static IEnumerator Preload(RecoveredFrontend fe, RecoveredTeamVsMatch.TvSwitch[] models, Func<bool> cancelled)
        {
            if (models == null || !RecoveredIntenseChasing.IsSeason22(fe)) yield break;
            foreach (var m in models)
            {
                if (m == null || m.next_bg == null || m.next_bg.resource == null || string.IsNullOrEmpty(m.next_bg.resource.md5)) continue; string err = null;
                yield return RecoveredDynamicRoles.PrepareRole(m.next_bg.name, m.next_bg.resource.url, m.next_bg.resource.md5, null, e => err = e, cancelled, "PREFAB:" + m.next_bg.name);
                Debug.Log("[BBPC.VsTour] fondo ts=" + m.ts + " " + m.next_bg.name + " " + (err ?? "listo"));
            }
        }

        public static RecoveredVsTour Attach(RecoveredFrontend fe, RecoveredTeamVsMatch.TvSwitch[] models)
        {
            var roles = fe != null && fe.PlayRoom != null ? fe.PlayRoom.Roles : null;
            if (models == null || models.Length == 0 || roles == null || !RecoveredIntenseChasing.IsSeason22(fe)) return null;
            var t = new GameObject("BBPC_VsTour").AddComponent<RecoveredVsTour>(); t.transform.SetParent(fe.transform, false); t.fe = fe;
            foreach (var m in models)
            {
                if (m == null || m.next_bg == null || m.next_bg.resource == null || string.IsNullOrEmpty(m.next_bg.resource.md5)) continue;
                var go = roles.CreateBackground(m.next_bg.resource.md5, m.next_bg.name); if (go == null) { Debug.LogWarning("[BBPC.VsTour] fondo " + m.next_bg.name + " no disponible"); continue; }
                t.infos.Add(new Info { ts = (int)m.ts, type = m.next_bg.type, name = m.next_bg.name, go = go });
            }
            if (t.infos.Count == 0) { Destroy(t.gameObject); return null; }
            t.infos.Sort((a, b) => a.ts.CompareTo(b.ts)); t.fx = Build(roles.SceneRoot); Debug.Log("[BBPC.VsTour] " + t.infos.Count + " fondos, transicion=" + (t.fx != null)); return t;
        }

        private void Update()
        {
            var pr = fe != null ? fe.PlayRoom : null; if (changing || pr == null || pr.Session == null || pr.Roles == null) return;
            int need = -1; for (int i = 0; i < infos.Count; i++) if (infos[i].ts <= pr.Session.TimeMs) need = i;
            if (need < 0 || need == current) return; changing = true; StartCoroutine(Switch(need));
        }
        private IEnumerator Switch(int phase)
        {
            var q = infos[phase]; Debug.Log("[BBPC.VsTour] transicion -> " + q.name + " ts=" + q.ts + " t=" + fe.PlayRoom.Session.TimeMs);
            if (fx != null) { fx.SetActive(false); fx.SetActive(true); }
            yield return new WaitForSeconds(1f); var roles = fe.PlayRoom != null ? fe.PlayRoom.Roles : null; if (roles == null) yield break;
            roles.ShowBackground(q.go); StartCoroutine(CameraEffect(roles)); Debug.Log("[BBPC.VsTour] ChangeBg " + q.name + " t=" + (fe.PlayRoom.Session != null ? fe.PlayRoom.Session.TimeMs : 0));
            yield return new WaitForSeconds(1f); if (fx != null) fx.SetActive(false); current = phase; changing = false;
        }
        private static IEnumerator CameraEffect(RecoveredRolePresentation roles)
        {
            yield return new WaitForSeconds(0.5f); if (roles.SceneCamera == null) yield break; float from = roles.SceneCamera.orthographicSize;
            for (float t = 0; t < 0.5f; ) { t += Time.deltaTime; float k = Mathf.Clamp01(t / 0.5f); roles.SetCameraSize(Mathf.Lerp(from, 5.652f, k * (2f - k))); yield return null; }
            for (float t = 0; t < 0.15f; ) { t += Time.deltaTime; float k = Mathf.Clamp01(t / 0.15f); roles.SetCameraSize(Mathf.Lerp(5.652f, 6.5f, k * (2f - k))); yield return null; }
        }

        private static GameObject Build(Transform parent)
        {
            var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = TransitionPack }); var dir = RecoveredUiPacks.FindDirectory(TransitionPack); var anim = dir != null ? RecoveredUiAnim.Load(dir) : null;
            if (data == null || anim == null) { Debug.LogWarning("[BBPC.VsTour] pack de transicion: " + RecoveredUiPacks.LastError); return null; }
            var byT = new Dictionary<string, UiObject>(); UiObject root = null; foreach (var o in data.scenes[0].objects) { byT[o.transformId] = o; if (string.IsNullOrEmpty(o.parent)) root = o; }
            return root == null ? null : Node(root, byT, parent, data, anim);
        }
        private static GameObject Node(UiObject o, Dictionary<string, UiObject> byT, Transform parent, RecoveredUiData data, UcData anim)
        {
            var go = new GameObject(o.name); go.SetActive(false); go.layer = 30; go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(o.position[0], o.position[1], o.position[2]); go.transform.localRotation = new Quaternion(o.rotation[0], o.rotation[1], o.rotation[2], o.rotation[3]); go.transform.localScale = new Vector3(o.scale[0], o.scale[1], o.scale[2]);
            if (o.name.StartsWith("trans", StringComparison.Ordinal)) go.AddComponent<UnityEngine.Rendering.SortingGroup>(); // trans1..4: SortingGroup orden 0
            var r = o.renderer;
            if (r != null && !string.IsNullOrEmpty(r.sprite)) { var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = RecoveredUiBuilder.Asset<Sprite>(data, r.sprite); sr.color = new Color(r.color[0], r.color[1], r.color[2], r.color[3]); sr.flipX = r.flipX; sr.flipY = r.flipY; sr.enabled = r.enabled; sr.sortingOrder = r.sortingOrder; }
            if (o.children != null) foreach (var c in o.children) { UiObject co; if (byT.TryGetValue(c, out co)) Node(co, byT, go.transform, data, anim); }
            if (anim.animators != null) foreach (var a in anim.animators) if (a.owner == o.id) RecoveredUiClipPlayer.Attach(go, anim, a, data);
            go.SetActive(o.active); return go;
        }
        private void OnDestroy() { foreach (var i in infos) if (i.go != null) Destroy(i.go); if (fx != null) Destroy(fx); }
    }
}
