using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Efectos del icono de rango (RankBar/RankEffectController y GodImage/BallImage/Partical): ParticleSystems del prefab VersusPanel
    // (data.unity3d/sharedassets3, volcados completos con UnityPy en StreamingAssets/Recovered606/RankEffects/*.json).
    // El original los dibuja con UIParticle (Coffee): simula los ParticleSystem, hornea la malla (ParticleSystemRenderer.BakeMesh) y la
    // pinta con CanvasRenderer en el orden de m_Particles, escala 'm_Scale3D' (150) unidades de canvas por unidad de particula,
    // material UI/Default (todos los materiales apuntan a builtin 10770). Aqui: misma tecnica, un CanvasRenderer por sistema.
    // Env BBPC_FORCE_RANK=<n> (solo Development Build): fuerza el rango visual (VS/season/record) para capturas.
    public static class RecoveredParticleBuilder
    {
        static readonly Dictionary<string, Dictionary<string, object>> docs = new Dictionary<string, Dictionary<string, object>>();
        static Dictionary<string, object> materials;
        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
        static Mesh auraMesh;
        static Camera bakeCamera;
        static int simSlot;

        static string Dir { get { return Path.Combine(Application.streamingAssetsPath, "Recovered606/RankEffects"); } }

        // ---- Hooks -------------------------------------------------------------------------------------------------------
        static readonly int[] CycleSeq = { 800, 400, 500, 550, 600, 700 }; static int cycle; // BBPC_FORCE_RANK=cycle: cada llamada devuelve el siguiente rango (lista de recompensas con todos los efectos)
        public static int ForcedRank(int rank)
        {
            if (!Debug.isDebugBuild) return rank;
            var e = Environment.GetEnvironmentVariable("BBPC_FORCE_RANK");
            if (e == "cycle") { int cv = CycleSeq[cycle++ % CycleSeq.Length]; Debug.Log("[BBPC.RankFx] BBPC_FORCE_RANK=cycle -> " + cv); return cv; }
            int v; if (!string.IsNullOrEmpty(e) && int.TryParse(e, out v) && v > 0) { Debug.Log("[BBPC.RankFx] BBPC_FORCE_RANK=" + v + " (real " + rank + ")"); return v; }
            return rank;
        }

        // RankEffectController.TryActivityEffect(ranks) 0x272A450: 400 -> platinumEffect "1", 500/550 -> diamond "2", 600/800 -> master "3", 700 -> legend "4".
        public static string EffectNodeForRank(int rank) { return rank == 400 ? "1" : rank == 500 || rank == 550 ? "2" : rank == 600 || rank == 800 ? "3" : rank == 700 ? "4" : null; }

        // Efecto del rango sobre el icono (hermano ANTERIOR de RankImageComponent => detras del icono).
        public static void ApplyRankEffect(Transform rec, int rank, float scale3D = 0f)
        {
            if (rec == null) return;
            string on = EffectNodeForRank(rank);
            foreach (Transform c in rec) c.gameObject.SetActive(false);
            if (on != null) { var t = rec.Find(on); if (t != null) t.gameObject.SetActive(true); }
            var parent = rec.parent; if (parent == null) return;
            foreach (var n in new[] { "1", "2", "3", "4" })
            {
                var h = parent.Find("BBPC_RankFx_" + n);
                if (n == on)
                {
                    if (h == null) { var hg = BuildHolder(parent, "BBPC_RankFx_" + n, "effects", n, rec, scale3D); h = hg != null ? hg.transform : null; }
                    if (h != null) h.gameObject.SetActive(true);
                }
                else if (h != null) h.gameObject.SetActive(false);
            }
        }

        // GodImage/BallImage/Partical (rank >= 800): hijo de BallImage, por encima de GodImage/Hands/Ball y por debajo de NumText (jerarquia original).
        public static void ApplyGodParticles(Transform god, float scale3D = 0f)
        {
            if (god == null) return;
            var ball = god.Find("BallImage"); if (ball == null) return;
            if (ball.Find("BBPC_RankFx") != null) return;
            BuildHolder(ball, "BBPC_RankFx", "god", null, null, scale3D);
        }

        // ---- Holder + Fx --------------------------------------------------------------------------------------------------
        static GameObject BuildHolder(Transform parent, string name, string set, string sub, Transform anchorFrom, float scale3D)
        {
            GameObject go = null;
            try
            {
                go = new GameObject(name, typeof(RectTransform));
                go.layer = parent.gameObject.layer; var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = Vector2.zero; rt.localScale = Vector3.one; rt.anchoredPosition = Vector2.zero;
                if (anchorFrom != null)
                {
                    var src = anchorFrom as RectTransform;
                    if (src != null) { rt.anchorMin = src.anchorMin; rt.anchorMax = src.anchorMax; rt.pivot = src.pivot; rt.anchoredPosition = src.anchoredPosition; }
                    rt.SetSiblingIndex(anchorFrom.GetSiblingIndex() + 1);
                }
                var fx = go.AddComponent<RecoveredRankFx>();
                fx.Build(set, sub, scale3D);
                return go;
            }
            catch (Exception ex) { Debug.LogWarning("[BBPC.RankFx] holder " + set + "/" + sub + " fallo: " + ex); if (go != null) { go.SetActive(false); UnityEngine.Object.Destroy(go); } return null; }
        }

        internal static Dictionary<string, object> Doc(string set)
        {
            Dictionary<string, object> d;
            if (!docs.TryGetValue(set, out d)) { d = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(Path.Combine(Dir, set + ".json"), Encoding.UTF8)); docs[set] = d; }
            return d;
        }

        // Crea la jerarquia de ParticleSystem (fuera del canvas, renderers desactivados: solo se hornea) y devuelve (ps, renderer) en orden de dibujo.
        internal static List<KeyValuePair<ParticleSystem, ParticleSystemRenderer>> BuildSystems(string set, string sub, Transform simRoot, out float scale3D)
        {
            var doc = Doc(set);
            var ui = (Dictionary<string, object>)doc["uiParticle"];
            var s3 = (Dictionary<string, object>)ui["scale3D"]; scale3D = F(s3, "x");
            var nodes = new Dictionary<string, Dictionary<string, object>>();
            foreach (var o in (List<object>)doc["nodes"]) { var n = (Dictionary<string, object>)o; nodes[(string)n["path"]] = n; }
            var gos = new Dictionary<string, GameObject>();
            var list = new List<string>(nodes.Keys);
            list.Sort((a, b) => a.Split('/').Length.CompareTo(b.Split('/').Length));
            foreach (var path in list)
            {
                if (sub != null && path != sub && !path.StartsWith(sub + "/")) continue;
                var n = nodes[path]; int cut = path.LastIndexOf('/');
                Transform par = cut < 0 ? simRoot : gos[path.Substring(0, cut)].transform;
                var go = new GameObject(cut < 0 ? path : path.Substring(cut + 1), typeof(ParticleSystem));
                go.transform.SetParent(par, false);
                var tr = (Dictionary<string, object>)n["transform"];
                go.transform.localPosition = V3(tr, "m_LocalPosition"); go.transform.localRotation = Q(tr, "m_LocalRotation"); go.transform.localScale = V3(tr, "m_LocalScale");
                gos[path] = go;
            }
            var result = new List<KeyValuePair<ParticleSystem, ParticleSystemRenderer>>();
            foreach (var o in (List<object>)doc["drawOrder"])
            {
                var path = (string)o; GameObject go;
                if (!gos.TryGetValue(path, out go)) continue;
                var n = nodes[path]; var ps = go.GetComponent<ParticleSystem>(); var psr = go.GetComponent<ParticleSystemRenderer>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ApplySystem(ps, (Dictionary<string, object>)n["particleSystem"], path);
                ApplyRenderer(psr, (Dictionary<string, object>)n["renderer"]);
                result.Add(new KeyValuePair<ParticleSystem, ParticleSystemRenderer>(ps, psr));
            }
            return result;
        }

        internal static Camera BakeCamera()
        {
            if (bakeCamera == null)
            {
                var go = new GameObject("BBPC_RankFxBakeCam") { hideFlags = HideFlags.HideAndDontSave };
                bakeCamera = go.AddComponent<Camera>(); bakeCamera.enabled = false; bakeCamera.orthographic = true;
                // maxParticleSize es relativo al viewport: ortho grande para no recortar (UIParticle hornea con su propia camara).
                bakeCamera.orthographicSize = 50f; bakeCamera.nearClipPlane = 0.01f; bakeCamera.farClipPlane = 100f;
            }
            return bakeCamera;
        }

        // Sin offset: los renderers estan desactivados (solo se hornea), asi que no se ve nada en la camara principal.
        internal static Vector3 NextSimOffset() { return Vector3.zero; }

        internal static Material MakeMaterial(string materialName)
        {
            if (materials == null) materials = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(Path.Combine(Dir, "materials.json"), Encoding.UTF8));
            var m = (Dictionary<string, object>)materials[materialName];
            // Todos los materiales usan builtin_extra 10770 (always-included en GraphicsSettings) = Legacy Shaders/Particles/Additive:
            // Blend SrcAlpha One, color = 2 * vertexColor * _TintColor * tex (los _TintColor 0.5 son neutros). UI/Default (alpha blend) no replicaba el brillo aditivo.
            var sh = materialName == "Default-Particle" ? Shader.Find("Legacy Shaders/Particles/Alpha Blended Premultiply") : null; if (sh == null) sh = Shader.Find("BBPC/ParticleAdditiveUI") ?? Shader.Find("Legacy Shaders/Particles/Additive"); if (sh == null) { Debug.LogWarning("[BBPC.RankFx] Particles/Additive no encontrado; fallback UI/Default"); sh = Shader.Find("UI/Default"); }
            var mat = new Material(sh) { name = "BBPC_RankFx_" + materialName };
            var texList = (List<object>)m["tex"];
            foreach (var o in texList)
            {
                var t = (Dictionary<string, object>)o; if ((string)t["prop"] != "_MainTex" || t["name"] == null) continue;
                mat.mainTexture = Tex((string)t["name"]);
                var sc = (Dictionary<string, object>)t["scale"]; var of = (Dictionary<string, object>)t["offset"];
                mat.mainTextureScale = new Vector2(F(sc, "x"), F(sc, "y")); mat.mainTextureOffset = new Vector2(F(of, "x"), F(of, "y"));
            }
            foreach (var o in (List<object>)m["colors"]) { var kv = (List<object>)o; string cn = (string)kv[0]; if (mat.HasProperty("_TintColor") ? cn == "_TintColor" : cn == "_Color") mat.SetColor(mat.HasProperty("_TintColor") ? "_TintColor" : "_Color", Col((Dictionary<string, object>)kv[1])); }
            return mat;
        }

        static Texture2D Tex(string name)
        {
            Texture2D t;
            if (texCache.TryGetValue(name, out t) && t != null) return t;
            t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.name = name;
            t.LoadImage(File.ReadAllBytes(Path.Combine(Dir, "Textures/" + name + ".png")), true);
            t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear; texCache[name] = t; return t;
        }

        // Mesh por referencia del typetree: ext file 2 = resources.assets (532 = ETFX_AuraVerticalCentered, nodos 'god/Cutters');
        // ext file 3 = 'Library/unity default resources' (10210 = Quad integrado, nodo '2' de RankEffectController: grab2).
        static Mesh quadMesh;
        static Mesh BuiltinQuad()
        {
            if (quadMesh != null) return quadMesh;
            quadMesh = new Mesh { name = "Quad" }; // identico al Quad de Unity: +-0.5 en XY, normal -Z
            quadMesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0) };
            quadMesh.normals = new[] { new Vector3(0, 0, -1), new Vector3(0, 0, -1), new Vector3(0, 0, -1), new Vector3(0, 0, -1) };
            quadMesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            quadMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 }; quadMesh.RecalculateBounds(); return quadMesh;
        }

        static Mesh MeshFor(Dictionary<string, object> meshRef)
        {
            if (meshRef != null && meshRef.ContainsKey("pid") && I(meshRef, "pid") == 10210) return BuiltinQuad();
            if (meshRef != null && meshRef.ContainsKey("pid") && I(meshRef, "pid") == 10207) { var sph = Resources.GetBuiltinResource<Mesh>("Sphere.fbx"); if (sph != null) return sph; } // Clouds (level18 WinParticle): malla Sphere de unity default resources
            return AuraMesh();
        }

        static Mesh AuraMesh()
        {
            if (auraMesh != null) return auraMesh;
            var d = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(Path.Combine(Dir, "mesh_ETFX_AuraVerticalCentered.json"), Encoding.UTF8));
            var v = (List<object>)d["vertices"]; var uv = (List<object>)d["uv0"]; var idx = (List<object>)d["indices"];
            var verts = new Vector3[v.Count / 3]; for (int i = 0; i < verts.Length; i++) verts[i] = new Vector3(Fl(v[i * 3]), Fl(v[i * 3 + 1]), Fl(v[i * 3 + 2]));
            var uvs = new Vector2[uv.Count / 2]; for (int i = 0; i < uvs.Length; i++) uvs[i] = new Vector2(Fl(uv[i * 2]), Fl(uv[i * 2 + 1]));
            var tri = new int[idx.Count]; for (int i = 0; i < tri.Length; i++) tri[i] = (int)Fl(idx[i]);
            auraMesh = new Mesh { name = "ETFX_AuraVerticalCentered", vertices = verts, uv = uvs, triangles = tri };
            auraMesh.RecalculateNormals(); auraMesh.RecalculateBounds(); return auraMesh;
        }

        // ---- ParticleSystem (typetree -> API) -----------------------------------------------------------------------------------
        static readonly HashSet<string> mapped = new HashSet<string> { "InitialModule", "EmissionModule", "ShapeModule", "SizeModule", "RotationModule", "ColorModule", "UVModule", "ClampVelocityModule", "VelocityModule", "NoiseModule", "TrailModule" };
        // SubModule necesita la jerarquia (emisor hijo): lo aplica RecoveredStageParticles.Attach (sub = true mientras llama); otros consumidores lo siguen avisando.
        internal static bool subExternal;

        static void ApplySystem(ParticleSystem ps, Dictionary<string, object> d, string path)
        {
            var main = ps.main;
            main.duration = F(d, "lengthInSec"); main.loop = B(d, "looping"); main.prewarm = B(d, "prewarm"); main.playOnAwake = false;
            main.startDelay = Curve(D(d, "startDelay")); main.useUnscaledTime = B(d, "useUnscaledTime");
            main.simulationSpeed = F(d, "simulationSpeed"); main.scalingMode = (ParticleSystemScalingMode)I(d, "scalingMode");
            int mv = I(d, "moveWithTransform"); main.simulationSpace = mv == 1 ? ParticleSystemSimulationSpace.World : mv == 2 ? ParticleSystemSimulationSpace.Custom : ParticleSystemSimulationSpace.Local;
            // UIParticle hornea cada frame: los sistemas fuera de vista no deben pausarse (el renderer esta desactivado).
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var im = D(d, "InitialModule");
            main.maxParticles = I(im, "maxNumParticles");
            main.startLifetime = Curve(D(im, "startLifetime")); main.startSpeed = Curve(D(im, "startSpeed")); main.startColor = Grad(D(im, "startColor"));
            if (B(im, "size3D")) { main.startSize3D = true; main.startSizeX = Curve(D(im, "startSize")); main.startSizeY = Curve(D(im, "startSizeY")); main.startSizeZ = Curve(D(im, "startSizeZ")); }
            else main.startSize = Curve(D(im, "startSize"));
            if (B(im, "rotation3D")) { main.startRotation3D = true; main.startRotationX = Curve(D(im, "startRotationX")); main.startRotationY = Curve(D(im, "startRotationY")); main.startRotationZ = Curve(D(im, "startRotation")); }
            else main.startRotation = Curve(D(im, "startRotation"));
            main.flipRotation = F(im, "randomizeRotationDirection"); main.gravityModifier = Curve(D(im, "gravityModifier"));
            main.gravitySource = (ParticleSystemGravitySource)I(im, "gravitySource");
            main.emitterVelocityMode = (ParticleSystemEmitterVelocityMode)I(d, "emitterVelocityMode");
            ps.useAutoRandomSeed = B(d, "autoRandomSeed");

            // Emision + bursts.
            var em = D(d, "EmissionModule"); var emm = ps.emission; emm.enabled = B(em, "enabled");
            emm.rateOverTime = Curve(D(em, "rateOverTime")); emm.rateOverDistance = Curve(D(em, "rateOverDistance"));
            var bl = (List<object>)em["m_Bursts"]; var bursts = new ParticleSystem.Burst[bl.Count];
            for (int i = 0; i < bursts.Length; i++)
            {
                var b = (Dictionary<string, object>)bl[i];
                bursts[i] = new ParticleSystem.Burst(F(b, "time"), Curve(D(b, "countCurve")), I(b, "cycleCount"), F(b, "repeatInterval")) { probability = F(b, "probability") };
            }
            emm.SetBursts(bursts);

            // Shape.
            var sh = D(d, "ShapeModule"); var shm = ps.shape; shm.enabled = B(sh, "enabled");
            shm.shapeType = (ParticleSystemShapeType)I(sh, "type"); shm.angle = F(sh, "angle"); shm.length = F(sh, "length");
            shm.boxThickness = V3(sh, "boxThickness"); shm.radiusThickness = F(sh, "radiusThickness"); shm.donutRadius = F(sh, "donutRadius");
            shm.position = V3(sh, "m_Position"); shm.rotation = V3(sh, "m_Rotation"); shm.scale = V3(sh, "m_Scale");
            shm.alignToDirection = B(sh, "alignToDirection"); shm.randomDirectionAmount = F(sh, "randomDirectionAmount");
            shm.sphericalDirectionAmount = F(sh, "sphericalDirectionAmount"); shm.randomPositionAmount = F(sh, "randomPositionAmount");
            var rad = D(sh, "radius"); shm.radius = F(rad, "value"); shm.radiusMode = (ParticleSystemShapeMultiModeValue)I(rad, "mode"); shm.radiusSpread = F(rad, "spread"); shm.radiusSpeed = Curve(D(rad, "speed"));
            var arc = D(sh, "arc"); shm.arc = F(arc, "value"); shm.arcMode = (ParticleSystemShapeMultiModeValue)I(arc, "mode"); shm.arcSpread = F(arc, "spread"); shm.arcSpeed = Curve(D(arc, "speed"));

            // Size over lifetime.
            var sz = D(d, "SizeModule"); var szm = ps.sizeOverLifetime; szm.enabled = B(sz, "enabled");
            szm.separateAxes = B(sz, "separateAxes");
            if (szm.separateAxes) { szm.x = Curve(D(sz, "curve")); szm.y = Curve(D(sz, "y")); szm.z = Curve(D(sz, "z")); } else szm.size = Curve(D(sz, "curve"));

            // Rotation over lifetime (radianes, igual que la API).
            var ro = D(d, "RotationModule"); var rom = ps.rotationOverLifetime; rom.enabled = B(ro, "enabled");
            rom.separateAxes = B(ro, "separateAxes");
            if (rom.separateAxes) { rom.x = Curve(D(ro, "x")); rom.y = Curve(D(ro, "y")); }
            rom.z = Curve(D(ro, "curve"));

            // Color over lifetime.
            var co = D(d, "ColorModule"); var com = ps.colorOverLifetime; com.enabled = B(co, "enabled"); com.color = Grad(D(co, "gradient"));

            // Texture sheet animation.
            var uv = D(d, "UVModule"); var uvm = ps.textureSheetAnimation; uvm.enabled = B(uv, "enabled");
            if (uvm.enabled)
            {
                uvm.mode = (ParticleSystemAnimationMode)I(uv, "mode"); uvm.timeMode = (ParticleSystemAnimationTimeMode)I(uv, "timeMode"); uvm.fps = F(uv, "fps");
                uvm.frameOverTime = Curve(D(uv, "frameOverTime")); uvm.startFrame = Curve(D(uv, "startFrame"));
                var sr = D(uv, "speedRange"); uvm.speedRange = new Vector2(F(sr, "x"), F(sr, "y"));
                uvm.numTilesX = I(uv, "tilesX"); uvm.numTilesY = I(uv, "tilesY"); uvm.animation = (ParticleSystemAnimationType)I(uv, "animationType");
                uvm.rowIndex = I(uv, "rowIndex"); uvm.cycleCount = Mathf.Max(1, Mathf.RoundToInt(F(uv, "cycles")));
                uvm.uvChannelMask = (UnityEngine.Rendering.UVChannelFlags)I(uv, "uvChannelMask"); uvm.rowMode = (ParticleSystemAnimationRowMode)I(uv, "rowMode");
                uvm.flipU = F(uv, "flipU"); uvm.flipV = F(uv, "flipV");
            }

            // ClampVelocityModule = LimitVelocityOverLifetime.
            var cv = D(d, "ClampVelocityModule"); var lvm = ps.limitVelocityOverLifetime; lvm.enabled = B(cv, "enabled");
            if (lvm.enabled)
            {
                lvm.separateAxes = B(cv, "separateAxis");
                if (lvm.separateAxes) { lvm.limitX = Curve(D(cv, "x")); lvm.limitY = Curve(D(cv, "y")); lvm.limitZ = Curve(D(cv, "z")); } else lvm.limit = Curve(D(cv, "magnitude"));
                lvm.dampen = F(cv, "dampen"); lvm.drag = Curve(D(cv, "drag")); lvm.multiplyDragByParticleSize = B(cv, "multiplyDragByParticleSize"); lvm.multiplyDragByParticleVelocity = B(cv, "multiplyDragByParticleVelocity");
                lvm.space = B(cv, "inWorldSpace") ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            }

            // VelocityModule = VelocityOverLifetime (x/y/z, orbital*, radial, speedModifier; inWorldSpace). La API exige el mismo modo en x/y/z y en orbitales.
            var ve = D(d, "VelocityModule");
            if (B(ve, "enabled"))
            {
                try
                {
                    var vom = ps.velocityOverLifetime; vom.enabled = true;
                    vom.x = Curve(D(ve, "x")); vom.y = Curve(D(ve, "y")); vom.z = Curve(D(ve, "z"));
                    vom.orbitalX = Curve(D(ve, "orbitalX")); vom.orbitalY = Curve(D(ve, "orbitalY")); vom.orbitalZ = Curve(D(ve, "orbitalZ"));
                    vom.orbitalOffsetX = Curve(D(ve, "orbitalOffsetX")); vom.orbitalOffsetY = Curve(D(ve, "orbitalOffsetY")); vom.orbitalOffsetZ = Curve(D(ve, "orbitalOffsetZ"));
                    vom.radial = Curve(D(ve, "radial")); vom.speedModifier = Curve(D(ve, "speedModifier"));
                    vom.space = B(ve, "inWorldSpace") ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
                }
                catch (Exception ex) { Debug.LogWarning("[BBPC.RankFx] " + path + ": VelocityModule " + ex.Message); }
            }

            // NoiseModule = NoiseModule de la API (strength por eje si separateAxes; remap por eje; octaves -> octaveCount).
            var nz = D(d, "NoiseModule");
            if (B(nz, "enabled"))
            {
                try
                {
                    var nm = ps.noise; nm.enabled = true; nm.separateAxes = B(nz, "separateAxes");
                    if (nm.separateAxes) { nm.strengthX = Curve(D(nz, "strength")); nm.strengthY = Curve(D(nz, "strengthY")); nm.strengthZ = Curve(D(nz, "strengthZ")); nm.remapX = Curve(D(nz, "remap")); nm.remapY = Curve(D(nz, "remapY")); nm.remapZ = Curve(D(nz, "remapZ")); }
                    else { nm.strength = Curve(D(nz, "strength")); nm.remap = Curve(D(nz, "remap")); }
                    nm.frequency = F(nz, "frequency"); nm.damping = B(nz, "damping"); nm.octaveCount = Mathf.Clamp(I(nz, "octaves"), 1, 4);
                    nm.octaveMultiplier = F(nz, "octaveMultiplier"); nm.octaveScale = F(nz, "octaveScale"); nm.quality = (ParticleSystemNoiseQuality)I(nz, "quality");
                    nm.scrollSpeed = Curve(D(nz, "scrollSpeed")); nm.remapEnabled = B(nz, "remapEnabled");
                    nm.positionAmount = Curve(D(nz, "positionAmount")); nm.rotationAmount = Curve(D(nz, "rotationAmount")); nm.sizeAmount = Curve(D(nz, "sizeAmount"));
                }
                catch (Exception ex) { Debug.LogWarning("[BBPC.RankFx] " + path + ": NoiseModule " + ex.Message); }
            }

            // TrailModule = TrailModule de la API (el material de la estela es m_Materials[1] del renderer: lo pone el consumidor).
            var tm0 = D(d, "TrailModule");
            if (B(tm0, "enabled"))
            {
                try
                {
                    var tm = ps.trails; tm.enabled = true; tm.mode = (ParticleSystemTrailMode)I(tm0, "mode"); tm.ratio = F(tm0, "ratio"); tm.lifetime = Curve(D(tm0, "lifetime"));
                    tm.minVertexDistance = F(tm0, "minVertexDistance"); tm.textureMode = (ParticleSystemTrailTextureMode)I(tm0, "textureMode"); tm.ribbonCount = Mathf.Max(1, I(tm0, "ribbonCount"));
                    tm.shadowBias = F(tm0, "shadowBias"); tm.worldSpace = B(tm0, "worldSpace"); tm.dieWithParticles = B(tm0, "dieWithParticles");
                    tm.sizeAffectsWidth = B(tm0, "sizeAffectsWidth"); tm.sizeAffectsLifetime = B(tm0, "sizeAffectsLifetime"); tm.inheritParticleColor = B(tm0, "inheritParticleColor");
                    tm.generateLightingData = B(tm0, "generateLightingData"); tm.splitSubEmitterRibbons = B(tm0, "splitSubEmitterRibbons"); tm.attachRibbonsToTransform = B(tm0, "attachRibbonsToTransform");
                    tm.colorOverLifetime = Grad(D(tm0, "colorOverLifetime")); tm.widthOverTrail = Curve(D(tm0, "widthOverTrail")); tm.colorOverTrail = Grad(D(tm0, "colorOverTrail"));
                }
                catch (Exception ex) { Debug.LogWarning("[BBPC.RankFx] " + path + ": TrailModule " + ex.Message); }
            }

            // Modulos que existen en el typetree y estan activos pero este builder no mapea: avisar (no inventar).
            foreach (var kv in d)
            {
                var md = kv.Value as Dictionary<string, object>;
                if (md != null && kv.Key.EndsWith("Module") && !mapped.Contains(kv.Key) && !(subExternal && kv.Key == "SubModule") && md.ContainsKey("enabled") && B(md, "enabled"))
                    Debug.LogWarning("[BBPC.RankFx] " + path + ": modulo activo sin mapear " + kv.Key);
            }
        }

        static void ApplyRenderer(ParticleSystemRenderer r, Dictionary<string, object> d)
        {
            r.renderMode = (ParticleSystemRenderMode)I(d, "m_RenderMode"); r.alignment = (ParticleSystemRenderSpace)I(d, "m_RenderAlignment");
            r.sortMode = (ParticleSystemSortMode)I(d, "m_SortMode"); r.minParticleSize = F(d, "m_MinParticleSize"); r.maxParticleSize = F(d, "m_MaxParticleSize");
            r.pivot = V3(d, "m_Pivot"); r.flip = V3(d, "m_Flip"); r.normalDirection = F(d, "m_NormalDirection");
            r.velocityScale = F(d, "m_VelocityScale"); r.lengthScale = F(d, "m_LengthScale"); r.allowRoll = B(d, "m_AllowRoll");
            if (r.renderMode == ParticleSystemRenderMode.Mesh) r.mesh = MeshFor(D(d, "m_Mesh"));
            r.enabled = false; // solo se hornea; se dibuja via CanvasRenderer
        }

        // ---- Conversion de tipos ----------------------------------------------------------------------------------------------
        static Dictionary<string, object> D(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) ? o as Dictionary<string, object> : null; }
        internal static float F(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? Fl(o) : 0f; }
        static float Fl(object o) { if (o is double) return (float)(double)o; if (o is bool) return (bool)o ? 1f : 0f; return 0f; }
        static int I(Dictionary<string, object> d, string k) { return (int)Math.Round(F(d, k)); }
        static bool B(Dictionary<string, object> d, string k) { object o; if (d == null || !d.TryGetValue(k, out o)) return false; if (o is bool) return (bool)o; return Fl(o) != 0f; }
        static Vector3 V3(Dictionary<string, object> d, string k) { var v = D(d, k); return new Vector3(F(v, "x"), F(v, "y"), F(v, "z")); }
        static Quaternion Q(Dictionary<string, object> d, string k) { var v = D(d, k); return new Quaternion(F(v, "x"), F(v, "y"), F(v, "z"), F(v, "w")); }
        static Color Col(Dictionary<string, object> v) { return new Color(F(v, "r"), F(v, "g"), F(v, "b"), F(v, "a")); }

        static AnimationCurve AC(Dictionary<string, object> c)
        {
            var keys = new List<Keyframe>();
            foreach (var o in (List<object>)c["m_Curve"])
            {
                var k = (Dictionary<string, object>)o;
                var kf = new Keyframe(F(k, "time"), F(k, "value"), F(k, "inSlope"), F(k, "outSlope"), F(k, "inWeight"), F(k, "outWeight"));
                kf.weightedMode = (WeightedMode)I(k, "weightedMode"); keys.Add(kf);
            }
            return new AnimationCurve(keys.ToArray());
        }

        // MinMaxCurve serializado: 0 = constante (scalar), 1 = scalar*maxCurve, 2 = scalar*(minCurve..maxCurve), 3 = (minScalar..scalar).
        static ParticleSystem.MinMaxCurve Curve(Dictionary<string, object> c)
        {
            if (c == null) return new ParticleSystem.MinMaxCurve(0f);
            float sc = F(c, "scalar");
            switch (I(c, "minMaxState"))
            {
                case 1: return new ParticleSystem.MinMaxCurve(sc, AC(D(c, "maxCurve")));
                case 2: return new ParticleSystem.MinMaxCurve(sc, AC(D(c, "minCurve")), AC(D(c, "maxCurve")));
                case 3: return new ParticleSystem.MinMaxCurve(F(c, "minScalar"), sc);
                default: return new ParticleSystem.MinMaxCurve(sc);
            }
        }

        static Gradient GradOf(Dictionary<string, object> g)
        {
            var gr = new Gradient(); int nc = I(g, "m_NumColorKeys"), na = I(g, "m_NumAlphaKeys");
            var ck = new GradientColorKey[nc]; var ak = new GradientAlphaKey[na];
            for (int i = 0; i < nc; i++) { var c = D(g, "key" + i); ck[i] = new GradientColorKey(new Color(F(c, "r"), F(c, "g"), F(c, "b"), 1f), F(g, "ctime" + i) / 65535f); }
            for (int i = 0; i < na; i++) { var c = D(g, "key" + i); ak[i] = new GradientAlphaKey(F(c, "a"), F(g, "atime" + i) / 65535f); }
            gr.SetKeys(ck, ak); gr.mode = (GradientMode)I(g, "m_Mode"); return gr;
        }

        // MinMaxGradient: 0 Color(maxColor), 1 Gradient(maxGradient), 2 TwoColors, 3 TwoGradients, 4 RandomColor(maxGradient).
        static ParticleSystem.MinMaxGradient Grad(Dictionary<string, object> c)
        {
            switch (I(c, "minMaxState"))
            {
                case 1: return new ParticleSystem.MinMaxGradient(GradOf(D(c, "maxGradient")));
                case 2: return new ParticleSystem.MinMaxGradient(Col(D(c, "minColor")), Col(D(c, "maxColor")));
                case 3: return new ParticleSystem.MinMaxGradient(GradOf(D(c, "minGradient")), GradOf(D(c, "maxGradient")));
                case 4: return new ParticleSystem.MinMaxGradient(GradOf(D(c, "minGradient")), GradOf(D(c, "maxGradient"))) { mode = ParticleSystemGradientMode.RandomColor };
                default: return new ParticleSystem.MinMaxGradient(Col(D(c, "maxColor")));
            }
        }

        // ---- JSON minimo (acepta Infinity/NaN de Python) ---------------------------------------------------------------------------
        sealed class MiniJson
        {
            readonly string s; int p;
            MiniJson(string t) { s = t; }
            public static object Parse(string t) { var j = new MiniJson(t); return j.Val(); }
            void Ws() { while (p < s.Length && char.IsWhiteSpace(s[p])) p++; }
            object Val()
            {
                Ws(); char c = s[p];
                if (c == '{') { p++; var d = new Dictionary<string, object>(); Ws(); if (s[p] == '}') { p++; return d; } while (true) { Ws(); var k = Str(); Ws(); p++; d[k] = Val(); Ws(); if (s[p++] == '}') return d; } }
                if (c == '[') { p++; var l = new List<object>(); Ws(); if (s[p] == ']') { p++; return l; } while (true) { l.Add(Val()); Ws(); if (s[p++] == ']') return l; } }
                if (c == '"') return Str();
                if (Lit("true")) return true; if (Lit("false")) return false; if (Lit("null")) return null;
                if (Lit("Infinity")) return double.PositiveInfinity; if (Lit("-Infinity")) return double.NegativeInfinity; if (Lit("NaN")) return double.NaN;
                int st = p; while (p < s.Length && "+-0123456789.eE".IndexOf(s[p]) >= 0) p++;
                return double.Parse(s.Substring(st, p - st), CultureInfo.InvariantCulture);
            }
            bool Lit(string w) { if (string.CompareOrdinal(s, p, w, 0, w.Length) == 0) { p += w.Length; return true; } return false; }
            string Str()
            {
                p++; var sb = new StringBuilder();
                while (s[p] != '"')
                {
                    if (s[p] == '\\') { p++; char e = s[p++]; if (e == 'u') { sb.Append((char)Convert.ToInt32(s.Substring(p, 4), 16)); p += 4; } else sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e); }
                    else sb.Append(s[p++]);
                }
                p++; return sb.ToString();
            }
        }
    }

    // Capa maskable (como UIParticle, que es MaskableGraphic): respeta Mask/RectMask2D del ScrollRect; la malla la pone RecoveredRankFx via CanvasRenderer.SetMesh.
    public sealed class RecoveredRankFxLayer : MaskableGraphic
    {
        Texture tex;
        public void Init(Material m) { material = m; tex = m.mainTexture; raycastTarget = false; }
        public override Texture mainTexture { get { return tex; } }
        protected override void OnPopulateMesh(VertexHelper vh) { vh.Clear(); }
        protected override void UpdateGeometry() { }
    }

    // Equivalente a UIParticle: simula los ParticleSystem, hornea cada frame y envia la malla a un CanvasRenderer por sistema (orden = m_Particles).
    public sealed class RecoveredRankFx : MonoBehaviour
    {
        sealed class Layer { public ParticleSystem ps; public ParticleSystemRenderer psr; public Mesh mesh; public CanvasRenderer cr; public readonly List<Vector3> v = new List<Vector3>(); }
        readonly List<Layer> layers = new List<Layer>();
        readonly List<Material> ownedMats = new List<Material>();
        GameObject simRoot; Vector3 offset; float scale = 150f; int logFrames;
        string tag;

        public void Build(string set, string sub, float scaleOverride)
        {
            tag = set + "/" + (sub ?? "-");
            offset = RecoveredParticleBuilder.NextSimOffset();
            simRoot = new GameObject("BBPC_RankFxSim_" + tag) { hideFlags = HideFlags.HideAndDontSave };
            simRoot.transform.position = offset;
            var systems = RecoveredParticleBuilder.BuildSystems(set, sub, simRoot.transform, out scale);
            if (scaleOverride > 0f) scale = scaleOverride; // m_Scale3D del UIParticle de cada prefab (VS 150/150, RewardBar 120/100, RecordDialog 168/200)
            var doc = RecoveredParticleBuilder.Doc(set);
            var nodes = (List<object>)doc["nodes"]; var order = (List<object>)doc["drawOrder"];
            var matName = new Dictionary<string, string>();
            foreach (var o in nodes)
            {
                var n = (Dictionary<string, object>)o; var rd = (Dictionary<string, object>)n["renderer"];
                var m0 = (Dictionary<string, object>)((List<object>)rd["m_Materials"])[0];
                matName[(string)n["path"]] = (string)m0["name"];
            }
            var matCache = new Dictionary<string, Material>();
            var paths = new List<string>(); foreach (var o in order) { var p = (string)o; if (sub == null || p == sub || p.StartsWith(sub + "/")) paths.Add(p); }
            for (int i = 0; i < systems.Count; i++)
            {
                var mn = matName[paths[i]]; Material mat;
                if (!matCache.TryGetValue(mn, out mat)) { mat = RecoveredParticleBuilder.MakeMaterial(mn); matCache[mn] = mat; ownedMats.Add(mat); }
                var go = new GameObject(paths[i].Replace('/', '_'), typeof(RectTransform), typeof(CanvasRenderer), typeof(RecoveredRankFxLayer));
                go.layer = gameObject.layer; go.transform.SetParent(transform, false);
                ((RectTransform)go.transform).sizeDelta = new Vector2(1000f, 1000f); go.GetComponent<RecoveredRankFxLayer>().Init(mat);
                var l = new Layer { ps = systems[i].Key, psr = systems[i].Value, mesh = new Mesh { name = "bake_" + paths[i] }, cr = go.GetComponent<RecoveredRankFxLayer>().canvasRenderer };
                l.mesh.MarkDynamic(); 
                layers.Add(l);
            }
            Debug.Log("[BBPC.RankFx] build " + tag + " sistemas=" + layers.Count + " escala=" + scale);
            PlayAll();
        }

        void PlayAll() { foreach (var l in layers) { l.ps.Clear(false); l.ps.Play(false); } }

        // Recorte en listas con scroll: el viewport original usa Mask (stencil) y los shaders de particulas no tienen stencil -> el halo se salia del viewport.
        // Se anade un RectMask2D al viewport del ScrollRect ancestro (mismo rect) para que el CanvasRenderer de cada capa se recorte.
        System.Collections.IEnumerator EnsureClip()
        {
            yield return null;
            if (GetComponentInParent<RectMask2D>() == null && GetComponentInParent<Mask>() == null) // con Mask: recorte por stencil (shader BBPC/ParticleAdditiveUI)
            {
                GameObject host = null; var sr = GetComponentInParent<ScrollRect>(); if (sr != null) host = sr.viewport != null ? sr.viewport.gameObject : sr.gameObject;
                if (host == null) yield break;
                host.AddComponent<RectMask2D>(); Debug.Log("[BBPC.RankFx] RectMask2D anadido a " + host.name);
            }
            foreach (var g in GetComponentsInChildren<RecoveredRankFxLayer>(true)) g.RecalculateClipping();
        }

        void Start() { StartCoroutine(EnsureClip()); }

        void OnEnable() { if (layers.Count > 0) PlayAll(); }
        void OnDisable() { foreach (var l in layers) { if (l.ps != null) l.ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear); if (l.cr != null) l.cr.Clear(); } }
        void OnDestroy() { if (simRoot != null) Destroy(simRoot); foreach (var l in layers) if (l.mesh != null) Destroy(l.mesh); foreach (var m in ownedMats) if (m != null) Destroy(m); ownedMats.Clear(); }

        void LateUpdate()
        {
            var cam = RecoveredParticleBuilder.BakeCamera();
            cam.transform.position = offset + new Vector3(0f, 0f, -10f); cam.transform.rotation = Quaternion.identity;
            int total = 0;
            foreach (var l in layers)
            {
                l.psr.BakeMesh(l.mesh, cam, true);
                l.mesh.GetVertices(l.v);
                if (logFrames < 3 && Time.frameCount % 60 == 0 && l.v.Count > 0) Debug.Log("[BBPC.RankFx] " + tag + " " + l.mesh.name + " n=" + l.v.Count + " b=" + l.mesh.bounds + " v0=" + l.v[0] + " uv=" + (l.mesh.uv.Length > 0) + " col=" + (l.mesh.colors32.Length > 0 ? l.mesh.colors32[0].ToString() : "-"));
                for (int i = 0; i < l.v.Count; i++) { var p = l.v[i] - offset; l.v[i] = new Vector3(p.x * scale, p.y * scale, 0f); }
                l.mesh.SetVertices(l.v);
                l.cr.SetMesh(l.mesh); total += l.v.Count;
            }
            if (logFrames < 3 && Time.frameCount % 60 == 0) { logFrames++; Debug.Log("[BBPC.RankFx] " + tag + " vertices=" + total + " particulas=" + CountParticles()); }
        }

        int CountParticles() { int n = 0; foreach (var l in layers) n += l.ps.particleCount; return n; }
        public string Diag() // diagnostico: estado de cada capa (sistema en marcha, particulas, vertices, bounds de la malla, jerarquia activa, canvas)
        {
            var sb = new System.Text.StringBuilder(); var cv = GetComponentInParent<Canvas>();
            sb.Append(tag).Append(" activeInH=").Append(gameObject.activeInHierarchy).Append(" canvas=").Append(cv != null ? cv.rootCanvas.name + "/" + cv.rootCanvas.renderMode + "/order=" + cv.rootCanvas.sortingOrder : "none").Append(" pos=").Append(transform.position).Append(" lossy=").Append(transform.lossyScale);
            foreach (var l in layers) sb.Append(" | ").Append(l.mesh.name).Append(" playing=").Append(l.ps.isPlaying).Append(" n=").Append(l.ps.particleCount).Append(" v=").Append(l.mesh.vertexCount).Append(" b=").Append(l.mesh.bounds.size).Append(" crDepth=").Append(l.cr != null ? l.cr.GetMaterial() != null ? l.cr.GetMaterial().shader.name : "nomat" : "nocr");
            return sb.ToString();
        }
    }
}
