# Verificacion a mano del nucleo de juego (15-dic-2026)
Sin cambios de codigo: no se hallaron diferencias que cambien el juicio de notas. Sin build ni prueba en Player (solo lectura Ghidra vs port).

## 1. Entrada
- KeyState/IdleKey/TouchingInvalid/LineHit/SingleHit/Valid + KeyStateMachine (0x2D34920..0x2D34B8C): FSM solo VISUAL (efecto de dedo: Animator.SetTrigger "Play", clips First/Second/Third/Forth, KeyNoteUIManager). IsValidNextState: Idle=siempre; Invalid/LineHit/SingleHit/Valid = "no a si mismo" (+LineHit no a Valid). No participa en el juicio; el juicio es CellCollisionDetection (HitDetection 0x2CFF504, HoldDetection 0x2CFFAF0), ya portado en Core/NoteJudgement.cs. Sin impacto en puntuacion.
- PlayRoomLeanTouches.PointsForKeyType (0x2D24648): 4 columnas rectangulares de pantalla: k0 x<=0.25w (extiende a -2w), k1 .25-.5w, k2 .5-.75w, k3 >=.75w (hasta 2w). Port (WindowsLaneInput): lane=clamp(x/ancho*4) sobre pixelRect de la camara = equivalente (diferencia solo si hay pillarbox: original usa Screen.width).
- JudgeTouchInfos (0x2D2368C): recalcula carril por frame desde la posicion del dedo (mover = cambiar de carril) -> port Continue()=Moved; hold termina si tocas otro carril (ShouldEndHold sameTouch&&touchKey!=noteKey) OK. Re-pulsar durante hold: nuevo contacto (finger id nuevo) como en LeanTouch.
- BlockTouchRects (Add/RemoveBlockTouchRects): ningun llamador en el decompilado (solo se define); el port no tiene equivalente y no hace falta. Peculiaridad original: un dedo dentro de un rect bloqueado aborta JudgeTouchInfos entero tras ResetTouchInfos.
- Varias teclas por carril: slots 0-3 (D,F,J,K) + slot 4 raton, cada uno contacto propio; original usa HashSet de fingerIds por carril: equivalente.

## 2. StateMachines GameRound/Player/Enemy/Together/GameRoundMachine
Solo mueven la camara con DOTween.DOMove (Enemy x=-1,y=0,z=-10; Player x=1,y=-0.5,z=-10; Together 0,0,-10; IsValidNextState = no a si mismo). GameStageController.GenRoundMachine (0x2D15164) las construye, pero NADIE llama a GameRoundMachine.Enter en todo el decompilado (codigo muerto/no usado en freeplay). No hay turnos jugador/CPU en freeplay: no portar.

## 3. Constantes
- GameDetailConstant.HitAfterDelta (0x2D0694C): Perfect(5)=75, Good(3)=150, resto(Great)=100; HoldAfterDelta igual; HitScore(3..5)=1..3; HoldIntermediateCheckDelta=60.0 (0x42700000). Port NoteJudgement: identico.
- HitDetection: orden Perfect,Great,Good; fuera de ventana -> None si tiempo<=ts, Miss si pasa (0x2CFF504): identico. Hold: cabeza +-150 (HoldAfterDelta(3)), checkpoint +-60, fin ts+duracion+60, cabeza None y t>=ts+150 termina: identico.
- Blood.cctor (0x2D0EAC4): 100/100, OneMissReduce=1 -> NormalScoreState idem. PlayRoomHealth (0x2CFCB54..): solo etiqueta "hp/max" (RefreshHP, RefreshStageMetaModel: hp=min(hp,stage.hp)); sin dano ni curacion propios; port usa Definition.hp (+extras) y muestra "Blood/CurrentMaxBlood".
- NodeStartDeltaTime=(1050-y)/vel, NodeEndDeltaTime=-(y+1100)/vel; KeyNodeRealPosition/CellStart (tablas UNK_012a5340/6244) no comparadas numericamente (datos en rodata).
Pendiente real: verificar a mano ErrorTip (PlayRoomHealth no lo contiene; revisar donde vive) y las tablas de posicion.
