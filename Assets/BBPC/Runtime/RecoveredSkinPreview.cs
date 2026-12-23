using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Animated character preview of the Skins page.
    // Original (Ghidra): CharacterPresenter.Update 0x28AA2BC calls BoyAnimator.PlayIdleIfNeed every 0.5 s;
    // BoyAnimator.PlayIdleIfNeed 0x28545AC re-triggers Idle when the state is not looping and normalizedTime >= 1;
    // CustomBfPanel.<Start>b__4 (tap on the character, BF tab): BoyAnimator.PlayAniByIndex(Random.Range(0,4))
    // (0 left, 1 down, 2 up, 3 right success) + SEPlayer.PlayOneShot(bfAudios[Random.Range(0,count)]).
    // The 4 audio clips are GameUIConfig.bfClickSound; they are loaded from Resources/RecoveredSkins606/BfClick when exported.
    public sealed class RecoveredSkinPreview : MonoBehaviour
    {
        public const string DefaultBfBundle = "62dffd442afaf1dcf4e9e36bd08ad057"; // Dunk bundle, BF_Default prefab
        private const float Pad = 1.3f, IdlePeriod = .5f, ActionPeriod = 4.78f, Fill = 1.15f;
        private static readonly string[] Poses = { "left_success", "down_success", "up_success", "right_success" };
        private RawImage image; private GameObject world, actor; private Camera cam; private RenderTexture rt; private Animator animator;
        private AudioSource source; private AudioClip[] clips = new AudioClip[0];
        private float timer, actionTimer; private bool startIdle; private int idleHash, leftHash, rightHash; private string shown;
        private bool girl, isLeft, hasIdle, hasLeft, hasRight;
        private static bool warnedClips; private static int worldSeq;

        // Geometria original de CustomBfPanel (typetree navigation.json, escena Character): RoleDecorContainer es hijo de BfImageButton con localScale 120 y
        // localPosition (-175,54) para BF / (0,-10) para GF (LoadRoleWithDecor 0x28B8F3C -> UpdateOriReferenceParentCenter). Sin ajuste de altura: el rol sale a escala del bundle x120.
        public bool Exact; public Vector2 ExactPos; private const float ExactScale = 120f;
        // Modo RoleDisplay del LotteryCentralDisplay (MainDialog del pack tematico, typetree): RawImage 230x345 <- RenderTexture RoleDisplayRect 318x477 <- RoleDisplayCamera (ortografica 2.1, pos relativa
        // al RoleDecorContainer), bg SpriteRenderer detras (orden -1), MaxHeightReference del container. Requiere Exact = true.
        public bool Display; public Vector2 DispSize, DispPos, DispCam, DispBgPos; public Vector2Int DispRt; public float DispOrtho, DispMaxRef, DispBgScale; public Sprite DispBg; public int DispClear = 1, DispBgOrder = -1; public Color DispBgColor = new Color(0, 0, 0, 0);
        public bool NoActions; // solo idle: RoleDecorContainer.LoadRole no lanza poses (las poses al azar son de CustomBfPanel.Update)
        public bool Active => actor != null;
        public bool IsLoading(string key) { return loadingKey == key; }
        public string Key => shown;
        public string LastPose { get; private set; }

        public static RecoveredSkinPreview Create(Transform host)
        {
            var go = new GameObject("BBPCAnimatedPreview", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(host, false); go.transform.SetAsFirstSibling();
            var rt = (RectTransform)go.transform; rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f); rt.anchoredPosition = Vector2.zero;
            var c = go.AddComponent<RecoveredSkinPreview>(); c.image = go.GetComponent<RawImage>(); c.image.raycastTarget = false; c.image.enabled = false;
            c.source = go.AddComponent<AudioSource>(); c.source.playOnAwake = false; c.source.spatialBlend = 0;
            return c;
        }

        // target = size in canvas units the character must occupy (original: ~20% width x ~12% height of the viewport).
        public bool Show(string key, string bundle, string prefabName, Vector2 target, Vector2 offset = default, bool girlRole = false) { return ShowCore(key, bundle, prefabName, target, offset, girlRole, null); }

        private bool ShowCore(string key, string bundle, string prefabName, Vector2 target, Vector2 offset, bool girlRole, Func<Transform, GameObject> make)
        {
            if (make == null) { gen++; HideSpinner(); loadingKey = null; }
            if (Exact) offset = Vector2.zero;
            image.rectTransform.anchoredPosition = offset;
            if (actor != null && shown == key) { image.enabled = true; return true; }
            HideActorOnly();
            GameObject prefab = null;
            if (make == null) { prefab = Resources.Load<GameObject>(RecoveredRoleAssets.PrefabResource(bundle, prefabName)); if (prefab == null) return false; }
            world = new GameObject("BBPC skin preview world"); world.transform.position = new Vector3(50000 + 200 * (worldSeq++ % 50), 50000, 0); // offset unico por instancia: otra camara (layer 30) no ve este mundo
            actor = make != null ? make(world.transform) : Instantiate(prefab, world.transform, false);
            if (actor == null) { Destroy(world); world = null; return false; }
            SetLayer(actor, 30); dynamicRole = make != null;
            animator = actor.GetComponentInChildren<Animator>();
            var renderers = actor.GetComponentsInChildren<SpriteRenderer>(true);
            bool any = false; Bounds b = default;
            foreach (var r in renderers) if (r.enabled && r.sprite != null) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            if ((animator == null && !dynamicRole) || !any) { HideActorOnly(); return false; }
            Bounds refB = b;
            if (dynamicRole)
            {
                // Misma escala y ancla que el Default animado de esta vista: se ajusta el rol a la altura del Default (RoleQueue.NormalizeHeight) y se usan los limites del Default para la escala del lienzo.
                var defPrefab = Resources.Load<GameObject>(RecoveredRoleAssets.PrefabResource(DefaultBfBundle, girlRole ? "GF_Default" : "BF_Default"));
                if (defPrefab != null)
                {
                    var tmp = Instantiate(defPrefab, world.transform, false); tmp.GetComponentInChildren<Animator>()?.Update(0);
                    bool dAny = false; Bounds db = default;
                    foreach (var r in tmp.GetComponentsInChildren<SpriteRenderer>(true)) if (r.enabled && r.sprite != null) { if (!dAny) { db = r.bounds; dAny = true; } else db.Encapsulate(r.bounds); }
                    DestroyImmediate(tmp);
                    // Ghidra: CustomBfPanel/CharacterPresenter no escalan el rol (RoleQueue.NormalizeHeight es solo del VS): se respeta la escala del bundle;
                    // solo se usan los limites del Default como referencia de escala del lienzo.
                    if (dAny) refB = db;
                }
            }
            idleHash = Animator.StringToHash("Base Layer.idle");
            if (animator == null || !animator.HasState(0, idleHash)) idleHash = 0;
            // GirlAnimator.Start 0x2855B24: hasIdle / hasLeft / hasRight come from the controller (here: its states).
            girl = girlRole; isLeft = false; hasIdle = idleHash != 0;
            leftHash = Animator.StringToHash("Base Layer.IdleLeft"); rightHash = Animator.StringToHash("Base Layer.IdleRight");
            hasLeft = animator != null && animator.HasState(0, leftHash); hasRight = animator != null && animator.HasState(0, rightHash);
            if (animator != null) animator.Update(0);
            if (Exact) return ShowExact(key, b);
            var camGo = new GameObject("camera", typeof(Camera)); camGo.transform.SetParent(world.transform, false);
            cam = camGo.GetComponent<Camera>(); cam.enabled = false; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0); cam.cullingMask = 1 << 30;
            cam.transform.position = new Vector3(b.center.x, b.center.y, -10);
            float aspect = Mathf.Max(.1f, target.x / Mathf.Max(1f, target.y));
            cam.orthographicSize = Mathf.Max(b.size.y * .5f, b.size.x * .5f / aspect) * Pad;
            rt = new RenderTexture(Mathf.Max(64, Mathf.RoundToInt(512 * aspect)), 512, 24, RenderTextureFormat.ARGB32) { name = "BBPC skin preview" }; rt.Create();
            cam.targetTexture = rt;
            // Canvas units per world unit so the sprite bounds fit the target box; the texture shows 'cam.orthographicSize' around them.
            // Sprite bounds include transparent margins; Fill compensates so the visible character measures ~20% x 12% like the original.
            float scale = Fill * Mathf.Min(target.y / Mathf.Max(.01f, refB.size.y), target.x / Mathf.Max(.01f, refB.size.x));
            image.texture = rt; image.rectTransform.sizeDelta = new Vector2(2 * cam.orthographicSize * aspect, 2 * cam.orthographicSize) * scale;
            image.enabled = true;
            clips = girl ? RecoveredUiConfig.GfClickSound : RecoveredUiConfig.BfClickSound; // GameUIConfig de la variante white/black (user_skin)
            if (clips.Length == 0 && !warnedClips) { warnedClips = true; Debug.LogWarning("[BBPC.Skins] Sin AudioClip de ui_config (" + RecoveredUiConfig.Variant + "); el toque no suena."); }
            shown = key; timer = 0; actionTimer = 0; startIdle = false; LastPose = null;
            cam.Render();
            return true;
        }

        // La textura cubre exactamente el rect de BfImageButton (anclas de estiramiento); el origen del rol cae en ExactPos respecto al centro, 120 px de lienzo por unidad de mundo.
        private bool ShowExact(string key, Bounds b)
        {
            var host = transform.parent as RectTransform; Vector2 size = host != null ? host.rect.size : Vector2.zero;
            if (Display) size = DispSize; else if (size.x < 10f || size.y < 10f) { var cv = GetComponentInParent<Canvas>(); var rr = cv != null ? cv.rootCanvas.transform as RectTransform : null; size = new Vector2(rr != null ? rr.rect.width : 1080f, 530f); }
            ResizeIfNeed(true);
            var camGo = new GameObject("camera", typeof(Camera)); camGo.transform.SetParent(world.transform, false);
            cam = camGo.GetComponent<Camera>(); cam.enabled = false; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0); cam.cullingMask = 1 << 30;
            cam.transform.position = world.transform.position + new Vector3(-ExactPos.x / ExactScale, -ExactPos.y / ExactScale, -10f);
            cam.orthographicSize = size.y * .5f / ExactScale;
            rt = new RenderTexture(Mathf.Max(64, Mathf.RoundToInt(size.x * .75f)), Mathf.Max(64, Mathf.RoundToInt(size.y * .75f)), 24, RenderTextureFormat.ARGB32) { name = "BBPC skin preview" };
            if (Display)
            {
                Vector2 dc = girl ? new Vector2(0f, 0.2f) : new Vector2(-1.5f, 1.1f); /* LotteryCentralDisplay.AfterProcessRewardDisplay 0x292D48C: UpdateOriReferenceParentCenter(container) -> localPosition (-1.5,1.1,0) si no es Gf (0x3fc00000/0x3f8ccccd), (0,0.2,0) si Gf; DispCam/DispBgPos vienen en el marco del padre */ cam.transform.position = world.transform.position + new Vector3(DispCam.x - dc.x, DispCam.y - dc.y, -10f); cam.orthographicSize = DispOrtho; cam.clearFlags = DispClear == 2 ? CameraClearFlags.Depth : CameraClearFlags.SolidColor; cam.backgroundColor = DispBgColor; // cullingMask se mantiene aislado (capa 30): el original usa Everything con layers propios
                rt = new RenderTexture(DispRt.x, DispRt.y, 24, RenderTextureFormat.ARGB32) { name = "RoleDisplayRect" };
                if (DispBg != null) { var bg = new GameObject("bg", typeof(SpriteRenderer)); bg.layer = 30; bg.transform.SetParent(world.transform, false); bg.transform.localPosition = DispBgPos - dc; bg.transform.localScale = Vector3.one * DispBgScale; var sr = bg.GetComponent<SpriteRenderer>(); sr.sprite = DispBg; sr.sortingOrder = DispBgOrder; }
                image.rectTransform.anchoredPosition = DispPos;
            }
            rt.Create();
            cam.targetTexture = rt; image.texture = rt; image.rectTransform.sizeDelta = size; image.enabled = true;
            clips = girl ? RecoveredUiConfig.GfClickSound : RecoveredUiConfig.BfClickSound;
            if (clips.Length == 0 && !warnedClips) { warnedClips = true; Debug.LogWarning("[BBPC.Skins] Sin AudioClip de ui_config (" + RecoveredUiConfig.Variant + "); el toque no suena."); }
            shown = key; timer = 0; actionTimer = 0; startIdle = false; LastPose = null;
            Debug.Log("[BBPC.Skins] preview exacto " + key + " rect=" + size + " boundsCentro=" + b.center + " tam=" + b.size);
            cam.Render();
            return true;
        }

        // Decoracion sobre el BF de muestra (RoulettePresenter, premio de tipo 5): Content > {rol, decoracion}. part null = solo el BF mientras se carga.
        public bool ShowDecor(string key, RecoveredRoleDecors.Part part)
        {
            gen++; HideSpinner(); loadingKey = null;
            return ShowCore(key, null, "BF_Default", DispSize, Vector2.zero, false, parent =>
            {
                var prefab = Resources.Load<GameObject>(RecoveredRoleAssets.PrefabResource(DefaultBfBundle, "BF_Default")); if (prefab == null) return null;
                var content = new GameObject("Content"); content.transform.SetParent(parent, false); var role = Instantiate(prefab, content.transform, false); role.AddComponent<RecoveredVsHome.IdleKeeper>();
                decorSprites = null; if (part == null) return content;
                var go = RecoveredDynamicRoles.InstantiateRole(part.md5, part.prefab, content.transform); if (go == null) return content;
                var c = RecoveredRolePresentation.Pivot(role).localPosition; go.transform.localPosition = new Vector3(c.x + part.anchor.x, c.y + part.anchor.y, 0f);
                decorSprites = go.GetComponentsInChildren<SpriteRenderer>(true); decorTop = part.location == 2; if (decorSprites.Length > 0) decorSprites[0].sortingOrder = part.order;
                RecoveredIdleReplay.Attach(go, RecoveredRolePlayer.Attach(go)); return content;
            });
        }
        private SpriteRenderer[] decorSprites; private bool decorTop;
        // Decoraciones del rol mostrado (RoleDecorContainer.LoadDecors): el rol sigue en pantalla y cada lugar carga por separado, con su propio LoadingIndicator (RoleDecorBasePart.Load).
        // Las conversiones van de una en una y no se cortan al elegir otra: solo se coloca lo ultimo pedido en cada lugar.
        private static readonly int[] DecorLocations = { 2, 7, 9 };
        private static readonly Vector2[] DecorLoadingAt = { new Vector2(1.44f, 1.09f), new Vector2(-.2f, -1.6f), new Vector2(3.12f, -1.6f) }; // CenterTop / LeftBottom / RightBottom > DecorLoading (navigation.json, escena Character)
        private sealed class DecorSlot { public RecoveredRoleDecors.Part want; public string id; public GameObject root, spinner; public bool pending; public int tries; public float retryAt; }
        private readonly DecorSlot[] slots = { new DecorSlot(), new DecorSlot(), new DecorSlot() };
        private bool decorWorker; private RecoveredFrontend decorHost; private Transform spinnerFrom;

        private void SetDecors(RecoveredFrontend fe, RecoveredServerRole decorated)
        {
            if (actor == null || roleRoot == null) return;
            var cfg = fe != null && fe.Account != null ? fe.Account.Config : null; bool on = cfg != null && cfg.decor_enable; bool placed = false; decorHost = fe; // AppConfigManager.DecorEnable
            for (int i = 0; i < slots.Length; i++)
            {
                var want = on ? RecoveredRoleDecors.PartAt(decorated, DecorLocations[i]) : null; string id = want != null ? want.md5 : null; var s = slots[i];
                if (s.id == id) continue;
                ClearSlot(s); placed = true; s.id = id; s.want = want; if (want == null) continue;
                if (RecoveredDynamicRoles.IsRoleReady(want.md5)) Place(s); else { s.pending = true; s.spinner = DecorSpinner(i); }
            }
            if (placed) ResizeIfNeed(false);
            if (!decorWorker && fe != null && Array.Exists(slots, x => x.pending)) fe.StartCoroutine(DecorWorker(fe));
        }
        private static void ClearSlot(DecorSlot s)
        {
            if (s.root != null) { s.root.SetActive(false); Destroy(s.root); } if (s.spinner != null) Destroy(s.spinner);
            s.root = s.spinner = null; s.want = null; s.id = null; s.pending = false; s.tries = 0; s.retryAt = 0f;
        }
        private void Place(DecorSlot s)
        {
            s.pending = false; if (s.spinner != null) { Destroy(s.spinner); s.spinner = null; } if (actor == null || roleRoot == null) return;
            var go = RecoveredDynamicRoles.InstantiateRole(s.want.md5, s.want.prefab, actor.transform); if (go == null) { Debug.LogWarning("[BBPC.Decor] " + s.want.id + " sin prefab " + s.want.prefab); return; }
            var c = RecoveredRolePresentation.Pivot(roleRoot).localPosition; go.transform.localPosition = new Vector3(c.x + s.want.anchor.x, c.y + s.want.anchor.y, 0f); // UpdateLocalPosition 0x26348FC
            var sr = go.GetComponentInChildren<SpriteRenderer>(true); if (sr != null) sr.sortingOrder = s.want.order; // UpdateSpriteRenderer 0x263461C
            SetLayer(go, 30); RecoveredIdleReplay.Attach(go, RecoveredRolePlayer.Attach(go)); s.root = go;
            Debug.Log("[BBPC.Decor] " + shown + " lugar " + s.want.location + " = " + s.want.id + " en " + go.transform.localPosition.ToString("0.000"));
        }
        // En el frontend, que no se desactiva: si la corrutina muriese al cerrar la pagina, PrepareRole dejaria ese bundle marcado como "en preparacion" y no volveria a cargar en toda la sesion.
        private IEnumerator DecorWorker(RecoveredFrontend fe)
        {
            decorWorker = true;
            while (this != null)
            {
                DecorSlot s = null; bool waiting = false;
                foreach (var x in slots) if (x.pending) { if (x.retryAt <= Time.unscaledTime) { s = x; break; } waiting = true; }
                if (s == null) { if (!waiting) break; yield return null; continue; }
                var want = s.want; string err = null; yield return RecoveredRoleDecors.Fetch(want, e => err = e, () => false);
                if (this == null) yield break; if (!ReferenceEquals(s.want, want) || !s.pending) continue; // ya se eligio otra
                if (err == null) { Place(s); ResizeIfNeed(false); continue; }
                // RoleDecorBasePart._Load_d__35: espera min(n * 100, 500) ms y reintenta. Aqui con tope: un bundle que no se puede convertir fallaria siempre.
                s.tries++; s.retryAt = Time.unscaledTime + Mathf.Min(s.tries * .1f, .5f);
                if (s.tries >= 5) { Debug.LogWarning("[BBPC.Decor] " + want.id + " no cargada: " + err); s.pending = false; if (s.spinner != null) { Destroy(s.spinner); s.spinner = null; } }
            }
            decorWorker = false;
        }
        private GameObject DecorSpinner(int i)
        {
            if (spinnerFrom == null || transform.parent == null) return null;
            var go = NewSpinner(ExactPos + DecorLoadingAt[i] * ExactScale); go.transform.localScale *= .5f; return go; // DecorLoading: localScale 0.5
        }

        // RoleDecorContainer.ResizeIfNeed 0x2D730FC, tras cargar el rol o una decoracion: si el borde superior (el mayor entre el rol y CenterTop) pasa de MaxHeightReference, Content se reduce y se desplaza.
        // Los calculos son en unidades de mundo del original: camara ortografica 5 y MainCanvas en ScreenSpaceCamera (level3), o sea 10 / alto del canvas por unidad de lienzo.
        private void ResizeIfNeed(bool log)
        {
            if (actor == null) return; var body = roleRoot != null ? roleRoot : actor; var t = actor.transform;
            if (roleRoot != null) { t.localPosition = Vector3.zero; t.localScale = Vector3.one; } // ResetContentTransform
            Bounds rb = default; bool any = false; foreach (var r in body.GetComponentsInChildren<SpriteRenderer>(true)) if (r.enabled && r.sprite != null && (decorSprites == null || Array.IndexOf(decorSprites, r) < 0)) { if (!any) { rb = r.bounds; any = true; } else rb.Encapsulate(r.bounds); }
            if (!any) return; float topY = rb.max.y;
            var crown = slots[0].root != null ? slots[0].root.GetComponentInChildren<SpriteRenderer>(true) : decorTop && decorSprites != null && decorSprites.Length > 0 ? decorSprites[0] : null;
            if (crown != null && crown.sprite != null) topY = Mathf.Max(topY, crown.bounds.max.y);
            float zero = world.transform.position.y, maxTop = zero + (Display ? DispMaxRef : 1.58f), k = 1f;
            { var cv = GetComponentInParent<Canvas>(); var rr = cv != null ? cv.rootCanvas.transform as RectTransform : null; if (rr != null && rr.rect.height > 10f) k = ExactScale * 10f / rr.rect.height; }
            string at = " top=" + (topY - zero).ToString("0.00") + " bottom=" + (rb.min.y - zero).ToString("0.00") + " centroX=" + (rb.center.x - world.transform.position.x).ToString("0.00");
            if (topY <= maxTop) { if (log) Debug.Log("[BBPC.Skins] sin resize" + at); return; }
            if (Display)
            {   // Ruleta/tematicas: escala del contenedor sin contrastar; se queda el ajuste anterior (borde inferior fijo).
                float q = (float)(Math.Round(maxTop - rb.min.y, 2) / Math.Round(topY - rb.min.y, 2)); var bc = new Vector3(rb.center.x, rb.min.y, 0f);
                t.localScale *= q; t.position = bc + (t.position - bc) * q; Debug.Log("[BBPC.Skins] ResizeIfNeed ratio=" + q.ToString("0.000") + at); return;
            }
            float a = (float)Math.Round((maxTop - rb.min.y) * k, 2), b = (float)Math.Round((topY - rb.min.y) * k, 2), ratio = a / b, unit = ExactScale / 100f, w = rb.size.x * k;
            t.localScale *= ratio; t.localPosition = t.localPosition * ratio + new Vector3(unit * (w - ratio * w), -(b - a) * .5f / unit, 0f);
            Debug.Log("[BBPC.Skins] ResizeIfNeed ratio=" + ratio.ToString("0.000") + at);
        }

        public void Hide()
        {
            gen++; HideSpinner(); loadingKey = null; HideActorOnly();
        }

        private int gen; private RecoveredServerRole wearing; private GameObject roleRoot; private bool dynamicRole; private string loadingKey; private GameObject spinner;

        // Skin de pago: spinner pequeno en la posicion de la vista previa, PrepareRole (cancelable al elegir otra skin), InstantiateRole + RecoveredRolePlayer idle.
        // Si falla se mantiene la portada estatica (done(false)). Original: RoleDecorBasePart.Load muestra LoadingIndicator en el contenedor del rol; CancelLoad al cambiar.
        public void LoadRole(string key, string rid, RemoteSongFile animation, bool girlRole, Vector2 target, Vector2 offset, Transform spinnerSource, Action<bool> done, RecoveredFrontend fe = null, RecoveredServerRole decorated = null)
        {
            wearing = decorated; if (shown == key && actor != null) { SetDecors(fe, decorated); image.rectTransform.anchoredPosition = Display ? DispPos : Exact ? Vector2.zero : offset; image.enabled = true; done?.Invoke(true); return; }
            if (loadingKey == key) return;
            Hide(); loadingKey = key; spinnerFrom = spinnerSource; int my = gen;
            if (animation == null || string.IsNullOrEmpty(animation.url) || string.IsNullOrEmpty(animation.md5)) { loadingKey = null; Debug.LogWarning("[BBPC.Skins] rol " + rid + " sin animation url/md5; portada estatica"); done?.Invoke(false); return; }
            if (!isActiveAndEnabled) { loadingKey = null; Debug.LogWarning("[BBPC.Skins] vista previa inactiva; portada estatica"); done?.Invoke(false); return; } // StartCoroutine falla en objetos inactivos
            ShowSpinner(spinnerSource, offset);
            ((MonoBehaviour)fe ?? this).StartCoroutine(LoadRoutine(my, key, rid, animation, girlRole, target, offset, done, fe));
        }

        private IEnumerator LoadRoutine(int my, string key, string rid, RemoteSongFile animation, bool girlRole, Vector2 target, Vector2 offset, Action<bool> done, RecoveredFrontend fe)
        {
            string err = null; var t0 = System.Diagnostics.Stopwatch.StartNew();
            yield return RecoveredDynamicRoles.PrepareRole(rid, animation.url, animation.md5, null, e => err = e, () => gen != my, girlRole ? "GF" : "BF");
            if (gen != my) yield break; // cancelado por otra seleccion
            bool ok = false;
            if (err == null)
            {
                string prefab = girlRole ? "gf_play" : "bf_play";
                ok = ShowCore(key, null, prefab, target, offset, girlRole, parent =>
                {   // Content > {rol, decoraciones}
                    var content = new GameObject("Content"); content.transform.SetParent(parent, false); var go = RecoveredDynamicRoles.InstantiateRole(animation.md5, prefab, content.transform); if (go == null) { Destroy(content); return null; }
                    RecoveredIdleReplay.Attach(go, RecoveredRolePlayer.Attach(go)); roleRoot = go; return content;
                });
                if (ok) SetDecors(fe, wearing);
                if (!ok) err = "InstantiateRole/bounds fallo (" + prefab + ")";
            }
            if (gen != my) yield break;
            loadingKey = null; HideSpinner();
            Debug.Log("[BBPC.Skins] rol " + rid + " animado=" + ok + " en " + t0.ElapsedMilliseconds + " ms" + (err != null ? " error=" + err : ""));
            if (!ok) Debug.LogWarning("[BBPC.Skins] rol " + rid + " no cargado, queda la portada estatica: " + err);
            done?.Invoke(ok);
        }

        private void ShowSpinner(Transform source, Vector2 offset)
        {
            HideSpinner(); spinnerFrom = source; if (source == null || transform.parent == null) return;
            spinner = NewSpinner(offset);
        }
        private GameObject NewSpinner(Vector2 offset)
        {
            var spinner = Instantiate(spinnerFrom.gameObject, transform.parent, false); spinner.SetActive(true); spinner.name = "BBPCRoleSpinner";
            if (spinner.GetComponent<RecoveredLoadingIndicator>() == null) spinner.AddComponent<RecoveredLoadingIndicator>();
            foreach (var g in spinner.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            var rt = spinner.transform as RectTransform; if (rt == null) return spinner;
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f); rt.anchoredPosition = offset; rt.localRotation = Quaternion.identity;
            float m = Mathf.Max(rt.rect.width, rt.rect.height); rt.localScale = Vector3.one * (m > 90f ? 90f / m : 1f);
            spinner.transform.SetAsLastSibling(); return spinner;
        }
        private void HideSpinner() { if (spinner != null) { Destroy(spinner); spinner = null; } }

        private void HideActorOnly()
        {
            if (image != null) { image.enabled = false; image.texture = null; }
            if (cam != null) cam.targetTexture = null;
            if (rt != null) { rt.Release(); Destroy(rt); rt = null; }
            if (world != null) { world.SetActive(false); Destroy(world); } /* Destroy es diferido: sin SetActive el actor viejo (mismo mundo 50000,50000, layer 30) se renderiza bajo el nuevo un frame */
            foreach (var s in slots) ClearSlot(s); decorSprites = null; world = actor = roleRoot = null; cam = null; animator = null; shown = null; dynamicRole = false;
        }

        // CustomBfPanel.<Start>b__4, BF branch.
        public void Tap() { if (actor != null) actionTimer = 0; /* CustomBfPanel.<Start>b__4 (0x28BB7E4): actionTimer = 0 antes de PlayAniByIndex */ PlayRandom(true); }

        // CustomBfPanel.Update (0x28BA52C, rama boy): cada 4.78 s PlayAniByIndex(Random.Range(0,4)) SIN sonido.
        private void PlayRandom(bool sound)
        {
            if (dynamicRole) { var rp = actor != null ? actor.GetComponentInChildren<RecoveredRolePlayer>() : null; if (rp != null && !girl) { LastPose = Poses[UnityEngine.Random.Range(0, 4)]; if (!rp.Play(LastPose)) LastPose = null; else { var rr = rp.GetComponent<RecoveredIdleReplay>(); if (rr != null) rr.Restart(); } } if (sound) PlayClick(); return; }
            if (animator == null) return;
            if (girl)
            {
                // GF branch: GirlAnimator.useMove = false, PlayIdleIfNeed, then a random gfAudios clip.
                GirlIdleIfNeed(); LastPose = isLeft ? "IdleLeft" : "IdleRight";
            }
            else
            {
                int index = UnityEngine.Random.Range(0, 4); LastPose = Poses[index];
                int hash = Animator.StringToHash("Base Layer." + Poses[index]);
                if (animator.HasState(0, hash)) animator.Play(hash, 0, 0);
            }
            if (sound) PlayClick();
        }

        private void PlayClick()
        {
            clips = girl ? RecoveredUiConfig.GfClickSound : RecoveredUiConfig.BfClickSound;
            if (clips.Length == 0) return;
            var c = clips[UnityEngine.Random.Range(0, clips.Length)]; source.PlayOneShot(c);
            Debug.Log("[BBPC.Sound] click " + (girl ? "gf" : "bf") + " " + c.name + " variante=" + RecoveredUiConfig.Variant);
        }

        // GirlAnimator.PlayIdleIfNeed 0x2855D64 (useMove = false): with an Idle state it waits for the clip to end, otherwise it always plays.
        private void GirlIdleIfNeed()
        {
            if (hasIdle && animator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f) return;
            // GirlAnimator.PlayIdle 0x2855E40: alternates IdleLeft / IdleRight; isLeft starts false, so the first one is IdleRight.
            if (hasIdle) { animator.Play(idleHash, 0, 0); return; }
            if (isLeft && hasLeft) animator.Play(leftHash, 0, 0);
            else if (hasRight) animator.Play(rightHash, 0, 0);
            else return;
            isLeft = !isLeft;
        }

        private void Update()
        {
            if (actor == null) return;
            if (!girl && !NoActions) { actionTimer += Time.deltaTime; if (actionTimer >= ActionPeriod) { PlayRandom(false); actionTimer = 0; Debug.Log("[BBPC.Skins] auto anim " + LastPose); } }
            if (animator == null) { cam.Render(); return; }
            timer += Time.deltaTime;
            if (timer >= IdlePeriod)
            {
                if (girl) GirlIdleIfNeed();
                else
                {
                    var info = animator.GetCurrentAnimatorStateInfo(0);
                    if ((!startIdle || !info.loop) && info.normalizedTime >= 1f && idleHash != 0) { animator.Play(idleHash, 0, 0); startIdle = true; }
                }
                timer -= IdlePeriod;
            }
            cam.Render();
        }

        private void OnDisable() { Hide(); } // al cerrar Skins/Edit Team no queda el mundo vivo
        private void OnDestroy() { Hide(); }
        private static void SetLayer(GameObject go, int layer) { go.layer = layer; foreach (Transform t in go.transform) SetLayer(t.gameObject, layer); }
    }
}
