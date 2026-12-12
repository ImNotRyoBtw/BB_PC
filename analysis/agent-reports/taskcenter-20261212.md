# TaskCenterDialog (6.0.6) - 12-dic - BLOQUEADO: prefab no localizable

Sin cambios de codigo. No hubo build/test (nada que probar).

Evidencia:
- Catalogo Addressables 6.0.6 (analysis\aa_android\catalog.json, 62/62 bundles presentes): 0 claves/ids con "TaskCenterDialog" ni "TaskCenterButton". Solo hay `Assets/Prefabs/MainRoom/TaskCenter/Dialog/PrizePoolDetailsDialog.prefab` (lightdialog28) y `Assets/Dialog/PeriodicTaskDialog.prefab`.
- Base data.unity3d (typetree_api\data\assets\bin\Data): los MonoScript TaskCenterDialog/TaskCenterButton/TaskCenterHelper/TaskCellBase/VSTaskCell existen en globalgamemanagers.assets, pero 0 MonoBehaviour instancias y 0 GameObjects "TaskCenter*" (scan.py + script propio, 14948 MB leidos sin error).
- Bundles typetree_api\bundles (Halloween/S28/ui_config): solo HolidayEventTaskCenterPage (ya portado en RecoveredHolidayEvent.cs).
- Abridores en Ghidra: TaskCenterButton.__c._Start_b__2_0 (0x267250C) y LuckyWheelDialog.c:875 llaman DialogTool.CreateTaskCenterDialog (DialogManager.GetDialog<T>), y TaskCenterButton solo se activa via CheckSeasonSpecialEntry (VSGameManager season flag). Sin prefab del boton ni del dialogo, no hay layout que portar.
- ESTADO_PORT.md:154 ya registraba "TaskCenterDialog (bundle con hash desconocido)".
- El port ya cubre las tareas periodicas reales de 6.0.6 con RecoveredPeriodicTasks.cs (PeriodicTaskDialog; usa task/period/*).

Hipotesis: TaskCenterDialog es legado/dead code en 6.0.6 (sustituido por PeriodicTaskDialog) o su prefab vive en un catalogo/bundle remoto no descargado.

Que falta para continuar (una de):
1. Un bundle CDN con el prefab (nombre tipo taskcenterdialog_assets_all_<hash>.bundle) o catalogo remoto distinto del de aa_android; o una captura Frida del GetDialog<TaskCenterDialog> en el juego real (no hay rastro en LOG_NET).
2. Confirmar si el usuario ve alguna vez este dialogo en 6.0.6 (boton en VS season / LuckyWheel).
No inventar el layout (regla de fidelidad).
