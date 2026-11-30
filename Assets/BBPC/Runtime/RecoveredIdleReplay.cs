using UnityEngine;
namespace BBPC.UnityRuntime
{
    // BoyAnimator.PlayIdleIfNeed (0x28545AC, cada 0.5 s desde CharacterPresenter/RoleQueue.Update): relanza idle si el estado actual no es loop y ya termino.
    // RecoveredRolePlayer solo lanza idle una vez (clip sin loopTime se queda en el ultimo frame): este componente replica el replay para roles dinamicos.
    public sealed class RecoveredIdleReplay : MonoBehaviour
    {
        private RecoveredRolePlayer player; private RecoveredSpriteAnimator[] animators; private float t0, next; private Vector3 baseScale; private Vector3? fitted;
        public static RecoveredIdleReplay Attach(GameObject root, RecoveredRolePlayer rp)
        {
            if (root == null || rp == null) return null;
            var r = root.GetComponent<RecoveredIdleReplay>() ?? root.AddComponent<RecoveredIdleReplay>();
            r.player = rp; r.baseScale = root.transform.localScale; r.fitted = null; r.animators = root.GetComponentsInChildren<RecoveredSpriteAnimator>(true); r.Restart(); return r;
        }
        public void Restart() { t0 = Time.unscaledTime; next = t0 + .5f; }
        // RecoveredSpriteAnimator.Play (idle replay, pose, transicion de estado) restaura la escala 'default' capturada ANTES de FitHeight en todos los transforms, raiz incluida:
        // el rol se agranda al segundo loop. La primera escala distinta de la base se toma como la ajustada (FitHeight) y se reimpone si la animacion la resetea a la base.
        private void LateUpdate()
        {
            var cur = transform.localScale;
            if ((cur - baseScale).sqrMagnitude > 1e-8f) { if (fitted == null || (cur - fitted.Value).sqrMagnitude > 1e-8f) { fitted = cur; Debug.Log("[BBPC.IdleReplay] escala ajustada " + name + " base=" + baseScale + " fit=" + cur + " animatorEnRaiz=" + (GetComponent<RecoveredSpriteAnimator>() != null)); } }
            else if (fitted != null) { transform.localScale = fitted.Value; Debug.Log("[BBPC.IdleReplay] escala reimpuesta " + name + " " + fitted.Value); }
        }
        private void Update()
        {
            if (player == null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + .5f;
            float len = 0; bool loop = false;
            foreach (var a in animators) { if (a == null) continue; if (a.Loop) loop = true; if (a.Length > len) len = a.Length; }
            if (loop || len <= 0 || Time.unscaledTime - t0 < len) return;
            player.PlayIdle(); t0 = Time.unscaledTime;
        }
    }
}
