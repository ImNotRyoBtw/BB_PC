using System.Collections;
using UnityEngine;
using UnityEngine.UI;
namespace BBPC.UnityRuntime
{
    // VSRacePresenter (PlayRoom.S16Effect, 0x280DB6C..0x280E244) para la temporada S22 (season_theme 2 = RunSeason; VSGameManager.IsSeason22).
    // Awake: isRacing = IsSeason22; camaras (Main+UI) a ortho 6,5 (el port: RecoveredRolePresentation.SetCameraSize); isRight = GetCurrentMatchPlayType()==1 (el propio es el BF, lado derecho).
    // SetScore -> CheckLead (0x280DD34): sin isRacing o con lockPkRace no hace nada; inPk nunca se activa en VS (StartPkRace no tiene llamadores); compara pScore/rScore:
    //   propio por delante -> status = !isRight; rival por delante -> status = isRight; empate -> nada. El que va por delante queda a la derecha.
    // SwitchPosition (0x280DDC4): si currentStatue==status o isChanging -> nada. PrepareSwitch (oculta el texto de nombre, emoji off). Sequence 0,5 s: BF.moveTransform.DOLocalMoveX(status ? -3,08 : 0) y
    //   Boss.moveTransform.DOLocalMoveX(status ? +3,08 : 0) (ease por defecto OutQuad); 0,25 s: SetDecorMirrorWithEffect; OnComplete: currentStatue=status, ResetPosition (reposiciona y muestra el texto), isChanging=false.
    // LockedPkRace (0x280E1FC, desde FinishPk): inPk=false, lockPkRace=true (nunca se libera: FinishPkRace no tiene llamadores en VS). RefreshPkRace(result) (0x280E208): 2 -> !isRight, 0 -> isRight, 1 -> nada.
    // Portado aqui: escala 0,75 / pos (+-0,5;-0,5) del Role (SetScaleAndPosition) y espejo SwitchSpriteRender en el swap; NO portado: SetHorizontalKeyRevers (intercambio de las animaciones izq/der del rol) ni DealPlayEffect de los decors, SetEmojiPos/SetEmojiEnable/SetDecorMirrorWithEffect (RoleDecorContainer, el port no tiene los containers de skin en la sala), SetScore(finish=true) de ProcessToNext, escala/posicion (+-0,5,-0,5, 0,75) de RaceComponent.SetScaleAndPosition (containers de skin).
    public sealed class RecoveredVsRace : MonoBehaviour
    {
        private const float Shift = 3.08f, MoveSec = 0.5f;
        private RecoveredFrontend fe; private bool isRight, isChanging, currentStatue, lockPk; private int pScore, rScore; private bool selfBoss;
        private GameObject lastBf, lastBoss; private float bfApplied, bossApplied, bfFrom, bfTo, bossFrom, bossTo, t = -1f; private Transform selfLabel, rivalLabel;

        public static RecoveredVsRace Create(RecoveredFrontend fe, RecoveredVsHud hud, bool selfBoss)
        {
            if (!RecoveredIntenseChasing.IsSeason22(fe)) return null;
            var stage = hud != null && hud.PkRoot != null ? hud.PkRoot.parent : null; // UI/Stage (vive y muere con el HUD del VS)
            var go = new GameObject("VSRacePresenter"); go.transform.SetParent(stage != null ? stage : fe.transform, false);
            var r = go.AddComponent<RecoveredVsRace>(); r.fe = fe; r.selfBoss = selfBoss; r.isRight = !selfBoss;
            if (stage != null) { r.selfLabel = stage.Find("BattlerInfo/PlayerBattlerInfo"); r.rivalLabel = stage.Find("BattlerInfo/RivalBattlerInfo"); }
            if (fe.PlayRoom != null && fe.PlayRoom.Roles != null) fe.PlayRoom.Roles.SetCameraSize(6.5f);
            Debug.Log("[BBPC.VsRace] S22: camara base 6,5, isRight=" + r.isRight);
            return r;
        }

        public void SetScore(int player, int rival) { if (player == pScore && rival == rScore) return; pScore = player; rScore = rival; CheckLead(); }
        private void CheckLead()
        {
            if (lockPk) return;
            if (rScore < pScore) Switch(!isRight); else if (pScore < rScore) Switch(isRight);
        }
        public void LockedPkRace() { lockPk = true; }
        public void RefreshPkRace(int result) { if (result == 2) Switch(!isRight); else if (result == 0) Switch(isRight); }
        // true si el rol (boss/bf) esta ahora en el lado izquierdo (boss por defecto; con currentStatue intercambiados)
        // desplazamiento X actual del moveTransform (BF/Boss) = origen de eTransform (UnderAttack, local 0 bajo RoleDecorContainer/BF; typetree level11 OffenseAndDefense #2450/#2451)
        public float MoveOffset(bool boss) { return boss ? bossApplied : bfApplied; }
        public bool OnLeft(bool boss) { return boss != currentStatue; }

        private void Switch(bool status)
        {
            if (currentStatue == status || isChanging) return;
            isChanging = true; HideLabels(true);
            bfFrom = bfApplied; bossFrom = bossApplied; bfTo = status ? -Shift : 0f; bossTo = status ? Shift : 0f; t = 0f; mirrored = false; pendingStatus = status;
            if (Debug.isDebugBuild) Debug.Log("[BBPC.VsRace] SwitchPosition status=" + status + " p=" + pScore + " r=" + rScore);
        }
        private bool pendingStatus;

        private void LateUpdate()
        {
            var roles = fe != null && fe.PlayRoom != null ? fe.PlayRoom.Roles : null; if (roles == null) return;
            var bf = roles.BfRoot; var boss = roles.BossRoot;
            if (bf != lastBf) { Place(bf, lastBf == null, false); lastBf = bf; } // ReplaceActor hereda la posicion (y el lado/espejo) del actor anterior: bfApplied se conserva
            if (boss != lastBoss) { Place(boss, lastBoss == null, true); lastBoss = boss; }
            if (t >= 0f)
            {
                t += Time.deltaTime; float k = Mathf.Clamp01(t / MoveSec), e = 1f - (1f - k) * (1f - k); // OutQuad
                SetOffset(bf, ref bfApplied, Mathf.Lerp(bfFrom, bfTo, e)); SetOffset(boss, ref bossApplied, Mathf.Lerp(bossFrom, bossTo, e));
                if (!mirrored && t >= 0.25f) { mirrored = true; Mirror(bf, boss, pendingStatus); } // Sequence 0,25 s: SetDecorMirrorWithEffect(status)
                if (k >= 1f) { t = -1f; mirrored = true; currentStatue = pendingStatus; isChanging = false; ResetLabels(); }
            }
            else
            { // los roles recien instanciados (cambio de actor por ambient) heredan el lado actual
                SetOffset(bf, ref bfApplied, bfTo); SetOffset(boss, ref bossApplied, bossTo);
            }
        }
        private bool mirrored = true; private int mirrorState; // mirrorState: 0 = sin espejo, 1 = espejado (status del ultimo SwitchPosition)
        // RaceComponent.SetScaleAndPosition (VSRacePresenter.Awake, S22; typetree level11 #2303): el Role (resetTrans[0]) pasa a pos (+-0,5;-0,5) y escala 0,75 (el signo de x lo conserva el actor: Boss -0,75).
        // La posicion se hereda en ReplaceActor (solo el primer actor se desplaza); la escala del prefab nuevo no se hereda (abs(x)*signo), de ahi que cada actor nuevo se escale.
        private void Place(GameObject go, bool first, bool boss)
        {
            if (go == null) return; var tr = go.transform; if (first) { var p = tr.localPosition; p.x += boss ? -0.5f : 0.5f; p.y += -0.5f; tr.localPosition = p; }
            tr.localScale = tr.localScale * 0.75f;
        }
        // SwitchSpriteRender(mirror) (Boy/BossAnimator): localScale.x = mirror ? -normalScale : normalScale en el transform del animator del rol.
        // BF y Boss reciben mirror = status (DisplayClass25_0.b__0 -> RoleDecorMirrorPresenter.SetDecorMirrorWithEffect: changed = status).
        private void Mirror(GameObject bf, GameObject boss, bool status)
        {
            if (mirrorState == (status ? 1 : 0)) return; mirrorState = status ? 1 : 0;
            FlipX(bf); FlipX(boss);
            if (Debug.isDebugBuild) Debug.Log("[BBPC.VsRace] espejo de roles status=" + status);
        }
        private static void FlipX(GameObject go) { if (go == null) return; var s = go.transform.localScale; s.x = -s.x; go.transform.localScale = s; }
        private static void SetOffset(GameObject go, ref float applied, float target)
        {
            if (go == null || Mathf.Approximately(applied, target)) return; var p = go.transform.localPosition; p.x += target - applied; go.transform.localPosition = p; applied = target;
        }

        // PrepareSwitch: textInfo.gameObject.SetActive(false); ResetPosition (OnComplete): vuelve a mostrar el texto sobre su rol (GetVSInfoPosition); aqui desplazado el mismo tramo de pantalla que el rol.
        private void HideLabels(bool hide)
        {
            if (selfLabel != null) selfLabel.gameObject.SetActive(!hide); if (rivalLabel != null) rivalLabel.gameObject.SetActive(!hide);
        }
        private void ResetLabels()
        {
            var cam = fe.PlayRoom.Roles.SceneCamera; var parent = selfLabel != null ? selfLabel.parent as RectTransform : null;
            if (cam != null && parent != null)
            {
                float d = Shift / (2f * cam.orthographicSize * cam.aspect) * parent.rect.width; // mismo tramo de pantalla que el rol
                Place(isRight ? selfLabel : rivalLabel, currentStatue ? -d : 0f); Place(isRight ? rivalLabel : selfLabel, currentStatue ? d : 0f);
            }
            HideLabels(false);
        }
        private readonly System.Collections.Generic.Dictionary<Transform, float> baseX = new System.Collections.Generic.Dictionary<Transform, float>();
        private void Place(Transform label, float dx)
        {
            if (label == null) return; var rt = (RectTransform)label; float b; if (!baseX.TryGetValue(label, out b)) { b = rt.anchoredPosition.x; baseX[label] = b; }
            var p = rt.anchoredPosition; p.x = b + dx; rt.anchoredPosition = p;
        }
    }
}
