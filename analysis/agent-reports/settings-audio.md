# Ajustes y audio: original vs port (solo lectura)
Fuentes: Ghidra TODO_ordenado 1_GHIDRA_legible_Assembly-CSharp (VA en comentarios), dump.cs/stringliteral.json 6.0.6, analysis/aa_android/se_assets_all_*.bundle (UnityPy, copia), port RecoveredHomeDialogs.cs.
[V]=verificado en Ghidra/dump. [I]=inferido/no verificado.

## 1. Dialogo de ajustes
- Prefab: Assets/BeatMusicSpecial/MainRoom/Settings/SettingsDialog.prefab (catalog.json). Bundle exacto [I] (candidato dialog_assets_all_*).
- Clase: Pages.MainRoom.SetPanel.SettingsDialog : SetPanelDialog (SettingsDialog.c:26, Awake VA 0x29036B0) [V].
- SetPanelDialog: Awake VA 0x2902430; SetOnOffsHandler 0x290254C; OnOffChangedHandler 0x2903018 (SetPanelDialog.c:1124); OnFeedBackClicked 0x2902904; OnPolicyClicked 0x2902B2C; OnTermsClicked 0x2902BC8; OnCleanCacheClicked 0x2902D08 [V].
- Campos: effectOnOff, voiceOnOff, shakeOnOff, notification (OnOff), versionText, clearCacheButton [V].
- SettingItem (dump.cs:174487): Effect=0, Voice=1, Shake=2, Notification=3 [V].
  - Effect (efectos): case 0 -> AudioManager.SetMuteFor(SFX.Volume); tracker sound_effect_on/off [V].
  - Voice (musica): case 1 -> SoundManager.StopBGM (off) / PlayBGM (on) + SetMuteFor(BGM.Volume); tracker bgm_on/off [V].
  - Shake (vibracion): case 2 -> sin mute ni llamada de vibracion localizada; tracker turn_vibrate_on/off [V].
  - Notification: case 3 -> PushManager.SetEnable; tracker notification_on/off [V].
  - No hay toggle de "eco" [V].
- Persistencia: PlayerPrefsSaveManager.SetInt(key) + Save() [V]. Claves: key_setting_bgm_off, key_setting_sound_off, key_setting_vibrate_off (stringliteral.json:55223/55227/55231; 1 = OFF) [V].
- Mapeo Item->clave (SettingKeyStr VA 0x2C732F0, tabla UNK_056b1b30): 0->sound_off, 1->bgm_off, 2->vibrate_off [I].
- Clase antigua NMNH.Game.SettingDialog (dump.cs:186934): IsBGMOn 0x2CE94DC, IsSoundOn 0x2CE9554, IsVibrateOn 0x2CE95CC; GetInt(key)!=1 [V].
- Botones: feedback, privacy, terms, resource list, version. Idioma y cuenta: no aparecen [V].

## 2. Musica del lobby
- Gestor: NMNH.Utility.SoundManager : MonoBehaviour, DontDestroyOnLoad (Awake VA 0x2C72750) [V].
- PlayBGM VA 0x2C72EBC: si IsEnableForType(Voice) y HasStringKey("latest") y valor no vacio -> TryPlayBGM [V].
- TryPlayBGM VA 0x2C7315C (MoveNext 0x2C73E48): GetFileName -> BeatmapResourceManager.GetFullPathForSavedTemp -> UnityWebRequestMultimedia.GetAudioClip (AudioType 13 MPEG) -> audioBGM.clip; Play si needBGMPlaying, si no Stop [V]. Sin fade ni offset en el codigo [V].
- Guardado: SaveLatestSongFilePath VA 0x2C72CB0, llamado en LoadingPresenter._StartLoadPlayRoom_d__20.c:1895, _StartLoadAdventurePlayRoom_d__24.c:1141, _StartLoadGuiderRoom_d__34.c:201 [V]. Se guarda al cargar la sala de juego.
- Parada: StopBGM VA 0x2C73230, llamado en LoadingPresenter.c:40 [V].
- Arranque: PauseAdvBGM VA 0x2C73518 llama PlayBGM si BGM on y no suena. Llamador NO encontrado [I/no resuelto].
- Tras PlayRoom: EndRoomAudioEventObserver.ReceivedPlayBGMIfNeeded VA 0x287CFD4 / ReceivedStopBGMIfNeeded 0x287D028 [V].
- Musica de aventura aparte: PlayAdvBGM VA 0x2C736A4 (AdventurePanel.c:427) [V].
- Splash (SplashPresenter..._d__11.c:1141) solo llama SetMixerBySettings VA 0x2C739E4: SetMuteFor(BGM.Volume, !BGM) y SFX (!SE). No inicia musica [V].
- Mixer: AudioManager SetMuteFor 0x2C6D938, SetFloat 0x2C6D9C8, .cctor 0x2C6DA50 con "BGM.Volume" (AudioManager.c:248, -80 dB). Parametros: BGM.Volume, SFX.Volume, SFX.PlayRoom.MidEffect.Volume [V]. Routing de la cancion al grupo BGM: NO verificado.

## 3. Efectos de sonido
- Gestor: NMNH.Game.SEPlayer : SingletonMono (NMNH/Game/SEPlayer.c). Awake 0x2CE8C7C: isMute = !IsEnableForType(Effect) solo una vez [V]. PlayOneShot 0x2CE8E0C: return si isMute, si no esta en seDict, throttle minPlayIntervalSeconds salvo force; variant concatenado [V]. SetMute 0x2CE9150: sin llamadas encontradas [V]. LoadAudioClipWithLableAsync 0x2CE7BE0 (Addressables label) [V].
- Bundle: se_assets_all_38580d187bd60a535262b674e16fd2e2.bundle [V]. Clips (UnityPy): SE_Tap 0.44s, SE_Click 0.03s mono, SE_Select 1.51s, SE_Confirm, SE_Ahyeah 1.52s, SE_Intro1/2/3, SE_IntroGo, SE_Up_Level, SE_Up_Star, SE_Down_Level, SE_Down_Star, SE_Loss_Sfx, SE_Victory, SE_Coin, SE_Coin_New, SE_Enlarge_SP, SE_Enlarge_ORD, SE_Shrink, SE_Healing, SE_Winter, SE_Xmas, SE_Trial_Unlock, SE_BossFight_End, SE_Win_Arena, SE_Match_N, SE_Survive, SE_HitFire, SE_UnderAttack, SE_Kill_Note, SE_Like_Tap, SE_Energy_Out, SE_Worldboss_Rank, entre otros.
- SoundManager.Play VA 0x2C72888 (gate IsEnableForType(Effect)) [V]: Back/Next->SE_Tap; Play->SE_Confirm; Loss->SE_Loss_Sfx; CountDown1-3->SE_Intro1/2/3; CountGo->SE_IntroGo; UpLevel->SE_Up_Level; UpStar->SE_Up_Star; DownLevel->SE_Down_Level; 11->SE_Down_Star.
- Llamadas explicitas (no componente de boton): "SE_Tap" en BattleBFTeamEditDialog.c:903; "SE_Select" en DecorativePanel.c:1938; "SE_Click" en LotteryRewardsShowcase._PlayDrawAnimationAsync_d__14.c:275; BaseDialog.ShowWithSE VA 0x2CE98B4 [V].
- SE_Ahyeah: solo en stringliteral.json:29807, sin llamador en Ghidra [I].
- Componente ButtonSound/ClickSound: no encontrado [V]. Variantes _W: no encontradas [V].

## 4. Estado del port (RecoveredHomeDialogs.cs)
- Init :35: Preference("SE"/"BGM") = RecoveredPreferences.GetInt(PreferencePrefix+key, 1). Claves propias, 1 = on [V].
- ApplyAudio :58-66: mutea la AudioSource de cancion con !bgm. SILENCIA la cancion en gameplay [V], contrario al original (ver 5).
- Textos inventados: :294 "Aplica a la fuente de efectos de PlayRoom.", :295 "Silencia la cancion sin detener el reloj...", :296-297 vibracion/notificaciones "Preferencia local guardada", :299 "Ajustes guardados en este equipo..." [V].
- No hay musica de lobby, ni SEPlayer/SoundType, ni mixer en el port [V].

## 5. Veredicto de las afirmaciones del usuario
1. "Musica nunca silencia la cancion en gameplay": NO confirmado. BGM.Volume se aplica en cada splash; si la fuente de cancion va al grupo BGM, si se silencia. Routing no verificado. El port SI la silencia.
2. "Solo apaga musica del lobby; al salir del splash suena la ultima cancion": PARCIAL. Lobby = "latest" via PlayBGM; el splash solo fija el mixer. Llamador de PauseAdvBGM sin resolver.
3. "SE controla SFX de UI": PARCIAL. isMute solo en Awake; SoundManager.Play si se gatea con Effect; SFX.Volume depende de routing [no verificado].
4. "Eco/vibracion/notificaciones sin efecto en PC": notificaciones = PushManager.SetEnable (efecto en PC no confirmado); vibracion sin llamada localizada; "eco" no existe. Solo parcial.

## Plan para el obrero
1. Abrir SettingsDialog.prefab (copia, UnityPy/AssetRipper): bundle, toggles, textos i18n reales.
2. Resolver tabla UNK_056b1b30 y confirmar 1 = off en cada clave.
3. Verificar routing de la AudioSource de cancion y SEPlayer a los grupos BGM/SFX (AudioMixerConfig + prefab PlayRoom).
4. Reemplazar ApplyAudio: no mutear la cancion salvo que el routing lo haga; si lo hace, replicar BGM.Volume.
5. Musica de lobby: clip = archivo "latest", desde 0, loop; Stop al cargar PlayRoom; PlayBGM al volver (EndRoomAudioEventObserver).
6. Mapear SoundType->SE_* y PlayOneShot con gate isMute y throttle; quitar textos inventados.
7. Usar claves key_setting_*_off (1 = off) para compatibilidad.
8. Probar en build (una Unity): toggles en MainRoom y persistencia tras reinicio; confirmar con logs, no con PASS.
