# Efectos de fase PK del VS 1v1 (S28): evidencia y alcance

## Donde estan los componentes (UnityPy sobre data.unity3d del APK; script: %TEMP%\w\find.py, tipo MonoBehaviour por m_Script)
- level11 (= OnlineVSPlayRoom, mismo level que el pack del HUD): VSPKAnimationController #2142 (GO "Roles"), VSLegacyController #2295 (GO "LegacyController"), MidEffectController #2296, S17NPCDisplay #2297, S17NPCEffect #2298, NPC S14/S15 #2147/#2148 (S14NPCComponent #2318, S15NPCComponent #2546), RoleDecorContainer bf #2308 / boss #2309, PkDisplayConfig pk_display_config #512 (sharedassets8), HugeKillConfigs GodDefaultConfigs #5318 (resources.assets), c_squish #509, win_squish #510, effect_config_default #511, s25_effect_normal #513. level8 tiene copias (VS offline); level22 = Team*.
- Son referencias serializadas de la escena (no carga por ruta). Claves Addressables NPC/Even, NPC/EvenEffect, NPC/exit_grad, S23KillEffect/s23PkEffect existen en analysis\aa_android\catalog.json (solo temporadas viejas).

## Que usa S28 (evidencia)
- _mcp_data\server_replies\season_need_description.json: season_id 28, season_theme 2. dump.cs:114741: theme 2 = RunSeason = VSGameManager.IsSeason22 (0x2A0ECD0, `Theme==2`).
- PlayRoomPkPresenter._FinishPk_d__17 (Ghidra S14Effect): StartCoinTossing solo si S24 (theme 4); StartSettlementEffect[WithoutDefault] solo S20/S21/S23/S25 (themes 0,1,3,5). Con theme 2 NO hay settlement ni coin: llama VSRacePresenter.LockedPkRace + 300 ms. StartPk con S22 llama IntenseChasingEffectController.StartPk. (Ninguna de estas clases existe en el port.)
- StartPk -> NpcExitImmediately + PerformNpcEntry(phaseIndex): PKAnimationControllerBase.PerformNPCEntry (0x28110D8) exige phase.NPC.name no vacio y esta en npcAssetDict. Las 3 fases de ws_1210_1.json no traen ningun campo npc (0 coincidencias) -> no-op en S28.
- ExecutePk -> VSLegacyController.ShowEffectByWorldFaction (0x2803398): solo si result in {0 Fail, 2 Win} (PkResultType, dump.cs:69681); segun resolution.action_type: 1 DealNpcEffect, 2 DealNpcDisplay, 3 DealS21MidEffect. S28 trae action_type 3, display_type 100, box_id/keepsake_id y win_animation.
- DealS21MidEffect -> WinAssetsModel(win_animation) -> GetMidConfig (S12MidEffectConfig) -> MidEffectController.GeneralKillEffectByMidConfig(config, selfWin): en el PERDEDOR, OffenseAndDefenseComponent.ShowUnderAttackEffectWithDuration(config) y espera config.animDurationMs. Si config.disableSpriteRendererTransformTransfer==0 etc. el prefab copia transform/color/sprite de los SpriteRenderer del rol (CloseSpriteRendererTransformTransfer en ExecutePk).

## Resoluciones S28 (fase -> win_animation, md5 verificado al descargar de la CDN sin proxy)
- fase0 [33882,41559] type1: android_game_s28_effect_lv0_1021 (md5 d9fb3934aa48669bc3ff92366b85aef0, 59 KB): config animDurationMs 4440, prefab Victim (12 SpriteRenderer con sprite placeholder "BaseDialogScreenshot" alfa 0, 12 AudioSource con game.mp3, clip Victim: escala/alfa de color/active), roleAnimatorController victim_bf (1.5 s, 5 colores de SpriteRenderer del rol). Shader Sprites/Color estandar.
- fase1 [56471,70412] type2: android_universe_s28_effect_lv0_final (4c593bf63298433fee006a2c6e908057, 201 KB): 72 sprites reales (idle_*, loop_particle_*) en atlas 2048 ETC2, clips universe_idle/loop/Victim/victim_bf (4.0 s, scripts MonoBehaviour 114 sobre el rol).
- fase2 [90353,100235] type1: android_sonic_s28_effect_lv0_1024 (no inspeccionado).
- pk_bar de cada fase ya convertido (PkBars). Descarga: http://cdn.makeawesomeapps.com/mtools/beatmusic/role/<nombre> (200 sin proxy).

## Decision
- Settlement/CoinTossing/NPC entry: NO aplican a S28 (no inventados). Solo existen para otros temas de temporada.
- El efecto real de S28 (kill effect del perdedor) NO se porto: depende de la infraestructura de roles (RoleDecorContainer / OffenseAndDefenseComponent: transferencia de sprite/transform/color del rol al prefab Victim, animator victim_bf sobre el rol), que vive en RecoveredRolePresentation/RecoveredRoleAssets (zona MCP), y de clips con curvas en muscle-clip + scripts 114 sin definir. Hacerlo a medias seria inventar.
- Siguiente paso viable (si se desbloquea la zona MCP): reutilizar el conversor de prefabs (StagePackWorker) con estos bundles de win_animation, y enganchar a RecoveredPkSliders.ExecutePk (t > end+2000, result Win/Fail) el prefab sobre el rol perdedor con animDurationMs.

## Correccion (10-dic, verificado con captura y typetree)
- El sprite "BaseDialogScreenshot" NO es un placeholder: es el popup real "TIPS / Loading Failed... Network Error / OK" (726x387, textures/f901e8...png). El efecto Victim son 12 popups de error apilados sobre el rol perdedor; el prefab no copia sprites del rol (scripts del prefab: solo GroupedAudio y FlipFixer; config s12_mid_effect_config: disableSpriteRendererTransformTransfer=1, BasedOnRolePosition=0, transferredShaderParams=[_OverlayColor]).
- El alfa 0 es solo el valor serializado inicial: el clip Victim lo anima a 1 (Fire: t=0.1 s; Text1: t=1.6 s...), escala 0.7->1.08->1->0.62 y activa los AudioSource. victim_bf solo tiene una curva m_Sprite (null,null) sobre el SpriteRenderer auxiliar de RoleEntryAnim: no tiene efecto visible sobre el rol.
- Ghidra: GeneralKillEffectByMidConfig (0x27E52F0) -> OffenseAndDefenseComponent.ShowUnderAttackEffectWithDuration (0x282FC6C) -> AnimationPart.ShowEffect (Instantiate(config.prefab, eTransform)) + SetSelfAnim (InitRoleEntryAnim con roleAnimatorController + SetTrigger) + WaitConfigFinish. SetObjPosition solo mueve si BasedOnRolePosition (0 aqui).
- Port: ya funcionaba (RecoveredPkSliders.ExecuteRoutine -> RecoveredEntryEffectPlayer). Captura: _mcp_data\shots61210_230911_3.jpg / _6.jpg (popups TIPS sobre el rol YOU, ~43,4-46 s de cancion).

## Fases 1/2 y posicion (11-dic)
- eTransform (UnderAttack) esta en local 0 bajo BF/Boss (typetree level11 OffenseAndDefenseComponent #2450/#2451, underAttackPart #821/#820): el efecto va en el origen del contenedor + desplazamiento de carrera (no en el rol). Corregido (RecoveredVsRace.MoveOffset).
- Bindings 114/212 de victim_bf: RoleEntryAnimExtra.containerPosition/containerScale (xyz) + SpriteRenderer m_Color.* del helper; transfieren al contentContainer del rol (RoleEntryAnim.DealTransfer, flags ~disabledContainerTransformTransferType=7). Implementado en EntryEffectWorker/Player.
- Capturas: _mcp_data\shots\20261210_235017_{2,3,4}.jpg (fase 1: agujero negro Universe en el boss, parcialmente recortado a la derecha), 20261211_000051_{2,3}.jpg (fase 2 sonic: monedas/aro sobre BF, BF desplazado/girado).
