using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // IntenseChasingEffectController (PlayRoom.S22Effect, Ghidra IntenseChasingEffectController.c; VA StartPk 0x27D7440 / FinishPk 0x27D79D0 / ExecutePk 0x27D79E8), solo temporada theme 2 (VSGameManager.IsSeason22 0x2A0ECD0).
    // Original: lo llaman PlayRoomPkPresenter.StartPk (tras ShowSlider, si IsSeason22), _FinishPk_d__17 y _ExecutePk_d__18. Aqui los llama RecoveredPkSliders (Show / entrada en Finish / Finish(ph)).
    //  StartPk : mata el tween anterior; Animator.SetBool(Toggle,true); tween de la camara principal (tourPhase+0x38 = mainCamera): Sequence{ DOOrthoSize(5,0); DOOrthoSize(6.5, 2*60/bpm).SetEase(animationCurve) } con SetLoops(-1).
    //            bpm = PlayRoomCenter.Instance+0x50 -> +0x10 -> +0x14 (Nullable<float>; 120 si no hay; si < 100 se duplica). INFERENCIA: ese campo es el bpm del chart (Chart.bpm).
    //  FinishPk: mata el tween de camara. ExecutePk: Animator.SetBool(Toggle,false) + mata el tween.
    // Animator IntenseChasingEffect (controller sharedassets8 #151): estados Idle (clip 1 s, alfa 0 en Frame y Line) y chase (0,8 s, alfa 1; Line cicla 24 sprites windCHASED_vroom a 30 fps en el orden de pptrCurveMapping);
    //   AnyState->chase (Toggle true) y AnyState->Idle (Toggle false), ambas con duracion fija 0,5 s. Hijos del GO (level11 #451): Frame (SpriteRenderer, material Unlit/Flame -> BBPC/Flame, orden 15) y Line (Sprites/Default, orden 14).
    // BGSpeedUpAnimatorCapture (StartPk 0x27D7440: x4 en los Animator de capturedAnimators del fondo que da TourPhase.GetCurrentShowingBg, solo si ese GameObject tiene el componente): NO aplica a S28; los tres fondos tour (android_bg_s28_fallguy/neonpassage/happy) no contienen ningun MonoBehaviour (UnityPy), asi que TryGetComponent falla y es no-op. VSRacePresenter: RecoveredVsRace.
    public sealed class RecoveredIntenseChasing : MonoBehaviour
    {
        private const float LowSize = 5f, HighSize = 6.5f, FadeSec = 0.5f, ClipFps = 30f, ClipLen = 0.8f; // 0x40a00000 / 0x40d00000 (Ghidra), duracion de transicion y clip (typetree)
        private const int Layer = 30; // capa de la escena original del port (RolePresentation.camera.cullingMask = 1<<30)
        private SpriteRenderer frame, line; private Sprite[] lineSprites; private Material flameMat;
        private AnimationCurve curve; private RecoveredFrontend fe;
        private bool toggle, tweening, ready; private float alpha, chaseT, tweenT, tweenDur, prevSize; private Camera cam; private bool hasPrev;

        [System.Serializable] private sealed class Spr { public string file, name; public float ppu; public float[] pivot; }
        [System.Serializable] private sealed class Tex { public string file; public int wrapU; }
        [System.Serializable] private sealed class Meta { public Spr[] lineSprites; public Tex center, noise, voronoi; public Spr frameSprite; }

        // VSGameManager.IsSeason22: CurrentSeasonModel.Theme == 2 (battle/season del servidor: season_theme)
        public static bool IsSeason22(RecoveredFrontend fe)
        {
            if (Debug.isDebugBuild && System.Environment.GetEnvironmentVariable("BBPC_FORCE_THEME") == "2") return true; // solo Development Build: partidas grabadas de S28 con otra temporada en curso
            string raw = fe != null && fe.Services != null ? fe.Services.SeasonRawJson : null; if (string.IsNullOrEmpty(raw)) return false;
            var m = Regex.Match(raw, "\"season_theme\"\\s*:\\s*(\\d+)"); return m.Success && m.Groups[1].Value == "2";
        }

        public static RecoveredIntenseChasing Create(RecoveredFrontend fe)
        {
            if (!IsSeason22(fe)) return null;
            var go = new GameObject("IntenseChasingEffect"); go.layer = Layer; var c = go.AddComponent<RecoveredIntenseChasing>(); c.fe = fe; c.Build(); return c;
        }

        private void Build()
        {
            // animationCurve serializada (level11 #2261): key0 t0 v0 inSlope 2 outSlope 756,7108765 weightedMode Out(2) outWeight 0,00118624; key1 t1 v1 inSlope 1,2593e-7 outSlope 0 weightedMode In(1) inWeight 0,94661921
            curve = new AnimationCurve(new Keyframe(0f, 0f, 2f, 756.7108764648438f, 0f, 0.001186243025586009f), new Keyframe(1f, 1f, 1.2593162068696984e-07f, 0f, 0.9466191530227661f, 0f));
            curve.keys = new[] { SetW(curve[0], WeightedMode.Out), SetW(curve[1], WeightedMode.In) }; curve.preWrapMode = WrapMode.ClampForever; curve.postWrapMode = WrapMode.ClampForever;
            StartCoroutine(Load());
        }
        private static Keyframe SetW(Keyframe k, WeightedMode m) { k.weightedMode = m; return k; }

        private readonly System.Collections.Generic.List<Object> owned = new System.Collections.Generic.List<Object>();
        private Texture2D Png(string dir, string file, bool repeat)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(File.ReadAllBytes(Path.Combine(dir, file)));
            t.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear; owned.Add(t); return t;
        }

        // Precarga repartida (un PNG por frame) para no congelar al montar el VS
        private IEnumerator Load()
        {
            string dir = Path.Combine(Application.streamingAssetsPath, "Recovered606/IntenseChasing");
            Meta meta; try { meta = JsonUtility.FromJson<Meta>(File.ReadAllText(Path.Combine(dir, "meta.json"))); } catch (System.Exception e) { Debug.LogWarning("[BBPC.IntenseChasing] sin assets: " + e.Message); yield break; }
            var center = Png(dir, meta.center.file, meta.center.wrapU == 0); yield return null;
            var noise = Png(dir, meta.noise.file, meta.noise.wrapU == 0); yield return null;
            var vor = Png(dir, meta.voronoi.file, meta.voronoi.wrapU == 0); yield return null;
            lineSprites = new Sprite[meta.lineSprites.Length];
            for (int i = 0; i < lineSprites.Length; i++)
            {
                var s = meta.lineSprites[i]; var t = Png(dir, s.file, false);
                lineSprites[i] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(s.pivot[0], s.pivot[1]), s.ppu, 0, SpriteMeshType.FullRect); lineSprites[i].name = s.name; owned.Add(lineSprites[i]); yield return null;
            }
            // Frame: transform (0,01,0,0) escala (5,2158713; 5,2158713; 1,2828); Line: escala 1,197 (level11 #785/#1001); ambos con color blanco alfa 0 (Idle)
            var fgo = new GameObject("Frame") { layer = Layer }; fgo.transform.SetParent(transform, false); fgo.transform.localPosition = new Vector3(0.01f, 0, 0); fgo.transform.localScale = new Vector3(5.215871334075928f, 5.215871334075928f, 1.2827999591827393f);
            frame = fgo.AddComponent<SpriteRenderer>(); frame.sprite = Sprite.Create(center, new Rect(0, 0, center.width, center.height), new Vector2(meta.frameSprite.pivot[0], meta.frameSprite.pivot[1]), meta.frameSprite.ppu, 0, SpriteMeshType.FullRect);
            var sh = Shader.Find("BBPC/Flame");
            if (sh != null)
            { // material "Flame" (sharedassets8 #9): _MainColor, _Speed.x=16, _Ramp, _StepStart/_StepEnd
                flameMat = new Material(sh); flameMat.SetTexture("_NoiseTex", noise); flameMat.SetTexture("_VoronoiTex", vor); flameMat.SetColor("_MainColor", new Color(0.3353396952152252f, 0.5023077726364136f, 0.9460915327072144f, 1f));
                flameMat.SetVector("_Speed", new Vector4(16f, 0f, 0f, 0f)); flameMat.SetFloat("_Ramp", 0.1289999932050705f); flameMat.SetFloat("_StepStart", 0.5009999871253967f); flameMat.SetFloat("_StepEnd", 0.8109999895095825f); frame.sharedMaterial = flameMat;
            }
            else Debug.LogWarning("[BBPC.IntenseChasing] shader BBPC/Flame no encontrado");
            frame.sortingOrder = 15; frame.color = new Color(1, 1, 1, 0);
            var lgo = new GameObject("Line") { layer = Layer }; lgo.transform.SetParent(transform, false); lgo.transform.localScale = Vector3.one * 1.1970000267028809f;
            line = lgo.AddComponent<SpriteRenderer>(); line.sprite = lineSprites[0]; line.sortingOrder = 14; line.color = new Color(1, 1, 1, 0);
            frame.enabled = line.enabled = false; ready = true;
            Debug.Log("[BBPC.IntenseChasing] montado: " + lineSprites.Length + " sprites Line, Flame=" + (flameMat != null));
        }

        private Camera Cam() { if (cam == null && fe != null && fe.PlayRoom != null && fe.PlayRoom.Roles != null) cam = fe.PlayRoom.Roles.SceneCamera; return cam; }

        public void StartPk()
        {
            KillTween(false); toggle = true; chaseT = 0f; var c = Cam();
            if (c != null && transform.parent == null && c.transform.parent != null) { transform.SetParent(c.transform.parent, false); transform.localPosition = Vector3.zero; }
            // bpm: PlayRoomCenter+0x50 (ResourceWrapper) -> +0x10 (BeatmapModel) -> +0x14 = BeatmapModel.<Bpm> (dump.cs 186141/186508/182446); sin dato 120, <100 se duplica (Ghidra 0x27D77A0)
            float bpm = 120f; try { var ch = fe.PlayRoom.Content.Chart; if (ch != null && ch.bpm > 0) { bpm = ch.bpm; if (bpm < 100f) bpm *= 2f; } } catch { }
            tweenDur = 60f / bpm + 60f / bpm; tweenT = 0f;
            if (c != null) { prevSize = c.orthographicSize; c.orthographicSize = LowSize; tweening = true; } // DOOrthoSize(5, 0) del Sequence
            Debug.Log("[BBPC.IntenseChasing] StartPk bpm=" + bpm + " dur=" + tweenDur + " cam=" + (c != null ? prevSize.ToString("F2") : "null"));
        }
        public void FinishPk() { KillTween(true); }
        public void ExecutePk() { toggle = false; KillTween(true); }

        private void KillTween(bool restore)
        {
            tweening = false; // Ghidra (FinishPk 0x27D79D0 / ExecutePk 0x27D79E8): solo Kill del tween (+ SetBool Toggle=false en ExecutePk); ninguna clase llama set_orthographicSize para restaurar: la camara se queda en el valor del instante del Kill.
        }

        private void Update()
        {
            if (!ready) return;
            if (tweening && Cam() != null) { tweenT += Time.deltaTime; if (tweenT >= tweenDur) tweenT -= tweenDur; cam.orthographicSize = LowSize + (HighSize - LowSize) * curve.Evaluate(tweenT / tweenDur); } // SetLoops(-1): reinicia en 5 y sube a 6,5 con la curva
            alpha = Mathf.MoveTowards(alpha, toggle ? 1f : 0f, Time.deltaTime / FadeSec);
            bool on = alpha > 0f; frame.enabled = line.enabled = on; if (!on) return;
            if (toggle || alpha > 0f) { chaseT += Time.deltaTime; line.sprite = lineSprites[Mathf.FloorToInt((chaseT % ClipLen) * ClipFps) % lineSprites.Length]; }
            var col = new Color(1, 1, 1, alpha); frame.color = col; line.color = col;
        }

        private void OnDestroy() { KillTween(true); foreach (var o in owned) if (o != null) Destroy(o); owned.Clear(); if (flameMat != null) Destroy(flameMat); }
    }
}
