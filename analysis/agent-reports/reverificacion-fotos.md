# Re-verificacion contra fotos del original (uploads\ordenadas) - por tandas
Metodo: foto del original (720x1280, 29-nov, cuenta Monika895803) vs captura propia del port (_mcp_data\shots, 444x960 vertical) en el mismo estado. Las fotos son de otra cuenta/fecha: se separan diferencias de ESTADO (datos de cuenta/servidor) de diferencias de PREFAB/LOGICA. Regla: solo se corrige con evidencia (prefab/Ghidra), nunca midiendo sobre la foto. Escala: el CanvasScaler (ref 828x1792, match=altura) explica que los dialogos ocupen 80% del ancho en 9:16 y 97% en 9:19.5; no es una diferencia.

## Tanda 1: vs-panel (05-11) y clan (05-16, 05-19, 05-22)
Capturas del port: 20261207_234750_1 (VS), _2 (menu Clan), _3 (Join Clan), _4 (Received Invitations).
- VS home: mismos elementos y posiciones relativas (RECOMPENSA, Mi Record, barra de rango con 3 estrellas, ?, Boss Fight, 3v3, boton dorado, Entry Effect, Friends, Edit Team, nombre, Batalla en linea, Clan, Private Room, barra inferior). Sin diferencias de prefab.
  Diferencias de ESTADO (no son bugs): cabecera "Claim Reward" (foto, rojo) vs "Ends in 9 Day(s)" (port: la cuenta del port no tiene reclamo); temporizadores ("Close in 19 Hour(s)" vs "Open in 3 Day(s)"); cohete x0 vs x2; boton derecho "Grand Dash 0/11" (foto, 29-nov) vs "Companions 3/8" (port: el hotfix S28 de la config dinamica cambio el texto del RoleCollectionButton; el port lo toma de la config actual); BF por defecto vs Red as BF; mini icono de estrella x2 a la izquierda de Boss Fight solo en el port (inventario de la cuenta).
- Menu Clan (OutsideGuildOperationDialog): titulo, 3 botones (rosa/morado/verde) y X identicos.
- Join Clan: cabecera roja con cinta, buscador "Search Name", "Available/Active Clan" + refresco, filas con nombre/Lv./n-max/MIN/icono, boton Join/Apply: identico. El contenido difiere por datos del servidor (el port recibio 3 clanes, la foto 5+).
- Received Invitations: cinta, X, "Delete All": identico; el port muestra 1 invitacion real (N25), la foto ninguna.
- Correcciones aplicadas: ninguna (no hay evidencia de diferencia de prefab).
## Pendiente en siguientes tandas
recompensas-rango (6), vs-panel Star Booster (06-35, 06-38), clan Create (05-26), edit-team (4), skins/Entry Effect (1), tienda/stickers (1), vs-pass (3), grand-dash (2), team-vs-3v3 (1). Fotos fuera de ordenadas: Shop, Friends_y_namebox, Private_room_y_emoji, Team_edit_y_skin, Leaderboard, mi record, etc.
