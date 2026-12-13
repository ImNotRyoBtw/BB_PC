# Plataformas voladoras VS 1v1 (13-dic-2026)

## Ghidra / typetree
- Plataforma = RoleDecorContainer/RoleGodMode/Content/Vehicle (RoleDecorMirrorPresenter, dump.cs 1526). level11 (OnlineVSPlayRoom) Roles/BF y Roles/Boss.
- RoleDecorContainer.RefreshSkateboard 0x2D6C30C: solo VSGameManager.IsSeason22 y no-god; rank en skateboardDict (100,200,300,400,500,550,600,700,800 -> qingtong-b..jiezoudashi-b) sino sin plataforma. Ejector (huo01) si rank!=800, BeatGodEjector si 800.
- VSRoleAnimationPresenter.InitPrefabList: PlayType 1 -> BF=GetSelfRank, Boss=rank rival (MatchInfo); PlayType 2 al reves.
- CheckSkateboardActive 0x2D7224C: activa Body + Animator Content (bob y 0->0,3->0, 2 s) salvo tag Parkour/ParkourFixed o god.
- level11: Vehicle BF pos (0,1;0) scale 0,9; Boss (-0,1;0) scale (-0,9;0,9); Body pos (1,6;-2,1) order -200; ejectores -201/-199. RaceComponent (VSRacePresenter.Awake S22): Role pos (+-0,5;-0,5) scale 0,75 (Boss x negativa); Vehicle no entra en resetTrans.
- La carrera (swap +-3,08) ya estaba en RecoveredVsRace.cs.

## Implementado
- tools\uipack\level_vs_platform.py (pack original de level11): Assets\StreamingAssets\Recovered606\UiPacks\ed25f945b0a716c2c3c124bf32d288f6 (17 sprites, anim.json).
- Assets\BBPC\Runtime\RecoveredVsPlatform.cs (nuevo) + 1 linea en RecoveredRoomBattle.cs tras RecoveredVsRace.Create. Compila (build --rebuild OK).

## Falta / no verificado
- NO verificado visualmente: el vssim fallo ("exige botplay on": hay que abrir un PlayRoom freeplay con botplay antes, p.ej. play SID AID start; botplay on; vssim 1). Posicion/orden de dibujo sin comprobar en captura.
- Sin portar: escala 0,75 y pos (+-0,5;-0,5) del Role en S22; tag Parkour; ruedas; SetSpeedUp (particulas); espejo en el swap; god.
- Rival sin rango = sin plataforma (el original podria mostrar la por defecto).

## Parte 2 (13-dic-2026)
- Prueba: `botplay on; play 2Nq YZL start; vssim 1` (el orden del guion original falla: vssim exige botplay ANTES del play). Capturas en unity\BB_PC\_mcp_data\shots\20261213_105955_{1,2,3}.jpg (verticales).
- Bug hallado: la plataforma no se veia (capa por defecto; la camara del escenario solo dibuja la capa del rol) -> Resort ahora copia role.layer. Tambien: el sim 1210 no trae rank_info propio -> RoomBattle.SelfSeasonRank() (VSHelper.GetSelfRank = season record.rank_info). Rival sin rank_info = sin plataforma (InitPrefabList: GetRank -> -1 -> RefreshSkateboard no encuentra clave; Ghidra 0x2D68364, no hay plataforma por defecto).
- Visto: BF rank 100 con plataforma (qingtong + cohete) bajo el rol, dibujada debajo del rol y de los botones; tras el swap la plataforma va con el BF (captura 3). Rival no mostrado (rank null en el sim).
- Portado (RecoveredVsRace.Place/Mirror): RaceComponent.SetScaleAndPosition (typetree level11 #2303: resetTrans = Role, Decors, Defense, UnderAttack, Attack, EntryEffectCommon/Append; pos (+-0,5;-0,5), escala 0,75, idx>=2 abs) -> el primer actor se desplaza (ReplaceActor hereda posicion) y cada actor nuevo se escala 0,75. Espejo en el swap a 0,25 s: SwitchSpriteRender(status) (Boy/BossAnimator: x = -normalScale) invierte el signo de x de ambos actores; log "[BBPC.VsRace] espejo de roles".
- Corregido doble desplazamiento potencial: al cambiar de actor ya no se pone applied=0 (ReplaceActor copia la posicion del anterior).
- NO portado: SetHorizontalKeyRevers (intercambia animaciones izq/der; BF -> status, Boss -> !status), DealPlayEffect de decors, ruedas, SetSpeedUp, god, tag Parkour.
- Sin verificar: posicion exacta plataforma-rol (no hay foto 1v1 S22; la foto 3v3 uploads\3v3\...05-44-03.jpg tiene otro contenedor), oscilacion conjunta (el bob se aplica a rol y plataforma, no medido en capturas), rival con rango, fidelidad de la escala 0,75 (no medida).

## Parte 3 (13-dic-2026): posicion de la plataforma (captura 20261213_105955_3.jpg)
- typetree level11 (UnityPy, transforms locales): Roles/BF y Roles/Boss en (0,0,0) escala 1; RoleDecorContainer y RoleGodMode/Content en (0,0,0) escala 1; Vehicle BF (0,1;0;0) esc 0,9, Boss (-0,1;0) esc (-0,9;0,9;0,9); Body (1,6;-2,1;0) (Boss esc x -1). Mundo del Body = Roles/BF + (0,1+0,9*1,6; -0,9*2,1) = (1,54; -1,89). El rol (RaceComponent) esta en (0,5;-0,5) dentro del mismo contenedor -> plataforma = rol + (1,04; -1,39), a la derecha y debajo del origen del rol.
- RecoveredVsPlatform: root = posicion mundo del rol - (0,5;-0,5), con la jerarquia local del pack (Vehicle 0,9, Body 1,6/-2,1): coincide con el typetree. No hay error de local/mundo ni de padre en la conversion: no se cambia codigo.
- Por que sale a la izquierda y cortada en la captura 3: tras el swap el original mueve BF -3,08 en X (BF.moveTransform.DOLocalMoveX, RecoveredVsRace) y la plataforma va con el contenedor. Con captura vertical (aspecto 0,46) el escenario muestra poca anchura, asi que el BF queda medio fuera; el rol sale igual de cortado (captura 3). Camara del escenario = la del stage pack (la Main Camera de level11 es ortho 5, pos 0,0,-10, sin script de ajuste visto en el typetree).
- Sin verificar: foto original 1v1 S22 para comparar (no existe); no se midio nada de fotos.
