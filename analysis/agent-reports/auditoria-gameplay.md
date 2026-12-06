# Auditoria gameplay port vs Ghidra (6-dic, agente bpm)
Ghidra = TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp\NMNH\Game. Port = Assets\BBPC.

## Verificado IGUAL (sin cambios)
- Descifrado: DecryptorUtils.Decryptor 0x2CCBB54 / GetMD5Hash 0x2CCBF20 / DecryptedAES256Data 0x2CCC048 (Rijndael, CipherMode 2=ECB, PaddingMode 2=PKCS7, clave = ASCII del md5 hex minuscula, XOR con suma&255) = RecoveredContentBytes.cs:19-20.
- StageJsonParser 0x2CC8168: NodeId=indice, Bpm=bpm global por accion = RecoveredBeatmap.cs:35. GetKey 0x2CC7E14 (uint>2 -> 3), GetHitType 0x2CC7D20 (Enum.IsDefined, si no 0), GetActionType (at==2 hold) = port.
- BeatmapAmbientModel .ctor 0x2CC7FB4 (bgm/role=-1, camera -1/500ms, bf/gf/boss/bg -1) = RecoveredAmbient.Defaults.
- Velocidad: GameStageController ~L1171 StageSpeed = chart.speed solo si >0 (defecto 1.0, PlayRoomCenter ctor) = Session.Speed.
- HitAfterDelta 0x2D0694C (75/100/150), HitScore 0x2D0E730 (Good 1, Great 2, Perfect 3), HoldIntermediateCheckDelta 60, Blood cctor 0x2D0EAC4 (100/100/1) = Core/NoteJudgement.cs, NormalScoreLedger.cs.
- Checkpoints de hold: HoldBeatmapCellModel .ctor 0x2CFA3F0 (interval=(int)(60000/bpm*0.25), count=(int)(dur/interval); <2 -> 1 checkpoint en max(ts, ts+dur-16); si no ts+interval*i) = HoldCheckpointSchedule.cs.
- Spawn: NodeStartDeltaTime 0x2D0E7C8 = (1050-y)/speed con y=-373 -> 1423/speed = Session L101.

## Discrepancias encontradas (corregidas)
1. Reciclaje de celdas. Original: CellStateController 0x2E06800 recicla cuando PlayingTime > BaseBeatmapCell.RecycleTime; Hit 0x2CFA360 = ts + NodeEndDeltaTime + 16 (NO lee duration); Hold 0x2CFB470 = ts + duration + NodeEndDeltaTime; NodeEndDeltaTime 0x2D0E904 = (int)((y+1100)/speed). Port (RecoveredStageSession.cs:118 antes): PositionY(ts+duration) < -1100 para ambos -> un tap con duration>0 se reciclaba tarde. Corregido (formula del original).
2. Ambients. Original ChangeCameraOrRoles 0x2D17640: PlayingTime>0, procesa SOLO el primero de la lista por llamada, estricto PlayingTime>ts, y lo elimina aunque sea End. Port (LateUpdate) drenaba todos con ts<=time. Corregido a 1 por LateUpdate y `>`.
3. Roles. Original (L2845-2861): TryInstantiateBf/Gf/Boss solo si bf_index, gf_index Y boss_index son los tres >=0; el port cambiaba cada actor por separado. Corregido en RecoveredRolePresentation.Apply (no toca ChangeBackground).
4. Suma XOR: original usa Encoding.ASCII.GetBytes(fileName) (no-ASCII -> '?'); port sumaba bytes UTF8. Sin efecto con nombres ASCII (sid_aid.bpm). Alineado.

## Diferencias que se mantienen (decision/limite)
- RecoveredBeatmap.Parse lanza si bpm<=0, duration<0, ts+duration desborda o ambient.ts<0; y la sesion lanza si actions/ambients no estan ordenados. El original no valida (Newtonsoft + lista). Son salvaguardas del port (bpm<=0 daria intervalo de hold invalido); T5 solo registra YzZ_ERL (ts=int.MinValue) como caso limite; resto del corpus no verificado contra estas salvaguardas.
- Reciclaje exige Complete (el original recicla por tiempo); solo importa con velocidades >4.8 (miss ts+150 > ts+727/speed+16). No cambiado para no tocar la vista de una nota aun no juzgada.
- Avisos "no de carga" (holds duracion 0, bpm/audio != catalogo, ultima nota > audio): son solo flags del audit del driver (RecoveredTestDriver ~L289-310); el original no valida nada de eso y el port tampoco bloquea la partida. Sin cambios necesarios. Holds de duracion 0 generan 1 checkpoint en ts (igual que el original).
- HoldCheckpointSchedule usa double para 60000/bpm (el original aparenta float): solo diferiria si el resultado cae a <1e-5 de un entero.
- Propagacion role/other de Refresh (0x2D06F00): ChangeCameraOrRoles vacia _beatmapAmbient, que es la misma lista del BeatmapModel (GameStageController L354); si Refresh lee esa lista, el original veria menos ambients que el port (que clona). No verificado (T5 pendiente 3).
