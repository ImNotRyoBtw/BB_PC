# bf click, Edit Team, ui_config (white/black) y canción gratis

Fuente Ghidra: TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp (rutas relativas abajo). dump.cs: analysis\m0\dumps\6.0.6\dump.cs.

## 1. Auto-click (CustomBfPanel.Update, VA 0x28BA52C)
- Archivo: Pages\MainRoom\CustomBfPanel.c:2610-2674.
- No hay timer de 5 s. Es un acumulador de deltaTime (UnityEngine.Time.get_deltaTime) por frame, con dos ramas según CustomBfPanel.<tipo>+0xb8: 1 = girl, 0 = boy.
- Rama boy (líneas 2637-2671):
  - playerTimer += dt. Si >= 0.5: BoyAnimator.PlayIdleIfNeed y RoleDecorContainer.PlayDecorsIdleIfNeed; playerTimer -= 0.5.
  - actionTimer += dt. Si actionTimer >= 4.78 (línea 2662, constante 4.78 f): idx = UnityEngine.Random.Range(0,4) y BoyAnimator.PlayAniByIndex(idx); actionTimer = 0.
- Rama girl (2620-2635): gfTimer += dt; si >= 0.5 llama GirlAnimator.PlayIdleIfNeed y gfTimer -= 0.5.
- Conclusión: el "bf click" automático es una animación aleatoria (4 índices) cada ~4.78 s, sin sonido en Update. El sonido sólo sale en el tap (_Start_b__4, ver informe leaderboard-bfclick.md sec. 2). El 5 s de la nota previa es 4.78 s (o 5 s redondeado); el intervalo exacto es 4.78 s.
- PlayAniByIndex: PlayRoom\Animators\BoyAnimator.c:532. No verifiqué en esta sesión si reproduce SE; la lectura no llegó a completarse.

## 2. Edit Team (preview)
- No encontrado. Búsqueda de "ShowBFQueue" y de clases BattleTeam* sin resultados en el decompilado de Assembly-CSharp. NO VERIFICADO si la vista previa de Edit Team tiene tap o auto-click.

## 3. Sonido bfClickSound y ui_config
- Cadena: CustomBfPanel.Start (CustomBfPanel.c:~296-420) -> Singleton<UserProfileManager>.Instance -> get_GameUIConfig (NMNH\Game\UserProfileManager.c:42-44) -> campo +0x60 bfClickSound (UI\GameUIConfig.c:13,82-86).
- CustomBfPanel.c no referencia GameUIConfig directamente; la selección de variante viene de UserProfileManager.
- Carga: UserProfileManager.LoadNoteConfig(RemoteLocationModel model, ct) (NMNH\Game\UserProfileManager.c:1283), con MemoryCacher<GameUIConfig>. Model = ProfileModel.UserSkin (ProfileModel.c:9, +0x38; get_UserSkin VA 0x2CDD714). Bundle "GameUIConfig", item "ui_config".
- Por tanto white/black lo decide la URL user_skin que devuelve el servidor para cada cuenta (perfil), no un flag local. Ver ui-config-bundles.md. No hay lógica "cuenta nueva" en el decompilado.
- Hipótesis "un mismo ui_config trae ambos sonidos": NO. GameUIConfig tiene un solo campo AudioClip[] bfClickSound (+0x60) y uno gfClickSound (+0x68) (dump.cs, clase GameUIConfig línea 75127; campos matchAudio +0x48, seReplacements +0x50). Cada bundle (white o black) trae su propia lista; no hay campo alterno de la otra variante. Lo que sí existe: seReplacements (SerializableDictionary<string,AudioClip>) que puede sustituir SE por nombre; no lo analicé en detalle.
- Clips (typetree, analysis\typetree_api\out\ui_config_fields.txt, líneas 25 white / 53 black):
  - white bfClickSound: Ai_Short_W, Ayy_Short_W, Bep_Short_W, Boa_Short_W, Dah_Short_W, ... (sufijo _W).
  - black bfClickSound: Ai_Short, Ayy_Short, Bep_Short, Boa_Short, Dah_Short, Duh_S... (sin _W).
  - gfClickSound white: Down_W, Left _W (con espacio en el nombre), Right_W, Up_W; black: Down, Left, Right, Up.
  - Recuento exacto no fiable con mi grep (salió 8 por variante, pero no leí la línea completa).
- Otros campos de GameUIConfig que afectan pantallas ya portadas (ui_config_fields.txt): battlePassIcon/storyCompleteIcon (Sprite iccon / weekClear en white), mainProgressTex, vsChangeTeamsButton (ett/team), vsFriendButton (Friends/friends), navegación (NormalNavigationBar_W vs NormalNavigationBar), bfGfIcons, hitResult/result/comboSprite/numbers, countDown, tipsIcon, matchAudio, seReplacements. Ver sección 4 de ui-config-bundles.md.

## 4. Canción gratis (FreeSongHelper)
- Petición: FreeSongHelper._StartAsync_d__25.MoveNext (VA 0x2D9E500; _global\FreeSongHelper._StartAsync_d__25.c:15-277). GET "/beatmusic/stage/free" (línea 123), responseCode 200, DataInResponseAsync<FreePlayModel>.
- Wrapper: FreeSongHelper::StartAsync VA 0x2D9D248 (_global\FreeSongHelper.c:355).
- Llamada desde _LoadFreeModel_d__23 (_global\FreeSongHelper._LoadFreeModel_d__23.c:404) tras un gate (líneas ~380-400): si el awaiter ya tiene resultado (+0x28/+0x10) y TimeCorrectionManager.CurrentServerTimestamp < FreeSongHelper.NextNeedShowTimestamp (+0x38 del singleton), NO pide (goto LAB_02e9e20c). Si no, StartAsync.
- Reintentos: si falla, retryTime (default 3) decrementa y espera UniTask.Delay(8 s) (línea 241-250).
- Quién llama LoadFreeModel(3): SplashPresenter._TryShowMainListAsync_d__11 (NMNH\Game\SplashPresenter..., línea 1328), o sea durante Splash al mostrar la lista principal. También RecommendDialog._LoadFreeData_d__21 (_global\RecommendDialog...:64), ResultViewController._LoadFree_d__13 (UI\EnhanceScroll:39), SingleplayerResultReporterBase (Pages\PlayRoom:187, tras reportar resultado).
- Cache: sí cachea en memoria: FreePlayModel (set_FreePlayModel) e IsFreePlayModelReady; se regenera sólo si el gate de NextNeedShowTimestamp lo permite. Persistencia en PlayerPref (NextNeedShowTimestamp, LastRequestNotificationAuthTime). NO verifiqué los nombres exactos de las PlayerPrefs.
- Port: RecoveredFreeSongDialog.cs no leído en esta sesión; comparar con este gate.

## Plan
1. Port CustomBfPanel auto-click: sustituir cualquier timer por 4.78 s (acumulador de deltaTime, rama boy/girl) y confirmar si PlayAniByIndex reproduce SE (leer BoyAnimator.c:532-600).
2. Confirmar en Ghidra la vista previa de Edit Team (buscar "BattleTeam"/"ShowBF" con otro patrón; no hallado con ShowBFQueue).
3. Elegir clip de bfClickSound según UserSkin (white=_W, black=sin _W); verificar que RecoveredSkinPreview.cs:99 use la lista de la variante activa, no un clip fijo.
4. Revisar seReplacements y los campos de navegación de GameUIConfig en el port.
5. FreeSongHelper: en el port, pedir /beatmusic/stage/free sólo si NextNeedShowTimestamp pasó, reintentar 3 veces con 8 s, cachear FreePlayModel; llamar desde Splash (no al abrir el diálogo).
6. Leer PlayerPrefs exactas de FreeSongHelper (get_NextNeedShowTimestamp, Set...) antes de implementar.
