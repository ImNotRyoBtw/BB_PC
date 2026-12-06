# Auditoria 1 a 1 (obrero auditor) - estado parcial
Lock de build ocupado por otros obreros durante toda la sesion; capturas del port pendientes.

| Foto / pantalla | Diferencia | Estado |
|---|---|---|
| Free Song (ProgressiveFreeSongDialog) | Franja titulo: el port ponia sprite=null + negro 0.6 (medido de la foto). Original: Image BG con sprite songback (negro, alpha 201/255, color 1,1,1,1; typetree pack c2896daa). | Corregido en RecoveredHomeDialogs.ShowFreeStage (quita override). Sin compilar/probar. |
| Free Song (RecommendDialog, RecoveredFreeSongDialog) | Sin override de color en codigo. | Pendiente captura |
| Freeplay, Leaderboard, Team, Skin/Rename, Season/Mi record, Pase, VIP/shop | Sin captura del port aun | Pendiente |

## Pendientes antiguos (verificados en codigo)
- bf click: RecoveredSkinPreview.Tap ya hace actionTimer=0 (hecho).
- Rename CONFIRM: RecoveredRenameDialog usa YText name_change_confirm (hecho; falta captura).
- Lottery RewardAnimationDialog: referenciado en RecoveredShopDialogs (zona tienda, no tocar).
- Nameframes leaderboard / particulas de rango / revive: requieren captura; sin verificar.
