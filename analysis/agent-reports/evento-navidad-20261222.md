# Evento Christmas Eve Lucky Board (S29): Rewards, Tasks y Check In

## Datos guardados (GET reales, 23-dic 00:13, cuenta invitada; commit 6960511)
`Assets/StreamingAssets/Recovered606/Sim/`: `holiday_model_christmaseve2026.json` (activity de battle/season, holiday_activity, textos, fondos y next_activity `christmas_2026`), `holiday_tasks_type1_…`, `holiday_tasks_type2_…` (check-in), `holiday_tasks_notype_…`, `holiday_rewards_…`. Solo campos del evento: sin ids de cuenta, tokens ni ids de partida.
- `activity/tasks`: type 1 = daily/weekly/season; type 2 = signin; 0, 3 y sin type = las cuatro listas.
- `activity/rewards`: el servidor responde **lo mismo con cualquier type** (shop, lotteries vacia, exchange con 14 articulos).
- `activity.type` = 2. Es `ActivityType`: 1 ruleta+tareas, 2 intercambio+tareas+check-in, 3 ruleta+tareas+check-in. No es el `type` de los GET.
- Bundles: los de la cache del telefono son los mismos del CDN (md5 iguales): `15a5ee59`=dialogo 1c1c9624, `83982887`=popup 66e20083, `4dc8997c`=fondo VS 1ccaa7f2, `f587a32e`=BossClearDialog 10065ee1, `texture/12bb127c`=fondo BossFight 044a1e6c. Todos son de este evento. Copias y los 5 del evento siguiente en `C:\Users\elpri\Downloads\BB_PC\analysis\agent-reports\holiday\christmas26\`.

## Contador de copos en VS y resultado: corregido el 23-dic en LoadConfig (nombres winter_2023 / winter_2023_dark); compila por revisar en la siguiente build, sin ver en partida
- `RecoveredRaceCoin.cs`, `LoadConfig`: acepta solo sprites llamados `coin` y `coin-h`. El Config navideno (8517700b) los llama `winter_2023` y `winter_2023_dark`, asi que quedan nulos y sale la moneda dorada `coinLight` en notas, contador y resultado.
- Arreglo: usar las referencias del MonoBehaviour: `lightSprite` = pathID 1514165504702868171 (`winter_2023`), `darkSprite` = -5290476229324790321 (`winter_2023_dark`); o, sin tocar el conversor, tomar como oscuro el sprite cuyo nombre acaba en `-h` o `_dark` y el otro como claro.
- La fila del resultado ya existe (`RecoveredRoomBattle.cs:795/802` -> `RecoveredVsResult.cs:68/93`, tipo 9) y hereda ese icono: con el arreglo saldria el copo. El original muestra 7 (cuadros idx.jpg y 20_fin.jpg).
- Leido en codigo y bundle; no jugado.

## Conversor
- `UiPackWorker`: `m_StreamedClip.curveCount` son dos ushort en Unity 2022 (curveCount + discreteCurveCount). Leido como un int, los clips con curvas discretas perdian todas las curvas constantes. Comprobado con el Halloween: 59 pistas iguales, 0 distintas, 68 rellenadas.
- Exporta tambien `m_EffectColor` de UIShadow; `RecoveredUiClipPlayer` lo aplica.
- Siguen con pistas vacias (no regenerados): 39519b47, 82d7d286, 8cc8a349, 90699001, b46fb1ed, b5b1c3b9, cb204098.
- `tools/freeplay/StagePackWorker.cs:146` tiene la misma lectura: puede perder curvas constantes en canciones. No tocado.

## Paginas portadas (`RecoveredHolidayEvent.cs`)
- La activity decide dialogo y paginas: `activity.type` 2 = Rewards / Tasks / Check In, prefab `Christmas23_1EventDialog` (md5 1c1c9624). Presenters: `HolidayEventExchangeCell`, `HolidayEventSignInCell`, `HolidayTaskScroller`.
- Pagina inicial y puntos rojos segun `task_status` / `signin_status`. Pestanas con las animaciones del propio dialogo.
- Rewards: icono, nombre (o diamante + cantidad), precio, `comprado/limite`; con saldo insuficiente sale el aviso con `token_not_enough_message`.
- Check In: DAY 1-7, tres premios visibles por celda (`NReward=3`; DAY 4 trae cuatro, igual que el original solo caben tres), boton Reclamar con status 1.
- Tasks: fondo `tiaowu2` en todas las no completadas (`HolidayTaskItemViewModel.ParseFromModel` pone `isShortTerm=false` en las tres listas) y copo del dialogo. Antes salian azules y con moneda dorada.
- Popup de entrada `Christmas23_1_Re_26_PopupDialog` y punto rojo del boton del panel VS.
- Fondo VS `Christmas_re_VSBG`: se veia blanco porque el cuadrado "Snow" usa el shader `Custom/SnowOnTexture` y el pack no guardaba el material. Ahora el conversor lo exporta (`renderer.material`, marca `srmat.v1`) y se usa la traduccion `BBPC/SnowOnTexture` que ya existia.
- Sprites con malla: AssetStudio dejaba una linea de pixeles vacios (barra de progreso con puntos). `FillMeshSeams` los rellena desde la textura.

## POST: ninguno enviado
- Cuerpo (Ghidra `VSActivityManager`): `/beatmusic/battle/activity/reward` con `client_id, season_id, activity_id, type, id, cost, active_type`. Tarea y check-in = type 1 (id de la tarea, cost 0); intercambio = type 3 (`shop_NN`, cost = precio), active_type 9.
- En el driver y en simulacion es siempre dry-run. **En la build normal el boton SI enviaria la peticion.**
- Respuestas grabadas: type 1 de tarea (LogReal606 id 349) y type 3 de la tienda "71" (LogF ids 142-148, incluido err_code 36). **No hay respuesta grabada de un check-in ni de un intercambio `shop_NN` de este evento**: el tratamiento de esas dos respuestas no esta verificado.

## Pruebas en el Player (capturas verticales; montajes en `C:\Users\elpri\Downloads\BB_PC\analysis\agent-reports\holiday\christmas26\capturas\`)
- Con datos reales (cuenta invitada, 0 copos, solo GET): panel con fondo navideno y nieve, popup, y las tres paginas al lado de las fotos del telefono. Abre en Check In.
- Aviso de saldo: "Not enough Snowflakes" y se cierra con Aceptar. Antes salia **invisible**: `BaseDialog` trae escala 0 y nadie la cambiaba dentro de la pagina Versus. Corregido en `RecoveredErrorDialog.Show`, asi que afecta tambien a los demas avisos abiertos en esa pagina (no probados uno a uno).
- Con saldo **simulado** de 1200 y POST en dry-run: reclamar DAY 4 (celda gris con visto), intercambiar `shop_47` (1200 -> 1170, contador 1/99) y reclamar una tarea (+25).
- `holidaysim halloween`: tareas (calabaza y fondo morado) y ruleta con sus premios. Su pack viejo se volvio a descargar y convertir en esta prueba.
- Build probada: 23-dic 02:13, copiada a `Builds\claude-latest`. Incluye los cambios de los otros agentes hasta esa hora.

## Diferencias con el original
- DAY 2 y siguientes salen reclamables porque la cuenta invitada tiene 4 dias; en la foto solo lo es DAY 1. Es dato de la cuenta, no del port.
- Si falla la carga de una pagina solo se escribe en el log; el original abre un aviso con el mensaje del servidor.
- Vista 3D del rol en la ruleta (`RoleDisplay`) y su POST: no portados.

## Sin verificar
- Respuestas reales de reclamar check-in y de intercambiar.
- Celda de intercambio totalmente agotada (limite alcanzado): programada, no vista.
- Evento siguiente `christmas_2026` (tipo 3, abre hacia el 25-dic 06:00 UTC): su dialogo se convierte y tiene las paginas esperadas, pero no se ha abierto en el Player.
- Contador de copos en VS y resultado: sigue el fallo de arriba.
