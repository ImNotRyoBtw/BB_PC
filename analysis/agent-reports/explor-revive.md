# Explorador: Revive en partida (GameStageController / ReviveButtonControl)
Fuente: TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp (NMNH\Game\PlayRoom\GameStageController.c, PlayRoom\ReviveButtonControl.c) + analysis\m0\dumps\6.0.6\dump.cs. Solo lectura. Leyenda: CONFIRMADO = visto en decompilado/dump; NO ENCONTRADO = no hallado.

## 1. Qué pasa tras revivir
- CONFIRMADO: los 3 caminos de revive (AD, VIP, gratis) terminan con `GameStageViewModel::Increase(vm, vm+0x18, notify=1)` (sube Blood hasta CurrentMaxBlood), `SetStage(this,1)` (pausa: `IsPaused=1`, pausa audio/roles) y `ShowPauseNode(this)`. El AD no llama ShowPauseNode en `_b__145_0` (0x2D1EA84, L15791) sino SetStage(1) y luego startButton/maskSprite.
- CONFIRMADO: el juego queda pausado hasta que el jugador despausa. Despausar = `ContinueCountdown` de `CountdownSpritePresenter` (0x2D0D988, CountdownSpritePresenter.c L320): cuenta regresiva con UniRx Interval cada `CountdownIntervalByMillionSecond` ms, `Take(ReleaseTime)`; `_b__24_0` (0x2D0DC80) llama countDownAction(ReleaseTime--); `_b__24_1` (0x2D0DCA8) llama finishAction. El 3-2-1 es esta cuenta.
- CONFIRMADO: `ContinueCountdown` no hace nada si ReleaseTime<1. `SetActionAfterCountdown` (0x2D0D544) define countDownAction/finishAction; NO ENCONTRADO ningún caller en NMNH (solo la definición en CountdownSpritePresenter.c) → qué hace finishAction (¿SetStage(0)?) y los valores de intervalo/ReleaseTime no están en el decompilado de NMNH.
- Duración de inmortalidad: NO ENCONTRADO. No hay campo invincible/protect/godMode en GameStageController/ViewModel/Countdown. Único candidato que aparece: `RoleGodMode` (dump.cs L65711: isGodStatus, IsGod, IsTrialGod, godMaterial, godEffect, flyAnimator), pero no hay evidencia de que lo use el revive (no verificado).
- NO ENCONTRADO: ningún flag de inmortalidad; no verificado que el daño se ignore durante la pausa.
- HP tras revivir: AD → `Increase(vm, vm+0x18, 1)` (vm+0x18 es el valor pasado; el 2º argumento es el valor de recarga, no verificado si es el HP de revive). VIP → `IncreaseMaxBlood(vm, moreHp)` (0x2CF74E8: CurrentMaxBlood += moreHp) y luego `Increase(vm, vm+0x18, 1)`. Gratis → solo `Increase`. Puerta: CurrentMaxBlood sube solo por VIP/compra MoreHp (MoreHpPurchaseSuccess 0x2D1D454, L10791).
- Blood: `Increase` (0x2CF7508) = min(Blood+x, CurrentMaxBlood).

## 2. Botones del panel de muerte
- Ver anuncio: `ReviveCountdownContainerContinueButtonClicked` (0x2D1C29C, L10097) → `ADHelper.IsReady(0)` / `IsReady(2)` → `TryShow` → `_b__145_0(isReward)` (0x2D1EA84). isReward=false: solo ContinueCountdown (sin revive). isReward=true: SendV2ReviveAppLog("ad") + Increase + SetStage(1). CONFIRMADO. Visibilidad: `ReviveButtonControl.RefreshButton` (0x27D5838) muestra reviveADButton cuando QuerySkuTimes(-10006)<1 (ver abajo).
- VIP rojo "free revive" (`reviveVipButton`, `freeForVipButton`): `RefreshButton` muestra reviveVipButton (y oculta AD y reviveTimesButton) si `UserInfoManager.isVIP.Value` (UserInfoManager+0x28 → ReactiveProperty<bool> +0x10, deducido de dump L174296 `isVIP`) Y `reviveTimes < 3` (campo del componente +0x78). CONFIRMADO en código; el "VIP" es isVIP de UserInfoManager, NO has_purchased del pase (has_purchased aparece en dump L12791/L48121, no ligado aquí).
- VipContainerContinueButtonClicked (0x2D1C764, L10235): IncreaseMaxBlood(moreHp) → SendV2ReviveAppLog("vip") → Tracker revive/"vip_revive" → StopPlay/SFX 7 → CancelCountdown, ocultar container → Increase → `ReviveButtonControl.ReviveTimesCount()` (0x27D5BCC: reviveTimes++ y refresca) → SetStage(1) → ShowPauseNode. Wrapper 0x2D1C78C (L10372) sin argumento.
- Gratis / usos (SKU -10006 "/10"): `RefreshButton` (L158) QuerySkuTimes(0xffffd8f6 = -10006)<1 → muestra AD. Si ≥1 → muestra reviveTimesButton con texto `N + "/10"` (literal, L189), donde N = `UserInfoManager.StarterPackReviveTimes` (+0x80, PlayerPref "STARTER_PACK_REVIVE_TIMES", getter vtbl+0x178; si N<1 → AD). CONFIRMADO.
- FreeReviveTimesContinueButtonClicked (0x2D1CFB0, L10627): Tracker revive/"times_revive", CancelCountdown, ocultar container, Increase(vm,vm+0x18,1), StarterPackReviveTimes = N-1 (setter vtbl+0x188, local), RefreshButton, SetStage(1), ShowPauseNode. NO hay POST ni descuento de SKU -10006 aquí. NO ENCONTRADO dónde se descuenta el SKU (¿servidor?).
- Cerrar/abortar: ReviveCountdownContainerCloseButtonClicked (0x2D1BB28), SendV2ReviveAbortAppLog (0x2D1BF2C, "click_abort"), luego GameOver (L9981).
- Botón que lleva a VIP / moreHealth: `RefreshMoreHealthButtonExist` (0x27D5A60, L211): oculta/muestra moreHealthButton según SKU -10003/-10004/-10005 <1 (y IAPManager.IsInitialized). MoreHpPurchaseSuccess (0x2D1D454) es la compra. NO ENCONTRADO el destino exacto (¿abre tienda VIP?).
- Límite: ReviveTimesCount solo sube reviveTimes en la rama VIP (y `reviveTimes<3`). CONFIRMADO: máximo 3 revives VIP por instancia del componente. NO ENCONTRADO límite de revives por partida global ni si el componente se recrea por partida.

## 3. ¿El report lleva algo del revive?
- ReportResultWithStory (0x2D18520, L4831) → _ReportResultStoryAndRetry_d__89 (0x2D1FC88) → `NetworkHelper.POSTRequest("/beatmusic/result/report", dict, extra)`. CONFIRMADO.
- Claves literales en ReportResultWithStory (grep de strings): client_id, sid, aid, role, story, story_id, score, progress, perfect, great, good, miss, has_full_combo, blood, over (bool, literal 0 en una rama), final, full_score, c_count, game_mode, bf, exbf_level, gf, arrow, click_effect, decors, revive, story. En d__89: "rjm" (this->b) y el dict `extra`.
- `"revive"` = OwnRolesManager +0xD8 → GetValue() (vtbl+0x178): el ID de skin de revive equipado (p. ej. __DEFAULT_REVIVES__), NO un contador. CONFIRMADO (L5289-5295). No hay clave tipo revive_count/revive_times en el report. CONFIRMADO.
- Campos no vistos como literales en este bloque (actual_bf, actual_gf, rsids, extra_blood): NO ENCONTRADO en el decompilado de ReportResultWithStory; aparecen en los logs reales según explor-vs-endpoints/LogAll (no re-verificado aquí).
- SendV2 / POST de revive aparte: CONFIRMADO no hay POST en los handlers de revive (AD, VIP, gratis). Solo Tracker.Send/V2_Send (game_room/revive/{display, vip_revive, times_revive, click_abort, ad}) y SendV2ReviveAppLog/AbortAppLog. NO ENCONTRADO el endpoint que consume el SKU -10006 ni la compra del revive.
- Bloqueo del report tras revivir: NO se encontró ninguna comprobación en ReportResultWithStory (coincide con explor-20261130f §2: no bloquear).

## Pendiente (NO ENCONTRADO)
- Duración de la inmortalidad y el valor de ReleaseTime/intervalo del countdown (caller de SetActionAfterCountdown fuera de NMNH/Game/PlayRoom, o en prefab).
- finishAction exacto tras el countdown.
- Endpoint que descuenta -10006 y que da el VIP/isVIP (UserInfoManager).
