# Kill divino de Trial + pantalla BeingSummoned (15/16-dic-2026)

## Hallazgos
- HugeKillConfigs/HugeKillConfig/S12MidEffectConfig NO estan en el APK: van dentro de los bundles CDN de cada skill_effect (trial/list levels[].skill_effects[{eff_id, animation{url,md5}}], p.ej. android_god_attack_s28_effect_lv0_1022_1). Solo los scripts estan en el APK. Bundles muestreados en analysis\typetree_api\bundles\godkill (sonic, evil, dutch, squeeze, fire).
- RoleGodMode (level36/level11 de data.unity3d): flyAnimator + GodFly, godMaterial BeatGodEntryTrans, particleTransforms lizi/quan, GodEffect. No existe en los roles del port.
- Ghidra RestoreSkills.GodKillEffect 0x2A97204 (selfWin=false): killer=maker, victima=rol propio; config=HugeKillConfigs.GetKillConfig(false,false)=smallEvenConfig (+0x30); DivineAttackState(true) sube Y a 2 en 0.5 s, Delay 700, ShowUnderAttackEffectWithDuration + Delay(animDuration), DivineAttackState(false).
## Hecho
- tools\freeplay\EntryEffectWorker.cs: si el bundle no tiene entry/s12 config usa huge_kill_configs.smallEvenConfig (compilado; sonic/dutch/squeeze/fire/evil convierten OK probados por consola).
- RecoveredTrialList (skill_effects), RecoveredTrialBattle: carga paralela de packs por eff_id, Replay type 1 -> GodKill (sube killer, efecto sobre BF con RecoveredEntryEffectPlayer, baja). Driver: trialsim.
- BeingSummonedRoom = level29: pack 7a1e0c1e... (level_to_pack.py ahora exporta SpriteRenderer; level_anim.py), RecoveredBeingSummoned.cs (texto/mm:ss/cancelar -> 976 dry-run -> pestana VS), enganchado en ConfirmButton de RecoveredSummon. Driver: summonwait/summoncancel.
## Probado
- Summon: capturas 20261216_003417_1 (sprites originales escalados 896/5, texto, timer, boton) y 002131_3 (cancelar vuelve a VS). Particulas del prefab NO portadas.
- Kill: log "[BBPC.TrialBattle] kill divino eff_sonic_s28 / corruptedworld / dutchman" con process sim (8 type1); NO hay captura del efecto (la 1a quedo tapada por la pantalla Summon, la 2a la partida sim termino antes). Sin verificar visualmente; el movimiento Y del killer asume escala local 1.
## No portado
GodFly/godMaterial/particulas del RoleGodMode, reposicion de VSBattlerInfoText, camera scale, IsGod real (siempre smallEven), 976 real (payload sin captura).
