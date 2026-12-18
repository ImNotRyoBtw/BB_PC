# Stickers en partida (Trial) + packs de particulas (18-dic-2026) - SIN COMPILAR (licencia Unity)
## Ghidra
- TrialChallengePresenter.CheckEmoticonSimSend 0x2A9B8AC (por frame): 1o de `emoticon_send_actions` sin enviar con ts < playingTs -> `emoticon_info[eid]` -> NotificationCenter nombre 0xe (EmoticonInfoModel, auid del maker).
- EmoticonPresenters.<AddObserver>b__14_0: si auid != propio y EmojiObjHelper.mute -> ignora; si no `RoleDecorContainer.ShowEmoji(model, autoHide=true)` en el contenedor del rival (el maker = lado boss) + callback de ComboCountManager. ShowEmoticonComponent: emoShowTime = 2.0 s, posicion bgImage (+-140,40) segun lado.
## Implementado (no compilado)
- RecoveredWorldBossBattle.cs: WbEmoSend/WbEmoUrl/WbEmoAsset/WbEmoInfo; WbProc.emoticon_send_actions/emoticon_info.
- RecoveredBattleEmoji.AttachReceiver (sin botones, reutiliza ShowEmoticonComponent real + RecoveredStickerAsset, 2 s, respeta Muted).
- RecoveredTrialBattle: emoticonos del maker en Replay + ancla UI que sigue al BossRoot (SceneCamera.WorldToViewportPoint -> hud.Mc); RecoveredVsHud.Mc (propiedad publica).
- Diferencia: el original cuelga la burbuja del RoleDecorContainer en mundo (offset 140,40); aqui ancla UI sobre el boss con offset (0,160) del MakeBubble. Sin audio probado.
- VS 1v1 online: sin WS de partida en el port, no se toca.
## Particulas
- level_particles.py: acepta `Escena=archivo` (packs mezcla); claves "Escena/goN" (ids repetidos entre escenas). Runtime: RecoveredStageParticles.Attach(…, sceneName) busca "Escena/goN" y cae a "goN"; RecoveredUiBuilder pasa source.name.
- b055f18a regenerado (`level_particles.py level18 <dir> Canvas=level18 PlayerResultCell=sharedassets18.assets`): 33 nodos, 11 materiales, 10 texturas PNG (alfa/medias razonables, no truncadas). Copiado a UiPacks\b055f18a... (particles.json, ptextures, particles.v1, ptex.v1).
- Otros packs: 5b7c, ab45, cb20, d4f7, e5a8, b055f1b0/1 = 0 ParticleSystem. 4ea5 (privatemessage, rank effect MagicDust x34) tiene ParticleSystem y NO particles.json; no regenerable aqui: falta el .bundle (sin URL en logs/indice; Addressables/index.json solo da el nombre) y la copia en StreamingAssets impide la regeneracion automatica.
## Pendiente
Compilar y probar: `trialsim; trialopen; trialenter 0; botplay on; trialaccept; waitstate Prepared; trialstart; waitsong 1600; shot; waitsong 2100; shot; waitsong 20700; shot` (emoticonos en ts 1249/1832/20275...). Probar tambien TeamVs/WorldBoss RoomEnd (b055f18a) por la nueva busqueda de nodos.

## Verificación 18-dic
- Compila (exit 0). Trial: con el servidor en S29 no hay season (err 38) -> "sin trial en season"; añadido paso driver `seasonsim` (Dev; RecoveredServiceClient.DebugSeasonFromFile con la season S28 grabada). La partida Trial corre (capturas _mcp_data\shots\20261218_123823_1..3.jpg) pero NO se vio ningun emoticono del maker a ts 1249/1832/20275 y el log no trae "emoticono del maker": Replay no llega a emitirlos (emoji/hud.Mc nulo o emoticon_info vacio). SIN RESOLVER; siguiente paso: log en la creacion de AttachReceiver y tras SongCatalog.Read de emoticon_info.
- Pack b055f18a (WorldBoss/TeamVs END): NO probado.
