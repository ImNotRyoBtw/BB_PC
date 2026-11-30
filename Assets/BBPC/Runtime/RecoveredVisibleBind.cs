using UnityEngine;
using UnityEngine.UI;
namespace BBPC.UnityRuntime
{
    // Icono de celda bajo demanda: BFCoverNetImage.LoadWithIndicator solo se dispara para las celdas que entran en el viewport del scroll
    // (EnhancedScroller instancia/recicla solo las visibles; el panel no precarga). RecoveredCoverCache ya guarda en disco/memoria, asi que la 2a vez sale de cache.
    public sealed class RecoveredVisibleBind : MonoBehaviour
    {
        public static int Requested; private static int diag; // celdas cuyo Bind ya se pidio (diagnostico)
        private RecoveredCoverCache covers; private SongImage cover; private RawImage raw; private bool done; private float next; private Vector2 authored, box; private bool haveAuthored; // box = (wi,hi) del caller original (UpdateRole); si 0, rect authored del RawImage
        private ScrollRect scroll; private readonly Vector3[] a = new Vector3[4], b = new Vector3[4];

        public static void Defer(GameObject host, RecoveredCoverCache covers, SongImage cover, RawImage raw, Vector2 box = default)
        {
            host.SetActive(true); // BFIcon viene inactivo en el prefab (TripleCell): inactivo no corre Update y la descarga asincrona se descarta (isActiveAndEnabled)
            var v = host.GetComponent<RecoveredVisibleBind>() ?? host.AddComponent<RecoveredVisibleBind>();
            if (!v.haveAuthored) { v.authored = raw.rectTransform.sizeDelta; v.haveAuthored = true; } /* rect authored del BFIcon (200x200 en TeamIconButton): el original no lo encoge al padre */
            v.covers = covers; v.box = box; v.cover = cover; v.raw = raw; v.done = false; v.next = 0; raw.enabled = false;
            v.TryBind();
        }

        private void Update() { if (done || Time.unscaledTime < next) return; next = Time.unscaledTime + .1f; TryBind(); }

        private void TryBind()
        {
            if (done || raw == null || covers == null) return;
            if (scroll == null) scroll = GetComponentInParent<ScrollRect>();
            if (scroll != null)
            {
                var vp = scroll.viewport != null ? scroll.viewport : scroll.transform as RectTransform;
                vp.GetWorldCorners(a); ((RectTransform)transform).GetWorldCorners(b);
                float h = a[1].y - a[0].y, w = a[2].x - a[0].x, pad = Mathf.Max(h, 0f) * .15f;
                // Viewport degenerado (sin layout todavia / tamano 0): no hay criterio fiable, se pide ya. Comparacion con tolerancia en ambos ejes.
                bool degenerate = h < 1f || w < 1f;
                if (!degenerate && (b[2].y < a[0].y - pad || b[0].y > a[1].y + pad || b[2].x < a[0].x - w * .15f || b[0].x > a[2].x + w * .15f))
                {
                    if (diag < 3 && Time.unscaledTime > 3f) { diag++; Debug.Log("[BBPC.Covers] fuera de viewport " + name + " vp=" + a[0] + "/" + a[2] + " celda=" + b[0] + "/" + b[2]); }
                    return;
                }
            }
            done = true; Requested++; if (Requested % 10 == 1) Debug.Log("[BBPC.Covers] iconos pedidos bajo demanda: " + Requested + " (" + name + ")");
            var bd = GetComponent<RecoveredCoverBinding>() ?? gameObject.AddComponent<RecoveredCoverBinding>(); bd.fitBox = box != Vector2.zero ? box : authored; bd.Bind(covers, cover, raw, null, false, true);
        }
    }
}
