using System.Collections.Generic;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Material no estandar de un SpriteRenderer de stage (source.json renderer.material, emitido por StagePackWorker.MatJson):
    // shader original + floats/colores guardados del material. Los shaders se traducen 1:1 del GLSL del bundle (Resources/Shaders).
    public sealed class RecoveredRoleMaterial { public string shader, name; public Dictionary<string, float> floats; public Dictionary<string, float[]> colors; }

    public static class RecoveredStageMaterial
    {
        public static void Apply(SpriteRenderer sr, RecoveredRoleMaterial m)
        {
            if (sr == null || m == null || string.IsNullOrEmpty(m.shader)) return;
            string local = m.shader == "Unlit/Blooming2D" ? "BBPC/Blooming2D" : m.shader == "Custom/SnowOnTexture" ? "BBPC/SnowOnTexture" : null;
            var sh = local != null ? Shader.Find(local) : null;
            if (sh == null) { Debug.LogWarning("[BBPC.StageMaterial] shader sin traduccion: " + m.shader); return; }
            var mat = new Material(sh) { name = m.name };
            if (m.floats != null) foreach (var f in m.floats) if (mat.HasProperty(f.Key)) mat.SetFloat(f.Key, f.Value);
            if (m.colors != null) foreach (var c in m.colors) if (c.Value != null && c.Value.Length == 4 && mat.HasProperty(c.Key)) mat.SetColor(c.Key, new Color(c.Value[0], c.Value[1], c.Value[2], c.Value[3]));
            sr.sharedMaterial = mat;
            Debug.Log("[BBPC.StageMaterial] " + m.shader + " -> " + local + " (" + m.name + ")");
        }
    }
}
