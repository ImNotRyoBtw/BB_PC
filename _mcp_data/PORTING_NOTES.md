[2026-11-21 18:09]
# Notas BB_PC (2026-11-21)
Estado: parches 2–14 aplicados (fix14 aplicado a mano por el usuario). Nada validado en Player por mí; solo veo compilación/log vía este conector.
Cambios recientes: fix12 (Slider JSON, casts), fix13 (BFStoreDialog cast, RecoveredDebugCapture F9), fix14 (NRE en RecoveredUiTree.Find/ApplyProfileName; log [BBPC.Net] al rechazar envelope).
Pendientes: skins 1 personaje (¿cuenta de prueba?), skins "gigantes" (ambiguo), animación de sorteo/Saltar, diálogos EX/auto-desbloqueo/desafío, Legacy Current, preview animado.
Reglas: sin compras/giros salvo petición explícita; cambios pequeños; no declarar PASS sin que el usuario pruebe en el Player.
Docs: BB_PC_BOOTSTRAP/HANDOFF/OPEN_QUESTIONS en raíz del workspace; CAMBIOS_TIENDA.md en el proyecto.

[2026-11-21 18:14]
## 2026-11-21 build temporal
- Build 1 falló: RecoveredDebugCapture.cs(39) CS0103 'ScreenCapture' (módulo screencapture no está en Packages/manifest.json). Corregido con edit_file: captura por corutina (WaitForEndOfFrame + ReadPixels + EncodeToPNG, módulo imageconversion sí presente).
- Build 2 (job a0d7ee6d): "Build Finished, Result: Success", exit 0. Editor.log solo avisos de licencia/red (sin ULF, curl error 6) que no afectan.
- El Player temporal arrancó pero la captura solo muestra el aviso del Firewall de Windows (bb_pc.exe) sobre el splash de Unity; Player.log vacío → NO se validó nada en ejecución. Pendiente: que el usuario pulse Permitir/Cancelar y pruebe en el Player.
- Pendiente de comprobar por el usuario: giro → buscar línea [BBPC.Net] ... rechazado en Player.log.

[2026-11-21 22:00]
## 2026-11-21 prueba de tienda (unity_run_test, rebuild=false)
Guion que funcionó para abrir la tienda: `wait 6; key enter; wait 10; move 880 685; wait 1; click 880 685; wait 8; shot tienda1; scroll -10; wait 2; shot tienda2`. El clic en (880,685) (coords 1280x720) abre la tienda desde la barra inferior. (Un primer intento con click 900 690 sin move previo no cambió de página.)
Resultado: el HUD muestra 1842 diamantes (la identidad cargó en el menú), pero la tienda mostró "Tienda sin datos. Tienda requiere identidad propia y hora verificadas" con banners/sorteos vacíos y 3 celdas BF vacías; scroll -10 no movió nada. Sin giros ni compras. Pendiente: ver si es carrera de arranque (hora/identidad aún no verificadas al abrir) y reintentar con más espera.

[2026-11-22 00:23]
## 2026-11-22 prueba tienda (1 corrida, rebuild=false)
Guion: wait 6; key enter; wait 25; shot inicio; click 880 685; wait 10; shot tienda1; scroll -10; wait 2; shot tienda2.
- inicio: menú Freeplay con HUD "ÚLTIMO SALDO CONOCIDO" (sin números en diamantes/tickets) → sigue en modo offline.
- tienda1: abre la tienda; muestra 1842 diamantes pero "Tienda sin datos. Tienda requiere identidad propia y hora verificadas", banners/sorteos vacíos, 3 celdas BF vacías.
- tienda2: NO es el juego: capturó el escritorio (chat de Claude); el juego perdió foco/cerró antes del scroll.
- Player.log: sin [BBPC.Net], sin "rechazado", sin Exception. Cierre: Application.Shutdown y "Input System ... Shutdown" presentes → cierre limpio. Sin acceso a lista de procesos, no puedo confirmar que no quede ninguno.
- Causa probable (sin confirmar): BBPC.Windows.OnlineEnabled=0 en este build → no arranca la identidad/hora (RecoveredFrontend.cs:324). Siguiente: activar modo online en ajustes del build (o PlayerPrefs) y repetir. Sin giros ni compras.

[2026-11-22 03:56]
## 2026-11-22 tienda online (start_test job 988909c0, rebuild=true, game_args=-bbpc-online)
- Compilación: 1er intento falló por RecoveredTestDriver.cs(100) CS0103 'ScreenCapture' (módulo no está en manifest). Fix mínimo: Texture2D + ReadPixels en Shot(). 2º build OK (exit 0).
- Guion: wait 6; shot inicio; click 880 685; wait 25; shot tienda1; scroll -10; wait 2; shot tienda2. driver.log: el clic cayó en NavigationBar/ShopButton (correcto).
- Player.log: [BBPC.Online] arranque online (OnlineEnabled=1, flag -bbpc-online=True, identidad guardada=True); luego terminó con identity/time/config/profile/wealth/roles/catalog = True; requests 200 Success (advertise, app_config, init/config, time/sync, dynamic, wealth, profile/v2, role/own, stage/list…). Sin "rechazado", sin excepciones.
- Resultado visual: la tienda YA muestra datos reales (banners "Súper paquete", sorteo EX Void Matt, VS Legacy). La captura inicial seguía con "ÚLTIMO SALDO CONOCIDO" a los 6 s (aún cargando). Scroll -10 desplazó los banners del carrusel, no la lista (la lista no se movió; sin verificar si debía).
- Sin giros ni compras. Pendiente: revisar el resto de la tienda (scroll no bajó), línea [BBPC.Online] completa (el conector recorta a 300 caracteres).

[2026-11-22 04:08]
## 2026-11-22 skins (1 corrida online, job c4ec7dd3)
- Skins con -bbpc-online: role/own = 200 Success y OwnRolesVerified=True, pero la lista muestra 1 personaje (A BF, __DEFAULT_BF__, EN USO). Con la cuenta Oswald999461 (parece de prueba) lo más probable es que de verdad solo tenga el por defecto; no descartado un fallo de lectura de bfs.
- Añadido log diagnóstico (RecoveredSkinsScreen): "[BBPC.Skins] role/own recibido: bfs=N gfs=N revives=N verificado=...". Build temporal OK (job 433bc267, exit 0). Aún NO ejecutado: pendiente de una próxima corrida online (o prueba del usuario) para ver los conteos crudos.
- La captura de la prueba salió con una ventana de chat superpuesta al final (el escritorio del usuario), no del juego; la de "skins" sí es del juego.
- No se hicieron giros ni compras ni clics dentro de pantallas.

[2026-11-22 19:50]
2026-11-22 skins: "skins con 1 personaje" CERRADO (el original también muestra solo A BF en cuenta nueva). Preview animado: RecoveredSkinPreview.cs (BF_Default del bundle 62dffd44…, idle cada 0,5 s, toque = pose aleatoria left/down/up/right_success + clip aleatorio). Tamaño 20% ancho x 12% alto del lienzo. Sonidos: GameUIConfig.bfClickSound = 8 clips (Ai/Ayy/Bep/Boa/Dah/Duh/Eah/Uhh_Short) y gfClickSound = 4 (Down/Left/Right/Up), extraídos de android_ui_config_black_2026052919 (prueba.7z del usuario); falta copiarlos a Assets/BBPC/Resources/RecoveredSkins606/BfClick/. Pendiente: GF/Revive animados, skins CDN (otros bundles), tap GF (gfClickSound). Commit fe942ff. Build temporal OK. No declarado PASS.

[2026-11-22 19:59]
2026-11-22 capturas: el MCP reduce TODA captura a 854x480 (grab_client resize), por eso la ventana vertical real (414x896, la fija WindowsWindow) salía deformada. Solución: comando de driver `window 1280 720` (RecoveredTestDriver) -> el juego hace letterbox y la captura sale sin deformar (click por ref 1280x720; Skins en ~ (773,684) con ventana 1280x720). Arreglo ideal en unity_mcp.py: no usar resize((854,480)) sino conservar proporción. Skins: GetMoreButton (<2 roles, no en GF), PIN/HIDE solo en roles gestionables, sin línea de estado, escala del personaje x1.15. Commit 48be29f. Pendiente: copiar BfClick/*.wav a Assets/BBPC/Resources/RecoveredSkins606/BfClick/ (zip entregado), GF/Revive animados, tap GF, skins CDN. No PASS sin prueba del usuario.

[2026-11-22 20:31]
2026-11-22 skins GF: RecoveredSkinPreview ahora anima GF_Default (bundle 62dffd44…): GirlAnimator.PlayIdleIfNeed/PlayIdle cada 0,5 s alterna IdleRight (primero) / IdleLeft; toque GF = PlayIdle + clip aleatorio de GfClick (4 wav). Tamaño GF ~20%x15%, centro ~26% de la altura. Commit b533194. Captura gf_tab OK (ventana 1280x720 con `window`). Pendiente: Revive (usa otro objeto, deathAnimator/Revive(Clone)/curAudio, no adivinar), celda silueta "Obtener Más" en la lista de GF (MoreGfButton que hoy se desactiva; ver CustomBfPanel.moreGfObject), skins CDN. Sin PASS: el usuario debe probar movimiento y sonido en el Player.

[2026-11-22 20:39]
2026-11-22 skins GF celda silueta: evidencia Ghidra — TripletCellView.Refresh 0x28BAB60: por cada slot g=index*3+i, si type==1 (GF) y g>=count y !get_shms => getMoreIcon (IconButton, MoreGfButton del prefab TripleCell: BfIcon sprite default_gf teñido negro + texto key get_more_to_shop) activo; el último slot decide. CustomBfPanel.GetNumberOfCells 0x28BA908: ceil(count/3), +1 fila en GF si count%3==0. IconButton.GetMoreGf 0x28C2888: log tracker click_get_more_gf + getMoreGfAction (destino real no visible en Ghidra; por la key 'get_more_to_shop' lo enlacé a la pestaña Tienda). Implementado, commit 685bafa, captura gf_more coincide con tu hoja. Asumido get_shms=false (SHHelper no investigado). Pendiente: Revive, skins CDN.

[2026-11-23 07:22]
2026-11-23 skins Revive: BLOQUEADO por asset. Ghidra: OwnRolesManager.LoadDefaultRevive carga Resources "RolePrefabs/Bf_Death" (prefab UI con Animator; CustomBfPanel.SetShowDeath 0x28B9B84 lo instancia bajo bfDeath con SSImagePivotFixer; toque en pestaña Revive: SetActive false/true del objeto para reiniciar la animación, StopPlay, y si el nombre es "Revive(Clone)" espera 0.7 s (DOTween, SetUpdate unscaled) y reproduce curAudio con PlayOneShot; si no, SEPlayer.PlaySpecifiedClip(curAudio)). Ese prefab, su AnimatorController/clips/sprites y el audio NO están extraídos en mis archivos (solo hay bundles CDN android_death_*). Hoy el port muestra la portada estática, más grande que el original (captura revive_tab). Necesito: exportar RolePrefabs/Bf_Death (+ clips, sprites, audio) de data.unity3d/resources.assets del APK 6.0.6. No adivinar la animación.

[2026-11-23 07:37]
2026-11-23 Revive — evidencia nueva (APK 6.0.6 del usuario extraído en sandbox: /home/claude/work/apk/x). 1) RolePrefabs/Bf_Death (resources.assets, pathID 2565) = RectTransform+Image(sprite 'icon' = corazón roto)+Animator SIN controller: es solo el fallback local, NO lo que muestra el juego (typetree generado con TypeTreeGeneratorAPI + libil2cpp + global-metadata, confirmado m_Sprite=1546 'icon'). 2) El Revive por defecto real viene del servidor: default_revive = rid __DEFAULT_REVIVES__, title 'Default Revive', icon death_eliteoctoling__9.png, animation.url http://cdn.makeawesomeapps.com/mtools/beatmusic/role/android_0609_death_eliteoctoling md5 971dd34e1ba1c9f8e9add2e8e60b05fb. 3) Los bundles death_* de la CDN tienen un GameObject 'bf_death' (Image + Animator), clips Death1 (16 fps, 2 s, sin bucle) y Death2 (6 fps, 1 s, bucle), controller, ~26 sprites y 1 AudioClip 'bf_death_sound'; las claves de sprite están en el clip optimizado (pptrCurveMapping + stream), no en m_PPtrCurves. 4) El video del usuario (480x1040) muestra la secuencia: mancha morada del octoling -> elipse blanca/línea -> fantasma azul pequeño que se mueve -> globo RETRY? en bucle (= Death1 luego Death2). 5) sharedassets24 'default_death' (calavera con RETRY) NO es esto: es la pantalla de muerte normal. 6) La sandbox NO resuelve cdn.makeawesomeapps.com. Falta: que el usuario descargue ese bundle (URL arriba, comprobar md5) y lo adjunte; luego convertir (decodificar stream de clips) + reproductor Image sprite-swap en la pestaña Revive + toque: reinicia animación, 0,7 s y suena bf_death_sound (si el objeto se llama 'Revive(Clone)') o suena directo.

[2026-11-24 00:14]
2026-11-24 Revive por defecto: bundle android_0609_death_eliteoctoling recibido (md5 OK). Convertido con UnityPy: 29 sprites, Death1 (21 claves, 9 fps, 2.444 s, sin bucle) -> Death2 (8 claves, 6 fps, bucle) con exitTime 0.939 (DeathAni->DeathLoop); Image 471x417 en (47,-20) dentro de BfDeath (512x512, escala .7); audio bf_death_sound.wav. Código: RecoveredRevivePreview.cs (nuevo) + RecoveredSkinsScreen (revivePreview, toque -> reinicia + sonido a 0,7 s). Assets en BBPC_revive_default_assets.zip -> Assets/BBPC/Resources/RecoveredSkins606/Revive/eliteoctoling/ (revive.json, *.bytes PNG, wav); el conector no escribe binarios, los extrae el usuario. Sin compilar/verificar aún. Pendiente: tiempo del sonido (0,7 s según Ghidra de resumen) y si el audio suena al mostrarse; sin PASS.

[2026-11-24 02:21]
2026-11-24 Revive por defecto implementado y compilado (rebuild OK). Bundle bajado con fetch_url (https, md5 OK) y exportado con unity_export_bundle a Resources/RecoveredSkins606/Revive/eliteoctoling/{Sprite,AudioClip}; ReviveSpriteImporter (Editor) los importa como Sprite sin escalar NPOT; revive.json (tiempos de Death1/Death2) escrito por write_file. Driver (window 1280 720, Skins > REVIVIR BF): captura a 0,4 s = mancha + flash; 1,3 s = fantasma azul; 2,4 s y 3,1 s = fragmentos (final de Death1 / ciclo de Death2). Sin errores en log. NO verificado: sonido (0,7 s tras el toque) ni el toque en Player; posición/tamaño frente al video aproximados (rect 471x417 dentro de BfDeath .7). Sin PASS.

[2026-11-24 02:57]
2026-11-24 (tanda tareas 1-5). Compila OK con RecoveredTestDriver nuevo (re-añadido comando `window` que faltaba) + RecoveredSongLog. Revive por defecto confirmado con inspect+clip (14 cuadros: mancha->flash->fantasma->fade->chispas). Tarea 4 hecha: RecoveredStageContent.Prepare ahora es wrapper (Begin/Phase/End incl. cancelado/excepción) sobre PrepareCore; compila; sin probar en una carga real. Tarea 1: bundle Android_run (md5 764de8de...) solo trae el boss Bob_song3_hell (más Material con shader builtin); bg_WhittyStreet NO está en el bundle: es prefab de resources.assets del APK (RolePrefabs/BG/). StagePackWorker.exe solo conoce 'fallbacks' de defaults.json (BF_Default/GF_Default) y si falta un nombre lanza 'Original root unavailable'. El APK trae 17 prefabs de rol/fondo: bg_Hex, bg_zavodila_casanova, bg_WhittyStreet, bg_city, bg_normal, bg_impostorgreen, bg_car-D, bg_stage, bg_Tricky, bg_tankman, bg_selfmade, GF_week7_song1-3, GF_selfmade, GF_Default, BF_selfmade, BF_Default, BOSS_selfmade. Afecta ~61 etapas (WhittyStreet 13, Tricky 12, Hex 10, zavodila 16, impostorgreen 9, stage 1). Plan: exportar los 15 no-default con role_pack_export adaptado (closure por PPtr desde resources.assets; probado en sandbox: 195 sprites, 38 texturas, 13 controllers, 31 clips, 18 MB PNG) a Resources/RoleStages606/Apk606/{source.json,textures} (stage sid '__apk606__', bundleMd5 'apk606') -> RecoveredRoleImporter genera prefabs; añadir a defaults.json los fallbacks y actualizar sha256 de defaults.json en files.json (cache key cambia). Falta el .apk en _mcp_data/downloads para correr el exportador en la PC (sin gastar tokens en base64). Auditor (tarea 2): stage/info solo da URLs beatmap/audio tras unlock; usuario autoriza el flujo de unlock (como al pulsar JUGAR) para verificar. Pendiente: 2, 3, 5.

[2026-11-24 05:57]
2026-11-24 Tarea 1 (Run de Bob) — fallbacks APK implementados, SIN verificar carga end-to-end. Del .xapk del usuario (_mcp_data/downloads) se extrajo data.unity3d a _mcp_data/apk606/ y el script apk_roles.py (UnityPy en la PC, closure por PPtr desde resources.assets) generó Assets/BBPC/Resources/RoleStages606/Apk606/{source.json,Sprites/*.png} (194 sprites, 14 prefabs, 13 controllers, 31 clips; aviso: clip 'halo' ConstantClip no exportado). RecoveredRoleImporter (ahora tolera estados sin clip y keys/renderers sin sprite) generó Generated/apk606/*.prefab; nuevo Editor/RoleImportOnBuild (IPreprocessBuildWithReport) ejecuta EnsureImported antes de cada build. defaults.json ahora tiene 17 fallbacks (BF_Default, GF_Default + bg_Hex->Generated/62dffd.../bg_Hex + 14 de apk606) y files.json con el nuevo sha256 (la clave de caché de conversión cambia -> reconvierte). Pendiente: probar de verdad la carga de Run (SID XpN/AID Dxp 65 s o nXqa/mo29 127 s; asset Android_run md5 764de8de...) con stage/unlock online (usuario autoriza unlock). Pendiente: tareas 2 (auditor), 3 (bolas moradas), 5 (carga). Notas: 'Original root unavailable' viene del worker cuando falta el nombre en bundle y en fallbacks. El worker usa 'fallbacks' solo si Resources.LoadAsync<GameObject>(path) lo encuentra al preparar el job. Los .meta de PNG/prefabs ya están en git.

[2026-11-24 06:15]
2026-11-24 Observado flujo manual con Headache (2Nq/YZL, Freeplay=Home, JUGAR de la 4ª fila; driver: window 1280 720; click 640 684; click 781 558): fases BundleTransport->ConverterAndActorAssets (4 s, bucle de sprites en hilo principal con yield por asset)->ChartTransport->AudioTransport->DecodeAndValidate->UnityAudio, total ~4,8 s con pack en caché (12,6 s la primera vez), y entra al PlayRoom en pausa con botón de play. BUG ENCONTRADO Y CORREGIDO (general, afectaba a TODAS las canciones convertidas): RecoveredDynamicRoles pasaba a Sprite.OverrideGeometry los vértices del worker tal cual (unidades de mundo relativas al pivote) -> Unity los rechazaba ('Invalid vertex array... outside of the Sprite rectangle', 39 errores en Headache) y los sprites se dibujaban con el rect completo. Ahora v*ppu + pivote*sprite.rect (rect real tras el recorte de Sprite.Create), clamp al borde y aviso [BBPC.Geometry] si pasa de 1 px. Tras el fix: logs=0 warnings=0 errors=0. Botplay existe: PlayRoom.BotplayEnabled (toggle en panel diagnóstico P2; ServerReportsRequested=false por defecto, LocalReportsEnabled=true). Pendiente: comando de driver 'botplay on' + 'play' (comprobar unlock_status antes; un unlock es permanente por cuenta) y probar Run de Bob; tareas 2, 3 y 5.

[2026-11-24 19:19]
2026-11-24 19:20 Driver: comandos `botplay on|off`, `play SID AID [timeout=N] [start]`, `waitstate ESTADO [timeout=N]` implementados y compilados (commit 0328b17). Probados: Headache (2Nq/YZL) y Run de Bob (XpN/Dxp, ya desbloqueada, 0 unlocks hechos) cargan, entran a PlayRoom y el bot juega (Run: ConverterAndActorAssets 91 ms desde caché, ChartTransport 6.3 s, total 10.5 s, 0 warnings/0 errors). Vidas 1/1 en Run = vidas de la canción (confirmado por el usuario). NO es PASS; falta que el usuario pruebe. Siguiente: tarea 2 (auditor), 3, 5.

[2026-11-24 19:30]
2026-11-24 19:35 Tarea 2 v1: driver `audit START COUNT [pause=S] [timeout=S] [unlock]` (carga como JUGAR sin iniciar partida; compara bpm chart vs catálogo, duración catálogo vs audio real, orden/tipos de acciones, holds, warnings/errors del songload; vuelve a Home entre canciones; salida BBPC.Audit/audit-*.jsonl + líneas AUDIT en driver.log). Catálogo propio: 3296 entradas. Bloqueadas se SALTAN salvo `unlock`. Probado índices 0-1 (Headache, Dunk): PASS (solo comprobaciones de consistencia, no equivale a fidelidad). total_time del chart suele ser 0 (ausente) -> solo se compara si >0. Pendiente: lotes de 10, índices de ambients vs slots del game_config, geometría vs Ghidra, tarea 3 y 5.

[2026-11-24 23:04]
2026-11-24 23:10 Versiones Play (PlayType Normal=0,Bf=1,Boss=2; HitType ALL=0,BOSS=1,BF=2; NoteActionFlag Normal=0,SwitchBF=1,Fire=2,Shield=4). Ghidra: PlayRoomCenter+0x7C = PlayType directo; GenCellType 0x2D06BAC y BaseBeatmapCell.CellType coinciden con el port (CPU si playType==hit_type en 1/2). GetHitType (BeatmapActionModel 0x2CC7D20) devuelve 0 si el valor no está definido -> aplicado. actionFlag SwitchBF=1 solo lo leen presentadores VS (CoinFrenzy/OnlineVS/VSRoleAnimation); GameStageController no lo lee -> el port ya no lanza excepción por flag 1 (Fire/Shield siguen no soportados, exigen WorldBossRPG/RoleChallenge). Esa excepción era la causa de que TODAS las versiones Play (Porcelain/Playtime) no cargaran. Notas CPU: KeyNoteUIManager.GetUISprite(light=isPlayerCell) usa KeyNoteInfo.normal (jugador) o .transparency (CPU); componente resources.assets:5873 = boss_left/down/up/right_arrow; boss_trail y boss_trail_end (supuesto por nombre, sin ver el ScriptableObject) exportados a Resources/Recovered606/Rival (script export_rival_notes). Probado Porcelain (Play BF): carga y las notas CPU salen grises. Audit 3..7: 5 cargan; Playtime Play BF/Huggy: 'holds sin duración: 1' (dato del chart, sin investigar). Duda: en la captura salió PERFECT con COMBO 0 durante Play BF (sin verificar). Sin PASS.

[2026-11-24 23:17]
2026-11-24 23:40 Play BF: sprites rival ligados en RecoveredPlayRoom.Spawn (rival=!n.Human; Human=kind<2, CPU=kinds 2/3 = IsCPUCell (CellType&0xFFFFFFFE)==2). Ghidra DealRecord 0x2CF76D0 casos 2/3: el record CPU solo marca resultado 5 + id, sin score/combo/vida -> el port ya no muestra popup PERFECT para CPU (Judged solo Feedback si Human). Holds CPU: antes lanzaban NotSupportedException ('CPU hold checkpoint controller not integrated') al pasar su ts; ahora se cierran en ts+duration sin puntuar (supuesto: no he visto en Ghidra el flujo solo de holds CPU; lo de SingleHoldBeatmapCell mira IsCPUCell solo en VS/TeamVS/Trial/BossFight). Captura Porcelain Play BF: notas CPU grises, score 0 mientras solo CPU; luego notas del jugador a color, combo 20, score 60. Sin PASS.

[2026-11-25 04:00]
2026-11-25 04:00 Auditoría nocturna lanzada: overnight_start.py (copia el último build a %TEMP%\bbpc_overnight y lanza overnight_loop.py desacoplado; relanza el juego si se cae o se atasca 15 min; audit reanuda por índices ya presentes en BBPC.Audit\overnight.jsonl; escribe overnight.done al terminar). Parar: crear el archivo BBPC.Audit\STOP. Resumen: run_script audit_summary. Con unlock autorizado por el usuario (solo si stage/info en vivo dice bloqueada). Tolerancia audio vs duración catálogo 4500 ms. audit ahora acepta out=NAME. Hallazgos del lote 8-47: 27 ok, 13 dif.: 11 audio 2.4-3.4 s más largo que duración catálogo; holds sin duración (dato); índice 8 (JGq/jVl) agotó 120 s sin log de carga (pendiente mirar).

[2026-11-26 23:01]
2026-11-26 — Video de fondo (Twiddle Finger y similares, familia CanvasRenderer ~27 canciones): el prefab bg trae objeto 'Video' = RectTransform+CanvasRenderer+RawImage(m_Texture=RenderTexture) y un VideoPlayer (m_DataSource=1 URL, m_RenderMode=2 RenderTexture, m_VideoClip vacío). Original: Pages.PlayRoom.Bg{prefab,urlPath}; GameRoleAnimationPresenter instancia el prefab, AddComponent BgVideoPlayer, AddVideo(urlPath) (0x28767E8: source=URL,url,playOnAwake,prepareCompleted→ShowFrame frame=1+Play). urlPath = SimpleAssetBundleManager.GetVideoPath (0x26436F0/0x26438F8): el mp4 viaja DENTRO del bundle como TextAsset '<name>_video'; se escribe a '<videoDir>/<name>_video.mp4' y esa ruta es la URL. CleanBgVideo limpia. Falta: conversor (extraer TextAsset+RawImage/Canvas/VideoPlayer) y runtime (VideoPlayer→RenderTexture→RawImage). ParticleSystem (30 canciones) objeto 'LiZi' con ParticleSystem+ParticleSystemRenderer: sin adaptador.
2026-11-26 — T5 aplicado (commit 5b36328): End(bgm_time_line_type==1) no aplica visuales; sin rechazo audio<chart; key uint>2→3; ts negativo aceptado (Pow YzZ/ERL y Long Sky oME/lXj cargan y juegan en botplay, no verificado visualmente). Pendiente T5: tap con duration>0 (84 canciones) usa duration en reciclado, el original no; ambient 1 por llamada.

## SeasonPanel (Claude Code, 28-nov)
RecoveredSeasonPanel.cs engancha botones de la pagina Versus (3V3/BossFight/WorldBoss/Holiday) y recalcula cada 1 s con RecoveredSeasonData.GetPeriodState (fiel a season-panel-periods.md; rango = record.rank_info.rank). FetchSeason ya corre en el arranque real; body no se persiste. Visto en captura: 'Close in 34 Hour(s)'. Falta: navegacion de destinos, SE_Tap, imagen/titulo Holiday, closedTint/unknownFight, S25 vs override del hotfix bundle.

## Arranque sin congelar (claude-boot, 28-nov)
- Medicion: `[BBPC.Boot] paso ms` y `[BBPC.Hitch]` (frame >0.5 s) via `RecoveredBoot` en `RecoveredLoadingIndicator.cs`. Antes: Start 6.7 s de bloqueo (Initialize 3.3 s + parse catalogo 2.6 s), parse online 3 s x varias veces, ApplyCatalogArrival 1.4 s. Ahora max ~1.7 s al arrancar y <1 s despues.
- Splash primero (`InitializeSplash`), rueda `RecoveredLoadingIndicator` (-360 grados/s), splash espera pasos online reales (`Services.Finished`, tope 30 s) y minimo 0.75 s; catalogo parseado en Task.Run (offline y cache/online con memo en `CatalogEnvelope.Parse`); favoritos del catalogo por trozos de 8 ms; calentamiento de DataContractJsonSerializer en hilo (Account ctor 1.77 s -> 0.11 s).
- Falta: sin panel de reintento si falla el online (sigue offline); Initialize aun ~1.5 s sincronos (PlayRoom/Navigation/ShopScreen); hitches de ~0.9 s al mostrar MainRoom.

## 2026-11-28 UiPackWorker + hotfix de temporada (Claude Code)
- Nuevo `W\tools\uipack\UiPackWorker.cs` (+ build_ui_worker.ps1; exe en `Assets/StreamingAssets/Recovered606/UiConverter`, reutiliza DLL de `StageConverter`): convierte bundles UI Android a pack ui-v1 (pack.json + Sprites). S28_config: ~4 s fuera de Unity, 9.4 s en el juego.
- `RecoveredSeasonHotfixLoader.cs` (descarga async + worker en Task + rueda + Build del override bajo SeasonPanel, S25 oculto); `RecoveredSeasonPanel.UseOverride` re-engancha botones. Informe: `analysis/agent-reports/uipack-worker.md`.
- Falta: animaciones de botones (clips en result.json.animators), vsPanelBgOverride (s28_vsbg), bossFightPrepareOverride, attract/teamvs.

## 2026-11-28 anti-hitch (Claude Code)
- Diagnostico: `[BBPC.Hitch]` ahora (umbral 0.3 s) añade gc0/gc2, heap y marcas por fase (E/F/U/L, motor, motor(prev)) via RecoveredProbeEarly/End (RecoveredLoadingIndicator.cs). Hallazgo: los saltos de ~5 s (tras hotfix S28 y tras ShowMainRoom) no son scripts ni GC (gc+0, scripts~0).
- Cambios: `RecoveredFrontend.Initialize` ahora es `InitializeSteps` (IEnumerator; yield entre pasos pesados, Initialize() sincrono lo drena); decodificacion de portadas con presupuesto 8 ms/frame (RecoveredCoverCache.CanDecode); LoadingIndicator de HolidayEntryButton gira (RecoveredSeasonPanel).
- Pendiente: build Splash/PlayRoom init (carga de motor/JIT) y parse del catalogo 4.6 MB (hilo, 3-18 s segun carga).

## 2026-11-29 Edit Team VS (Claude Code)
- `RecoveredBattleTeamDialog.cs` (nuevo): BattleBFTeamEditDialog desde pack UiPackWorker `Assets/StreamingAssets/Recovered606/UiPacks/8cc8a349...` (bundle lightdialog11 del APK). TeamButton en `RecoveredVsHome` lo abre. Celda = preview, SelectButton = SetSelectingRole del slot activo, Close = POST si cambio.
- POST `/beatmusic/role/config` mflag 8 `battle_bfs[3]` (`RecoveredBattleTeamOperation` + `RecoveredServiceClient.ChangeBattleTeam`); inferido del decompilado, sin captura real. Detalle en analysis/agent-reports/vs-rank-team.md.
- Falta: skins no default en RoleQueue/dialogo (necesita API de RecoveredDynamicRoles para instanciar un rol por rid), decor, EX level, orden/pin-hide.

## 2026-11-29 Record/Edit Team pulido (Claude Code)
- UiPackWorker (W\tools\uipack): `.LocalizedText` no casaba (clase real Universal.Modules.Base.LocalizedText) -> keys i18n ahora exportadas; packs 7ecbb6f4/8cc8a349/1c0e8ef7 reconvertidos; marcador `pad.v3` (loader del hotfix de temporada reconvierte packs viejos). Faltan 33fcd04f (SeasonDialog, BBPC_UI_DEPS) y 17e5d1f6/a3f146f7 (conversor viejo).
- RecoveredRecordDialog: foto del rol en caja 400x275 (`RecoveredCoverBinding.fitBox`), marco de NameBox. Clan (GuildParent) sin datos en el port.
- RecoveredBattleTeamDialog: boton "En uso"/"Elegir" (Inuse_bf/Choose_bf, choiceImage), rareza desde skins.json, etiqueta de celda default = bf_initial_role. Ver analysis/agent-reports/record-dialog-diff.md.
- SeasonDialog: UiPackWorker ahora exporta UI.Mask (viewports del scroll antes sin mascara); name_box async via RecoveredCoverBinding.BindSprite; pack 33fcd04f reconvertido (i18n). Falta: Master sin name_box visible, caja blanca Beat God.
## 2026-11-29 Edit Team filtro/ayuda (Claude Code)
- RecoveredBattleTeamDialog: SortButton cicla RarityOrder (static en RecoveredSkinsScreen, compartido); "?" abre QueueDescriptionDialog (pack bc812186..., lightdialog12); celda default sin solape; "En uso" para No BF. RecoveredVsHome: RoleScale 1.1. Detalle en analysis/agent-reports/vs-rank-team.md. Falta: auto-popup primera vez, NormalizeHeight.

## Pin/Hide Skins + ayuda Edit Team (29-nov)
- RecoveredSkinsScreen: Hide oculto si skin en uso/en battle_bfs; i18n order_*. Ver analysis/agent-reports/vs-rank-team.md.
- RecoveredBattleTeamDialog.OpenHelp: reparenta QueueDescriptionDialog y lo estira; No BF sin rect de rareza. Test: ref de click del driver es 1280x720 (= captura 854x480 x1.5).

[2026-11-29 19:54]
## 2026-11-29 — API de skins BF/GF bajo demanda (pedido de Claude Code)
- RecoveredDynamicRoles.PrepareRole(rid,url,md5,progress,error,cancelled,type=null,allowNetwork=true) [IEnumerator]; IsRoleReady(md5); HasRolePrefab(md5,name); RolePrefabNames(md5); InstantiateRole(md5,prefab,parent) (null si falta). RecoveredRolePlayer.Attach(go)/Play(state)/PlayIdle()/SpriteHeight()/FitHeight(h).
- Progreso: 0–50 % descarga (md5, escritura atómica en BBPC.Content606/transport/<md5>), 50–100 % conversión (StagePackWorker) + sprites. Idempotente por md5; llamadas concurrentes comparten la conversión; LRU de 24 packs de rol aparte del pack del stage.
- Worker: job.optionalRoots=true → raíces ausentes (bf_play_ugoku/giant/death…) se omiten en una sola pasada. Prefabs que existen en un BF skin real: solo bf_play (yarararateto, neo_normal); gf: gf_play. Controller trae estado "idle".
- Prueba driver: `role RID URL MD5 [BF|GF]`. neo_normal en frío 11 s (conversión), gf_staff 4.5 s, en caché 0 ms. Altura sin ajustar: bf 1.86, gf 2.14 u.
- RecoveredStageContent.Fetch/Write ahora internal; Fetch con progress opcional.
- Sin verificar: nombre exacto del estado idle original; constante de NormalizeHeight; revive/decor (android_0609_death_*, deco_*) no probados; cancelación probada solo por diseño.


## 30-nov (Claude Code): VS / pases / tienda
- VS Pass portado: RecoveredVsPass*.cs, packs vspassdialog/ticket/viptip (de analysis/aa_android). Barra del lobby real y star_shield. Pase freeplay arreglado (RecoveredBattlePass*.cs, exchange auditado).
- Edit Team: No BF = null (solo el slot 0 se rellena con el default), idle replay (RecoveredIdleReplay), sprites de pestañas y tarjetas del bundle (inyectados a mano en el pack 8cc8…).
- Tienda: RecoveredShopDialogs (ConfirmPurchase, RewardAnimation), RecoveredCoverCache.useAuthoredBox. GodImage (Beat God) en Season/Record/RankBar.
- Usa la API de roles de MCP (PrepareRole/InstantiateRole/RecoveredRolePlayer) en RecoveredSkinPreview y RecoveredVsHome. El clip idle no hace loop en RolePlayer; se compensa con RecoveredIdleReplay.

## vsfix (30-nov) puntos 9-12
- 9: RecoveredVsPassState.DealRewards (RewardHelper.DealReward case 4=ShieldCount, 8=booster count) suma local tras /battle/reward; VsHome sig incluye boost/shield. Hook de prueba BBPC_SIM_DEAL=tipo:cant.
- 10: celda nameframe: el RawImage NameBox/RateBg/Image viene inactivo y el bind asincrono se descartaba; se activa antes de BindContainer. Hook BBPC_VSPASS_SCROLL_LEVEL=N. Falta: BattlePassCells (otra zona) puede tener el mismo fallo.
- 11: RecoveredSpriteAnimator.Play resetea la escala de la raiz (default previo a FitHeight); RecoveredIdleReplay.LateUpdate la reimpone.
- 12: TeamMemberButtonClicked/SelectRole ignoran el clic si es el mismo elemento; portado.

## freepass3 (30-nov) pase freeplay: Consejos/VIP/rarity (SIN COMPILAR: lock "shop" ocupado)
- "Consejos" de comprar nivel = BaseDialog original (DialogTool.CreateAlertDialog, Ghidra BattlePassManager.TryExchangeDiamondForNextLevel; no usa ShowConfirmPurchaseDialog). Nuevo `RecoveredTipsDialog.Show` (pack 1c0e8ef7, reutilizable); `RecoveredBattlePassVipDialog.OpenTips` delega en el.
- SubscribeDialog: RestoreButton oculto (Start: SetVisible(false) incondicional); TryVipText vacio = original sin IAP; subscribe_description existe en es.json (revisar captura).
- Rarity: `RecoveredRarity.Apply(..., strict:true)` en celdas del pase (RoleModel.get_RarityV2 no cae a "rarity": sin rarity_v2 -> bg[0], sin icono R). Pendiente: Dead BF accesorio, fuente Explain de Extra, animacion al reclamar tras exchange (original no refetch: pone status=1 local y ShowRewardModel), animacion de barra: sin probar.
- freepass3 verificado en Player: Consejos (RecoveredTipsDialog) OK con Cancelar/Aceptar; VIP sin Restore; texto legal sigue vacio tras estirar Viewport (falta causa); driver bloquea reportes al servidor (no se pudo ver la animacion de barra tras jugar).

## Reward dialog (obrero reward, 30-nov) - NO compilado (lock shop3)
- RecoveredRewardType.cs (enum fiel dump.cs:78796), RecoveredDealReward.cs (Apply local 1/2/4/5/8/12 + Reconcile wealth+own roles), RecoveredGetRewardView.cs (vista compartida GetRewardDialog: 1,2,7,10 BFCover; 3 NameBox; 4 KeepStar; 5 Decor; 8 StarBooster; 12 BFTicket). Usada por RecoveredClaimReward y RecoveredVsPassDialog.ShowReward.
- GetRewardDialog.cancelButton = null: solo 1 boton (no hay 2o). Driver: `rewardpreview TYPE [id]`.
- Falta: compilar/capturar; multi-reward (AwardDisplayCell x3); nameframe propio solo via refresh; glow tras canje con gemas sin causa hallada (log [BBPC.Pass] claim ...).

## Audio/ajustes (obrero audio, 30-nov, commit df51736, SIN compilar: lock shop3)
- RecoveredSoundManager.cs: SE (Resources/RecoveredSE/*.wav del bundle se_assets), BGM lobby = "latest" (ruta mp3 en BBPC.Content606), claves key_setting_*_off (1=OFF) + migracion de BBPC.Windows.Settings.*.
- Hooks: PrepareAudio->SaveLatest; PlayRoom.Open->StopBGM; ShowMainRoom->PlayBGM; PrepareRemoteStageFlow->SE_Confirm; HomeDialogs OpenOriginal abrir/cerrar->SE_Tap. ApplyAudio (mute de cancion) eliminado.
- Falta: compilar/probar; SE de loteria (SE_Ahyeah sin llamador en Ghidra), countdown SE, SE de nav/botones por pantalla.

## 2026-11-30 Main room (obrero mainroom)
- RecoveredCatalogView.cs: buscador con animacion (coroutines, InQuad 0.113 s lupa/X, InOutQuad 0.24 s input) + SE_Tap; pestanas FilterCellView (celda 150x80, padding 13, spacing 0, Image 176x80 con offsets {(0,8),(0,0)}, sprites up/down por paridad, bestFit del prefab) + SoundManager.Play(0) solo si cambia el filtro.
- Free song: RecoveredHomeDialogs (CanShowFreeDialog/AutoFreeSong, pref FREE_SONGS_LAST_SHOWN_TIMESTAMP) + RecoveredServiceClient.FetchFreeStage (expiration/restriction). Con free_song_policy=0 el original usa RecommendDialog.prefab (dialog bundle), NO ProgressiveFreeSongDialog: pendiente convertirlo con UiPackWorker. Obtener&Jugar = anuncio recompensado (DealADRewarded): sin accion.
- Barra superior: el desplazamiento extra del original viene de Screen.safeArea (MainViewController.Awake: outSideTop-30 si >30); en PC es 0, no se replica.

## roleconv 30-nov (obrero Claude Code)
Cambios en conversor/roles (zona MCP) documentados en analysis/agent-reports/mcp_aaa.txt: fallback bf_play->bf_play_ugoku, Play solo repone transforms/grupos animados, rotacion (attr 2) en StagePackWorker, discardedCurves en result.json. Env de test: BBPC_ROLE_TRACE=1, BBPC_ROLE_HOLD=s. Falta: SkinPreview world compartido (Edit Team), normalizacion de altura.

## 30-nov obrero LB/nav
Reclamar premio ranking: RecoveredLeaderboard.ClaimLeaderboardPrize + ServiceClient.ClaimLeaderboardPrize (POST challenge/prize, ahora en IsAllowedWrite). SE_Tap en RecoveredNavigation (Home/VS/Shop). BallImage Beat God flota (RecoveredSeasonDialog). Particulas en analysis/agent-reports/rank-effects.md. Falta: runtime ParticleSystem.

## 30-nov noche: free song / rename / Edit Team (obrero-free-rename)
- Rename: el GameObject del prefab es "YesButton " (con espacio) -> Confirmar no tenia listener (causa de "no funciona"). Corregido en RecoveredRenameDialog.cs; mascara LoadingDialog durante el POST; SE_Tap: No (DismissWithOKSE) y dialogo de resultado (ShowWithOKSE + OK). Ghidra: vslots BaseDialog 0x178 ShowWithOKSE, 0x188 ShowWithSE, 0x198 Show, 0x1b8 DismissWithOKSE, 0x1c8 DismissWithSE, 0x1d8 Dismiss. Falta: OnValidateInput de _Start_b__4_2 (quita espacios/limita) no portado.
- Free song: Countdown dividia ms como s (arreglado) y al llegar a 0 hace GET stage/free (needRefresh; no re-bindea el dialogo abierto). stage/free devolvio data {} a la cuenta de prueba (servidor); en logs reales solo hay el caso unlock_status=false; estado gastado no capturado. Ningun POST stage/unlocking en Player.log/Player-prev.log.
- Edit Team: BFClickButton cableado a RecoveredSkinPreview.Tap (RecoveredBattleTeamDialog.cs). CustomBfPanel.c L1346 era GfSelected (SE_Tap de tab), no el bf click.
- Lottery: "bf_1_draw/animation_list/draw_over" son claves de Tracker/I18N, no clips. El regalo es RewardAnimationDialog (heavydialog 5cd5109f), ya en RecoveredShopDialogs.cs (zona tienda).
- Driver: pasos openrename, openteam, settext <txt>.

## 30-nov RankFx (obrero-rankfx): particulas del icono de rango
- `RecoveredParticleBuilder.cs` (+`RecoveredRankFx`): construye ParticleSystem reales desde `StreamingAssets/Recovered606/RankEffects/{god,effects}.json` (dump UnityPy completo de VersusPanel; texturas PNG, materials.json = UI/Default, mesh ETFX_AuraVerticalCentered). Equivalente a UIParticle: BakeMesh por sistema -> CanvasRenderer (x150 = m_Scale3D), orden = m_Particles. Scripts de volcado en `analysis/typetree_api/scripts/{pdump,mats,export_fx,mesh}.py`.
- Hooks: `ApplyGodSprites` (BallImage/BBPC_RankFx, rank>=800) y `ApplyRankEffect` (VsHome/SeasonDialog/RecordDialog; 400->1, 500/550->2, 600/800->3, 700->4). Env `BBPC_FORCE_RANK=<n>` (solo Development Build) fuerza el rango visual (800 = Beat God + efecto 3).
- Falta: simulationSpace Local no sigue la flotacion de BallImage igual que UIParticle (no verificado); efectos 1/2/4 sin ver en captura; comparar brillo en VS panel con foto original.

- 20261201 verif obrero: Keepsake (icono izq s28 + caja reward=RewardDisplay.referencedSize 125), regalo RewardAnimationDialog con SSImagePivotFixer (RecoveredSsPivotFixer en RecoveredShopDialogs.cs), UiPack 0cda37e7 commiteado. Falta: nameframes leaderboard sin evidencia visual.

## Revive fiel (1-dic, obrero)
- RecoveredStageOverlays/PlayRoom: botones VIP (Wealth.vip>0, max 3/partida), usos gratis (PlayerPref STARTER_PACK_REVIVE_TIMES, "N/10", descuenta local) o anuncio (sin accion en PC). Tras revivir: pausa hasta pulsar continuar, luego 3-2-1. UsedLocalRevive solo con el revive de validacion -> report permitido en VIP/usos gratis.
- Pendiente: duracion de inmortalidad (RoleGodMode es de VS, no revive), moreHp de IncreaseMaxBlood VIP, QuerySkuTimes(-10006) (sin SKU en el port: solo se mira el PlayerPref). Driver: pasos starter N / revive.

## 2026-12-01 RankFx brillo (obrero)
RecoveredParticleBuilder.MakeMaterial: builtin 10770 = Legacy Particles/Additive (Blend SrcAlpha One, 2*vertex*_TintColor*tex), no UI/Default alpha-blend; se aplica _TintColor del material. Antes casi sin brillo; ahora halos/destellos visibles en Platino/Diamante/Crown/Master/Legend/God. Recortes en analysis/agent-reports/rankfx. Sin verificar: relampagos ShanDian (lightning_spritesheet_3x3) apenas distinguibles.
Friends VS: RecoveredFriendsDialog.cs (pack lightdialog23 6bc38bc5, UiPackWorker ahora resuelve CAB externos con BBPC_UI_DEPS=toastmessage). Falta: busqueda sin probar, recientes (limite 2 + chevron), estados/colores de fila, invitar WS.

## Friends/NameBox (obrero, 1-dic)
- RecoveredNameBox.cs (nuevo): binding compartido de NameBoxComponent (nombre+color GetColorByText, marco draw_info, clan Inside/Outside, layout NameParent). Usado por Friends y Leaderboard. RefreshBorder original NO hace SetNativeSize: el Image ocupa el rect authored (300x80).
- Cells de Friends: EnhancedScroller estira la celda al ancho del scroller (canvas 828x1792 match=1 => 9:16 = 1008 unidades; en capturas BBPC_SHOT_ASPECT=1 el canvas sale de 829 y parece distinto).
- pack lightdialog23 (6bc38bc5): se anadieron a mano tiaomu-huang y tiaomu-lv (bgSprites de BuddyListCellDisplay, lista de MonoBehaviour); regenerar con UiPackWorker los perderia.
- Pendiente/no confirmado: limite 2 recientes + chevron y orden idle/playing/offline salen de la foto (BaseFriendsScrollView y la tabla FriendGameStateComparer no recuperables); Invite/emoji sin WS.

## NameBox unificado (1-dic, obrero)
- ApplyProfileName(page,name,box,covers,guild,inside) ahora usa RecoveredNameBox.Bind (VS panel inside=false, Skins UserNameZone inside=true, Mi record inside=false; guildDisplayType leido del typetree).
- RecoveredNameBox.ApplyRank = RankImageComponent.SetSprite/SetText (NumText = rank_num, fontSize 200/150, color por <10); usado en celdas de amigos.
- Falta: probar con cuenta con marco/clan; SeasonDialog/VsHome tienen su propio codigo de rango; Edit Team/resultado no llevan NameBoxComponent en los packs.

## 2026-12-01 UiPackWorker: mbSprites + transicion de Button (obrero-uipack)
- Worker (tools/uipack/UiPackWorker.cs) exporta por objeto `mbSprites[{component,field,sprites,ids}]` (campos Sprite/arrays/dicts de MonoBehaviour) y `buttonTransition{mode,colors,sprites}`; marcador pad.v4. `reconvert_all.py` reconvierte todos los packs con result.json.
- Runtime: `RecoveredUiPacks.FieldSprites(data,objName,component,field)`; `RecoveredButtonTransition` (ColorTint/SpriteSwap, independiente de Button.transition=None de las pantallas; Log=false por defecto, ponerlo true para ver `[BBPC.ButtonTint]`).
- Ya sobran inyecciones manuales: tiaomu-huang/lv (BuddyListCellDisplay.bgSprites), shoucangl (FavoritesButton.lightSprite), bfd/xuanzhongdi/bukexuandi (TeamIconButton.sprites), biqoqian1-xz/biaoqian2-xz (BattleBFTeamEditDialog.lightSpriteA/B). Falta migrar a FieldSprites los usos con nombre en Friends/EditTeam/Recommend (zona de otros).
- No reconvertidos (sin result.json, Tools/ui_pack viejo): 17e5d1f6, a3f146f7 (bf_s16_*_a inyectados), e505c3e7. Mask ahora True en scrollers de 8cc8/7ecb (antes False por worker viejo): sin verificar en Player el Edit Team/Record.

## WS persistente (1-dic, obrero)
- Assets/BBPC/Runtime/RecoveredWebSocket.cs (+Attach en RecoveredFrontend): ClientWebSocket en hilo, 930 al abrir/responder, 99 cierra, reconexion; token="" (GetTokenFromAppLocation solo en salas). URL = websocket.general_ws_url o WEBSOCKET_HOST+"/ws/home". Con Psiphon: handshake OK, pero el servidor cierra (NormalClosure "close by server") tras nuestro 930 sin enviar nada. Falta: causa del cierre, 950/951/952, 3020, salas.

## 2-dic amigos WS (obrero): emoji 954, invitacion 950/951/952
- RecoveredWebSocket.cs: SendFriendGameInvite(950, need_ack), SendFriendInviteReply(952), SendPrivateEmoticon(954), eventos FriendInviteReceived (951) y PrivateMessageReceived (954/955; el servidor entrega 955), CommonAck por client_id. Punto de enganche de la sala: AppLocationValue/GameLocationValue/LocationToken (hoy 5/1/"").
- RecoveredFriendsSocial.cs (partial de RecoveredFriendsDialog): globo verde = EmoticonComponent/PopupWindow de la celda con EmoticonUseCell (pack toastmessage 0a2378..., escenas anadidas), lista de GET emoticon/list; FriendGameInviteDialog (pack 6bc38bc5 + escena nueva) con 952 aceptar/rechazar.
- Falta: toast del emoji recibido (PrivateMessageManager), entrar a la sala al aceptar, ShowGameInviteIfNeed (filtro de ubicacion), el Invite original abre CreateFriendGameRoomDialog (sala) y 950 va desde ahi, popup recortado por la mascara en la primera fila.

## Sala privada VS (2-dic, obrero-sala-privada)
- RecoveredPrivateRoom.cs (ChooseRoom/JoinRoom de lightdialog15 pack d1e55fba, pantalla OnlineVSPrepare = level12 pack 9a312c6f generado con tools\uipack\level_to_pack.py), RecoveredRoomSocket.cs (WS de sala: 910x5, 1140 cada 2.5 s, 930), POST room/create|join|quit (RecoveredServiceClient.PostRoomAction). Probado create+WS+quit real.
- Invite (Friends) = room/create y luego 950 con token de sala; aceptar 951 = room/join (sin probar). Falta: roles/decor animado, emoji, Custom Room 1102/1103, cambiar cancion, empezar partida (UDP), guest en la sala.

## Sala privada v2 (2-dic, obrero)
- RecoveredPrivateRoom: roles por jugador (battle_bfs -> RoleQueue Single/Couple/Triple como VsHome, PrepareRole+bf_play), NameBox (RecoveredNameBox.Bind, clan fuera), StateText (Team Leader/Awaits/Ready), 1010/1140/1100 parseados con SongCatalog.Read<RecoveredRoomWsMsg>. "Current Songs" = rango (GetSongRankI18NText), correcto segun el usuario; boton Cambio = ChooseSongsDialog (pack lightdialog15 regenerado con raices ChooseSongsDialog+SongsLevelBar, iconos RankMic_* extraidos de resources.assets) -> WS 1100 {battle_id,rank,status:0}.
- RecoveredWebSocket.SetLocation(app,game,token): 930 con AppLocation/GameLocation reales (pestanas -1/-3/-4, Freeplay 1/3 y 1/4 via RecoveredPlayRoom.TrackLocation, sala 5/1). Falta: Loading (1,2), VSBattle 4, sala 5/2-4 (UDP).
- Falta: decor de la sala (bundle animado bg_room_* necesita conversor, zona MCP) y dialogo Customize (EditRoomDialog esta en lightdialog18, sin pack).

## Sala privada (2-dic, obrero-sala2)
- Rol invisible: los actores (SortingGroup 3..5 del typetree) quedaban bajo el Main Canvas puesto a orden 45; ahora escena=40, actores 40+orden, HUD=46 (original 0/3-5/99).
- Battle: BattleStatePresenter.OnHostChange: Button.enabled = estado invitado==2, sprite anniukaishi/anniuhui (gris), WaitText GetWaitText, InviteButton solo sin invitado; StateText invitado negro salvo Ready verde (FightPlayerInfo.RefreshState); FriendButton oculto en uno mismo.
- RankColor completo del desensamblado de libil2cpp (0x272EDA8); CD animator = anim.json del pack, solo en la fila elegida.
- Decor: RecoveredPrivateRoomDecor.cs (pack be782b71 EditRoomDialog/RoomDecorCell, GET room/config, POST solo en Save). Falta: aplicar fondo animado bg_room_* (necesita conversor), compra, MoveButton. Location: Loading(1,2) en Retry de Freeplay.

## Sala privada: YOU + emoji propio (2-dic, obrero)
- RecoveredPrivateRoom.PlaceYou = RoleComponent.RefreshIsYou (0x26BFEF8): YouImage en (x del 1er rol, top del SpriteRenderer + 0.35 unid. mundo orig. * ortho/5). EmoticonComponent propio visible (RefreshMode isSelf), selector PopupWindow con emoticon/list, clic en celda = WS 3020 {emoticon,battle_id,play_mode:5,location:1}. Falta: recepcion de 3020 (burbuja ShowEmoticonComponent) y count==2 de RefreshIsYou.

## 2-dic sala privada red (obrero room-net)
- Causa del "room owner left": el WS /ws/room se cerraba a ~16,7 s (16766/16717/16786 ms) porque no tenia KeepAliveInterval. OnlineVSWebSocket.ctor (Ghidra OnlineVSWebSocket.c:70) toma KeepAliveIntervalMs de AppWebSocketConfig+0x14 = gaming_interval (home usa +0x10 general_interval). RecoveredRoomSocket lo aplica a ClientWebSocket.Options.KeepAliveInterval (2000 ms en esta cuenta). Con el cambio el WS aguanto 146 s hasta cerrar la prueba.
- Tambien alineado con el original: 930 de sala responde server_id N+1 (antes fijo 1); 1140 se manda UNA vez (antes cada 2,5 s) con sync_time_success segun ecos 910; 5 PING UDP al udp_host:5566 al entrar (udp_info guardado en RecoveredRoomSocket.UdpInfoJson, aun sin uso: falta portar 1036); si el WS se cierra por el servidor la sala se abandona (WatchSocket); 1050/1060/1090/1107 refrescan jugadores.
- Pendiente: home WS (RecoveredWebSocket) responde server_id = N en vez de N+1; ChoiceButton de ChooseSongsDialog no responde (clickbtn ChoiceButton=False), 1100 no se llega a enviar.

## 2-dic sala: picker, emoji recibido, home 930 (obrero sala)
- ChoiceButton del picker no respondia porque RecoveredUiBuilder crea todos los Button con interactable=false (Wire lo activa; OpenSongPicker no). Arreglado; probado: clic -> "picker fila 600" -> cerrar -> OUT 1100 -> IN 1100 -> rank 100->600 y Current Songs actualizado.
- IN 3020: RecoveredPrivateRoomUi.ShowRoomEmoji pinta ShowEmoticonComponent bajo HostRoleQueue/GuestRoleQueue (2.0 s = emoShowTime 0x40000000) con la COVER real; falta el prefab animado del bundle asset.android. Hook: paso `roomemoji` del driver (Development Build).
- RecoveredWebSocket (home): IN 930 {server_id:N} -> OUT server_id=N+1 (LOG_NET_v4:98/101, 102/105...). Corregido.
- Entry Effect NO portado: pack lightdialog31 (82d7d286...) convertido en StreamingAssets/Recovered606/UiPacks (EntryEffectShopDialog, BuyEntryEffectInquiryDialog). GET /beatmusic/shop/goods/entryeffect {effects:[{entry_effect{efid,type,title,rarity,cover,animation},owned,original_price,discount_price}],description}. Equipar = POST role/config {client_id,mflag:64,entry_effects:[efid0,efid1],token?} (Ghidra UpdateEntryEffectAsync; NO capturado en logs), se envia al cerrar el dialogo si cambio la seleccion (Dismiss -> ReportSelectionUpdate). Faltan: celdas built-in (rank entry/VIP/quitar), preview con RoleDecorContainer, compra.

## 2026-12-02 Entry Effect (obrero)
- `RecoveredEntryEffectDialog.cs` (nuevo): EntryEffectShopDialog (pack 82d7d286, ahora con escena EntryEffectDisplayCellRow regenerada con UiPackWorker). Lista [VIP, Quitar, Rango, goods de GET shop/goods/entryeffect], 2 slots, POST role/config mflag 64 solo al cerrar si cambio, compra (type 6 efids) solo con clic+Comprar. Botones: VS `EntryEffectButton` (RecoveredVsHome) y sala (RecoveredPrivateRoomUi). Rutas: ShopEntryEffect (lectura) y RoleConfig en IsAllowedWrite.
- Falta: preview animado (RoleDecorContainer + bundle del efecto: se muestra la cover), SortButton/ExplainButton/AddButton/BuyVIP sin accion, InUse/texto de EquipButton inferidos, sin foto original para comparar. Driver: `eebtn`, `eeclick NAME [idx]`.

## Batalla sala privada 1v1 (fase 1, 2-dic)
- RecoveredRoomUdpProto.cs (protobuf manual, test offline byte-exacto: analysis/agent-reports/udp_proto_test, 6418/6460 paquetes del log reserializan igual; no cubre SyncEvent/events), RecoveredRoomUdp.cs (KEEP_ALIVE/NET_INFO/HIT_ACTIONS), RecoveredRoomBattle.cs (WS 1040/1150/1041/1042/1160/1130/1132/1131).
- Ganchos: PrivateRoom (BattleButton host -> 1040, ReadyButton invitado -> 1036 status 2, despacho en OnWs), PlayRoom.InputObserved, Frontend.LoadingProgress y sin reporte HTTP si InBattle.
- Falta/ no verificado: HUD de rival (solo log [BBPC.RoomUdp]), SyncEvent PK, RecentActionDelay, client_offset, battle_bfs/rank_info en 1130, pantalla VSMatchResult, volver a la sala tras la partida (el port sale de la sala).

## Sala privada: Customize (2-dic, obrero)
- RecoveredPrivateRoomDecor: WS 1102 al abrir EditRoomDialog (tras GET room/config) y 1103 al cerrar (OnlinePreparePresenter.OpenEditRoom/CloseEditRoom); clic en celda previsualiza el fondo (depth 3) como DepthDid->RoomDecorPresenter; Save no cierra el dialogo; celdas ahora interactuables (builder las deja interactable=false).
- Fondos depth 3: bundles android_bg_room_* = prefab Decor (RectTransform+Image estatica, UnityPy); PNG+rects.json extraidos a StreamingAssets/Recovered606/RoomDecor (12 fondos). Falta: frente/efecto (depth 1/0, bundles con Animator), compra (DecorateInquiryDialog/PurchaseDecorsDialog), toast save_success, MoveButton.
- RankMic_* (Resources/Recovered606/Sprites, ignorado por git) re-generados a 500x500 (m_Rect original; antes recortados a textureRect y se estiraban en RankImage 110x110).
- NameBox: prefab = NameParent offset -30/-30 (15 px por lado) en todos los packs; sin cambio de rect en codigo (NameBoxComponent.RefreshBorder solo mueve friendOrEmojiRect). No se cambio nada.

## Batalla sala privada fase 2 (2-dic, Claude Code)
- Sync inicio: RecoveredPlayRoom.StartPreparedPlaybackVs + RecoveredAudioPlayback.PlayVs. Cuenta atras por reloj servidor desde start_ts; audio agendado en start_ts+4*periodo+16+1000 ms (Ghidra OnlineLoadingPresenter.StartGame/EnterPlayRoom_b__1, OnlineVSGameManager.CalculateTs, AudioPlayer.VSPlay/SetOnlineVSStartTime, PlayRoomCenter 0x2CE.. total=periodo<<2). Falta: entry effects (+offset+1800), reloj OnlineVSTimeSyncer (el port usa CurrentServerTimestamp).
- 1130: full_score=dificultad*1000 (VSScoreHelper), score float = full/combos*(P+.75G+.5g-M), season/rank_info/max_rank_info (season.raw record), rival_auid/rival_rank_info (1040), battle_bfs/entry_effects/arrow/click_effect. Falta pk_results (PK de fases).
- Tras 1131: OUT 930(5/4)+1170; al cerrar resultados OUT 1180; IN 1180 propio -> vuelve a la sala (RecoveredPrivateRoom.OnNextBattle). Si no llega en 10 s, sale de la sala.
- HUD rival/VSMatchResult: NO portado. Escena OnlineVSPlayRoom = level11 de data.unity3d (MainCanvas/UI/Stage: VSNetGroup, VSScoreGroup, LifeBar, TimeBar, Player/RivalBattlerInfo, VSRivalClickKeyEffect x4); convertir con tools\uipack\level_to_pack.py level11 <out> <md5> MainCanvas. Resultado = VersusPlayRoomEnd (level9, VSPlayRoomEndPresenter) sin localizar aun.

## Batalla sala fase 3 (2-dic, Claude Code): HUD VS + resultado VS
- RecoveredVsHud.cs (pack 3b5a1d0e... = level11 MainCanvas): ScoreGroup, LifeBar (UpdateLifeTypeA), TimeBar, Player/RivalBattlerInfo (nombre/gremio/iconos red), efecto de tecla del rival (anim.json, RecoveredUiClipPlayer). RecoveredRoomUdp: RivalKey/SelfNetState/RivalNetState/OpenSim/InjectRival. PlayRoom.SetVsMode oculta Health/Score/Time de freeplay.
- RecoveredVsResult.cs (pack 5f0c2a7e... = level9 Canvas + vsrev.json): Win/Lose/Draw, % P/G/g/M, Revers/ExtraRevers. Falta: texto "BF Name" del prefab (ocultar RoleRankInfo/NameText), iconos de rango, roles, emoji/like, diamantes, ShowByNumber, narrow_win_score_gap (defecto 100), seguimiento de posicion de BattlerInfo, VSTouchEffect (UIGradient), cabezas de LifeBar.
- Driver: "vssim [playType]" (Development Build + botplay on): simula rival, NET_INFO y 1131 sin red.
- tools\uipack (fuera de git): level_to_pack.py (cname crudo, UICLS, Slider/RawImage, fuentes BAUHS93/28 DAYS LATER/ARLRDBD); nuevos level_anim.py y level_vsrev.py.

## 2026-12-03 Sala pulido C 17-20 (Claude Code, obrero)
- Emojis sala: panel PopupWindow con DOScale 0.15 s OutQuad, abierto (1.66,1.66,1) = targetScaleNew (escala authored del prefab), cerrado (1.66,0,1) (EmoticonComponent.RefreshDrawer/CloseDrawer), SE_Tap al pulsar EmojiButton. Envio 3020: el servidor devuelve eco IN 3020 al emisor (LOG_NET_v2 #515/#516), el globo propio sale por ese eco. Falta: sonido del emoji (AudioClip dentro del bundle asset.android del emoticono) y emoji animado.
- Copiar codigo: el listener funcionaba (systemCopyBuffer OK); faltaba feedback visible -> RecoveredToast.ShowFavoriteTips (FavoriteTipsDialog, pack a00d716b de heavydialog9 via UiPackWorker): sizeDelta 0->alto 0.3 s OutCubic, 1 s, fade 0.4 s.
- Decor: Save con toast save_success/save_fail; salir con cambios -> DecorateInquiryDialog type 2 (RecoveredPrivateRoomDialogs.cs); compra de un decor por BuyButton -> DecorateInquiryDialog + POST goods/purchase {client_id,type:3 (GoodsType.Decor),dids:[did],diamond (si ptype==1)} SOLO al pulsar Purchase. No portado: PurchaseDecorsDialog (guardar con decors sin comprar), IAP de diamantes, compra de emojis (EmoticonInquiryDialog/BuyEmoticonBundleDialog: GoodsType.Emoticon=4, eids; pack 387e8c76 ya convertido, falta el punto de entrada EditEmoji/EmoticonShop).
- Entry Effect: "?" = SeasonDisplayDetailDialog(description) (pack ac397d08, RecoveredDetailDialog.cs); NO ExplainDialog (ese es el de probabilidades). Preview de poseidos NO hecho: requiere cargar android_entry_effect_* como RoleDecorContainer (conversor, zona MCP). mcp_aaa.txt no encontrado.

## 3-dic: pantalla de carga VS online (OnlineVSLoading, level10)
- Pack UiPacks/7c1d3e5a... (level_to_pack Canvas20+Canvas30, anim.json fusionado), RecoveredVsLoading.cs, integrada en RecoveredRoomBattle (1040 -> pantalla; 1041 IN = slider rival; 1110 IN = vuelta a sala; ReturnButton 32 s tras cargar). Driver: `vsload [playType]`.
- Falta: Boom queda como bloque blanco tras su secuencia (revisar clip/ultimo frame), MatchAudio, estilo de borde del VSSongCell, OUT 1110 por analogia (formato no visto), vuelta a sala real sin probar.

## VsLoading fixes (obrero, 3-dic)
- Sprites recortados (m_Rect != png): pack 7c1d3e5a... paddeados con textureRectOffset (Boom ya no es bloque blanco); level_to_pack.py ahora lo hace solo; sha256 del pack.json actualizados.
- Rectangulos blancos = EmoticonComponent/PopupWindow dentro de NameBoxComponent/FriendOrEmoji: se oculta en FillInfo. Emoji amigo: popup abre a escala 1,66 (targetScaleNew).

## Editor/tienda de emojis de sala (3-dic)
- Nuevo `RecoveredPrivateRoomEmoji.cs` (EditEmojiButton -> EmoticonShopDialog, pack 387e8c76 regenerado con esa escena). GET emoticon/list + shop/goods/emoticon; Top/Hide/Reset como EmoticonManager; sync al cerrar si cambio (body = {client_id, items:[lista completa]}); compra {client_id,type:4,eids:[eid],diamond} solo tras EmoticonInquiryDialog. DRYRUN con BBPC_DRYRUN_TEAM=1. Paso de driver `emoedit open|my|shop|pin|hide|buy|confirm|close`.
- Falta: covers no se pintan en celdas/panel (el PNG esta en BBPC.Covers606; revisar RecoveredCoverBinding.Display), banners de bundles (BuyEmoticonBundleDialog), sticker animado/audio, MultipleEmoticonShopCell (aprox: rejilla de EmoticonUseCell), IAP de diamantes. Compra real y sync real NO probados.

## 4-dic Sala/batalla (Claude Code)
- Carga VS fallida: dialogo vs_return_by_load_fail -> OK -> ArenaTransition + salir de sala (original OnlineLoadingPresenter.__c b__24_0: ExitGameRoom + ArenaTransition -> lista principal, o sea Season panel = correcto). Rival sale en carga (IN 1050/1060 sin rival): vs_return_by_player_exit -> OUT 1110 -> IN 1110 -> sala (RecoveredRoomBattle.OnPlayerExit/LoadFailed, PrivateRoom.ShowBattleNotice).
- Salir de sala (AskLeave/room dismissed) pasa por ArenaTransition (LeaveWithArena). Edit Team ya estaba cableado (status 3/1-2, BattleBFTeamEditDialog); anadido vs_cannot_editing si invitado Ready. Falta: verificar con rival real que el eco 1036 refresca la skin propia (log "RefreshRoles slot").
- Driver: roomteam, roombattle left|fail, clickname <Boton>. Sin probar con rival real: 1041/1042/inicio sincronizado.

## 4-dic SBFDialog (Claude Code)
- SBFDialog = "SBF Available / Go To Check / Later" (lightdialog4, pack 6826a51f), popup de SBFPopupRegistry (OncePerStartUp), NO el "Bundle purchased. Go to check character?" (ese es JumpToBfDialog, ya portado en RecoveredShopScreen.OpenJumpToBf).
- RecoveredSbfDialog.cs: Offer() desde RecoveredShopScreen.Load (precarga tienda); lottery_zone_v2 con type==1, id nuevo (PlayerPrefs bbpc.hint.recorded_lottery_pools) y probabilities con rewards[0] rol. goToCheck -> tienda + RecoveredShopScreen.JumpToLuckyDrawArea(indice*451).
- Prueba: BBPC_TEST_SBF=1 (ignora "ya visto"). Falta: marcadores Upgrade/MAX por GetUnlockType (ocultos), cola de prioridad con los demas registries (no portados).

## Sticker Store (4-dic, obrero emoji-tienda)
- Pack 387e8c76 regenerado (EmoticonShopCellRow, BannerCell, EmoticonBundleCell, BannerIndicator/Index). Tienda: filas reales de 4 celdas; banners GiftBagBanner (carrusel propio, precio = suma de no poseidos); EmojiButton visible. RecoveredPrivateRoomEmoji.cs.
- Boton EditEmojiButton del panel VS cableado (RecoveredVsHome -> RecoveredPrivateRoom.OpenEmojiEditorFromHome).
- Falta: clic en banner (BuyEmoticonBundleDialog: Layout de filas + body POST banner emoticono sin confirmar), sticker animado/audio (conversor, zona MCP), covers de celdas tardan en cargar del CDN.

## 4-dic VS loading/result/HUD (obrero vs-loading-result)
- RecoveredVsResult: RoleRankInfo de cada lado se rellena con RecoveredVsLoading.Helper (FillInfo: rank, NameBox, texto "as <BF/Boss>" del NameText = RoleText de VSResultComponent.UpdatePlayerInfos; LoadRoles = UpdateRoleBF/RefreshAnimators). Datos de los players de 1131 (user, rank_info, battle_bfs).
- Loading: StopBGM + MatchAudio (clip SE_Match_N/SE_Match de ui_config, bucle, si Effect on), borde de VSSongCell con el sprite del estilo de dificultad. GodLoad1V1Panel no esta en la escena level10 (prefab aparte S18Effect): no portado.
- HUD: IN 1050/1060 en partida con el rival ausente -> Disconnect + BFLeave/BossLeaveGameLabel ("vs_online_leaved_game") + QuitButton visible (sin accion). Falta: roles con animacion win/lose en result, DealRivalCombo(0), QuitAction.

## 4-dic Invitar a sala + toast emoji (obrero invitar-toast)
- Invitar (RecoveredFriendsInvite.cs): causa del "no responde" = en el viewport de GameInvitationDialog BgImage (Image raycast) es el ultimo hijo y tapaba las celdas; ahora SetAsFirstSibling. Tras invitar: AddInvitedPlayer + ApplyButton oculto + ApplyText "have_invited_friend" (Ghidra: no hay toast). Pestana de clan sigue oculta.
- Toast 955 (RecoveredFriendsSocial.cs): ToastParent con VLG/Viewport de PrivateMessageParent (typetree), altura 0->112 en .3 s, Reply (EmojiButton -> selector, WS 954 con reply_client_id + ReplyMessageCell), Ignore (BlockRequestDialog de lightdialog23, WS 956 content_type/action_type, IgnoreList). Packs 4ea551.. (ReplyMessageCell) y 6bc38b.. (BlockRequestDialog) reconvertidos.
- Driver: pasos dryrun (no envia 950/954/956) y rclick (clic con raycast). Falta: ver ReplyMessageCell tras fix interactable de EmoticonUseCell; 956 sin captura Frida para contrastar.

## 4-dic BannerDialog + cola de popups (Claude Code)
- BannerDialog "Super paquete disponible" (lightdialog13, pack 4f1f393f), BannerPopupRegistry prio 2: RecoveredBannerDialog.cs. Puertas: >12 h desde install (pref APPRUN_INSTALL_TIME; si falta, fecha de la carpeta de datos), GamePlayCount (pref STARTER_PACK_REAL_COUNT) >10, banner type<=3 nuevo y no poseido. El incremento de GamePlayCount del original NO esta localizado/portado.
- RecoveredPopupQueue (en el mismo archivo): una vez por arranque, Banner(2) luego SBF(5), en serie esperando cierre, max 3. Prueba: BBPC_TEST_POPUPS=1. Go -> RecoveredShopScreen.JumpToBannerArea(id) (carrusel + tope).
- 4-dic (2): QuitButton HUD = QuitAction original (AddQuitActionToVSNetGroup b__182_0): no envia WS; host (duty 1) espera IN 1180 (WSWaitServerResponseDialog 0x49C, no portado el dialogo; 10 s -> sale) y vuelve a la sala, invitado sale de la sala. Perdedor del resultado: FailKeeper (Animator downFail cada 0,5 s, RoleQueue act=Fail); si el rol no tiene el estado es no-op (BF por defecto no lo tiene). DealRivalCombo solo actua con useNpcService (no online): nada que portar. Solape del gremio: geometria igual al prefab (GuildParent encima del NameBox por diseno), sin cambio.

## 4-dic GamePlayCount / install time / carrusel (Claude Code)
- GamePlayCount (pref STARTER_PACK_REAL_COUNT) +1 tras POST de resultado aceptado (RecoveredServiceClient.ReportOwnResult; original SingleplayerResultReporterBase._ReportResult -> VSGameManager.AddPlayCountIfNeed). No portado en VS online/aventura/story (mismos callers en original).
- RecoveredAppRun.Init (Splash): marca APPRUN_INSTALL_TIME si falta y APPRUN_LAUNCH_COUNT+1.
- Carrusel tienda: una ShopBannerCell por banner; precio = suma de goods no poseidos; compra con todos los rids.
- Sticker Store covers moradas: causa = binding con rect del padre aun sin layout (tamano 0) -> fitBox 132x132 (CoverModel) en EmojiRawImage. Hecho (RecoveredPrivateRoomEmoji.cs).
- BuyEmoticonBundleDialog portado (escena del pack 387e8c76): filas segun emoticonLayouts del prefab ([],[1],[2],[3],[4],[3,2]; n>5 = bloques de 4), precios = suma de no poseidos, preview (EditEmoticonCell, RefreshUI 2). BFIcon nace inactivo: hay que activarlo antes de Bind o el binding descarta la descarga.
- Compra de banner: Buy -> si diamantes<precio (IAP no portado) / ConfirmPurchaseDialog(price,title) -> POST goods/purchase {client_id,type:5,id:<banner.id>,eids:[TODOS los eids del banner],diamond:<descuento de no poseidos>} (CreatePurchaseParam case 5 + Confirm_0). Sin ejemplo en logs reales. Probado solo con BBPC_DRYRUN_TEAM=1. Driver: emoedit bundle|bundlepreview|bundlebuy|covers.
- Falta: posicion exacta del preview (b__0 mueve previewCell a la celda), animacion de entrada del dialogo, IAP de diamantes.

## Sala: PurchaseDecorsDialog (4-dic, obrero-decor)
- Save con decors sin comprar -> PurchaseDecorsDialog (RecoveredPrivateRoomDialogs.OpenPurchaseDecors): una DecorationPriceCell por decor + total; Comprar = POST type 3 dids+diamond (tras comprar re-guarda). Pack be782b71 regenerado con la escena DecorationPriceCell.
- Falta: IAP de diamantes si no alcanzan (DecorateInquiryDialog type 1), capas front/effect animadas (necesitan conversor de stages, zona MCP). Probado solo con captura en dryrun (sin POST).

## Entry Effect (5-dic)
- Nuevo conversor separado EntryEffectWorker.exe (fuente tools\freeplay\EntryEffectWorker.cs; build_entry_effect_worker.ps1). StagePackWorker.cs NO modificado (solo build_stage_worker.ps1 excluye EntryEffectWorker*/fmod.dll de files.json para no cambiar la clave de packs-v2). Salida ee.json (prefab/prefabLeft nodos con SpriteRenderer/SpriteMask/AudioSource/ParticleSystem typetree crudo, clips Hermite, controllers, materiales, audio wav via FMOD).
- Runtime RecoveredEntryEffectPlayer.cs; usa por reflexion RecoveredParticleBuilder.ApplySystem/ApplyRenderer/MiniJson (privados): si se renombran, se rompe. Shader BBPC/Blooming2D en Resources/Shaders (transcrito; relevante para el pendiente 3 Blooming2D de la sesion MCP: los 2 passes ya estan, mismo shader que usa Akage).
- Tienda (5-dic, obrero tienda): dialogos Legacy/Premium/Themed/Explain eran invisibles (hijo Dialog con scale 0; FitRoot ahora lo corrige + Layer 900). Premium: roles via LegacyDialog.FillShelf, NextPeriod, X de cierre = sprite guanbi (referencia perdida en el export). Pendiente: lotería x1/x10/tickets/banner (POST real ya capturado en uploads\logs_frida_v2\LOG_NET_v4.txt #25956), fotos Shop restantes.
- Tienda (6-dic, obrero tienda): LocalizedImage en runtime (RecoveredUiBuilder: ESSprite/EnglishSprite desde mbSprites; el UiPackWorker ya exportaba los campos) -> 'Saltar'. Rejilla Get10 visible (raiz scale 0), Premium: MainPanel/Progress (typetree), Finished (BBPC_DRYRUN_FINISHED=1) sin barra, boton All visible sin accion (AllBFDisplay pendiente), animacion de regalo tras comprar. Dryrun (solo Development Build): BBPC_DRYRUN_LOTTERY=<ruta con {guess}>, BBPC_DRYRUN_PURCHASE=<ruta>; respuestas en _mcp_data/server_replies (README_dryrun.txt). Pendiente: dialogo AllBFDisplay, fuente de 'Reclamar', tickets, x1 con respuesta real.
- Fuentes (6-dic, obrero fuentes): UpdateFonts/RemoteFont reasignan por NOMBRE (Addressables) y excluyen "Arial"; builtin 10102 = Arial es fiel. Fallos reales: exports viejos (legacy/rewards/slider.json) perdieron las fuentes CAB externas (parcheadas via UnityPy por ruta de jerarquia) y UiPackWorker/level_to_pack devolvian font "" (Text invisible) para el builtin 10102: ahora emiten "unity default resources:10102". Packs 33fcd04f, f0678900, 3b5a1d0e, 7c1d3e5a, b055f16d (sin referencias en el repo, no verificado) parcheados. build_ui_worker.ps1 arreglado (ruta). playroom/ui.json: los 10102 restantes son builtin legitimos (labels debug, buscador).
- AllBF (RecoveredAllBfDialog): solo rotate.all_rewards (category) agrupado por categoria; "poseido" = rotate.wins.Contains(reward_id) (BFTripleCell.Refresh). Sin inferencia por titulo.

## 6-dic auditoria gameplay (agente bpm) - ver analysis/agent-reports/auditoria-gameplay.md
- RecoveredStageSession: reciclaje = RecycleTime original (tap no usa duration); LateUpdate procesa 1 ambient (>, time>0). RecoveredRolePresentation.Apply: roles solo si bf/gf/boss>=0. RecoveredContentBytes: suma XOR sobre ASCII.
- Probado: 6qbg/j0Ab, xmn/YG7 (192 sick, 576), OKz/Yb5 (430 sick, 1290) con botplay; sin excepciones nuevas. Pendiente: Refresh vs lista de ambients compartida (T5 pto 3).

## Clan (6-dic, guild)
- RecoveredGuild.cs / RecoveredGuildMore.cs (partial RecoveredFriendsDialog): GuildButton -> intro -> Outside/Join/Main; pack b0e20404 con 20 escenas. Zona libre, no toca archivos MCP.
- Falta: Create, PendingApply, Change*, LevelUp, operaciones de miembro; todos los POST en dry-run (log).
- Adventure (7-dic): RecoveredAdventure.cs (panel+datos reales adventure/info), shader BBPCGrayscaleUI, driver openadv/advtoggle/advstep. Falta CharacterPresenter (roles/fondo del stage), result/report Adventure, cinematicas .bpma. Ver ESTADO_PORT.md.

## 2026-12-08 carga (Claude Code)
- RecoveredUiPacks.Prewarm (sprites de pack con IO/sha en hilo y decode troceado) + RecoveredHitchDiag.Cost. Hotfix.Apply 262->62 ms. Falta: hitches de motor (Render) y al iniciar cancion. Ver analysis/agent-reports/carga-20261208.md

## 10-dic PK effects VS S28
S28 = season_theme 2 (RunSeason): sin settlement/coin/NPC; solo win_animation (kill effect sobre rol perdedor, bundles android_game/universe/sonic_s28_effect_*). No portado: requiere RoleDecor (zona MCP). Ver analysisgent-reportss-pk-effects.md.

- S28 IntenseChasing (10-dic): RecoveredIntenseChasing.cs + shader BBPC/Flame + StreamingAssets/Recovered606/IntenseChasing (export_intense_chasing.py). VSRacePresenter no portado (solo mueve roles). Falta: BGSpeedUp x4 del fondo, win_animation.

## 2026-12-10 (obrero vsfx) VS S28: win_animation PK, VSRacePresenter, camara S22 (cambios en zona MCP documentados)
- RecoveredRolePresentation.cs (zona MCP): (1) Sample dejaba `cameraDuration>0` para siempre y reescribia orthographicSize cada frame (pisaba el pulso DOOrthoSize de IntenseChasing); ahora al llegar t>=1 pone cameraDuration=0. Evidencia: GameCameraPresenter.ChangeCamera(ambient) 0x2D0E400 es DOMove/DOOrthoSize de un disparo. Visual identico en Freeplay (el valor final queda). (2) Nuevo SetCameraSize(float) (VSRacePresenter.Awake 0x280DB6C fija ortho 6,5 en Main+UI camera si IsSeason22).
- Otros archivos zona MCP: ninguno tocado (StagePackWorker/RoleAssets/DynamicRoles/BgVideo intactos). Se reutiliza EntryEffectWorker.exe (tools\freeplay\EntryEffectWorker.cs): ahora acepta tambien el config `s12_mid_effect_config` (S12MidEffectConfig : BaseKillConfig : BaseEffectConfig, mismos campos 0x18..0x58). No toca files.json ni el cache de canciones.
- win_animation: RecoveredPkSliders.ExecuteRoutine (ExecutePk -> ShowEffectByWorldFaction -> DealS21MidEffect -> MidEffectController.GeneralKillEffectByMidConfig): Prepare del bundle (RecoveredEntryEffectPlayer.Prepare), Play sobre el rol PERDEDOR (+AttachRole = roleAnimatorController/RoleEntryAnim.DealTransfer), espera animDurationMs; luego VSRacePresenter.RefreshPkRace + IntenseChasing.ExecutePk (+1 s). Resultado por puntos de fase (_ExecutePk_d__18: rival<propio -> Win 2, propio<rival -> Fail 0, igual -> Draw 1, sin efecto).
- RecoveredVsRace.cs (nuevo): VSRacePresenter S22 (CheckLead/SwitchPosition/LockedPkRace/RefreshPkRace): roles +-3,08 en X en 0,5 s OutQuad; el lider queda a la derecha; lockPkRace tras la primera fase (FinishPkRace sin llamadores en VS).
- RecoveredIntenseChasing: ya no restaura orthographicSize al matar el tween (Ghidra FinishPk/ExecutePk solo hacen Kill). BGSpeedUpAnimatorCapture: no-op en S28 (los 3 bg tour no tienen MonoBehaviour). bpm = BeatmapModel.Bpm (+0x14) confirmado en dump.cs.
- Falta: containers de skin (RaceComponent.SetScaleAndPosition +-0,5/-0,5/0,75), emojis/SetDecorMirror, `switches` (fondos tour VSTourPresenter), clips de roleAnimatorController con bindings tipo 114/212 sin resolver.

## 2026-12-10 (obrero O) win_animation PK S28: verificado, ya se ve
- Premisa corregida: "BaseDialogScreenshot" es el popup real TIPS/Network Error, no un placeholder; alfa 0 = valor inicial, el clip Victim lo anima a 1. No hay copia de sprites del rol (config disableSpriteRendererTransformTransfer=1, BasedOnRolePosition=0; victim_bf solo anima un m_Sprite null). Detalle en analysisgent-reportss-pk-effects.md (seccion Correccion).
- Captura con DIAG temporal (retirado): alfa 0->1, vis=True, capa 30, ord 20-31. Archivos tocados: RecoveredTestDriver.cs (nuevo paso `waitsong MS [timeout=S]`: espera Session.TimeMs). Zona MCP: ninguna tocada.
- Falta: posicion exacta bajo eTransform del OffenseAndDefenseComponent (el port lo coloca en el rol); universe (fase 1, 72 sprites + scripts 114) y sonic (fase 2) sin verificar.

## 2026-12-11 win_animation PK (S28) - zona MCP tocada (EntryEffectWorker.cs, RecoveredEntryEffectPlayer.cs)
- Posicion: el prefab se instancia bajo eTransform = OffenseAndDefense/UnderAttack (typetree level11 #2450/#2451: todo local 0 bajo RoleDecorContainer/BF|Boss); SetObjPosition solo mueve con BasedOnRolePosition. Port: RecoveredPkSliders usa localPosition=(RecoveredVsRace.MoveOffset(lado),0,0), no la posicion del rol.
- Bindings 114 de victim_bf (universe/sonic) = RoleEntryAnimExtra.containerPosition/Scale xyz (crc32 verificado); 212 m_Color.* ya resolvian. EntryEffectWorker los exporta (comp RoleEntryAnimExtra); el player los aplica al rol (DealTransfer 0x263EF04: set local pos/euler/escala del contentContainer segun ~disabledContainerTransformTransferType) y ahora respeta los flags TransformType del sprite-transfer (universe: tipo 2 = solo euler). Cache de efectos -v2 (reconvierte).
- Falta: no comparado con captura del original; el contenedor se aproxima aditivo sobre el root del rol.

## pk_bar S28 descargado en runtime (obreroQ, 11-dic)
- Original: PKSliderResourceManager.LoadEffectConfigAsync(0x2813E40) = RemoteBundleRequest(url/md5 del pk_bar) + GetItem<SliderUIInfoConfig>("slider_config"), MemoryCacher(5) clave URL; fallo -> ExceptionHelper.Handle (log) y prefab por defecto.
- Port: RecoveredPkSliders.EnsureBar (GET CDN -> transport/<md5> verificado -> EntryEffectWorker.exe job mode=pkbar -> LocalLow/BBPC.Content606/pk-bars/<md5>-v1). Rama nueva `PkBar()` en tools\freeplay\EntryEffectWorker.cs (porta pk_bar_convert.py; StagePackWorker intacto). Packs offline quitados de StreamingAssets (backup en BB_PC\_backup_uipacks\PkBars).

## 2026-12-11 obreroS: pk_bar timing + avisos EntryEffect (SIN COMPILAR/PROBAR, lock ocupado por obreroR)
- RecoveredPkSliders.EnsureBar: quitado el refresco tardio (RefreshSliderUI al terminar la descarga). Original: PlayRoomPkPresenter.PreparePk (0x281718C) solo hace TryGetValue en VSRoleAssets.<IReadOnlyDictionary<string,SliderUIInfoConfig>>; la config se carga con await en VSRoleAssets.TryLoadCommonModeAssets (_d__31, Select PKPhaseModelV2->RemoteLocationModel) al montar. El port ya arranca la descarga al montar (Build).
- RecoveredEntryEffectPlayer.Load: los avisos de conversion se agrupan en 1 Debug.Log (antes uno por aviso; el "Prepare ~98" eran Debug.Log con stack, no excepciones).

## 11-dic obreroT: pk_bar en la carga del VS + EntryEffectWorker (win_animation)
- RecoveredPkSliders.PreloadBars (static, EnsureBar ahora static + barTried): RecoveredRoomBattle.LoadFlow espera la descarga/conversion de cada pk_bar antes de AttachSession (original VSRoleAssets.TryLoadCommonModeAssets d__31 await LoadEffectConfigAsync 0x2813E40). Fallo = log, sin reintento en Attach (prefab por defecto). Solo ruta sim1210 (no hay otro origen de pk_phases_v2).
- EntryEffectWorker: GroupedAudio se exporta como node.mixerGroupType (Awake 0x2C6DB5C solo asigna AudioMixerGroup; en S28 = 17500 SFX_PlayRoom_MidEffect x12); player lo mapea a los interruptores BGM/SE. victim_bf: el "sprite pptr" (customType 21) era un pptr a MATERIAL "corrupt" (shader Sprites/Color propio con _OverlayColor/_CostumeColor/_UVRect) -> clip.matSwaps; binding _OverlayColor.rgba (crc32 low28 0xb680ecc) ya resuelto. Cache de EE sube a -v3.
- NO portado: la transferencia del material "corrupt" al rol (shader custom del bundle sin traducir); sigue FlipFixer sin exportar.

## 11-dic obreroR: PrepareCore sin hitch + capas extra de Animator
- RecoveredDynamicRoles.PrepareCore: los PNG del pack se leen Y decodifican en un hilo (RecoveredPngRaw, 8-bit gray/ga/rgb/rgba/paleta, sin entrelazado; si no, cae a LoadImage) y el hilo principal solo sube RGBA crudo (LoadRawTextureData+Apply); bucle con presupuesto 8 ms/frame. Verificado pixel a pixel (BBPC_PNGCHECK=1 -> 0 distintos). Slices 279/126/271/490 -> max 90 ms. Metricas [BBPC.Slow] PackPng/PackSlice.
- StagePackWorker.cs: controllers con varias capas ya no fallan ("Multiple animator layers"): capa n>0 se exporta como controller "<id>#L<n>"; RecoveredDynamicRoles.InstantiateRole anade un RecoveredSpriteAnimator extra por capa (bf_s28_3v3_sonic, bossfight_s28_blackimpostor, capa de piernas). No se emula peso/mascara de capa (override puro, sin transiciones entre capas).

## ParticleSystem de stages/roles y UI (obreroU, 11-dic)
- Stage: StagePackWorker.cs NO modificado (clave packs-v2 intacta). Exe nuevo tools\freeplay\StageParticleWorker.exe (build_stage_particle_worker.ps1; build_stage_worker.ps1 lo excluye de files.json) exporta ParticleSystem+ParticleSystemRenderer (typetree crudo) + materiales a <pack>\particles.json (+ptextures\), clave = Id(GameObject) = RecoveredRoleNode.id. Se lanza perezosamente en RecoveredStageParticles.EnsureExport (llamado en RecoveredDynamicRoles.Convert) solo si result.json.skipped menciona ParticleSystem.
- Runtime: RecoveredStageParticles.cs (Attach desde RecoveredDynamicRoles.Node y RecoveredUiBuilder) crea los sistemas con RecoveredParticleBuilder.ApplySystem/ApplyRenderer (reflexion). Shader propio BBPC/StageParticle (Mobile/Particles/Additive, Alpha Blended, Legacy Alpha Blended, Particles/Standard Unlit); pid 10753 = Sprites/Default.
- UI: tools\uipack\UiPackWorker.cs (copia dentro del repo) exporta particles.json + marca particles.v1; RecoveredUiPacks.Ensure regenera una vez los packs persistentes con ParticleSystem sin marca. Ruleta EX Matt: 13 sistemas Mesh con shaders propios EX20261012/{ReferenceMorph,LocalMeshFlow} y mallas del bundle: NO soportado (se omiten con warning).
- Modulos activos sin mapear en RecoveredParticleBuilder (warning "modulo activo sin mapear"): SubModule, NoiseModule, VelocityModule, TrailModule.

## Particulas: mallas del bundle, shaders EX, modulos Velocity/Noise/Trail/Sub (obreroW, 11-dic)
- Workers (zona antes MCP, autorizado): tools\uipack\UiPackWorker.cs y tools\freeplay\StageParticleWorker.cs exportan ahora `pmeshes/<pathid>.json` (vertices/uv0/colors/indices/subMeshes, verificado igual que UnityPy en las 13 mallas del cover Void Matt), `m_Mesh.file`, `psId` (id del ParticleSystem), `emitterId` en SubModule.subEmitters y `particleTrailMaterial` (m_Materials[1]). StagePackWorker.cs NO tocado (packs-v2 sigue con la misma clave). RecoveredStageParticles.EnsureExport re-exporta una vez los packs viejos con render Mesh o SubModule sin psId; RecoveredUiPacks.Ensure regenera una vez packs UI con mallas de bundle sin pmeshes.
- Shaders: Resources/Shaders/BBPCReferenceMorph.shader (EX20261012/ReferenceMorph) y BBPCLocalMeshFlow.shader (EX20261012/LocalMeshFlow), traducidos 1:1 del GLSL ES3 hw_tier00 del bundle (Blend SrcAlpha OneMinusSrcAlpha, ZWrite Off, ZTest LEqual, Cull Off). _EXUseTestTime/_EXTestTime=0 -> _Time.y.
- RecoveredParticleBuilder.ApplySystem mapea VelocityModule (velocityOverLifetime), NoiseModule (noise), TrailModule (trails). OJO: tambien afecta a los entry effects (ee.json con NoiseModule activo en 10 efectos), que antes ignoraban el ruido.
- SubModule: RecoveredStageParticles.LinkSubEmitters (componente RecoveredStageSubLink; AddSubEmitter con type/properties/probability originales; el emisor debe ser descendiente del padre).

## 11-dic: material "corrupt" del win_animation S28 fase 0 + precarga pk_bar (obreroV)
- EntryEffectWorker.cs (conversor, autorizado): LocalShaderName lee el nombre del Shader del propio bundle (AssetStudio no lo carga como objeto; antes material.shader="?") -> ee.json trae "Sprites/Color". Cache EE sube a -v4 (RecoveredEntryEffectPlayer, dir entry-effects/<md5>-v4).
- Shader nuevo Assets/BBPC/Resources/Shaders/BBPCSpritesColor.shader (BBPC/SpritesColor), transcrito del GLES3 hw_tier00 del bundle (UnityPy: compressedBlob lz4 + m_ParsedForm.m_State). Pass 0 sprite premultiplicado, pass 1 overlay _OverlayColor*(tex.a).
- RecoveredEntryEffectPlayer.ApplyRoleTransfer: material del helper segun clip.matSwaps (DealTransfer 0x263EF04, EnableSpriteMaterialTransfer), clon por swap, _OverlayColor por MPB, restaura al acabar. Debug: BBPC_EE_HIDE_PREFAB=1 (solo Development Build) oculta los renderers del prefab para ver el rol.
- RecoveredRoomBattle: log "AttachSession" para comprobar que PreloadBars (3 pk_bar) termina antes. Falta: FlipFixer sin exportar; fases 1/2 no usan matSwaps (no verificado).

## 2026-12-11 correcciones post-auditoria (obreroX)
- RoomBattle: ownScore/ownCombo tras el clamp de vsScore estaban dentro de un comentario `//` (UDP hit con score obsoleto): arreglado. RecoveredNetPolicy documenta envios reales (WS 952/954/3020 con BBPC_SOCIAL_REAL bajo driver).
- PrivateRoom.JoinByToken pone busy sincrono; IntenseChasing/PkSliders liberan texturas/sprites/material; barTried se limpia en fallo; logs por fase solo en Development Build.
- Fuentes de workers copiadas a tools\freeplay\ (EntryEffect/StagePack/StageParticle/Sticker + build_*.ps1). RecoveredStageParticles.sets (Material/Texture2D estaticos) NO se libera: sin hook seguro de fin de cancion; acotado a los packs de la sesion.

## 11-dic obreroY: verificacion particulas/EE (sin cambios de codigo)
- uploads\Shop no contiene la ruleta EX Void Matt (solo VS Legacy/Premium/bundles); uploads\Entry Effect solo VIP/corona con aro dorado. Sin foto original de Void Matt: no comparable. Captura del port (20261211_062234_2) muestra Matt, rocas y galaxia sin artefactos evidentes.
- EE con BBPC_EE_TEST=1 (cells blue-beam, parachute, feather/scroll): se reproducen sin particulas desbocadas. Los ee.json cacheados no tienen NoiseModule enabled=true (solo 8 efectos cacheados), no se probo ninguno de los 10 con ruido.
- FlipFixer (NMNH.Game.PlayRoom.FlipFixer.Update 0x2CFC5C8): transform.localScale = f(parent.lossyScale); el decompilado oculta la operacion con el vector, no se porto por ambiguedad.

## obreroZ 11-dic: VS/temporada (VSNeedPlay/Error/WaitStart, VSPassTicket, SeasonIntroduction, ChooseBattlePassProduct, HolidayBossClear)
- Portado: RecoveredVsPanelStates.cs (VersusPanel.LoadData: Normal/NeedPlay por season.open_condition need_round>current_round / Error por RecoveredServiceClient.SeasonRequestResult; hook en RecoveredVsHome.Update). SHStartPanel/VSWaitStartPanel: sin logica; solo con AppConfigManager.SHMS (flag no grabado), no se activa. Driver: `vsstate needplay|error|wait|none`.
- Portado: VSPassTicketDialog en RecoveredVsPassDialog (pack 4ac850..., pref Pref.VSPass.VS_PASS_SHOW_ACTIVATE_PREMIUM_TICKET_<season>; guarda inferida: Ghidra perdio la llamada). Driver: `vspassticket` (no escribe la pref).
- SIN PORTAR SeasonIntroduction (VersusBattle/SeasonIntroduction): evidencia = app_config/dynamic.season_guides (27/28: dialog.background_music .bpmd, remote_background_prefab_override, pages[display_type 0 title,2 video,3 namebox,4 hero] con remote_prefab_override por bundle android S27_/S28_SeasonIntroduction*Preset, resource mp4, name_boxes), bundle local seasonintroductionpresetshared. Se abre: (a) VersusPanel.LoadData si TryGetSeasonGuideModel(season) y !HintTagHelper.IsIntroduceVideoShowed, (b) SeasonDisplayDialog.detailDisplayButton (0xB8), (c) AttractDialog. Falta: Builder/Loader/Dialog(1638 lineas)/~25 PageElements, video, dissolve, BGM, IntroduceVideoManager.
- ChooseBattlePassProductDialog: solo si ABManager.GetCanBuyPass||SHMS; la cuenta real manda can_buy_pass=False -> abre SubscribeDialog (ya portado). Sin prefab en aa_android. HolidayBossClearDialog: sin prefab ni coleccion grabados (extra_collection_id=halloween_2026 solo como id).
- Falta VSPassVipTipDialog.ShowVipTipDialogIfNeed (Pref.VSPass.VS_PASS_NOT_FIRST_ENTER_<season>, !isVip && !isPremium): el port tiene OpenVipTip pero nadie lo llama.

## 11-dic obreroAB: Feedback / FriendApply / Periodic popup
- RecoveredFeedbackDialog.cs (pack ac397d08; sort 960; POST /common/feedback dry-run en TODOS los builds salvo BBPC_FEEDBACK_REAL=1 Dev; exito = dialogo commit_success como Ghidra, no toast). Enganchado a Feedback de ajustes.
- RecoveredFriendApply.cs (WS 943 -> FriendRelationApplyDialog; aceptar = friend/process reply 1, dry-run bajo driver salvo BBPC_SOCIAL_REAL). Driver: friendapply, feedback, fbtext, periodicpopup.
- RecoveredPopupQueue: PeriodicTaskRegistry (prio 1; redDot && ahora>expiracion estatica = refresh_ts) abre PeriodicTaskDialog. Falta: Attract/Themed/VSLegacy/LoginTips.

## 11-dic obreroAD: popups de tienda (Themed/VSLegacy/VSLegacyPremium LotteryPopupDialog)
- Nuevo Assets/BBPC/Runtime/RecoveredShopPopups.cs, enganchado en RecoveredPopupQueue (RecoveredBannerDialog.cs) con ShouldShow original (pop_type 2/3/4, >24 h desde LatestShowPanelTs, >12 h instalacion). Boton Get -> pestana Tienda + dialogo de la loteria (RecoveredShopScreen.OpenPopupTarget).
- Prefabs: escenas anadidas al pack UiPacks/90699001... (lightdialog32) con UiPackWorker (fusion de pack.json/anim.json/Sprites). UiPackWorker.cs (tools/uipack): Export ya no aborta si un sprite no decodifica (aviso). Zona MCP no tocada salvo esto no.
- Falta: el dim MaskImage (0,0,0,0.6) no se ve en captura; el 3D/RawImage animado del original no se porta (solo cover/exhibicion estaticos). Prueba: BBPC_TEST_SHOPPOP=2|3|4 (Dev Build) fuerza ese popup.
- Sin portar por falta de caller/evidencia: JumpscareHintDialog (solo season 14), DecideFateDialog (sin caller), PrizeBox/PrizeWheel (PK de S17), Legend/Huge/CorruptedRoleDialog (sin caller; cubiertos por RecoveredRoleCollectDialog).

## obreroAC 11-dic: SeasonIntroduction (RecoveredSeasonIntroduction.cs)
- Portado: dialogo (pack lightdialog27 22eadc..), paginas Title/Video/Hero con packs remotos CDN, textos/colores del modelo, boton con button_delay_ts, Skip solo en paginas medias, dissolve 0.4s, fade dialogo 1s, BGM .bpmd en bucle con fade segun mute_bgm, videos .bpma descifrados (VideoPlayer->RT 768x1024), fondo (bg_flat.json -> camara ortografica 7.2 -> RT 1536x2048). Enganches: SeasonDisplayDialog.detailDisplayButton, RecoveredVsHome (auto una vez por temporada). Driver: seasonintro / seasonintronext (los pasos estan en RecoveredTestDriver.cs sin commitear, mezclados con cambios ajenos).
- UiPackWorker: decodificador ETC2 gestionado (Texture2D truncados de AssetStudio), raices opcionales "X?", fuente 321PERFECT.
- Falta: fondo y video no se ven en captura (revisar RawImage/RT en canvas anidado), NameBox showcase (BFNamebox/Capture camera/EffectSelector), AttractDialog, PageIn/PageOut con mascara.
- (11-dic, obreroAE) PreSeasonRankPanel portado en RecoveredVsPanelStates (prev_season del GET battle/season; pref __SHOW_PREV_SEASON_RANK__<id>; ContinueButton -> pref=1 + NormalPanel). Prueba: BBPC_TEST_PREVSEASON=1 (Dev, no escribe pref). Compila; NO verificado en captura (el popup diario bloqueaba el clic a VS). Popups tienda: MaskImage no se ve; diag [BBPC.Popup] maskdiag: cull=False, mats=1, rect 4000x8000, canvas ScreenSpaceCamera/900, material Default UI Material -> causa NO hallada (siguiente: color rojo opaco de prueba para saber si dibuja). Arreglado de paso RecoveredSeasonIntroduction.cs lineas 25/28 (escapes regex) que rompian la build. Sin evidencia/hook: Duel/GuildInvite*/Summon* (WS entrantes y POST no grabados), WorldFaction*, lag panels (solo ctor, debug), MasterChange (flujo RankBar>=600 sin portar), TrialMessage/StartPanel (fase grabacion maker no portada).
- obreroAF 11-dic: SeasonIntroduction fondo+video ya se ven (RawImage.enabled=true; AspectRatioFitter del pack llega vacio -> HeightControlsWidth 3:4). Pref original HintTagModel "BM.HTH.HTM" campo csiv (Ghidra HintTagHelper). BGM suena (clip 25.9 s). Falta NameBox (BFNamebox/CaptureCamera/EffectSelector: ShowcaseS28 con RawImage 2048 + IntroductionPageBFNameboxContainerS8, Ghidra PageElements/*), SE de Hero (AudioSource SE1/SE2 sin clip en pack), PageIn/Out con mascara, AttractDialog.
- (11-dic, obreroAG) PreSeasonRankPanel VERIFICADO en captura (el boton Continue tenia interactable=false -> ahora true; BBPC_TEST_PREVSEASON=1 inventa prev_season si la cuenta no tiene y se muestra una sola vez). MaskImage popups tienda: SI se dibuja (rojo 0,6 y medias de pixel oscuras); era falsa alarma, quitado maskdiag. MasterChangeDialog (RecoveredMasterChange.cs, pack b46fb1ed; prueba BBPC_TEST_MASTERCHANGE=1 con valores sinteticos; NumText solo visible en rango god como en el original) y OnlineVSAlertDialog (RecoveredOnlineAlert.cs; paso driver "onlinealert"; disparo real solo en RecoveredPrivateRoom.WatchSocket, falta enganche en carga/partida). Driver: caso onlinealert sin commit (RecoveredTestDriver.cs tiene cambios de obreroAF).
- obreroAH 11-dic: SeasonIntro NameBox + SE Hero (RecoveredSeasonIntroduction.cs). NameBox: pack ahora incluye raiz SeasonIntroductionNameboxCameraS28 (roots en Ensure; pack viejo sin ella se regenera); camara ortho 7.2 -> RT 1440 en RawImage 2048; roles [3,2,1] = name_boxes[0..2] via RecoveredNameBox.Bind/ApplyRank; deslizamiento x=-12 (.cctor 0xc1400000), 0.7*i+0.4 s, SE audioClips[i] (wav extraidos con UnityPy a StreamingAssets/Recovered606/SeasonIntro). Vehicle/skateboard queda oculto (prefab off; RefreshSkateboard depende de IsSeason22). Hero SE1/SE2: AudioSource.enabled animado por RolePageS16 (SE1 a 2.0 s, SE2 a 3.5 s), clip SE_Intro_Namebox. UiPackWorker: particulas con textura rota ya no abortan (aviso). Fondo: typetree confirma ortho 7.2/RT 1536x2048/AspectRatioFitter 0.75/PPU 100 = igual. Falta: S27 (container S9, otro flujo), PageIn/Out con mascara, AttractDialog, particulas del NameBox (no renderizan), icono amigo (FriendOrEmoji) visible sin evidencia.
- obreroAJ 11-dic: NameBox intro/toast: (1) RecoveredNameBox.Bind emula FriendOrEmojiComponent.Awake (0x2D884F0: friendButton y emoticonComponent SetActive(false)); causa de icono azul y rectangulos blancos/semitransparentes (DialogImage/EmojiScrollView) en la pagina NameBox de la intro. (2) RecoveredSeasonIntroduction.NbBox perdia draw_info.border -> Sliced sin borde (placas deformes); ahora lee border [l,b,r,t]. Verificado en captura (pagina Climb the Ranks, 5o seasonintronext). Toast friendpm: con test_namebox.json se ve el marco completo; el recorte izquierdo del reporte previo no se reprodujo (sin causa hallada). Falta particulas del NameBox.

## 11-dic GamePad (skins de notas) - obreroAI (zona MCP autorizada: solo este bloque + archivos nuevos)
- Conversor nuevo e independiente: tools\freeplay\GamePadWorker.cs (+build_gamepad_worker.ps1; NO toca StagePackWorker ni files.json). Convierte android_keyboard_note_* / android_keyboard_effect_* a gamepad.json + sprites PNG. Incluye decodificador ETC2_RGBA8 gestionado y reconstruccion de image_data desde el typetree (AssetStudio 0.16.47 lee mal Texture2D de Unity 2022.3: tamano 1 y AccessViolation nativo en ETC2A8).
- Runtime: RecoveredGamePad.cs (modelo list, seleccion del perfil, carga), RecoveredGamePadDialog.cs (GamePadListDialog, pack b3103ef2...), ApplySkin en RecoveredNoteEffects, Spawn en RecoveredPlayRoom (sprites head/line/tail, imgType). No se toco ninguna de las otras zonas MCP.
- Faltan: efecto de mantener (effect.hold) y celdas CPU con efecto transparency; clips con bindings de hijos (4 bundles) se ignoran con aviso.
- obreroAL 11-dic: VSPassDialog.ShowVipTipDialogIfNeed + MarkFirstEnter portados (RecoveredVsPassDialog; pref Pref.VSPass.VS_PASS_NOT_FIRST_ENTER_<season>, !wealth.vip && !premium; driver `vspasstip` no escribe pref, solo Dev). SHMS: app_config real trae "shms":false (LogReal606 l.158; si faltara, el original usa "true"), asi que SHStartPanel/VSWaitStartPanel NO se activan: sin cambio. Dim MaskImage de popups tienda visible en captura (BBPC_TEST_SHOPPOP=2). Home/VS/Amigos tras ocultar FriendOrEmoji: sin regresion visible. Driver con ref 444 960: clics en coords de captura; cerrar PeriodicTask X=(405,158), VS=(128,928).

## 11-dic: WS 939 gamepad_bundle_tid (aviso de skin de notas desbloqueada)
- `RecoveredGamePadUnlocked.cs` (nuevo): OnAppHint(tid) = GamePadAppearanceManager.SubscribeHintEvent b__13_0 0x2847504 (EnqueueTIDUnlocked 0x284767C + HintTag "gp_b_tids" AddIfNotContains); TryShowPopup (0x28467D0) -> dialogo del pack b3103ef2 (scene GamePadUnlockedPopupHintDialog); punto rojo en GamePadButton/Image (redDot).
- Enganches: RecoveredWebSocket case 939 (clave gamepad_bundle_tid), RecoveredShopScreen.Buy (tras PurchaseBanner), RecoveredSkinsScreen (BindRedDot), RecoveredGamePadDialog (New + ClearRedDot al usar), RecoveredHintTag (GetStrings/SetStrings).
- OJO: el original solo encola/muestra el boton si ProfileModel.user_ts es IMPAR (MatchUserTs 0x2CC090C; GamePadListButton.Start hace SetActive(MatchUserTs)). Puerta de la feature; el port aun no oculta el boton con user_ts par.
- Driver: `gpunlock [tid]` (939 sintetico, fuerza MatchUserTs, sin escribir prefs), `gppopup`. No portado: TryShowPopup desde PopoverPresenter/MainViewController/HomePageTopView.

## 2026-12-11 fallos de canciones (obreroAP)
- StagePackWorker.cs (ambas copias, exe recompilado): material con shader no estandar ya no falla, hace Skip("Material:shader:nombre"). Cambia la clave packs-v2 (reconversion total).
- Verificado lzkY/Vp8z, EZzl/lBrz, 4mbk/moDE, 6qbg/j0Ab: llegan a PlayRoom. Falta aplicar Blooming2D/SnowOnTexture en runtime. Informe: analysis/agent-reports/fallos-canciones-20261211.md

## 11-dic: shaders de stage (obreroAQ, ed510bc)
- StagePackWorker: SpriteRenderer.renderer.material (shader,floats,colors) en source.json; runtime RecoveredStageMaterial.Apply desde RecoveredDynamicRoles.Node; RecoveredRoleRenderer.material.
- Nuevo Resources/Shaders/BBPCSnowOnTexture.shader (GLSL 1:1). Blooming2D verificado. Probado en Player: lzkY y EZzl; O3VK/poLZ/lw9j/OqKW usan los mismos shaders (auditoria), sin probar. Texturas del material no exportadas (_MainTex null en ambos).
- Pendiente: result.skipped sigue marcando Material:* (informativo); otros shaders no traducidos siguen sin material (warning [BBPC.StageMaterial]).
2026-12-11 Pendientes 4-6 (obreroAS): (a) reciclaje de tap ya ignoraba duration (StageSession:119); LastEndMs ahora suma duration solo a holds. (b) Auditoria: bpm/audio/total_time/holds sin duracion/ultima nota pasan a "aviso:" y no cuentan como FAIL (el original no los valida; hold dur 0 = hold con 1 checkpoint, T5 sec.2). (c) Boxing Match (Play Matt) bQgQ/6g86 con botplay: no se ven bolas moradas persistentes (el morado es el ring); no reproducido. (d) draw/Saltar y dialogos EX: sin implementacion encontrada.

- (11-dic obreroAT) Carga: StagePackWorker.cs ahora codifica PNG de atlas en hilos (max 4) con nivel 1/adaptive; añade result.json.timing y log runtime `[BBPC.Pack] conversion`. zm8 90->39 s (worker solo), píxeles idénticos. Ver analysis/agent-reports/carga-20261208.md (sección final). Falta: ASTC decode secuencial (~10 s), vídeo/partículas sin medir.

## 11-dic obreroAU: carga de cancion
Zona MCP tocada (autorizado): RecoveredDynamicRoles.cs (RecoveredPngRaw rapido + 2 hilos, sin re-hash tras conversion, verificacion del conversor 1 vez/sesion, logs [BBPC.Load]) y RecoveredStageContent.cs (chart/audio solapados con bundle/conversion). zm8 134->100 s, RLNk 40,7->35,6, 6qbg 13,7->12,0. BBPC_LOAD=seq = comportamiento anterior. Detalle en analysis/agent-reports/carga-20261208.md. Falta: worker 61 s (CPU), readSource 5 s.
- 11-dic obreroAV: ReadSource usa RecoveredFastJson (nuevo, identico a DataContract; BBPC_JSONCHECK=1 compara, BBPC_LOAD=seq = antiguo). RecoveredPngRaw.DecodeRgba (streaming+SWAR+pool). Progreso barra: descarga 0-4 %, texturas 4-30 %. Tocados en zona MCP: RecoveredRoleAssets.cs (ReadSource), RecoveredDynamicRoles.cs (decodificador + metricas del bucle), RecoveredStageContent.cs (progreso). Falta: progreso real durante StagePackWorker (requiere linea PROGRESS en el worker, invalida cache) y decodificacion PNG aun es el cuello (cambiar a formato sin filtro en el worker).

- 11-dic (obreroAW): worker emite PROGRESS por fases; RecoveredDynamicRoles lo mapea a la barra (WorkerProgress); PNG filtro None por defecto (BBPC_PNGFILTER). Ver analysis/agent-reports/carga-20261208.md. Caché de packs invalidada una vez.

## 11-dic obreroAZ: correcciones de auditoria de carga
- RecoveredCachePrune: pack lleva `files.hash` (sello escrito en RecoveredDynamicRoles.Convert); poda borra solo si hash != files.json vigente; sin sello, recalcula clave solo si la del pack actual reproduce su nombre (si no, aborta). BBPC_PRUNE_DRYRUN=1 no marco vigentes.
- RecoveredStageContent: si chart/audio fallan, `abort` cancela descarga/conversion del bundle y se reporta ya.
- RecoveredFastJson: paridad con DCJS de Mono (medida): sin inicializadores, null en tipo valor/array numerico = error (Mono NO da 0), "2.0"/"1e2" a int OK, "1.5" error, \u truncado error. JSONCHECK IDENTICO en 3 canciones.

- (12-dic) Tanda 17: EE preview muestra el rol del usuario (RecoveredEntryEffectPreview.ShowRoleOnly; roles dinamicos con HasRolePrefab, no HasPrefab); skins sort persistido en PlayerPrefs; stickers Slider = RecoveredScrollerSlider. Ver analysis/agent-reports/reverificacion-fotos.md.
2026-12-12 Revive Bf_Death RE-verificado (UnityPy, data.unity3d/resources.assets pathID 2565): GameObject Bf_Death = RectTransform+CanvasRenderer+Image(sprite 'icon')+Animator con m_Controller=0 (sin clips ni audio). OwnRolesManager.get_DefaultReviveModel usa stageDefaultReviveModel del servidor si no esta vacio; solo si falta cae a LoadDefaultRevive(Bf_Death) = icono estatico. El port usa el default_revive del servidor (bundle android_0609_death_eliteoctoling) = comportamiento original; no hay controller/clips/audio locales que extraer. Fallback offline (icono estatico) no implementado: inalcanzable con cuenta normal.
- Loteria tematica (12-dic, obreroBE): giro/Skip/"?" ya estaban portados (8-9 dic); corregido comentario obsoleto y anadidos pasos driver themedskip/themedexplain (RecoveredTestDriver.cs). Capturas _mcp_data/shots/20261212_004001_2/4/5 (giro con SKIP, tras Skip, resultado) y 20261212_003722_5 ("?" = Instruccion). themed_lottery_x1_real.json va envuelto {request,response}: BBPC_DRYRUN_LOTTERY lo rechaza; su premio real es diamantes pid 25 sin celda (sin ruleta). Se uso lottery_10_response_body.json (destino simulado).

[2026-12-12 obreroBF] skins: MoreGfButton (GF "Obtener Mas") ahora abre Adventure (LogReal606 l.4677: click -> IconButton.GetMoreGf -> NewNavigationBarController.JumpToAdventurePage(-1,false)); antes iba a Tienda. GetMoreButton BF: sin persistent calls en el prefab ni destino en Ghidra (solo tracker click_get_more_bf), sigue en Tienda sin verificar. Tap GF (PlayIdleIfNeed + GfClick aleatorio) ya estaba portado, verificado en log. Skins CDN bf_s28_bird (bf_play_ugoku), boss_huggywuggy y bf_temp cargan animadas; no se reprodujo ningun fallo. RecoveredSkinsScreen.cs.

## Loteria tematica pid->celda (12-dic, obreroBG)
- Regla original (Ghidra LotteryPresenter.GetAnimationParam 0x292E6B8 + b__0 0x292EE24): TargetIndex = probabilities.Find(p.pid == resultado.pid).pos; LotteryRewardsShowcase.Refresh llena posArranged[pos] (el ultimo gana). Los pids 25/50/100/200 comparten pos 9 (celda de diamantes). El port ya mapeaba bien; pid 25 -> pos 9 con 10 celdas (log "[BBPC.Themed] zona=... pid=25 -> pos=9").
- Fix: celda de diamantes ahora muestra DiamondsImage+DiamondText (RouletteCell.Refresh/RewardDisplay); BBPC_DRYRUN_LOTTERY acepta el sobre {request,response}. ShowAutoUnlockedRoles/ShowChallengeUnlock: sin evidencia (ningun auto_unlock/challenge en respuestas grabadas), no portados.
[2026-12-12 obreroBH] Skins preview: RecoveredSkinPreview.Exact (geometria original CustomBfPanel: RoleDecorContainer escala 120, pos BF(-175,54)/GF(0,-10) en BfImageButton, textura = rect de BfImageButton; ResizeIfNeed si el rol supera MaxHeightReference y=1.58; ancla bottom-center inferida). Huggy: top 1.35<1.58 => sin resize, solo sale a escala real. Adventure desde 'Obtener Mas': igual que barra, carga completa a +3 s (la captura vieja fue temprana).
- Loteria tematica RoleDisplay (12-dic, obreroBI): el rol central usa RecoveredSkinPreview.Display (RecoveredSkinPreview.cs, ShowExact) + RecoveredThemedDialog.ConfigureRoleDisplay con valores del typetree MainDialog de android_VoidMatt_17e5d1f634: RT RoleDisplayRect 318x477 -> RawImage 230x345 (-1.8,-8.5), RoleDisplayCamera ortografica 2.1 pos (-0.027,0.32) (container en (0,0.1)), bg SpriteRenderer exMatt (0,-0.37) escala 1.217 orden -1, MaxHeightReference y=1.0. Ghidra LotteryCentralDisplay: solo idle cada 0.5 s (ya en el preview), sin toque. Valores fijos para ese pack (el pack.json no guarda camara/SpriteRenderer; otras zonas tematicas necesitarian extender UiPackWorker). Particulas GodEffect/RoleWorldEffect: inactivas por defecto (solo RoleGodMode/efecto S21), no portadas. Capturas _mcp_data/shots/20261212_015638_1/2.

## 12-dic obreroBK: RoleDisplay tematico desde el pack
- UiPackWorker exporta Camera (ortho, size, clearFlags, backgroundColor, cullingMask, targetTexture w/h) y SpriteRenderer en objetos de escena (item.camera / item.renderer). RecoveredThemedDialog.ConfigureRoleDisplay los lee (RoleDisplay rect, camara, RoleDecorContainer, bg) en vez de constantes. VoidMatt: pack estatico parcheado (camera/bg), identico al anterior.
- OJO: commit 687edad habia sobrescrito UiPackWorker.cs/exe con una copia vieja (sin particulas/pad.v5); restaurado por merge (0cb9b61). Zona MCP (UiPackWorker es de ambos).
- Pendiente: prueba runtime de Agoti (fixture themed_fixture.json en persistentDataPath no tomado), MaxHeightReference (MonoBehaviour) sigue fijo a 1.0, cullingMask original (Everything) no usado (capa 30).

## 12-dic TaskCenterDialog (bloqueado)
Prefab de TaskCenterDialog/TaskCenterButton no existe en catalogo 6.0.6 (aa_android) ni en data.unity3d (solo scripts, 0 instancias); PeriodicTaskDialog si existe y ya esta portado (RecoveredPeriodicTasks). Sin cambios de codigo. Detalle: analysis\agent-reports\taskcenter-20261212.md.

## 12-dic auditoria .bpm vs Ghidra
- RecoveredStageSession: ambients ts<0 filtrados (GameStageDataProvider.c:403); rol de ambient[0] no se aplica si ambient[0].ts>=actions[0].ts (c:172,238). RecoveredStageContent:198 UTF8 tolerante. DualPressure: sin consumidor en el decompilado. Detalle: analysis/agent-reports/bpm-audit-20261212.md

## 12-dic Matt RoleDisplay tematico (obreroBN)
- Original: LotteryCentralDisplay.AfterProcessRewardDisplay -> RoleDecorContainer.UpdateOriReferenceParentCenter(BF: -1.5,1.1,0; GF: 0,0.2,0) = localPosition del container antes de cargar el rol. Port: RecoveredSkinPreview.ShowExact (Display) resta ese centro a DispCam/DispBgPos; ConfigureRoleDisplay pasa cam/bg en el marco del padre. Evidencia en analysis/agent-reports/humo-20261212.md parte 4. Falta: GF/Revive no probados.

## 12-dic RemoteBossClearDialog
- Revisado vs Ghidra (BossClearButton/BossClearDialogBase): RecoveredBossFight.OpenBossClear ya cubre la ruta remota (S28BossClearDialogRemote + BossClearCellRemote). Sin cambios de codigo. Falta solo la rama local CreateBossClearDialogForSeason (sin dynamic config) y telemetria. Informe: analysis/agent-reports/bossclear-20261212.md.

## 12-dic obrero bpm ronda 2
- RecoveredStageSession.cs: skipRole generalizado (skipIdx) = rol del primer ambient con ts>=action0.ts no se aplica si ningun ambient previo tiene rol valido (Refresh c:192-231). Escaneo "primero vs ultimo" es equivalente (bucle principal continua).
- Holds duration 0: el port ya coincide con HoldBeatmapCellModel ctor (1 checkpoint en ts); sin cambios. Detalle en analysis/agent-reports/bpm-audit-20261212.md.

[12-dic] VS botones Super Boss/Summon: Ghidra confirma que dependen de rango>=min_rank (300); cuenta de prueba rank=100 => ocultos. Port ya fiel (RecoveredSeason.cs:94, RecoveredRelicUsage.Bind). Informe analysis/agent-reports/vs-botones-20261212.md. Sin cambios de codigo.

- (12-dic) Ajustes: SettingsDialog ya portado; probado con driver nuevo `opensettings`/`settoggle`; claves key_setting_{sound,bgm,vibrate}_off OK; version ahora Localization('version')+Application.version. Notification usa clave local BBPC.*. Ver analysis/agent-reports/ajustes-20261212.md

## 12-dic arranque en frio (obrero carga-frio)
Red anticipada (en paralelo a Initialize; BBPC_EARLYNET=0 la apaga) + memo de catalogo de 4 huecos (evitaba reparseo de 4,6 MB en hilo principal, 2,9-5 s congelado). Splash espera 7-15 s -> ~5 s. Logs [BBPC.Net]. Ver analysis/agent-reports/carga-frio-20261212.md. Pendiente: FileNotFound ui-v1 bg__*.png en AddZones (frio), handshake TLS 4 s.

## 2026-12-12 3v3 matchmaking (Claude Code)
- `RecoveredTeamVsMatch.cs` + pack UiPacks/7e4a1b0c...92 (S28_TEAMVS_LOADING_Remote): botones Fight First/Random/Second -> pantalla "Buscando oponente" + Cancelar. Todo dry-run (Sim/teamvs_match.json); cancelar = WS 1034 (no teamvs/quit). Falta: sala 1040, carga, partida, lineas MatchLine, relicPart. Informe: analysis/agent-reports/teamvs-match-20261212.md

## 12-dic BossFight V4 (Claude Code)
- RecoveredBossFight.cs: app_location 7 (VSBossFight; era 5), 1032 con payload real (estado+udp_info+battle_id, need_ack), pantalla de busqueda (pack b055f16c Canvas10/30) + Cancelar = WS 1034 {battle_id} + OUT 1000 (game_location 5 al buscar, 1 al cancelar); reward = POST battle/reward type 4 (no bossfight/reward), real en build normal. RoomSocket.Send(...,needAck), SendLocation; WebSocket 940 RequestAppHint tras 930 de TabBattle (-3).
- Evidencia: uploads\Logs_frida_V4\LOG_NET_udp_V4_2.txt #1160-1167 (match), #2509-2561 (cancel x2, battle_id 2), #2402-2435 (1130/1132/1131), #2478/#2486 (reward); copias en _mcp_data\server_replies\v4_bossfight_*.
- Falta: IN 1040 -> carga 1041 -> 1042 -> partida UDP -> 1130/1132/1131 -> 1180 (HUD level de 3 jugadores + LifeBar), RelicUsageDialog (Use x3/x10 -> 1032 relics), banda "Using 10 G to summon GOD", animator Matching/Loading del pack b055f16c (sin anim.json).

## 12-dic 3v3 parte 2 (Claude Code)
- RecoveredTeamVsMatch.cs: MatchLine con shader BBPCUIAdditive (UI-Add), timeout 120 s, sala simulada (Sim/teamvs_room_1040.json) -> pantalla Loading con 6 celdas + progreso + quit dry-run. Driver: `teamvs sim` / `teamvs sim noroom`.
- Falta: roles de las celdas no cargan (cuadro blanco), "Buscando oponente..." en 2 lineas, banda relic, partida real (1041/1042 reales, replays, 1131).

## BossFight partida simulada (12-dic, obrero bossfight-p2)
RecoveredBossFightBattle.cs / RecoveredBossFightRoomEnd.cs (+hooks en RecoveredBossFight.cs): BBPC_BOSS_SIM=1 (Dev) reproduce IN 1040/1042/1131/1180 del log V4_2 (Assets/StreamingAssets/Recovered606/Sim/bossfight_*.json) con Loading/HUD/RoomEnd originales (packs b055f16c/d/1a0). Todo OUT es dry-run. Falta: modo real (UDP, 1130/1132, process/report), roles en escena, animaciones. Detalle en analysis/agent-reports/bossfight-v4-20261212.md parte 2.
- (12-dic) 3v3 parte 3 (RecoveredTeamVsMatch.cs): roles de las celdas de carga visibles (SortingGroup raiz +1000 como los canvas; antes quedaban bajo Canvas10). "Buscando oponente..." envuelve solo en capturas 828:1792 (rect 828 < texto 890; a 9:16 son 1008). Informe: analysis/agent-reports/teamvs-match-20261212.md. Falta: celdas de 2/3 roles se salen del cuadro, partida no portada.
2026-12-12 BossFight p3: roles en escena (WorldBossRoles bossFight=true), RoomEnd con SceneConfig.result covers por variante (RecoveredUiConfig.ResultCover), warning shader Legacy Additive mapeado, guarda en VsLoading.LoadRoles. Falta: hit labels en partida por variante, DoMove de roles, anims de cabezas.
2026-12-12 ui_config variante en etiquetas: RecoveredUiConfig.Png(hit_i/num_i/combo/cd_i/result_i) desde UiConfig\<variante>\*.png; aplicado en RecoveredJudgementFeedback, StageOverlays (countdown), PlayRoom.ShowResult, VsResult, TrialResult. Cuenta white -> SICK/GREAT/BAD/MISS. Falta verificar RoomEnd VS/countdown en pantalla. Informe analysis\agent-reports\uiconfig-hit-20261212.md.
- (12-dic, 3v3 parte 4) Partida 3v3 simulada: RecoveredTeamVsBattle.cs / RecoveredTeamVsEnd.cs, packs UiPacks 7e4a1b0c..93 (END) y ..94 (HUD level22), Sim teamvs_1131_in/process_resource_v2_teamvs. Todo dry-run (`teamvs sim`, BBPC_TEAMVS_SIM_SKIP=<s>). Falta: ver HUD en captura, roles Couple/Triple, boton OK sin texto, modo real. Detalle en analysis/agent-reports/teamvs-match-20261212.md parte 4.

## 12-dic ui_config sprites.json
RecoveredUiConfig.Png ahora aplica pivote/ppu/border del Sprite original via StreamingAssets/Recovered606/UiConfig/<white|black>/sprites.json (UnityPy; pivote corregido por textureRectOffset en black). Verificado en pantalla variante white (golpe, combo, cuenta atras SET, resultado freeplay). Black sin ver.
- (12-dic, 3v3 parte 5) HUD visible (Prepare oculto durante la partida sim), END con fuentes BAUHS93/28 DAYS LATER + slider, un rol por celda (LoadFirstPrefabs). Roles/NameRankInfoTeam/NPC/PK en escena NO portados (TeamActingComponent). Detalle en analysis/agent-reports/teamvs-match-20261212.md (parte 5).
- (12-dic, 3v3 parte 6) RecoveredTeamVsRoles.cs: roles + NameRankInfoTeam en la partida simulada (equipo propio a la izquierda por foto, sin evidencia en Ghidra); NoDeath en TeamVS/BossFight/WorldBoss. NPC/fondo/PK pendientes (necesitan zona MCP para convertir bundles npc/bg); datos reales del IN 1040 (npcs/switches/pk_phases_v2) en analysis/agent-reports/teamvs-match-20261212.md parte 6. Sin probar en Player.

## 12-dic Summon tasks / TrialComment / God Trial (obrero summon-godtrial)
RecoveredSummonTasks.cs: "..." de GodLeaderboard -> GET battle/summon/tasks -> SummonRewardDisplayDialog (season FeaturedTaskShowcase + weekly TaskProgressBar con TaskMileStone; POST summon/reward solo dry-run). Packs locales 5b7c3e9a... (MileStoneBossAssault) y 6c1d8e2f... (TrialCommentCellView) extraidos con UiPackWorker (ORIGEN.txt).
RecoveredTrialComment.cs (GET trial/comment, via RatingButton de SongInfo; clic NO verificado en captura). Boton "God Trial x/10 + Close in" en el dialogo de reliquias; SongInfo: rank halo, Possible Rewards sumado, God Gift. GodLeaderboard: Power/WaitingForSummon/My segun Ghidra.
Falta: lista Trial invertida (X arriba, I abajo, "Finish Trial I to Unlock"), rank halo en celdas, iconos de recompensa con cantidad en el dialogo de reliquias, paginacion comentarios, NoDeath en TrialBattle (sin verificar).

## 12-dic Trial/GodTrial (obrero)
Lista Trial invertida (X arriba) con header/halo/CurrentMark; reliquias con premios inline xN (TrialRewardSmall); TrialCommentDialog con paginacion cursor_id + LoadingCellView/NoMoreCellView (packs 6c1d..62/63) + Author solo creador; Next Reward = NameBoxComponent del prefab; Trial NoDeath=true (Ghidra). Detalle: analysis/agent-reports/summon-godtrial-20261212.md. Falta: celda loading/noMore sin ver, POST sticker, NoDeath sin probar en partida.
- (12-dic, obrero 3v3 parte 7, zona MCP autorizada) RecoveredDynamicRoles.PrepareRole: nuevos type "NPC" (lv1/lv2/lv3/vehicle_motion) y "PREFAB:a,b" (raiz(es) arbitraria(s)); RecoveredRolePresentation.SwitchBackground(md5,prefab) instancia un fondo de otro bundle ya preparado. StagePackWorker.cs NO tocado. Usado por TvRoles (NPC 3v3 y switches de fondo). Falta: combos de rivales para NPC enemigo, PK. Informe: analysis/agent-reports/teamvs-match-20261212.md parte 7.

## 12-dic Clan (obrero clan)
- Nuevo: Edit Clan Notice (RecoveredGuildNotice.cs, pack e5a8b3d0... = heavydialog8 raiz GuildChangeDescriptionDialog; POST guild/profile edit_type 1 dry-run; TIPS al cerrar con cambios) y Clan Call (RecoveredClanCall.cs, pack d4f7a2c9... = guilddialog raiz GuildGameInvitationDialog; lista de miembros de guild/detail + Invite WS 950 dry-run).
- godslaying/quit: RecoveredGuildRooms.GuildGodSlayingQuit, dry-run (BBPC_GODSLAYING_REAL=1 en Dev), politica en RecoveredNetPolicy. Corregido edit_type de eligibility 1 -> 2 (GuildHelper.PostEligibility, Ghidra).
- Falta: sala GodSlaying (GOD vs YOU, escena no convertida), "+" de Clan Call sin llamador (salas de clan reales no portadas), TIPS al cerrar notice sin verificar en captura.

## 3v3 parte 8 (12-dic)
- Fondo rojo bg_s28_island = arte original (atlas pack eef650e2: cielo rojo, mar morado); flechas/SHIT = notas y juicio del HUD; cabezas = icono Number de las placas; Lag blanco = rol original. Popup EX Void Matt = cola de Home (RecoveredPopupQueue): ahora espera a que cierre TeamVs Prepare/Match/Battle (RecoveredBannerDialog.cs). Falta captura de bg_s28_dogma_2 (ts 152918) y PK. Informe: analysis/agent-reports/teamvs-match-20261212.md

## 12-dic Clan parte 2 (obrero clan-p2)
- Sala GodSlaying de clan = escena BossFightPrepare (RecoveredBossFight.OpenGuildGodSlaying, dry-run con respuesta grabada v4_godslaying_create.json); salida con GuildGodSlayingQuit.
- "+" de la sala BossFight de clan abre Clan Call. Super Boss de clan / 3v3: salas sin cablear.
- RecoveredTipsDialog: estira el Canvas authored (antes el TIPS bajo otros dialogos no se veia). Super Boss abierto en Create Game: RecoveredFriendsDialog.GuildWorldBossOpen (GuildWorldBossButtonStateSelector).
- Detalle: analysis/agent-reports/clan-20261212.md (Parte 2).

## 3v3 parte 9 (12-dic)
- "SHIT" = hit_3 de ui_config white (Miss), no bug; botplay se aplica a la proxima partida (ponerlo justo tras el click). PK 3v3: RecoveredPkSliders.AttachTeam + SetTeamHits (TvHud.PkRoot, TvRoom.pk_phases_v2, pack 94 + anim.json por level_anim.py). Falta: TeamVSPKAnimationController/Legacy/Race, red de puntos PK, maximos exactos, playType 2. bg_s28_dogma_2 verificado a +155 s. Informe: analysis/agent-reports/teamvs-match-20261212.md

## 2026-12-12 Tienda Legacy (obrero shop-legacy)
- Probabilidad de Legacy/Premium: el boton "Probability" del AllBFDisplay abre PrizePoolDetailsDialog (lightdialog28, pack f9945c71...) y no ExplainDialog: nuevo `RecoveredPrizePool.cs` (filas PoolGlPanel, display_probability, titulo+cover de la fila); cableado en RecoveredShopScreen (legacyDialog.OnProbability). Themed lottery sigue con ExplainDialog (Ghidra: ThemedLotteryPresenter tambien usa PrizePoolDetailsDialog; sin foto, sin tocar).
- Premium: boton "10Button VIP" (ptype 6, diario gratis) en NotFinished y Finished (VIPDrawButton 0x28FC410): caption draw_xtimes, "Free" si canDraw, cuenta atras en Time, Fake -> toast shop_draw_after. last_ts=-1 => Free (log+foto; el Ghidra literal daria false). POST real solo al pulsar.
- RecoveredUiPacks.ConvertBundle: stage/bundle por PID y no pisa un pack ya publicado (hipotesis de FileNotFound en arranque en frio = dos BB_PC.exe convirtiendo a la vez; en frio con un solo proceso no reproduce).
- Muestra: _mcp_data/server_replies/v4_shop_vs_legacy_zones.json. Sin endpoints nuevos para Legacy.

## 3v3 parte 10 (12-dic)
- PK 3v3: maximos del slider por CellType (RecoveredPkSliders.Build, team), checkpoints de hold FAKEU (RecoveredTeamVsBattle.LoadRecords; sim JSON con ts/key/ts_hit_end), Concurrent scale playType 2 = (-1,1,1) (desensamblado de PkSliders.Init). SIN compilar/probar (lock ocupado). No portado: TeamVSPKAnimationController, IconInfo.xFlip. Detalle: analysis/agent-reports/teamvs-match-20261212.md (Parte 10).

## 3v3 parte 10 probada (12-dic, Claude Code)
- PK 3v3 max por lado (282/282, 240/240), FAKEU hold checkpoints y marcador en vivo verificados en Player con teamvs sim; botplay on debe ir ANTES del click Random. Resultado Lose = 1131 grabado. Informe: analysis/agent-reports/teamvs-match-20261212.md (parte 10). Falta animacion PK (NPC) y xFlip de iconos.

- (12-dic) Themed lottery: boton ? (ExplainButton) ahora abre RecoveredPrizePool (PrizePoolDetailsDialog) con zone.probabilities, como ThemedLotteryPresenter._Start_b__8_0. Archivo: RecoveredThemedDialog.cs. Texto explicativo inferior = expTextObj del prefab, visible al scroll.

## 12-dic NPC/PK 3v3 (obrero opus-npc-pk)
- `RecoveredPkSliders` (team): win_animation sobre los 3 roles perdedores (TeamActors <- `TvRoles.Actors`) + IntenseChasing en AttachTeam; `TvRoles.Update` sube NPC por suma de combos del lado (`TvBattle.ComboSum`). Sin tocar StagePackWorker/DynamicRoles/RoleAssets. Informe: analysis/agent-reports/teamvs-match-20261212.md parte 11. Falta: TeamRacePresenter, tween de nivel NPC, vehicle_motion (solo S14/S15 entry).

## BossFight parte 4 (12-dic, claude-code obrero bossfight4)
anim.json en packs UiPacks b055f16c (level14) y b055f1a0 (level16) via wb-draft/level_anim_multiroot.py; AttachAnims/ApplyRootClip en RecoveredBossFight.cs; YOU sobre rol (PlaceYou); DoMove por puntuacion en RecoveredWorldBossRoles.cs. Probar: BBPC_BOSS_SIM=1 BBPC_SIM_DIR=_mcp_data\server_replies. Falta verificacion visual de busqueda/carga/RoomEnd. Ver analysis/agent-reports/bossfight-v4-20261212.md parte 4.
- (12-dic, 3v3 parte 12) TeamRace en TvRoles (swap de lado +-2,9 por liderazgo/PK, S22), combo_events reales en Sim\process_resource_v2_teamvs.json; winner branch/vehicle_motion verificados no-op en S28; DefaultTransformation NPC sin portar (material de escena). Detalle: analysis/agent-reports/teamvs-match-20261212.md parte 12.
- (12-dic, 3v3 parte 13) RecoveredTeamVsRoles.cs: InitPosition rama IsSeason22 (0,58; Second y -1,35; Third (0,95;0,3)); Boss izq / BF der por defecto (CurrentSelfFaction solo fija isRight); el propio cambia de lado solo por SwitchPosition (CheckLead). ShowLeading portado; RacePk desbloquea (FinishPkRace) y se llama antes del kill effect. Falta: SetSpeedUpActive/SetDecorMirror (decor), cameras ortho 6,5 de TeamRacePresenter.Init.

## BossFight parte 5 (12-dic)
- BBPC_BOSS_SIM=1 ya no necesita BBPC_SIM_DIR (Recovered606\Sim incluye create y coleccion). Driver: waitlog (regex en el log del juego). BBPC_BOSS_SIM_MATCH=<s> alarga la busqueda.
- Fix: pantalla Loading de BossFight colgaba de la pagina Versus (oculta en PlayRoom); ahora de fe.transform. Informe: analysis\agent-reports\bossfight-v4-20261212.md (parte 5).

## 3v3 parte 14 (12-dic, obrero 3v3)
- TvRoles (RecoveredTeamVsRoles.cs): camara de roles a ortho 6,5 en S28 (TeamRacePresenter.cameras = Main+UICamera, typetree level22); PlayEntryEffects (entrada con silueta/efecto, ShowAllPlayerEntryEffect) llamado desde RecoveredTeamVsBattle.RunMatch.
- TvHud: botones ojo (MuteButton) y emoji (EmojiButton) visibles, sin accion. Falta: emojis por red, mute rivales, SubModule de particulas del rank efecto, offset start_ts real.
- Informe: analysis/agent-reports/teamvs-match-20261212.md (parte 14).

## 2026-12-12 SubModule (sub-emitters) en efectos de entrada/rango
- EntryEffects/*/ee.json (APK, rellenados con ee_fill_particles.py) no traian psId/emitterId: parcheados con script one-off (UnityPy, ruta GameObject -> pid de resources.assets); nodos con particleSystem ahora llevan psId y subEmitters[].emitterId.
- RecoveredEntryEffectPlayer.BuildNode: subExternal=true al aplicar y llama RecoveredStageParticles.LinkSubEmitters (ahora internal) -> AddSubEmitter (type/properties/probabilidad), igual que en stages.
- Falta: EntryEffectWorker.cs (bundles descargados) aun no exporta psId/emitterId (StageParticleWorker/UiPackWorker si); ee_fill_particles.py sin actualizar (si se regenera ee.json, repetir el parche).

## 2026-12-12 BossFight parte 6 (Claude Code)
- RecoveredBossFightBattle: curva OUT 1041, BossIcon fit 520, sin YOU/artist en carga; RoomEnd: WinParticles; RecoveredRelicUsage.BindBossFight + pack nuevo UiPacks\b055f1b0... (ForBossfight, UiPackWorker raiz unica; el pack d652b8af no lo traia).
- Falta: RelicPart (banda "Using N G"), ShowSummonReward, YOU count==2 sin captura, particulas win con cuadrados blancos. Informe: analysis\agent-reports\bossfight-v4-20261212.md parte 6.

## 12-dic EntryEffectWorker psId/emitterId (obrero-ee)
EntryEffectWorker.cs exporta psId y subEmitters[].emitterId (como StageParticleWorker); ee_fill_particles.py igual. Driver: `eeplay <legend|beatgod|md5=..>`. legend verificado con sub-emisor en pantalla; falta un efecto descargado con particulas.

## 12-dic emoji/mute en partida (Claude Code)
- `RecoveredBattleEmoji.cs`: EmojiButton (selector + WS 3020 dry-run + eco local) y MuteButton (EmojiObjHelper.mute, sprite yincang) para 3v3 (`RecoveredTeamVsBattle.AttachEmoji`) y BossFight (`RecoveredBossFightBattle`, sin probar). Burbuja = ShowEmoticonComponent del pack 387e8c76 colgada de `InfoOf(auid)` (TvRoles/WorldBossRoles).
- Falta: WS de partida real (BattleWebSocket) para recibir emojis ajenos; ShowEmoticonComponent en mundo sobre el rol (RoleDecorContainer). Informe: analysis\agent-reports\emoji-partida-20261212.md.

- (12-dic obrero-prompt) /common/prompt portado: RecoveredPromptDialog.cs, pack UI 0cda37e7 con escena PromptDialog. Cuadro blanco BossFight = particulas xing/fushi en modo Sprites sin sprite (falta worker+runtime), ver analysis/agent-reports/prompt-y-cuadro-20261212.md

## 12-dic: particulas UVModule Sprites (obrero)
- StageParticleWorker exporta por sprite tex/texRect/pivot/ppu (UVModule.sprites); RecoveredStageParticles.ApplySprites crea Sprite + AddSprite y pasa el atlas por MaterialPropertyBlock si el material no trae _MainTex. NeedsReexport regenera packs sin texRect.
- Visto en Glitched Finn (xing/fushi) sin cuadrados blancos. Falta: UiPack/EntryEffect si algun dia usan mode 1; sprites rotados del atlas. Informe: analysis\agent-reports\particles-sprites-20261212.md

## 13-dic: bundles UI de app_config/dynamic (obrero)
- Los ~51 bundles `beatmusic/ui/android_*` de los logs V4 NO son descargas: son entradas de la respuesta /app_config/dynamic (linea 61 V4, 53 V4_2). Casi todos ya los usa el port por config (season_hotfix_bundle, collection_info.remote_prefab, season_guides, holiday_activity).
- Nuevo: fondo VS de evento (holiday_background_replacement[activity_id].background_prefab_pack, `<X>_VSBG`): RecoveredHolidayVsBackground.cs + UiPackWorker raiz `bg:<name>` (tools\uipack, fuera de git). Probado con BBPC_SIM_HOLIDAY=blackfriday_2026 (no hay evento vigente hoy).
- Falta: background_pack (sprites BOSSFIGHT_*/VS_PANEL_BG/TEAMVS_BANNER, HolidaySpriteReplacer) y playroom_config (PlayRoomConfig coin sprites/audio; el port no tiene monedas VS). Informe: analysis\agent-reports\ui-bundles-v4-20261213.md

## 13-dic background_pack de evento (Claude Code)
- RecoveredHolidaySprites.cs + RecoveredBossFight.HolidaySpritesRoutine: sustituye BgImage/Stage/NameImage/BgLightImage de BossFightPrepare por los 4 sprites bossfight_* del background_pack del evento. UiPackWorker acepta raiz `sprites:all`. Prueba: BBPC_SIM_HOLIDAY=blackfriday_2026 BBPC_BOSS_SIM=1.
- Monedas VS (Race Coin/PlayRoomConfig *26Config) NO portadas: dependen de VSRaceCoinModel en el config del stage (StagePackWorker, zona MCP). Detalle en analysis\agent-reports\ui-bundles-v4-20261213.md.
- Los logs de bbpc_cli test estan en %TEMP%\bbpc_mcp\Player.log (no en LocalLow).

## 13-dic Race Coin de VS (obrero)
- race_coin NO esta en bundles de stage: viene en game_config.race_coin del JSON del servidor (GameConfigure [JsonProperty("race_coin")]; muestra real en Sim\ws_1040_in_worldboss.json, stage 425V/JdaY, 69 note_config). StagePackWorker/zona MCP NO tocados.
- SongCatalog.SongGameConfig.race_coin; RecoveredRaceCoin.cs (monedas sobre notas con (ts,key) exacto, sprite coin/coin-h del PlayRoomConfig, contador CoinUI, SE); UiPackWorker raiz "config:all" (Sprites + AudioClip->wav, copia fmod.dll). Hook: RoomBattle.AttachSession + RecoveredPlayRoom.NoteSpawned.
- Falta: Coin Frenzy/Fever (bpm aparte + CoinFrenzyPresenter), moneda del rival, VSScoreChange/sync, TeamVS/Boss, fallback sin playroom_config. Test: BBPC_SIM_HOLIDAY=blackfriday_2026 + pasos `vs1040 ws_1040_in_vs_racecoin_diag.json; wait 60; vs1042`.

- (13-dic) Race Coin parte 2: RecoveredRaceCoin.cs (fever .bpm cargado + FeverGate, moneda rival, fallback Resources Texture/<id>), RecoveredRoomBattle.cs (fever_hit/fever_start_ts). Ronda CoinFrenzy no portada: exige season_id==16 (hoy 28). Falta: HitCell.coinLight, captura nitida de moneda. Ver analysis/agent-reports/racecoin-20261213.md
- Race Coin parte 3: fallback christmas_2023/winter_2023 PNG en StreamingAssets/Recovered606/RaceCoin (RecoveredRaceCoin.ResSprite); probado con BBPC_SIM_HOLIDAY=christmas_2023 + waitlog 'sprite de moneda'. Ver analysis/agent-reports/racecoin-20261213.md parte 3.

- (13-dic, Claude Code) HolidaySprites: VS_PANEL_BG aplicado en RecoveredHolidayVsBackground (sin prefab de fondo; probado halloweenreturn_2026); TEAMVS_BANNER en RecoveredTeamVsPrepare.HolidayBanner (sin pack con el sprite, no verificado). Race Coin: ultimo fallback coinLight/coinLight_dark (huobi01/02 de resources.assets MB 5874/5873) en StreamingAssets/Recovered606/RaceCoin. Ver analysis/agent-reports/ui-bundles-v4-20261213.md tanda 3.

## 13-dic Sala privada (Claude Code, zona MCP autorizada 10-dic)
- RecoveredRolePresentation: nuevo ReplaceActor(slot, go) + InstallActor (extraido de ChangeActor, sin cambio de comportamiento).
- RecoveredRoomBattle: durante la carga PrepareRole(...,"BF") del primer battle_bfs de ambos jugadores del 1040; en AttachSession InstantiateRole(md5,"bf_play") sustituye BF_selfmade/BOSS_selfmade (VSRoleAssets.PlayerAsset/RivalAsset). Sin verificar en pantalla; reacciones (left/down...) del skin solo si su bf_play tiene esos estados.
- Tambien: IN 1221 GameInvalidEnd, phase_score/pk_results (ver analysis/agent-reports/sala-privada-20261213.md).
- 13-dic BossFight parte 2: compilado/probado; ver analysis/agent-reports/bossfight-bugs-20261213.md (rank path, Awaits, RewardParent, season_id teamvs).

- 14-dic NYOOOM: StagePackWorker.cs ahora resuelve AnimatorOverrideController (base + override de clips, id de controller = id del override). Driver: paso playjob FILE. Solo gEG6/mJAW afectaba (packs cacheados + audits). Falta ver NYOOOM en pantalla (bg posterior).

- 14 dic: RecoveredVsResult.Rewards/extra_rewards 1v1 (zona libre; sin tocar archivos MCP). Falta DiamondRewardBar.

## 15-dic VS resultado 1v1 (obrero)
VsResult: DiamondRewardBar + vista 9 EventActivePoint + orden original de Canvas/roles (+110, nested canvases reaplicados por nombre). Tocado en zona MCP: solo RecoveredRaceCoin.LightSprite (accesor). No se toco StagePackWorker/RoleAssets/DynamicRoles/ChangeBackground. Falta: reclamo multiplicador. Detalle: analysis/agent-reports/relics-1v1-20261214.md Parte 3.

## 15-dic stage-effects
Auditoria: ningun stage usa ColorActivator/BlackAndWhite/ScreenEffect/Erosion/NPC* (0 "MonoBehaviour requires" en overnight.jsonl). Sin cambios en conversor. Falta: ver los 287 cancelados. Informe: analysis/agent-reports/stage-effects-20261215.md

- 15-dic: re-chequeo fallos de conversion: sin cambios de codigo; ver analysis/agent-reports/fallos-conversion-20261215.md

## 15-dic re-auditoria dirigida (Claude Code)
- 62 filas `load:` del overnight.jsonl re-corridas con `audit ... idx=... out=reaudit3` (timeout 240): 62/62 PASS, sin tocar StagePackWorker.cs. Cold max 119 s (Aoq/ejE), 95 s (zm8/RYR).
- Tiempo cold: sprites 71 s de 78 s de conversion (atlasDecode 41 s). Candidato a optimizar. Falta: runtime ParticleSystem (visual), verificacion visual de las demas.

- 15-dic Boss Assault: RecoveredBossAssault.cs (BossAssaultDialog: bosses rotando, reset_in, Invade/Info/Exit; sin tareas = SeasonReward/WeeklyReward ocultos). Pack b5b1c3b9 = bundle Android bossassaultdialog (UiPacks). Click Invade = dry-run (con >=2 jugadores en sala: alert cannot_assault_with_other_players). Paso driver `bossassault` (BBPC_BOSS_SIM=1). Falta: celda de jefe (corregida con typetree), tareas win/round (sin JSON real), AssaultTips/BossFightAssaultEndPresenter/partida. Informe: analysis/agent-reports/boss-assault-20261215.md
- 15-dic Oh God No: particulas LiZi (bg2) funcionan en runtime (probe n=29 visible=True, brasas pequenas en captura). Sin cambios de codigo; ver analysis/agent-reports/particulas-ohgodno-20261215.md

## 15-dic-2026 optim conversion
StagePackWorker.cs: solo instrumentacion timing (sprites_atlasEncodeCpu). Worker CPU-bound (decode 10 s + encode 26 s CPU en 2 nucleos); PNG propio y paralelizar decode descartados. Informe: analysis/agent-reports/optim-conversion-20261215.md

## Verif nucleo 15-dic
KeyState FSM visual; GameRound* sin llamadores; constantes de juicio/blood verificadas contra Ghidra, sin cambios. Ver analysis/agent-reports/verif-nucleo-20261215.md

## WS parte 2 15-dic
803 GuildInvitationMessageDialog portado (RecoveredGuildInviteMsg.cs, partial de RecoveredFriendsDialog; evento RecoveredWebSocket.GuildInviteReceived). Summon 975/979/981 en RecoveredSummonFlow.cs (PING UDP + OUT 920 dry-run). 1111 corregido (WSClose; dialogo solo en partida) y CommonErrorText (RecoveredWsNotices). Falta: BeingSummonedPresenter/partida de dios, DecideFateDialog (1133) sin prefab. Ver analysis/agent-reports/ws-mensajes-20261215.md Parte 2.

- (15-dic, verif Trial/WB) RecoveredTrialEvaluate.cs: EvaluationButtons real (toggle, sprites zan01/zan02/cai01/cai02 del typetree, Done/CommentPart por voto). Falta: rol del maker en escena del Trial (free_moves/god_effects/emoticon_send del process), selector de stickers. Ver analysis/agent-reports/verif-trial-wb-20261215.md

## Trial maker (15-dic-2026)
RecoveredTrialBattle: PrepareRole de record_info.battle_bfs, ApplyBoss (bf_play + ReplaceActor slot 1), Replay de free_moves/god_effects type2. RecoveredRolePresentation: BossManual + PlayBossKey (boss no responde a Judged en Trial). Falta: god kill type 1, stickers. Ver analysis/agent-reports/trial-maker-20261215.md

## 15-dic Addressables (agente)
- RecoveredAddressables.cs + Tools/uipack/aa_index.py + StreamingAssets/Recovered606/Addressables/index.json: clave Addressable -> bundle del APK (local, sin CDN) -> UiPackWorker -> ui-v1. RecoveredUiPacks: ConvertLocal/RunWorker/Forget. Falta: BattleBFTeamEditDialog crashea UiPackWorker; migrar call-sites a Ensure. Informe analysis/agent-reports/addressables-20261215.md

## 16-dic godkill/BeingSummoned
EntryEffectWorker: fallback huge_kill_configs.smallEvenConfig; RecoveredTrialBattle.GodKill; RecoveredBeingSummoned (pack 7a1e0c1e, level29). Falta: captura del kill, RoleGodMode (fly/particulas), particulas de BeingSummoned.

## 16-dic Trial kill divino (Claude Code, zona MCP autorizada)
EntryEffectWorker.exe (tools\freeplay\EntryEffectWorker.cs, build_entry_effect_worker.ps1) recompilado con huge_kill_configs.smallEvenConfig; verificado en pantalla con driver trialsim (secuencia con `waitstate Prepared` antes de trialstart). Falta: escala local del killer, GodFly/particulas del RoleGodMode, IsGod real. Informe: analysis\agent-reports\godkill-summoned-20261215.md

## 16-dic UiPackWorker crash (zona MCP autorizada)
Causa: Texture2DDecoderNative.DecodeETC2A8 en PartTexture con ETC2_RGBA8 de image_data truncado (m_StreamData no parseado por AssetStudio). Fix en tools\uipack\UiPackWorker.cs (StreamEtc2: lee .resS por m_StreamData + EtcDec gestionado). 59/59 bundles Addressables convierten; otros packs solo ganan ptextures. Informe: analysis/agent-reports/uipackworker-crash-20261216.md. Falta: mirar particulas en pantalla.
## 16-dic UiPackWorker crash 0xC0000005 (zona MCP autorizada): causa DecodeETC2A8 nativo en PartTexture con ETC2_RGBA8 truncada (m_StreamData no parseado). Fix tools/uipack/UiPackWorker.cs StreamEtc2 (.resS + EtcDec). 59/59 bundles convierten. Informe analysis/agent-reports/uipackworker-crash-20261216.md

## 16-dic UI particulas (Claude Code)
- UiPackWorker (fix ETC2 .resS) + marca `ptex.v1` (RecoveredUiPacks.Ensure regenera una vez packs persistentes con particles.json sin marca; el worker la escribe). Packs StreamingAssets con particulas reconvertidos (12): 33fc,3951,6bc3,7ecb,82d7,8cc8,a330,b0e2,c7a1,d652,e8e9 + 7a1e (BeingSummoned, via tools/uipack/level_particles.py level29 = particles.json+ptextures desde data.unity3d con UnityPy).
- reconvert_all.py ahora salta packs sin 'scenes'. ~25 packs FAIL en reconvert (no dialog/toast bundle): no tocados.
- Falta: shader "UI/Default"/'?' sin mapear en StageParticle (aviso); malla builtin 532 de Summon omitida.
- 16-dic: packs level (5f0c,7c1d,9a4f,7a1e0c37,7a1e0c3c) con particles.json/ptextures (level_particles.py); RecoveredStageParticles acepta malla ext 532 (ETFX_AuraVerticalCentered). Falta b055f18a (mezcla level18+sharedassets).
2026-12-16 Result freeplay: quitada cover ui_config del ResultHead (original no la usa ahi, duplicaba grafiti) y oculto WindowsLocalSummary; RecoveredPlayRoom.ShowResult. Falta: artista largo se envuelve (bestFit original).
2026-12-18 Holiday boss clear: RecoveredBossFight.HolidayCollectionRoutine + Sim/role_collection_halloween2026_LogReal606.json + driver holclick. SIN compilar (licencia Unity ausente). Falta: verificar escena de celda en pack Halloween26BossClearDialog.
- 18-dic: Trial muestra emoticon_send_actions del maker (RecoveredTrialBattle.Replay + RecoveredBattleEmoji.AttachReceiver); pack b055f18a con particles.json (nodos 'Escena/goN', RecoveredStageParticles.Attach sceneName). SIN COMPILAR/PROBAR. 4ea5 sin particulas (falta bundle).
- 18-dic S29: TeamVS por temporada (RecoveredTeamVsSeason.cs; packs locales 7e4a...95/96/97 desde android_S29_config_teamvs con UiPackWorker; config_bg via UnityPy 29_TEAMVS). Sims *_s29.json. season_theme=6 (Legacy II) sin datos legacy en GET. Falta: Legacy, Attract, XX day Christmas Eve. Informe: analysis/agent-reports/season29-20261218.md

## S29 parte 3 (19-dic)
- AttractDialog portado: `RecoveredAttractDialog.cs` (ShouldShow = StartTs<ahora && season_guides[season] && csid!=season; prioridad 0 en RecoveredPopupQueue; env BBPC_TEST_ATTRACT=1 fuerza). Pack del dialogo `UiPacks/a77ac7d1...` (AttractDialog del bundle lightdialog27, UiPackWorker con md5 propio). Override S29_ATTRACT: bundle attract convertido con raices `S29_ATTRACT av:all`.
- UiPackWorker.cs (tools/uipack) nueva raiz `av:all`: VideoClip -> videos/*.mp4, AudioClip -> audio/*.wav (sin escena). Compilar con build_ui_worker.ps1.
- SeasonPanel: HolidayEntryButton del prefab S29 usa hijo `Time` (no OpenTimeText) como openTimeText; ya muestra "Close in N Day(s)".
- Intro: el script del contenedor de namebox es `IntroductionPageBFNameboxContainerS<n>` (S9 en S29); se detecta por prefijo.
- Pendiente: texturas ETC2 crunched (formato 65) de particulas S29 teamvs (grab2/sparkle/lightning) no decodifican en AssetStudio (UnityPy si): decorativas en la pantalla de carga 3v3.

## 22-dic Legacy S29 / VS 1v1 real
- RecoveredLegacyRules.cs (reglas 6.1), RecoveredLegacyRecorder.cs (graba WS/HTTP de partida si theme==6), RecoveredVsMatch.cs (match/v2 legible, type 0), PrepareRecord en RecoveredRoomBattle.cs, Settle/SelfHit en RecoveredPkSliders.cs.
- DTO leidos con SongCatalog.Read: nunca [Serializable] (exige todos los campos). Queda RecoveredBossAssault.cs:19-23.
- Falta: LegacyResolutionConfig/NPCAsset S29 reales; sin ellos no hay presentacion Legacy.

## 22-dic VS 1v1 (parte 2)
- Roles VS en RecoveredRolePresentation.BeginVsRoles/SetVsRole; fondos en RecoveredVsTour; etiquetas en RecoveredVsHud.LateUpdate.
- Driver: `vssim` = 1210 grabado S29; `vsmatch simws s29` + tools/legacy/match_ws_sim.py; `vsrivalleft`; env BBPC_FORCE_THEME=2 para ver S28.
- Packs viejos con SortingGroup sin orden quedan a 0 (RecoveredUiBuilder:93): fijar el orden o regenerar el pack.

## 22-dic: HitTips y caja del PK
- `RecoveredHitTips.cs` (TipsMask + CountDownImage de sala) y `RecoveredPkTossing.cs` (PkDisplayConfig: FinishPk la saca, DismissTossing la resuelve). Enganches en RecoveredPkSliders.
- `EntryEffectWorker` modo `pkbar` exporta `PkConfig` a `pk-bars/<md5>-v2/display/`. Arreglado `curveCount` (2022.3 suma `discreteCurveCount`); revisar si `StagePackWorker` pierde curvas constantes por lo mismo.
- Prueba del motor (solo Dev): `BBPC_PK_TOSS_TEST=1` usa la moneda de S25. Falta un `pk_bar` de S29. Informe: `analysis/agent-reports/hittips-caja-pk-20261222.md`.

## 23-dic: evento de temporada (Navidad)
- `RecoveredHolidayEvent.cs` elige paginas por `activity.type` (1 ruleta+tareas, 2 intercambio+tareas+check-in, 3 ruleta+tareas+check-in). Driver: `holidayopen`, `holidaysim [halloween|xmas] [saldo]`, `holidaypopup`; max 60 pasos por script.
- `UiPackWorker`: curvas constantes con curvas discretas, `renderer.material` de fondos (marca `srmat.v1`, regenera los `bg:` viejos) y `FillMeshSeams`.
- `RecoveredErrorDialog.Show`: BaseDialog anidado salia con escala 0 (invisible).
- Falta: respuestas reales de los POST, tipo 3 en el Player y el icono de copo en `RecoveredRaceCoin.LoadConfig`. Informe: `analysis/agent-reports/evento-navidad-20261222.md`.

## 23-dic: Legacy II (S29) en VS 1v1
- `RecoveredLegacyPresentation.cs` (tema 6), enganchado en `RecoveredPkSliders`; `EntryEffectWorker` modos `legacy` y `roleeffect`. Simulaciones: `vsmatch sim s29pka|s29pkb|s29pkc` (`tools/legacy/make_legacy_sim.py`).
- `RecoveredRolePresentation.Sample` renderiza el stage ahi mismo: lo que toque el rol en ese fotograma va en `BeforeRender`, no en un LateUpdate.
- Con la temporada viva en tema 6, las simulaciones de S28 no muestran su efecto de muerte: usar `BBPC_FORCE_THEME=2`. `waitsong` va en milisegundos.

## 23-dic HUD y resultado de VS 1v1
- RecoveredVsEmoji.cs (ojo, moneda, panel, burbujas, repeticion y grabacion de emoticonos) y RecoveredVsSocial.cs (favorito, amigo, me gusta y emoticono en el resultado).
- WS 3020 (emoticono) y 958 (me gusta). RecoveredToast: el prefab traia (0,280) y se sumaba a los 220 del contenedor; ahora Fill().
- RecoveredVsMatching.StartFakeRival (barra del rival) y pagina rota sobre el escenario en RecoveredRoomBattle.
- Falta: probar contra el servidor real. Detalle y variables BBPC_SIM_* en analysis/agent-reports/vs-hud-resultado-20261223.md.

## 23-dic-2026: Legacy II en 3v3 y boss del Trial (df7ca28, 0cfed2d, f7a4ea5)
- 3v3: `RecoveredLegacyPresentation` admite un puesto por jugador (`SetTeam`/`LaunchTeam`); cada ganador ataca al rival de su misma Position y el fondo es común. Driver: `teamvs sim29pk` (simulación, `tools/legacy/make_legacy_sim.py`).
- Trial: el boss usa los contenedores de VS (`BeginVsRoles(true)` + `SetVsRole`); `ReplaceActor` eliminado. Queda en su lado tras los cambios de rol.
- Falta: bundles y 1210 reales de 3v3, sonidos, NPC/Defense, CheckPosition y el cambio del BF propio en Trial (TrySwitchRole 0x2ACE188). Ver analysis/agent-reports/legacy-3v3-20261223.md.

## 23-dic-2026: BF propio del Trial y puestos del 3v3 (4107f29, b9a29b6)
- Trial: `RecoveredTrialBattle` pone el rol propio (`battle_bfs` del perfil o el equipado) y lo cambia con las notas SwitchBF propias. `BeginVsRoles` ya no tiene `keepBf`. Driver: `trialown N` (SIMULA el equipo propio con los roles del maker del nivel N); Remembrance es el nivel 6 y trae notas SwitchBF. `waitsong` va en ms.
- 3v3: `TvRoles.RefreshScore`/`MoveToRank` (CheckPosition), placa del segundo puesto debajo (`FixPlate`/`SetOpposite`) y cruce de la carrera por desplazamiento + volteo del sprite. La carrera se prueba con `BBPC_FORCE_THEME=2` y `teamvs sim`.
- Falta: emoticono por puesto en 3v3, decoraciones por rol en Trial, confirmar el desempate a puntos iguales. Ver analysis/agent-reports/legacy-3v3-20261223.md.

## 23-dic - Menús frente a 6.1
- `RecoveredNoHdr`: el original tiene useHDR=false en los tres niveles; se apaga en todas las cámaras (menús y partida). Sin probar en una canción.
- Conversor UI: emite `spriteScaler` (RectTransformSpriteScaler) y la marca `scaler.v1`; `RecoveredSpriteScaler` coloca los SpriteRenderer dentro de un RectTransform. Los packs locales 7e4a…93/97 y b055… no se han reconvertido.
- Tienda: `SizeLotteryAreas` (alto = ancho del canvas / 824) y Canvas de "Get" en orden 10, aplicados con la tienda visible.
- Falta: Summon, sala de Boss Fight, editor de decoraciones de Team. Informe: `analysis/agent-reports/menus-vs-6.1-20261223.md`.

## 23-dic pendientes de partida (informe analysis/agent-reports/pendientes-partida-20261223.md)
- Audio en vivo con reloj de servidor y recolocacion; evento tipo 3; friend/apply refer 2; burbuja y cruce del 3v3.
- EntryEffectWorker exporta RoleEntryAnimExtra.targetSpriteMaskInteraction (curva entera); cache entry-effects v5. EntryEffectWorker no esta en files.json: las canciones no se reconvierten.
- Una RenderTexture con SpriteMask necesita profundidad 24 (stencil).
- Falta: decoraciones de skin en partida, malla propia de godentry (g1/g2), las otras dos fases de muerte de S28.

## 23-dic tienda y avisos (informe analysis/agent-reports/tienda-avisos-20261223.md)
- RecoveredPopupQueue.Loop: una pasada por entrada a Home (tienda, luego cancion gratis y misiones); salir a jugar cierra el aviso y corta la pasada.
- Orden de dialogos: usar RecoveredLegacyDialog.TopOrder. Un dialogo con Canvas propio va colgado de frontend.transform, no de la pagina (si no, sale sin tamano).
- Driver: lotterysim vip|diamond|error (nunca POST), allscroll, popuptasks, closedialog. BBPC_DIAG=1 devuelve los logs de diagnostico.
- Falta: giro real, LoginTips, fallo de descarga forzado en la tematica.

## 23-dic Revision 1B (personajes, camara, VS) contra Ghidra
- RecoveredRolePresentation: SetOwnBf/SetOwnGf, BgNormal, hold del rival, VsCamera/IgnoreAmbients (1v1, Trial, 3v3), BeginRaid (BossFight/WorldBoss: sin BF de la cancion, boss/fondo/gf por separado) y SampleWaiting (animators en marcha en la cuenta atras).
- RecoveredVsHud.HitHead (latido del icono de vida), RecoveredWorldBossRoles.Listen/Switch (notas SwitchBF propias), puntuacion enviada = marcador en VS/3v3/WorldBoss.
- Falta: decoraciones de sala dentro de la partida (0x2D6ACA8), monedas por red en 1v1 (0x2D3CCF0), cambio de rol de companeros. Detalle: analysis/agent-reports/revision-ghidra/1B-personajes-vs.md.
