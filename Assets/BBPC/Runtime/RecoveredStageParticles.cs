using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // ParticleSystem de los prefabs de stage/rol (bf_play, bg_*, ...). StagePackWorker los omite (result.json.skipped); StageParticleWorker.exe (exe aparte, fuera de files.json
    // para no invalidar packs-v2) exporta el typetree crudo de ParticleSystem + ParticleSystemRenderer + materiales a <pack>/particles.json (+ptextures/), indexado por el id del GameObject
    // (mismo id que RecoveredRoleNode.id). Aqui se crean con RecoveredParticleBuilder.ApplySystem/ApplyRenderer (por reflexion, son privados), igual que RecoveredEntryEffectPlayer.
    public static class RecoveredStageParticles
    {
        sealed class Set { public Dictionary<string, object> nodes; public readonly Dictionary<string, Material> mats = new Dictionary<string, Material>(); }
        static readonly Dictionary<string, Set> sets = new Dictionary<string, Set>();
        static MethodInfo parse, applySystem, applyRenderer; static readonly HashSet<string> warned = new HashSet<string>();

        // Hilo de conversion: lanza StageParticleWorker si el pack omitio ParticleSystem y aun no se exporto. No fatal.
        public static void EnsureExport(string converter, string directory)
        {
            try
            {
                string receipt = Path.Combine(directory, "result.json"), done = Path.Combine(directory, "particles-result.json");
                if (!File.Exists(receipt) || !File.ReadAllText(receipt).Contains("ParticleSystem")) return;
                // Exportaciones anteriores a las mallas del bundle (pmeshes/) y a sub-emisores (psId/emitterId): se rehacen una vez si las necesitan.
                if (File.Exists(done) && !NeedsReexport(directory)) return;
                string exe = Path.Combine(converter, "StageParticleWorker.exe"), job = Path.Combine(directory, "job.json"), schema = Path.Combine(converter, "schema.bundle");
                if (!File.Exists(exe) || !File.Exists(job)) return;
                var start = new ProcessStartInfo(exe, "\"" + job + "\" \"" + directory + "\" \"" + schema + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = converter, RedirectStandardError = true, RedirectStandardOutput = true };
                using (var p = Process.Start(start))
                {
                    var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(60000)) { p.Kill(); Debug.LogWarning("[BBPC.StageParticles] exportacion > 60 s: " + directory); return; }
                    if (p.ExitCode != 0) Debug.LogWarning("[BBPC.StageParticles] exportacion fallo (" + p.ExitCode + "): " + directory);
                }
            }
            catch (Exception ex) { Debug.LogWarning("[BBPC.StageParticles] " + ex.Message); }
        }


        static bool NeedsReexport(string directory)
        {
            try
            {
                string f = Path.Combine(directory, "particles.json"); if (!File.Exists(f)) return false;
                string t = File.ReadAllText(f); if (t.Contains("\"UVModule\":{\"enabled\":true,\"mode\":1") && !t.Contains("\"texRect\"")) return true; if (t.Contains("\"psId\"")) return false; return t.Contains("\"m_RenderMode\":4") || t.Contains("\"UVModule\":{\"enabled\":true,\"mode\":1") || t.Contains("\"SubModule\":{\"enabled\":true");
            }
            catch (Exception) { return false; }
        }

        static object Parse(string t)
        {
            if (parse == null) parse = typeof(RecoveredParticleBuilder).GetNestedType("MiniJson", BindingFlags.NonPublic).GetMethod("Parse", BindingFlags.Public | BindingFlags.Static);
            return parse.Invoke(null, new object[] { t });
        }
        static double Num(Dictionary<string, object> d, string k) { object o; if (d != null && d.TryGetValue(k, out o)) { if (o is double) return (double)o; if (o is bool) return (bool)o ? 1 : 0; } return 0; }
        static bool Bool(Dictionary<string, object> d, string k, bool def) { object o; if (d != null && d.TryGetValue(k, out o)) { if (o is bool) return (bool)o; if (o is double) return (double)o != 0; } return def; }
        static string Str(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? o as string : null; }
        static Dictionary<string, object> Dic(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? o as Dictionary<string, object> : null; }
        static List<object> Lst(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? o as List<object> : null; }

        static Set Load(string dir)
        {
            Set s; if (sets.TryGetValue(dir, out s)) return s;
            s = null; string f = Path.Combine(dir, "particles.json");
            if (File.Exists(f))
            {
                try
                {
                    var root = (Dictionary<string, object>)Parse(File.ReadAllText(f));
                    s = new Set { nodes = Dic(root, "nodes") };
                    foreach (var o in Lst(root, "materials")) { var m = (Dictionary<string, object>)o; var mat = MakeMaterial(m, dir); if (mat != null) s.mats[Str(m, "id")] = mat; }
                }
                catch (Exception ex) { Debug.LogWarning("[BBPC.StageParticles] particles.json invalido " + dir + ": " + ex.Message); s = null; }
            }
            sets[dir] = s; return s;
        }

        // El exportador no resuelve shaders de fuera del bundle (shader "?"): nombre por PathID, leido del typetree de unity_builtin_extra (ids cortos) y del bundle
        // unitybuiltinshaders del APK (ids largos). Se compara como double: los ids largos superan 2^53 y MiniJson ya los redondeo igual.
        static string BuiltinShaderName(double pid)
        {
            if (pid == 10753d || pid == 4406650972873471458d) return "Sprites/Default";
            if (pid == 10770d || pid == 5128772788652239957d) return "UI/Default";
            if (pid == 10720d || pid == -7507344123457173615d) return "Mobile/Particles/Additive";
            if (pid == 4286312126772125146d) return "Mobile/Particles/Alpha Blended";
            if (pid == 211d || pid == -3801517640135355048d) return "Particles/Standard Unlit";
            if (pid == -5520382340163187056d) return "Mobile/Particles/Extension/Additive Multiply"; // shader del propio bundle (lightdialog11/31/32)
            return null;
        }

        // Shader original -> equivalente.
        static Material MakeMaterial(Dictionary<string, object> m, string dir)
        {
            string sn = Str(m, "shader"); long pid = (long)Num(m, "shaderPid"); Shader sh; float src = 5, dst = 10, mul = 1; string tintProp = null; bool ex = false;
            if (sn == "?") sn = BuiltinShaderName(Num(m, "shaderPid")) ?? sn;
            if (sn == "Sprites/Default") sh = Shader.Find("Sprites/Default");
            else
            {
                sh = Shader.Find("BBPC/StageParticle");
                switch (sn)
                {
                    case "UI/Default": break;                                                // mezcla fija alfa (One OneMinusSrcAlpha con rgb*=a); ignora _SrcBlend/_DstBlend/_TintColor del material
                    case "Mobile/Particles/Extension/Additive Multiply": dst = 1; tintProp = "_Color"; break; // GLSL del bundle: tex * vertex * _Color, Blend SrcAlpha One
                    case "Mobile/Particles/Additive": dst = 1; break;                       // Blend SrcAlpha One, texture * primary
                    case "Mobile/Particles/Alpha Blended": break;                            // Blend SrcAlpha OneMinusSrcAlpha
                    case "Legacy Shaders/Particles/Additive": dst = 1; mul = 2; tintProp = "_TintColor"; break;   // Blend SrcAlpha One, 2 * vertex * _TintColor * tex
                    case "Legacy Shaders/Particles/Alpha Blended": mul = 2; tintProp = "_TintColor"; break; // 2 * vertex * _TintColor * tex
                    case "Particles/Standard Unlit": tintProp = "_Color"; break;             // blend por _SrcBlend/_DstBlend del material
                    case "EX20261012/ReferenceMorph": sh = Shader.Find("BBPC/EXReferenceMorph"); ex = true; break;   // traduccion 1:1 del GLSL del bundle (BBPCReferenceMorph.shader)
                    case "EX20261012/LocalMeshFlow": sh = Shader.Find("BBPC/EXLocalMeshFlow"); ex = true; break;     // idem (BBPCLocalMeshFlow.shader)
                    default: Debug.LogWarning("[BBPC.StageParticles] shader sin mapear: " + sn + " (" + Str(m, "name") + ")"); break;
                }
            }
            if (sh == null) { Debug.LogWarning("[BBPC.StageParticles] shader no disponible: " + sn); return null; }
            var mat = new Material(sh) { name = Str(m, "name") };
            if (mat.HasProperty("_Mul")) { mat.SetFloat("_Mul", mul); mat.SetFloat("_SrcBlend", src); mat.SetFloat("_DstBlend", dst); }
            var fl = Dic(m, "floats");
            if (sn == "Particles/Standard Unlit" && fl != null) { if (fl.ContainsKey("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)Num(fl, "_SrcBlend")); if (fl.ContainsKey("_DstBlend")) mat.SetFloat("_DstBlend", (float)Num(fl, "_DstBlend")); }
            var cols = Dic(m, "colors");
            if (ex) // propiedades del material tal cual (vectores _Cell/_Frames/_Crop/_Flow/..., floats _Hue/_Pair/...); sin conversion
            {
                if (cols != null) foreach (var kv in cols) { var l = kv.Value as List<object>; if (l != null && l.Count == 4 && mat.HasProperty(kv.Key)) mat.SetVector(kv.Key, new Vector4((float)(double)l[0], (float)(double)l[1], (float)(double)l[2], (float)(double)l[3])); }
                if (fl != null) foreach (var kv in fl) if (mat.HasProperty(kv.Key) && kv.Value is double) mat.SetFloat(kv.Key, (float)(double)kv.Value);
            }
            if (tintProp != null && cols != null && cols.ContainsKey(tintProp) && mat.HasProperty("_Tint")) { var l = (List<object>)cols[tintProp]; mat.SetColor("_Tint", new Color((float)(double)l[0], (float)(double)l[1], (float)(double)l[2], (float)(double)l[3])); }
            foreach (var o in Lst(m, "textures"))
            {
                var t = (Dictionary<string, object>)o; if (Str(t, "prop") != "_MainTex") continue;
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp }; if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(Path.Combine(dir, Str(t, "file"))), true)) continue;
                mat.mainTexture = tex; var sc = Lst(t, "scale"); var of = Lst(t, "offset");
                mat.mainTextureScale = new Vector2((float)(double)sc[0], (float)(double)sc[1]); mat.mainTextureOffset = new Vector2((float)(double)of[0], (float)(double)of[1]);
            }
            return mat;
        }


        // ---- Mallas del bundle (pmeshes/<pathid>.json, exportadas por StageParticleWorker/UiPackWorker) -------------------------------
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static Mesh LoadMesh(string dir, string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            string key = dir + "|" + file; Mesh m; if (meshes.TryGetValue(key, out m)) return m;
            try
            {
                string f = Path.Combine(dir, file); if (!File.Exists(f)) { meshes[key] = null; return null; }
                var d = (Dictionary<string, object>)Parse(File.ReadAllText(f)); var v = Lst(d, "vertices"); var uv = Lst(d, "uv0"); var col = Lst(d, "colors"); var idx = Lst(d, "indices");
                var verts = new Vector3[v.Count / 3]; for (int i = 0; i < verts.Length; i++) verts[i] = new Vector3((float)(double)v[i * 3], (float)(double)v[i * 3 + 1], (float)(double)v[i * 3 + 2]);
                m = new Mesh { name = Str(d, "name") ?? file, vertices = verts };
                if (uv != null && uv.Count == verts.Length * 2) { var uvs = new Vector2[verts.Length]; for (int i = 0; i < uvs.Length; i++) uvs[i] = new Vector2((float)(double)uv[i * 2], (float)(double)uv[i * 2 + 1]); m.uv = uvs; }
                if (col != null && col.Count == verts.Length * 4) { var cs = new Color[verts.Length]; for (int i = 0; i < cs.Length; i++) cs[i] = new Color((float)(double)col[i * 4], (float)(double)col[i * 4 + 1], (float)(double)col[i * 4 + 2], (float)(double)col[i * 4 + 3]); m.colors = cs; }
                var tri = new int[idx.Count]; for (int i = 0; i < tri.Length; i++) tri[i] = (int)(double)idx[i];
                m.triangles = tri; m.RecalculateBounds(); m.RecalculateNormals();
            }
            catch (Exception ex) { Debug.LogWarning("[BBPC.StageParticles] malla " + file + ": " + ex.Message); m = null; }
            meshes[key] = m; return m;
        }

        // ---- SubModule: emisores secundarios (psId / emitterId en particles.json). El emisor hijo cuelga del GameObject del padre: se enlaza al crearse el segundo de los dos. ----

        internal static void LinkSubEmitters(GameObject go, ParticleSystem sys, Dictionary<string, object> n, Dictionary<string, object> ps)
        {
            string id = Str(n, "psId"); if (id == null) return;
            var sm = Dic(ps, "SubModule"); var subs = sm != null && Bool(sm, "enabled", false) ? Lst(sm, "subEmitters") : null;
            var link = go.GetComponent<RecoveredStageSubLink>() ?? go.AddComponent<RecoveredStageSubLink>(); link.psId = id; link.ps = sys;
            if (subs != null) foreach (var o in subs) { var e = o as Dictionary<string, object>; if (e != null && Str(e, "emitterId") != null) link.pending.Add(e); }
            // (a) mis emisores secundarios ya creados (hijos); (b) soy el hijo de algun padre pendiente.
            if (link.pending.Count > 0) foreach (var c in go.GetComponentsInChildren<RecoveredStageSubLink>(true)) if (c != link) Resolve(link, c);
            for (var t = go.transform.parent; t != null; t = t.parent) { var pl = t.GetComponent<RecoveredStageSubLink>(); if (pl != null && pl.pending.Count > 0) Resolve(pl, link); }
        }

        static void Resolve(RecoveredStageSubLink parent, RecoveredStageSubLink child)
        {
            for (int i = parent.pending.Count - 1; i >= 0; i--)
            {
                var e = parent.pending[i]; if (Str(e, "emitterId") != child.psId) continue;
                try
                {
                    var sub = parent.ps.subEmitters; sub.enabled = true;
                    sub.AddSubEmitter(child.ps, (ParticleSystemSubEmitterType)(int)Num(e, "type"), (ParticleSystemSubEmitterProperties)(int)Num(e, "properties"), (float)Num(e, "emitProbability"));
                    Debug.Log("[BBPC.StageParticles] sub-emisor " + child.gameObject.name + " -> " + parent.gameObject.name + " tipo=" + (int)Num(e, "type") + " props=" + (int)Num(e, "properties"));
                }
                catch (Exception ex) { Debug.LogWarning("[BBPC.StageParticles] sub-emisor " + child.gameObject.name + ": " + ex.Message); }
                parent.pending.RemoveAt(i);
            }
        }

        // UVModule mode 1 (Sprites): el worker exporta por sprite tex/texRect/pivot/ppu. Se crean los Sprite y se anaden al modulo; el material toma la textura del atlas
        // (Unity lo hace solo en el original: ParticleSystemRenderer usa la textura del sprite) via MaterialPropertyBlock si el material no trae _MainTex.
        static readonly Dictionary<string, Texture2D> spriteTex = new Dictionary<string, Texture2D>();
        internal static void ApplySprites(ParticleSystem sys, ParticleSystemRenderer psr, Dictionary<string, object> ps, string dir)
        {
            var uv = Dic(ps, "UVModule"); if (uv == null || !Bool(uv, "enabled", false) || (int)Num(uv, "mode") != 1) return;
            var list = Lst(uv, "sprites"); if (list == null) return;
            var tsa = sys.textureSheetAnimation; Texture2D first = null; int added = 0;
            foreach (var o in list)
            {
                var e = o as Dictionary<string, object>; string tf = Str(e, "tex"); var rc = Lst(e, "texRect"); var pv = Lst(e, "pivot"); if (tf == null || rc == null || pv == null) continue;
                string key = dir + "|" + tf; Texture2D tex;
                if (!spriteTex.TryGetValue(key, out tex))
                {
                    tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                    string fp = Path.Combine(dir, tf); if (!File.Exists(fp) || !ImageConversion.LoadImage(tex, File.ReadAllBytes(fp), true)) tex = null; spriteTex[key] = tex;
                }
                if (tex == null) continue;
                var r = new Rect((float)(double)rc[0], (float)(double)rc[1], (float)(double)rc[2], (float)(double)rc[3]); if (r.width <= 0 || r.height <= 0) continue;
                var sp = Sprite.Create(tex, r, new Vector2((float)(double)pv[0], (float)(double)pv[1]), Mathf.Max(0.01f, (float)Num(e, "ppu")), 0, SpriteMeshType.FullRect); sp.name = Str(e, "name") ?? "sprite";
                tsa.AddSprite(sp); added++; if (first == null) first = tex;
            }
            if (added == 0) { if (warned.Add(dir + "|uvsp")) Debug.LogWarning("[BBPC.StageParticles] UVModule Sprites sin sprites exportados (re-exportar particles.json): " + sys.name); return; }
            if (psr != null && psr.sharedMaterial != null && psr.sharedMaterial.mainTexture == null)
            {
                var mpb = new MaterialPropertyBlock(); mpb.SetTexture("_MainTex", first); psr.SetPropertyBlock(mpb);
            }
        }

        // Llamado por RecoveredDynamicRoles.Node tras crear el GameObject (antes de SetActive: playOnAwake arranca al activarse).
        public static void Attach(GameObject go, string nodeId, string directory, string sceneName = null)
        {
            if (string.IsNullOrEmpty(nodeId) || string.IsNullOrEmpty(directory)) return;
            var set = Load(directory); if (set == null) return;
            object o; if (!(sceneName != null && set.nodes.TryGetValue(sceneName + "/" + nodeId, out o)) && !set.nodes.TryGetValue(nodeId, out o)) return; // packs mezcla (level + sharedassets): ids repetidos entre escenas -> clave "Escena/goN"
            var n = (Dictionary<string, object>)o; var ps = Dic(n, "particleSystem"); if (ps == null) return;
            string pm0 = Str(n, "particleMaterial"); if (pm0 != null && !set.mats.ContainsKey(pm0)) { if (warned.Add(directory + "|" + pm0)) Debug.LogWarning("[BBPC.StageParticles] sin material soportado, sistemas omitidos: " + pm0 + " (" + Str(n, "name") + ")"); return; }
            var rd = Dic(n, "particleRenderer"); if (rd != null && (int)Num(rd, "m_RenderMode") == 5) return; // ParticleSystemRenderMode.None
            Mesh bundleMesh = null;
            if (rd != null && (int)Num(rd, "m_RenderMode") == 4)
            {
                var mr = Dic(rd, "m_Mesh"); long mp = (long)Num(mr, "pid"); string mf = Str(mr, "file");
                if (Num(mr, "m_FileID") == 0) { bundleMesh = LoadMesh(directory, mf); if (bundleMesh == null) { if (warned.Add(directory + "|mesh" + mf)) Debug.LogWarning("[BBPC.StageParticles] malla del bundle no exportada (" + (mf ?? "pid " + mp) + "), sistema omitido: " + Str(n, "name")); return; } }
                else if (mp != 10210 && mp != 10207 && mp != 532) { if (warned.Add(directory + "|mesh" + mp)) Debug.LogWarning("[BBPC.StageParticles] malla externa no soportada (pid " + mp + "), sistema omitido: " + Str(n, "name")); return; }
            }
            bool wasActive = go.activeSelf; go.SetActive(false); // Awake/playOnAwake deben ocurrir con la config final: se aplica inactivo y se restaura
            try
            {
                if (applySystem == null) { applySystem = typeof(RecoveredParticleBuilder).GetMethod("ApplySystem", BindingFlags.NonPublic | BindingFlags.Static); applyRenderer = typeof(RecoveredParticleBuilder).GetMethod("ApplyRenderer", BindingFlags.NonPublic | BindingFlags.Static); }
                var sys = go.GetComponent<ParticleSystem>() ?? go.AddComponent<ParticleSystem>(); var psr = go.GetComponent<ParticleSystemRenderer>();
                sys.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                RecoveredParticleBuilder.subExternal = true;
                try { applySystem.Invoke(null, new object[] { sys, ps, "stage/" + Str(n, "name") }); } finally { RecoveredParticleBuilder.subExternal = false; }
                var pr = Dic(n, "particleRenderer");
                if (pr != null)
                {
                    applyRenderer.Invoke(null, new object[] { psr, pr }); psr.enabled = Bool(pr, "m_Enabled", true);
                    if (bundleMesh != null) psr.mesh = bundleMesh;
                    var so = Dic(n, "particleSorting"); if (so != null) { psr.sortingOrder = (int)Num(so, "order"); psr.sortingLayerID = (int)Num(so, "layer"); }
                }
                string pm = Str(n, "particleMaterial"); Material mat; if (pm != null && set.mats.TryGetValue(pm, out mat)) psr.sharedMaterial = mat;
                string tm = Str(n, "particleTrailMaterial"); Material tmat; if (tm != null && psr != null && set.mats.TryGetValue(tm, out tmat)) psr.trailMaterial = tmat;
                LinkSubEmitters(go, sys, n, ps);
                ApplySprites(sys, psr, ps, directory);
                if (Debug.isDebugBuild) { var pb = go.AddComponent<RecoveredStageParticleProbe>(); pb.ps = sys; pb.psr = psr; pb.label = Str(n, "name") + " mode=" + (rd != null ? (int)Num(rd, "m_RenderMode") : -1) + " shader=" + (psr != null && psr.sharedMaterial != null ? psr.sharedMaterial.shader.name : "-") + (bundleMesh != null ? " mesh=" + bundleMesh.name + "/" + bundleMesh.vertexCount : ""); }
                var main = sys.main; main.playOnAwake = Bool(ps, "playOnAwake", true); main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            }
            catch (Exception ex) { Debug.LogWarning("[BBPC.StageParticles] " + Str(n, "name") + ": " + (ex.InnerException ?? ex).Message); }
            finally { go.SetActive(wasActive); }
        }
    }

    sealed class RecoveredStageSubLink : MonoBehaviour
    {
        public string psId; public ParticleSystem ps; public List<Dictionary<string, object>> pending = new List<Dictionary<string, object>>();
    }

    // Diagnostico (solo Development Build): a los 3 s de estar activo registra particulas vivas / visibilidad por camara.
    sealed class RecoveredStageParticleProbe : MonoBehaviour
    {
        public ParticleSystem ps; public ParticleSystemRenderer psr; public string label; float t;
        void Update()
        {
            t += Time.unscaledDeltaTime; if (t < 3f) return; enabled = false;
            if (ps != null) Debug.Log("[BBPC.StageParticles] probe " + label + " n=" + ps.particleCount + " playing=" + ps.isPlaying + " visible=" + (psr != null && psr.isVisible) + " order=" + (psr != null ? psr.sortingOrder : 0) + " activeInH=" + gameObject.activeInHierarchy);
        }
    }
}
