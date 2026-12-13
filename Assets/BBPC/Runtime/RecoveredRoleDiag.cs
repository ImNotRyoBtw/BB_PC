using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Diagnostico (solo Development Build con BBPC_ROLE_DIAG="x0,y0,x1,y1" en viewport 0..1, y desde abajo): cada 2 s lista los Renderer/Graphic
    // (incluye ParticleSystemRenderer) cuya proyeccion solapa esa region: ruta, tipo, sprite/textura, shader, sortingOrder. Max 40 volcados.
    public sealed class RecoveredRoleDiag : MonoBehaviour
    {
        private Rect region; private float next; private int count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Debug.isDebugBuild) return;
            var v = System.Environment.GetEnvironmentVariable("BBPC_ROLE_DIAG"); if (string.IsNullOrEmpty(v)) return;
            var p = v.Split(','); if (p.Length != 4) return;
            float a, b, c, d; var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (!float.TryParse(p[0], System.Globalization.NumberStyles.Float, ci, out a) || !float.TryParse(p[1], System.Globalization.NumberStyles.Float, ci, out b) || !float.TryParse(p[2], System.Globalization.NumberStyles.Float, ci, out c) || !float.TryParse(p[3], System.Globalization.NumberStyles.Float, ci, out d)) return;
            var go = new GameObject("RecoveredRoleDiag"); DontDestroyOnLoad(go);
            go.AddComponent<RecoveredRoleDiag>().region = Rect.MinMaxRect(a, b, c, d);
        }

        private static string Path(Transform t) { var s = t.name; for (t = t.parent; t != null; t = t.parent) s = t.name + "/" + s; return s; }

        private bool Hit(Camera cam, Vector3[] pts)
        {
            float x0 = 9, y0 = 9, x1 = -9, y1 = -9;
            foreach (var w in pts) { var v = cam.WorldToViewportPoint(w); if (v.z < 0) continue; x0 = Mathf.Min(x0, v.x); y0 = Mathf.Min(y0, v.y); x1 = Mathf.Max(x1, v.x); y1 = Mathf.Max(y1, v.y); }
            return x1 >= x0 && x1 - x0 < 0.6f && Rect.MinMaxRect(x0, y0, x1, y1).Overlaps(region);
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup < next || count >= 400) return; next = Time.realtimeSinceStartup + 1f;
            var cams = new List<Camera>(); foreach (var c in Camera.allCameras) if (c.isActiveAndEnabled) cams.Add(c);
            var sb = new StringBuilder(); int n = 0;
            var pts = new Vector3[8];
            foreach (var r in FindObjectsOfType<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var bnd = r.bounds; for (int i = 0; i < 8; i++) pts[i] = bnd.center + Vector3.Scale(bnd.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                foreach (var cam in cams)
                {
                    if (!Hit(cam, pts)) continue;
                    string sp = "-"; var s = r as SpriteRenderer; if (s != null) sp = s.sprite != null ? s.sprite.name + " " + s.sprite.rect.width + "x" + s.sprite.rect.height + " tex=" + (s.sprite.texture != null ? s.sprite.texture.name : "null") + " col=" + s.color : "SPRITE_NULL";
                    sb.Append("  R ").Append(r.GetType().Name).Append(' ').Append(Path(r.transform)).Append(" cam=").Append(cam.name).Append(" sprite=").Append(sp)
                      .Append(" shader=").Append(r.sharedMaterial != null && r.sharedMaterial.shader != null ? r.sharedMaterial.shader.name : "null").Append(" layer=").Append(r.gameObject.layer).Append(" order=").Append(r.sortingOrder).Append(" size=").Append(bnd.size.ToString("F2")).Append('\n'); n++; break;
                }
            }
            var corners = new Vector3[4];
            foreach (var g in FindObjectsOfType<Graphic>())
            {
                if (!g.enabled || !g.gameObject.activeInHierarchy || g.canvas == null || g.canvas.sortingOrder < 300 || !(g is Image) || ((Image)g).sprite != null) continue;
                g.rectTransform.GetWorldCorners(corners);
                var cam = g.canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : g.canvas.worldCamera;
                var vp = new List<Vector2>(); foreach (var w in corners) { Vector3 v = cam != null ? cam.WorldToViewportPoint(w) : new Vector3(w.x / Screen.width, w.y / Screen.height, 1); vp.Add(v); }
                float x0 = 9, y0 = 9, x1 = -9, y1 = -9; foreach (var v in vp) { x0 = Mathf.Min(x0, v.x); y0 = Mathf.Min(y0, v.y); x1 = Mathf.Max(x1, v.x); y1 = Mathf.Max(y1, v.y); }
                if (x1 - x0 >= 0.6f || !Rect.MinMaxRect(x0, y0, x1, y1).Overlaps(region)) continue;
                var im = g as Image; var spn = im != null ? (im.sprite != null ? im.sprite.name : "SPRITE_NULL") : "-";
                sb.Append("  G ").Append(g.GetType().Name).Append(' ').Append(Path(g.transform)).Append(" sprite=").Append(spn).Append(" col=").Append(g.color).Append(" order=").Append(g.canvas.sortingOrder).Append(" vp=").Append(x0.ToString("F2")).Append(',').Append(y0.ToString("F2")).Append(',').Append(x1.ToString("F2")).Append(',').Append(y1.ToString("F2")).Append('\n'); n++;
            }
            if (n > 0) { count++; Debug.Log("[BBPC.RoleDiag] t=" + Time.realtimeSinceStartup.ToString("F0") + " objetos en region " + region + ": " + n + "\n" + sb); }
        }
    }
}
