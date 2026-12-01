using UnityEngine;
namespace BBPC.UnityRuntime
{
    // BoyAnimator.PlayIdleIfNeed (0x28545AC, cada 0.5 s desde CharacterPresenter/RoleQueue.Update): relanza idle si el estado actual no es loop y ya termino.
    // RecoveredRolePlayer solo lanza idle una vez (clip sin loopTime se queda en el ultimo frame): este componente replica el replay para roles dinamicos.
    public sealed class RecoveredIdleReplay : MonoBehaviour
    {
        private RecoveredRolePlayer player; private RecoveredSpriteAnimator[] animators; private float t0, next;
        public static RecoveredIdleReplay Attach(GameObject root, RecoveredRolePlayer rp)
        {
            if (root == null || rp == null) return null;
            var r = root.GetComponent<RecoveredIdleReplay>() ?? root.AddComponent<RecoveredIdleReplay>();
            r.player = rp; r.animators = root.GetComponentsInChildren<RecoveredSpriteAnimator>(true); r.Restart(); return r;
        }
        public void Restart() { t0 = Time.unscaledTime; next = t0 + .5f; }
        private void Update()
        {
            if (player == null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + .5f;
            float len = 0; bool loop = false;
            bool anyIdle = false; foreach (var a in animators) if (a != null && a.HasState("idle")) anyIdle = true; // sonic_fly (raiz del pajaro, loop) no debe impedir el replay del idle del hijo
            foreach (var a in animators) { if (a == null || (anyIdle && !a.HasState("idle"))) continue; if (a.Loop) loop = true; if (a.Length > len) len = a.Length; }
            if (loop || len <= 0 || Time.unscaledTime - t0 < len) return;
            player.PlayIdle(true); t0 = Time.unscaledTime;
        }
    }
}
