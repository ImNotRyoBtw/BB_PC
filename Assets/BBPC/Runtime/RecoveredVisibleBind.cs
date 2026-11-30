using UnityEngine;
using UnityEngine.UI;
namespace BBPC.UnityRuntime
{
    // Icono de celda bajo demanda: BFCoverNetImage.LoadWithIndicator solo se dispara para las celdas que entran en el viewport del scroll
    // (EnhancedScroller instancia/recicla solo las visibles; el panel no precarga). RecoveredCoverCache ya guarda en disco/memoria, asi que la 2a vez sale de cache.
    public sealed class RecoveredVisibleBind : MonoBehaviour
    {
        public static int Requested; // celdas cuyo Bind ya se pidio (diagnostico)
        private RecoveredCoverCache covers; private SongImage cover; private RawImage raw; private bool done; private float next;
        private ScrollRect scroll; private readonly Vector3[] a = new Vector3[4], b = new Vector3[4];

        public static void Defer(GameObject host, RecoveredCoverCache covers, SongImage cover, RawImage raw)
        {
            var v = host.GetComponent<RecoveredVisibleBind>() ?? host.AddComponent<RecoveredVisibleBind>();
            v.covers = covers; v.cover = cover; v.raw = raw; v.done = false; v.next = 0; raw.enabled = false;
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
                float h = a[1].y - a[0].y, pad = h * .15f;
                if (b[2].y < a[0].y - pad || b[0].y > a[1].y + pad || b[2].x < a[0].x || b[0].x > a[2].x) return;
            }
            done = true; Requested++; if (Requested % 10 == 1) Debug.Log("[BBPC.Covers] iconos pedidos bajo demanda: " + Requested + " (" + name + ")");
            (GetComponent<RecoveredCoverBinding>() ?? gameObject.AddComponent<RecoveredCoverBinding>()).Bind(covers, cover, raw, null, false, true);
        }
    }
}
