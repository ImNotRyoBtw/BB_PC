# Barra del pase freeplay: animacion al volver al main room (original 6.0.6)

Fuentes: Ghidra `_global\BattlePassAnimBar.c`, `_global\HomePageTopView.c:2320-2360`, `_global\BattlePassManager.c`, `Pages\PlayRoom\SingleplayerResultReporterBase.c:100-125`, dump.cs `analysis\m0\dumps\6.0.6\dump.cs:11899` (solo stubs, sin cuerpos).

1. Progreso "mostrado" vs "real"
- Real: `BattlePassManager.battlePassData+0x18` (`point`). Lo escribe `BattlePassManager::SetPoint` (VA 0x266A50C, `_global\BattlePassManager.c:891`) con el valor de la respuesta del report: `SingleplayerResultReporterBase.c:113-124` (`resp+0x24`, nullable int). Tambien `AddPoint` (VA 0x266A4F0, :757) suma al real.
- Mostrado: campo estatico `BattlePassAnimBar.prevTotalPoint` (dump.cs:11902, memoria, no PlayerPrefs). Sin PlayerPrefs en las funciones leidas. No hay campos llamados "pending/lastPoint/added" en la barra; el nombre mas cercano es `prevTotalPoint`.
- `MakePointMark` (VA 0x29D2E20, .c:557) copia el real al "mostrado". Lo llaman `_InitValueSubscriber_b__11_3` (VA 0x29D37C8, :1093-1122, al cambiar point) y `TryAnimWithMark` (VA 0x29D3040, :642-699).
- `ResetMark` (VA 0x29D36B4, :977) pone prevTotalPoint=-1 y prevRedIconVisible=0.

2. Disparo al entrar al main room
- `HomePageTopView` (`_global\HomePageTopView.c:2320-2352`, Start/refresh, lambda `<Start>b__29_14(bool battlePassReady)`): si `NeedAnimator()` (VA 0x29D2F6C, :610: prev>=0 && prev!=real) -> `ResetToPrev` (VA 0x29D3078) + `DoPointChangeAnim` (VA 0x29D321C); si no -> `InitValueSubscriber` (VA 0x29D2788).
- `TryAnimWithMark` (:642) se llama despues y pone prevTotalPoint = GetCurrentPoint() (inmediato, no al final de la tween). Tambien actualiza redIcon.
- `ResetToPrev` (:703-754): slider.maxValue = GetLevelTarget(prev), value = GetLevelPoint(prev); levelText = nivel desbloqueado+1; sliderText = "local / target".
- `DoPointChangeAnim` (:759-871): niveles = nivel(real)-nivel(prev)+1 (min 1). Por nivel, duracion = 1.8/niveles s, ease (SetEase 1), DOTween DOValue del slider hasta GetLevelPoint/GetLevelTarget; OnUpdate actualiza; OnComplete llama al callback.
- `PlayPointChangeAnim` (VA 0x29D3398, :875-936) hace la tween de un tramo; `PointChangeAnimLevelUp` (VA 0x29D35A0, :940-972): levelText = nivel-1 (clamp 0), slider.maxValue=target, value=0, sliderText="0 / target" (reset a 0 al subir de nivel).
- Callback de fin de DoPointChangeAnim: Ghidra lo mezcla con InitValueSubscriber (:1292); lo mas probable es re-enganchar subscriber. No confirmado.
- Sonido/efecto: ninguna llamada de audio ni particula en estas funciones (grep sin resultados). No confirmado si hay en otra clase.

3. Acumulacion entre reports: SI. Cada report hace SetPoint (real) sin tocar prevTotalPoint; el "mostrado" solo cambia en MakePointMark/TryAnimWithMark. Por eso al volver al main room la animacion va de prev al real de golpe, con tantos niveles como se hayan cruzado (varias subidas seguidas).

4. Endpoint: el punto nuevo viene en la respuesta del report de partida (campo resp+0x24 de SingleplayerResultReporterBase, y VSReportHelper.c:301/_SendPlayResult:328 y AdventureRoomController._ReportResult:688 tambien llaman SetPoint). Nombre exacto del JSON no leido aqui; ver docs/network-contracts.md. No hay fetch del pase en esta ruta.

5. Port (`Assets\BBPC\Runtime\RecoveredBattlePassBar.cs`)
- Ya existe animacion: `ApplySnapshot` (:126-151) anima si previousPoint>=0 && previousPoint!=pass.point && isActiveAndEnabled; `Animate` (:162+) usa 1.8f/count por nivel, Render de local/target/unlocked.level+1 al inicio; `MakePointMark` (:153), `NeedAnimator` (:159), `ResetMark` (:160) reflejan el original. Comentario en :148 coincide con TryAnimWithMark.
- Diferencia clave: el port dispara la animacion en cada `BattlePassChanged` (:103, :124-151), es decir al llegar el report, mientras la original la dispara al entrar al main room (HomePageTopView). Si la barra del port esta activa durante PlayRoom, anima antes de tiempo. No probado en Player.
- previousPoint es `static`? (:160 lo resetea); confirmar que sobrevive a cambio de escena como prevTotalPoint estatico.

Que portar
- Disparar la animacion solo al entrar al main room (refresh de HomePageTopView), no en BattlePassChanged.
- Mantener prevPoint estatico entre escenas; el real se actualiza en SetPoint del report sin mover el mostrado.
- Verificar tween por nivel: 1.8/niveles, reset slider a 0 con nuevo max y texto "0 / target" al subir de nivel.
- Texto: levelText = nivel desbloqueado+1 en ResetToPrev; nivel-1 en LevelUp (comprobar en Player).
- Confirmar callback final (InitValueSubscriber?) y si hay sonido (no visto en Ghidra).
- Comprobar con captura que el port no anima durante PlayRoom.
