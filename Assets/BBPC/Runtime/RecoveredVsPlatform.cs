using System.Collections.Generic;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    // Plataformas voladoras bajo cada rol del PlayRoom VS (RoleDecorContainer/RoleGodMode/Content/Vehicle = RoleDecorMirrorPresenter, level11 de data.unity3d: Roles/BF y Roles/Boss).
    // Reglas (Ghidra): RoleDecorContainer.RefreshSkateboard(rank,isGod) 0x2D6C30C + CheckSkateboardActive 0x2D7224C + RoleDecorMirrorPresenter.RefreshSkateboard 0x263C39C:
    //   - solo VSGameManager.IsSeason22 (season theme 2), en VS/VS online/team (no BossFight/GodSlaying) y con el rol no-god (god -> rank = -1 -> sin plataforma).
    //   - VSRoleAnimationPresenter.InitPrefabList: PlayType 1 (propio = BF): BF <- VSHelper.GetSelfRank, Boss <- rank del rival (GetCurrentMatchInfo); PlayType 2: al reves. VSRankModel.GetRank: solo 100..800 validos.
    //   - skateboardDict[rank].bodySprite -> Body.sprite (qingtong-b 100 .. jiezoudashi-b 800, ranks 100,200,300,400,500,550,600,700,800). Rango ausente del dict -> Body oculto.
    //   - Ejector (cohete huo01, controller baiyin) activo si rank != 800; BeatGodEjector (jiezoudashi-huo01, controller jiezoudashi) solo con rank 800.
    //   - SetAnimator(true) habilita el Animator de Content (clip RoleDecor: bob y 0 -> 0,3 -> 0, 2 s, loop) que mueve a la vez el Role y el Vehicle: aqui el bob tambien se aplica al rol (delta sobre su localPosition).
    // Datos de level11 (pack ed25f945... generado por tools\uipack\level_vs_platform.py): Vehicle BF pos (0,1;0) scale 0,9 / Boss pos (-0,1;0) scale (-0,9;0,9); Body pos (1,6;-2,1), sortingOrder -200; ejectores back/front -201/-199.
    // Va bajo el RoleDecorContainer de su lado (RecoveredRolePresentation.VsSlot, SortingGroup 3) con los ordenes originales (-201..-199): el swap de carrera la mueve con el contenedor y la posicion/escala del Role no le afecta.
    // NO portado: tag del rol Parkour/ParkourFixed (sin plataforma en el original; el conversor no exporta el tag), ruedas Wheel1/2 (inactivas, skateboardObjDict sin llamadores), SetSpeedUpActive (JiaSu1/boostaura: VSRacePresenter no lo llama; sin runtime de particulas),
    //   SetHorizontalKeyRevers/DealPlayEffect del espejo (el espejo del sprite esta en RecoveredVsRace), modo god (IsGod: el port no tiene RoleGodMode en la sala).
    public sealed class RecoveredVsPlatform : MonoBehaviour
    {
        public const string PackMd5 = "ed25f945b0a716c2c3c124bf32d288f6";
        private sealed class Side
        {
            public bool boss; public GameObject root; public Transform content; public RecoveredUiClipPlayer bob; public GameObject body, ejector, godEjector;
            public int rank = -1; public bool shown;
        }
        private RecoveredFrontend fe; private readonly Side[] sides = new Side[2]; // 0 = BF, 1 = Boss
        private readonly Dictionary<int, Sprite> rankSprite = new Dictionary<int, Sprite>();

        public static RecoveredVsPlatform Attach(RecoveredFrontend fe, RecoveredVsRace race, int selfPlayType, int selfRank, int rivalRank)
        {
            if (race == null || !RecoveredIntenseChasing.IsSeason22(fe) || fe.PlayRoom == null || fe.PlayRoom.Roles == null || fe.PlayRoom.Roles.Slot(false) == null) return null;
            var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(PackMd5));
            if (data == null || anim == null) { Debug.LogWarning("[BBPC.VsPlatform] pack: " + RecoveredUiPacks.LastError); return null; }
            var p = race.gameObject.AddComponent<RecoveredVsPlatform>(); p.fe = fe;
            // InitPrefabList: PlayType 1 -> BF = propio, Boss = rival; PlayType 2 -> BF = rival, Boss = propio
            int bfRank = selfPlayType == 1 ? selfRank : rivalRank, bossRank = selfPlayType == 1 ? rivalRank : selfRank;
            foreach (var scene in data.scenes) { int i = scene.name == "BF" ? 0 : scene.name == "Boss" ? 1 : -1; if (i >= 0) p.sides[i] = p.Build(scene, data, anim, i == 1, i == 0 ? bfRank : bossRank); }
            if (p.sides[0] == null && p.sides[1] == null) { Destroy(p); return null; }
            Debug.Log("[BBPC.VsPlatform] S22: plataformas BF rank=" + bfRank + " Boss rank=" + bossRank);
            return p;
        }

        private Side Build(UiScene scene, RecoveredUiData data, UcData anim, bool boss, int rank)
        {
            var byT = new Dictionary<string, UiObject>(); UiObject rootObj = null; foreach (var o in scene.objects) { byT[o.transformId] = o; if (string.IsNullOrEmpty(o.parent)) rootObj = o; }
            if (rootObj == null) return null;
            var s = new Side { boss = boss, rank = rank }; s.root = new GameObject("BBPC_VsPlatform_" + (boss ? "Boss" : "BF"));
            s.root.layer = 30; s.root.transform.SetParent(fe.PlayRoom.Roles.Slot(boss).container, false);
            s.content = BuildNode(rootObj, byT, s.root.transform, data, anim, s).transform;
            // SetAnimator(true) habilita el Animator de Content; sin plataforma queda deshabilitado
            s.bob = s.content.GetComponent<RecoveredUiClipPlayer>();
            Dictionary<int, Sprite> dict = Ranks(rootObj, byT, data);
            Sprite sp; s.shown = rank >= 0 && dict != null && dict.TryGetValue(rank, out sp) && sp != null;
            var bodyR = s.body != null ? s.body.GetComponent<SpriteRenderer>() : null;
            if (s.shown && bodyR != null) { bodyR.sprite = dict[rank]; if (s.ejector != null) s.ejector.SetActive(rank != 800); if (s.godEjector != null) s.godEjector.SetActive(rank == 800); }
            if (s.body != null) s.body.SetActive(s.shown);
            if (s.bob != null) s.bob.enabled = s.shown;
            s.root.SetActive(s.shown);
            return s;
        }

        // skateboardDict (mbSprites de Vehicle): claves en skateboardDict.m_keys, sprites en .m_values.bodySprite (mismo orden)
        private static Dictionary<int, Sprite> Ranks(UiObject rootObj, Dictionary<string, UiObject> byT, RecoveredUiData data)
        {
            foreach (var o in byT.Values)
            {
                if (o.mbSprites == null || o.name != "Vehicle") continue; string[] keys = null; string[] ids = null;
                foreach (var m in o.mbSprites) { if (m.field == "skateboardDict.m_keys") keys = m.sprites; else if (m.field == "skateboardDict.m_values.bodySprite") ids = m.ids; }
                if (keys == null || ids == null || keys.Length != ids.Length) continue;
                var r = new Dictionary<int, Sprite>(); for (int i = 0; i < keys.Length; i++) { int k; if (int.TryParse(keys[i], out k)) r[k] = RecoveredUiBuilder.Asset<Sprite>(data, ids[i]); }
                return r;
            }
            return null;
        }

        private GameObject BuildNode(UiObject o, Dictionary<string, UiObject> byT, Transform parent, RecoveredUiData data, UcData anim, Side s)
        {
            var go = new GameObject(o.name); go.layer = 30; go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(o.position[0], o.position[1], o.position[2]); go.transform.localRotation = new Quaternion(o.rotation[0], o.rotation[1], o.rotation[2], o.rotation[3]); go.transform.localScale = new Vector3(o.scale[0], o.scale[1], o.scale[2]);
            if (o.name == "Body") s.body = go; else if (o.name == "Ejector") s.ejector = go; else if (o.name == "BeatGodEjector") s.godEjector = go;
            var r = o.renderer;
            if (r != null && !string.IsNullOrEmpty(r.sprite) && r.color != null && r.color.Length == 4)
            {
                var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = RecoveredUiBuilder.Asset<Sprite>(data, r.sprite); sr.color = new Color(r.color[0], r.color[1], r.color[2], r.color[3]);
                sr.flipX = r.flipX; sr.flipY = r.flipY; sr.enabled = r.enabled; sr.sortingOrder = r.sortingOrder;
            }
            if (o.children != null) foreach (var c in o.children) { UiObject co; if (byT.TryGetValue(c, out co)) BuildNode(co, byT, go.transform, data, anim, s); }
            if (anim.animators != null) foreach (var a in anim.animators) if (a.owner == o.id) RecoveredUiClipPlayer.Attach(go, anim, a, data);
            go.SetActive(o.active);
            return go;
        }

        // Content (Animator RoleDecor) contiene Role y Vehicle: el mismo bob mueve los dos.
        private void LateUpdate()
        {
            var roles = fe != null && fe.PlayRoom != null ? fe.PlayRoom.Roles : null; if (roles == null) return;
            foreach (var s in sides) { var slot = s != null && s.shown ? roles.Slot(s.boss) : null; if (slot != null) slot.content.localPosition = new Vector3(0f, s.content.localPosition.y, 0f); }
        }

        private void OnDestroy() { foreach (var s in sides) if (s != null && s.root != null) Destroy(s.root); }
    }
}
