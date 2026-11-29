# RecordDialog original vs port (investigación, solo lectura)

## A) RecordDialog
- dump.cs: `W\analysis\m0\dumps\6.0.6\dump.cs` línea ~46359. Campos: titleText 0x78, playerImage(RawImage) 0x80, nameBoxComponent 0x88, playText 0x90, winText 0x98, failText 0xA0, rankImageComponent 0xA8, rec(RankEffectController) 0xB0, divinityTimesText 0xB8, assaultKillsText 0xC0. Métodos: Start 0x273A740, RefreshData 0x273A760, RefreshMaxRankImage(VSRankModel) 0x273AED4, LoadTexture(RawImage,RoleModel) 0x273AC98.
- Ghidra: `D\TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp\_global\RecordDialog.c` (540 líneas).
- Título: RefreshData llama `RankHelper.GetTitleI18NText(...)` (singleton RankHelper, con VSGameManager). Es decir, el título sale de i18n de rango, no de un texto fijo. El port (RecoveredRecordDialog.cs:12) usa "vs_season_num"+"-"+title: hay que comprobar si el original concatena rank title o solo season.
- Literales en RefreshData: sólo "vs_assault_kills" y "vs_divinity_times" (visibles si >0, con SetActive). Textos "Juegos totales/Victorias/Derrotas" NO están en el .c como literal: vienen de Text/LocalizedText de los TextMeshes del prefab (playText/winText/failText) y de las claves del RankHelper.
- Rango máximo: RefreshMaxRankImage(VSRankModel) 0x273AED4; rankImageComponent.SetText(max_rank_info.rank_num) → el "13" del Master.
- Personaje/barra/N25/divinity: no resuelto en esta pasada. Pendiente: `RecordDialog.LoadTexture` (0x273AC98) y el prefab (jerarquía del bundle dialog_assets_all_5d6a7e2b) — no pude localizar `W\analysis\typetree_api\out` con RecordDialog en el tiempo disponible. "Divinity revealed to N" = divinityTimesText con vs_divinity_times (valor de record.divinity_display_times).
- Port: el personaje grande y la barra (nameplate/decor) y el "N25" (ex_level) no están en RecoveredRecordDialog.cs; el port solo pone cover RawImage del rol 0 del equipo VS (líneas 99-100).

## B) Localización
- Port: `Assets/BBPC/Runtime/RecoveredLocalization.cs`: `Language = "es"` por defecto; tablas en `Resources/Localization606/{es,en}` (TextAsset). `Text(key, fallback)` devuelve el fallback (literal inglés) si la key no está en la tabla. Hipótesis: el inglés sale por keys faltantes en es o porque los textos del prefab son literales en inglés (Total/Win/Lost/Best) no pasados por LocalizedText. No verificado: falta leer RecoveredUiBuilder y el Resources.
- Original: `LocalizationManager.LoadLocalizedText` no revisado en Ghidra (pendiente).

## C) Simulador headless
- No existe un simulador headless de HTTP documentado en los .md del workspace; el candidato real es `C:\Users\elpri\Downloads\testacc\` (no hay README): `probe.py` (34 KB; cliente de API con JMS propio, comandos init/bootstrap/read/get, y `probe_out/` con respuestas JSON reales), `HANDOFF_BBPC_RE.md` (protocolo, reglas de BF ticket, DealReward, roles, spinner), `RecoveredBFStore.cs`, `RecoveredRoleConfig.cs`, `bundle_inspect.py`.
- Cubre: registro (`common/unique_device_id`), `common/time/sync`, lecturas de wealth/tareas/pase/roles (`role/own`), reclamos `task/period/reward` y `task/battle/reward` (type entero). NO tiene ruta para `role` config mflag 8 ni `battle/reward` de partida; no sirve para validar esos POST sin cuenta real. Contiene ya datos de la cuenta de prueba: NO copiar credenciales (no leídas en detalle).
- Ejecución: `python -I probe.py <cmd>` con `PROBE_PROXY` (Psiphon) para el host de API.

## D) Edit Team (skin ya en otro slot)
- No resuelto en esta pasada. Ghidra: `W…\Pages\MainRoom\BattleBFTeamEditDialog.c` (3772 líneas) y `TeamTripleCellView.c`; buscar `_RefreshDialogByModel` (d__61) y `_ShowEXBFChooseDialog`. Pendiente.

## Pendiente
1. Jerarquía del prefab RecordDialog (typetree) y LoadTexture.
2. RankHelper.GetTitleI18NText para el título de 2 líneas.
3. Edit Team: estado "in team" en BattleBFTeamEditDialog.c.

## Implementado (2026-11-29)
- Causa del texto en ingles: UiPackWorker comparaba la clase `.LocalizedText` pero el nombre real es `Universal.Modules.Base.LocalizedText` -> `key` nunca se exportaba. Corregido (W\tools\uipack y copia del repo, `pad.v3` invalida packs runtime viejos); packs Record (7ecbb6f4), EditTeam (8cc8a349) y BaseDialog (1c0e8ef7) reconvertidos: ahora llevan keys (vs_total_games, vs_wins, vs_loss, vs_highest_rank, no_bf_text, tips...). 17e5d1f6/a3f146f7 (Tools/ui_pack viejo) y 33fcd04f (SeasonDialog, necesita BBPC_UI_DEPS) no se reconvirtieron.
- Titulo: RankHelper.GetTitleI18NText (0x272C308) = "vs_season_num"(n) + "-" + title: el port ya lo hacia igual; las 2 lineas salen del Text (bestFit 7..70, rect 500x120, wrap).
- Personaje: RecordDialog.LoadTexture usa RoleModel.Icon (+0x28, dump.cs) de GetSelectedRole(0); b__0 lo ajusta a una caja 400x275 sin mover el rect. Antes el port lo encajaba en el padre (100x100). Ahora `RecoveredCoverBinding.fitBox`.
- NameBox: marco equipado (user.name_box.fore_box). El clan (GuildParent fuera, "N25") sale de GuildPlayerIntroModel (sistema de clanes): el port no lo tiene -> oculto.
- Edit Team: RefreshAnimationList 0x28ACAF4: rol previsualizado en cualquiera de los 3 slots -> "Inuse_bf" + choiceImage oculta; el click del boton (Start_b__1) solo actua si choiceImage.enabled -> un rol no puede estar en 2 slots (sin swap). SelectImage = rol en el slot activo; marco de preseleccion = sprite distinto.
- Rareza: BFCoverComponent.qualityBgDict/qualityIconDict estan en sharedassets3, no en lightdialog11: Edit Team usa ahora el set de RecoveredSkins606 (1k/2k/3k/s/u/ex*).
