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
        private const float Pad = 1.3f, IdlePeriod = .5f, Fill = 1.15f;
        private static readonly string[] Poses = { "left_success", "down_success", "up_success", "right_success" };
        private RawImage image; private GameObject world, actor; private Camera cam; private RenderTexture rt; private Animator animator;
        private AudioSource source; private AudioClip[] clips = new AudioClip[0];
        private float timer; private bool startIdle; private int idleHash, leftHash, rightHash; private string shown;
        private bool girl, isLeft, hasIdle, hasLeft, hasRight;
        private static bool warnedClips;

        public bool Active => actor != null;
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
        public bool Show(string key, string bundle, string prefabName, Vector2 target, Vector2 offset = default, bool girlRole = false)
        {
            image.rectTransform.anchoredPosition = offset;
            if (actor != null && shown == key) { image.enabled = true; return true; }
            Hide();
            var prefab = Resources.Load<GameObject>(RecoveredRoleAssets.PrefabResource(bundle, prefabName));
            if (prefab == null) return false;
            world = new GameObject("BBPC skin preview world"); world.transform.position = new Vector3(50000, 50000, 0);
            actor = Instantiate(prefab, world.transform, false); SetLayer(actor, 30);
            animator = actor.GetComponentInChildren<Animator>();
            var renderers = actor.GetComponentsInChildren<SpriteRenderer>(true);
            bool any = false; Bounds b = default;
            foreach (var r in renderers) if (r.enabled && r.sprite != null) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            if (animator == null || !any) { Hide(); return false; }
            idleHash = Animator.StringToHash("Base Layer.idle");
            if (!animator.HasState(0, idleHash)) idleHash = 0;
            // GirlAnimator.Start 0x2855B24: hasIdle / hasLeft / hasRight come from the controller (here: its states).
            girl = girlRole; isLeft = false; hasIdle = idleHash != 0;
            leftHash = Animator.StringToHash("Base Layer.IdleLeft"); rightHash = Animator.StringToHash("Base Layer.IdleRight");
            hasLeft = animator.HasState(0, leftHash); hasRight = animator.HasState(0, rightHash);
            animator.Update(0);
            var camGo = new GameObject("camera", typeof(Camera)); camGo.transform.SetParent(world.transform, false);
            cam = camGo.GetComponent<Camera>(); cam.enabled = false; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0); cam.cullingMask = 1 << 30;
            cam.transform.position = new Vector3(b.center.x, b.center.y, -10);
            float aspect = Mathf.Max(.1f, target.x / Mathf.Max(1f, target.y));
            cam.orthographicSize = Mathf.Max(b.size.y * .5f, b.size.x * .5f / aspect) * Pad;
            rt = new RenderTexture(Mathf.Max(64, Mathf.RoundToInt(512 * aspect)), 512, 16, RenderTextureFormat.ARGB32) { name = "BBPC skin preview" }; rt.Create();
            cam.targetTexture = rt;
            // Canvas units per world unit so the sprite bounds fit the target box; the texture shows 'cam.orthographicSize' around them.
            // Sprite bounds include transparent margins; Fill compensates so the visible character measures ~20% x 12% like the original.
            float scale = Fill * Mathf.Min(target.y / Mathf.Max(.01f, b.size.y), target.x / Mathf.Max(.01f, b.size.x));
            image.texture = rt; image.rectTransform.sizeDelta = new Vector2(2 * cam.orthographicSize * aspect, 2 * cam.orthographicSize) * scale;
            image.enabled = true;
            string folder = girl ? "GfClick" : "BfClick";
            clips = Resources.LoadAll<AudioClip>("RecoveredSkins606/" + folder);
            if (clips.Length == 0 && !warnedClips) { warnedClips = true; Debug.LogWarning("[BBPC.Skins] Faltan los AudioClip de GameUIConfig (" + folder + "); el toque no suena. Exportar a Resources/RecoveredSkins606/" + folder + "."); }
            shown = key; timer = 0; startIdle = false; LastPose = null;
            cam.Render();
            return true;
        }

        public void Hide()
        {
            if (image != null) { image.enabled = false; image.texture = null; }
            if (cam != null) cam.targetTexture = null;
            if (rt != null) { rt.Release(); Destroy(rt); rt = null; }
            if (world != null) Destroy(world);
            world = actor = null; cam = null; animator = null; shown = null;
        }

        // CustomBfPanel.<Start>b__4, BF branch.
        public void Tap()
        {
            if (animator == null) return;
            if (girl)
            {
                // GF branch: GirlAnimator.useMove = false, PlayIdleIfNeed, then a random gfAudios clip.
                GirlIdleIfNeed(); LastPose = isLeft ? "IdleLeft" : "IdleRight";
            }
            else
            {
                int index = Random.Range(0, 4); LastPose = Poses[index];
                int hash = Animator.StringToHash("Base Layer." + Poses[index]);
                if (animator.HasState(0, hash)) animator.Play(hash, 0, 0);
            }
            if (clips.Length > 0) source.PlayOneShot(clips[Random.Range(0, clips.Length)]);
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
            if (actor == null || animator == null) return;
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

        private void OnDestroy() { Hide(); }
        private static void SetLayer(GameObject go, int layer) { go.layer = layer; foreach (Transform t in go.transform) SetLayer(t.gameObject, layer); }
    }
}
