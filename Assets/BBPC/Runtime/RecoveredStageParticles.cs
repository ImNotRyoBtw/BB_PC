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
                if (File.Exists(done) || !File.Exists(receipt) || !File.ReadAllText(receipt).Contains("ParticleSystem")) return;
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

        // Shader original -> equivalente. Builtins del player (fuera de bundle): shaderPid 10753 = Sprites/Default (siempre incluido en GraphicsSettings).
        static Material MakeMaterial(Dictionary<string, object> m, string dir)
        {
            string sn = Str(m, "shader"); long pid = (long)Num(m, "shaderPid"); Shader sh; float src = 5, dst = 10, mul = 1; string tintProp = null;
            if (sn == "?" && pid == 10753) sh = Shader.Find("Sprites/Default");
            else
            {
                sh = Shader.Find("BBPC/StageParticle");
                switch (sn)
                {
                    case "Mobile/Particles/Additive": dst = 1; break;                       // Blend SrcAlpha One, texture * primary
                    case "Mobile/Particles/Alpha Blended": break;                            // Blend SrcAlpha OneMinusSrcAlpha
                    case "Legacy Shaders/Particles/Alpha Blended": mul = 2; tintProp = "_TintColor"; break; // 2 * vertex * _TintColor * tex
                    case "Particles/Standard Unlit": tintProp = "_Color"; break;             // blend por _SrcBlend/_DstBlend del material
                    default: Debug.LogWarning("[BBPC.StageParticles] shader sin mapear: " + sn + " (" + Str(m, "name") + ")"); break;
                }
            }
            if (sh == null) { Debug.LogWarning("[BBPC.StageParticles] shader no disponible: " + sn); return null; }
            var mat = new Material(sh) { name = Str(m, "name") };
            if (mat.HasProperty("_Mul")) { mat.SetFloat("_Mul", mul); mat.SetFloat("_SrcBlend", src); mat.SetFloat("_DstBlend", dst); }
            var fl = Dic(m, "floats");
            if (sn == "Particles/Standard Unlit" && fl != null) { if (fl.ContainsKey("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)Num(fl, "_SrcBlend")); if (fl.ContainsKey("_DstBlend")) mat.SetFloat("_DstBlend", (float)Num(fl, "_DstBlend")); }
            var cols = Dic(m, "colors");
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

        // Llamado por RecoveredDynamicRoles.Node tras crear el GameObject (antes de SetActive: playOnAwake arranca al activarse).
        public static void Attach(GameObject go, string nodeId, string directory)
        {
            if (string.IsNullOrEmpty(nodeId) || string.IsNullOrEmpty(directory)) return;
            var set = Load(directory); if (set == null) return;
            object o; if (!set.nodes.TryGetValue(nodeId, out o)) return;
            var n = (Dictionary<string, object>)o; var ps = Dic(n, "particleSystem"); if (ps == null) return;
            string pm0 = Str(n, "particleMaterial"); if (pm0 != null && !set.mats.ContainsKey(pm0)) { if (warned.Add(directory + "|" + pm0)) Debug.LogWarning("[BBPC.StageParticles] sin material soportado, sistemas omitidos: " + pm0 + " (" + Str(n, "name") + ")"); return; }
            var rd = Dic(n, "particleRenderer"); if (rd != null && (int)Num(rd, "m_RenderMode") == 5) return; // ParticleSystemRenderMode.None
            if (rd != null && (int)Num(rd, "m_RenderMode") == 4) { var mr = Dic(rd, "m_Mesh"); long mp = (long)Num(mr, "pid"); if (Num(mr, "m_FileID") == 0 || (mp != 10210 && mp != 10207)) { if (warned.Add(directory + "|mesh" + mp)) Debug.LogWarning("[BBPC.StageParticles] malla del bundle no exportada (pid " + mp + "), sistema omitido: " + Str(n, "name")); return; } }
            bool wasActive = go.activeSelf; go.SetActive(false); // Awake/playOnAwake deben ocurrir con la config final: se aplica inactivo y se restaura
            try
            {
                if (applySystem == null) { applySystem = typeof(RecoveredParticleBuilder).GetMethod("ApplySystem", BindingFlags.NonPublic | BindingFlags.Static); applyRenderer = typeof(RecoveredParticleBuilder).GetMethod("ApplyRenderer", BindingFlags.NonPublic | BindingFlags.Static); }
                var sys = go.GetComponent<ParticleSystem>() ?? go.AddComponent<ParticleSystem>(); var psr = go.GetComponent<ParticleSystemRenderer>();
                sys.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                applySystem.Invoke(null, new object[] { sys, ps, "stage/" + Str(n, "name") });
                var pr = Dic(n, "particleRenderer");
                if (pr != null)
                {
                    applyRenderer.Invoke(null, new object[] { psr, pr }); psr.enabled = Bool(pr, "m_Enabled", true);
                    var so = Dic(n, "particleSorting"); if (so != null) { psr.sortingOrder = (int)Num(so, "order"); psr.sortingLayerID = (int)Num(so, "layer"); }
                }
                string pm = Str(n, "particleMaterial"); Material mat; if (pm != null && set.mats.TryGetValue(pm, out mat)) psr.sharedMaterial = mat;
                var main = sys.main; main.playOnAwake = Bool(ps, "playOnAwake", true); main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            }
            catch (Exception ex) { Debug.LogWarning("[BBPC.StageParticles] " + Str(n, "name") + ": " + (ex.InnerException ?? ex).Message); }
            finally { go.SetActive(wasActive); }
        }
    }
}
