# BB_PC — port nativo Windows de Beat Battle (Beat Music) 6.0.6

Port fiel por ingeniería inversa. Unity 2022.3.62f3, repo git `main` en `C:\Users\elpri\Downloads\BB_PC\unity\BB_PC`.
Workspace: `C:\Users\elpri\Downloads\BB_PC\` (tools\, docs\, analysis\ = evidencia, Ghidra/dump). Builds finales: `Builds\flan\BB_PC.exe`.

## Reglas del usuario (siempre)
- Responder en **español**, breve y conversacional. Los tokens son oro: no volcar logs/archivos grandes, greps precisos, pocos polls.
- **Nunca declarar PASS/listo**: el usuario verifica en el Player. Informa qué cambiaste, qué probaste y qué difiere del original.
- Fidelidad: comparar contra Ghidra (`docs`/`analysis`, TODO_ordenado = decompilación Assembly-CSharp), dump.cs, assets originales. Nada parcial/inventado; usar assets originales.
- Actuar, no anunciar el siguiente paso. Si algo tarda, decir en pocas palabras qué haces y seguir.
- Orden: (1) arreglar bugs/fallos de carga, (2) optimizar carga (sin congelar, progreso real: descarga de assets y luego preparación, natural), (3) más features del port. Si traducir no es viable: simulador aparte que corra los bundles originales sin traducir.
- `git commit` antes de cambios riesgosos (sin push salvo que lo pida). No borrar muestras/evidencia sin pedir.

## Compilar y probar (sin MCP)
- `python C:\Users\elpri\Downloads\BB_PC\tools\handoff\bbpc_cli.py test "wait 240; botplay on; play SID AID timeout=200 start; wait 30; shot" --rebuild --max 700`
  - `--rebuild` ≈ 8–10 min (Unity batchmode). Sin él reutiliza `%TEMP%\bbpc_mcp\build`. Capturas en `_mcp_data\shots\*.jpg` (léelas con Read).
  - Empieza con `wait 240`: el arranque online es lento; sin eso "catálogo propio aún no recibido". Tras un `play` exitoso queda en PlayRoom → **una canción por ejecución**. `wait` máx 60 s por paso (encadena varios).
  - Pasos: `wait N`, `botplay on`, `play SID AID timeout=S start`, `shot`, `click x y`, `waitstate`, `audit`. Driver: `Assets/BBPC/Runtime/RecoveredTestDriver.cs`.
- Solo compilar: `python C:\Users\elpri\Downloads\BB_PC\tools\handoff\bbpc_cli.py build`. Si Unity ya está abierto da "Another Unity instance".
- Conversor de packs (mcs 4.5, **sin funciones locales C#**): fuente `C:\Users\elpri\Downloads\BB_PC\tools\freeplay\StagePackWorker.cs`; compilar con `powershell C:\Users\elpri\Downloads\BB_PC\tools\freeplay\build_stage_worker.ps1` (regenera files.json/defaults.json en `Assets\StreamingAssets\Recovered606\StageConverter`). Probar sin lanzar el juego: `python _mcp_data\scripts\worker_rerun.py <subcadena sid/aid> <maxchars>` (reconvierte los jobs fallidos cacheados; `/` = todos).
- Scripts útiles en `_mcp_data\scripts\*.py` (se ejecutan con `python`, cwd = proyecto): `grep_player`/`tail_player` (Player.log), `asset_grep` (regex específico, si no inunda), `cs_grep` (StagePackWorker.cs), `chart_*`, `audit_summary`, `failed_packs`, `overnight_*` (auditoría masiva de ~3300 canciones; borra `BBPC.Audit\overnight.done` antes de relanzar), `video_ui`, `pack_videos`, `add_module`.
- Notas de sesiones previas: `_mcp_data\PORTING_NOTES.md` (léelo por partes con grep, es largo). Informe T5 de cartas/ambients: `C:\Users\elpri\Downloads\BB_PC\docs\agent-reports\T5-charts-ambients.md`.
- Datos runtime: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\BB_PC\` (`nnwc_stages.json` catálogo; `BBPC.Content606\transport\<md5>` bundles; `packs-v2\<key>` job.json/result.json/source.json; `BBPC.Audit`).
- Red: usa Psiphon; python necesita `PROBE_PROXY` para CDN/API.

## Arquitectura clave
- Canción: `RecoveredStageContent.Prepare` → `RecoveredDynamicRoles.Prepare/Convert` → `StagePackWorker.exe` (AssetStudio) convierte el bundle del stage a pack (sprites PNG, clips, controllers, prefabs, `source.json`) en `packs-v2` → runtime reconstruye (`RecoveredRoleAssets`, `RecoveredRolePresentation`, `RecoveredSpriteAnimator`).
- Chart `.bpm`: md5 check, AES-ECB clave = md5(basename) en hex ASCII, PKCS7, XOR con suma de bytes del basename &255 → JSON (actions/ambients/bpm…). Parse en `RecoveredBeatmap.cs`, sesión en `RecoveredStageSession.cs`.
- Comportamientos originales (Ghidra) ya aplicados: PlayFinishDuration; sin validar chart vs audio; GetKey uint>2→carril 3; ambient End no toca cámara/roles/bg; Animator.Play de estado ausente = no-op; sprite null en keyframe = ocultar; bundles `<name>_video` (TextAsset mp4).

## Estado (28-nov-2026)
Auditoría: 3305 filas, 2915 PASS (solo carga/botplay) / 390 FAIL. Arreglado: Pow/Long Sky, IndexOutOfRange, cámaras duplicadas, sprites null, estado de animator ausente, stages Hex sin asset (alias a Dunk lJY/MZm).
Hecho hoy (commit 42eb3ac + cambios sin commitear de video): el conversor omite Canvas/RawImage/VideoPlayer/ParticleSystem/CanvasScaler/GraphicRaycaster (los cuenta en `result.json.skipped`); extrae el mp4 `<prefab>_video` a `videos/` y emite `videos[]` en source.json (prefab,file,rtWidth/Height,size,scale,order,looping). Runtime: `RecoveredBgVideo.Attach` (quad con RenderTexture + VideoPlayer, tamaño/orden del Canvas original) llamado en `RecoveredRolePresentation.ChangeBackground`. Módulos Unity añadidos a `Packages\manifest.json`: video, particlesystem. **Compila y Twiddle Finger (6qbg/j0Ab) entra a PlayRoom; falta ver el video en pantalla** (solo sale en bg2/bg3/bg5, cambios de fondo a mitad de canción; las capturas a 15–180 s salieron idénticas con un icono ▶ central → posible juego pausado/terminado: revisar). Oh God No (4mbk/moDE) convierte, pero **no hay partículas** (no hay runtime).

## Pendientes
1. Confirmar video en pantalla (ideas: añadir paso `waitsong S` al driver para capturar a un segundo de canción; mirar logs `[BBPC.Video]`; que el video arranque al activarse el bg, como `BgVideoPlayer`).
2. Runtime ParticleSystem (30 canciones; ej. "LiZi"): leer parámetros del ParticleSystem del bundle en el conversor y recrearlos.
3. Shaders `Unlit/Blooming2D` (Akage lzkY/Vp8z) y `Custom/SnowOnTexture` (Always Here EZzl/lBrz).
4. 287 canciones "cancelado" (timeout 120 s por conversión lenta); re-auditar tras cambios; warnings no de carga (260 holds duration 0, 46 bpm chart≠catálogo, 17 audio≠catálogo).
5. T5: tap con duration>0 no debe alargar el reciclaje (`RecoveredBeatmap.LastEndMs`, `RecoveredStageSession.cs:118`); original procesa 1 ambient por llamada con `>` estricto.
6. Otros: bolas moradas VS Matt/Boxing Match no desaparecen, skins animadas de pago, Revive de pago, animación de draw/Saltar, diálogos EX.
7. Luego: optimizar carga (primeras conversiones 70–110 s) y más features.


## Zonas de trabajo (dos agentes en paralelo)
La sesión de claude.ai con MCP ("sesión MCP") conoce a fondo el conversor/video y sigue activa. Para no pisarse:
- **Zona MCP ABIERTA (usuario, 22-dic):** cualquier agente puede corregir bugs, mejorar, optimizar y añadir cosas en estos archivos cuando sea necesario, siempre documentándolo en su informe. No hay que pedir permiso. Archivos: `C:\Users\elpri\Downloads\BB_PC\tools\freeplay\StagePackWorker.cs`, `Assets/BBPC/Runtime/RecoveredBgVideo.cs`, `RecoveredRolePresentation.ChangeBackground`, `RecoveredRoleAssets.cs`, `RecoveredDynamicRoles.cs`, `Packages/manifest.json`. Trabajo: video de fondo, ParticleSystem, shaders Blooming2D/SnowOnTexture, 287 timeouts, re-auditoría.
- **Claude Code (zona libre), incluye TODO lo online** (API/servicios `RecoveredServiceClient*`, tienda, skins/roles, pase, misiones, leaderboard, VS/season panel, partidas online UDP/WS; RE del API en `HANDOFF_BBPC_RE.md`, `probe.py`, cuenta de prueba; pruebas de red con `PROBE_PROXY`/Psiphon) y: pendientes 5–7 (T5: reciclaje de tap con duración y un ambient por llamada; avisos no de carga: holds duración 0, bpm/audio ≠ catálogo; bolas moradas VS Matt/Boxing Match; skins animadas/Revive de pago; animación draw/Saltar; diálogos EX), optimización de la carga (no congelar + progreso real) y más features del port.
- **Una sola Unity/build a la vez** (comparten el proyecto y `%TEMP%\bbpc_mcp`): antes de compilar comprueba `tasklist | findstr /i Unity` y avisa al usuario si la otra sesión está compilando. Commits pequeños y frecuentes en `main`; `git pull`-style no aplica (mismo árbol): revisa `git status` antes de editar.
- Cuando acabes algo, añade 3–5 líneas a `_mcp_data/PORTING_NOTES.md` (qué, dónde, qué falta) para que la sesión MCP lo vea.

## Subagentes (.claude/agents)
`explorador` (haiku, solo lectura: localizar código/evidencia), `obrero` (sonnet, implementa y prueba cambios acotados), `auditor` (sonnet, revisa diffs). Flujo: explorador → tú decides → obrero con lista de archivos → auditor si es delicado. Usa Opus/tú solo para decisiones y RE difícil.

## Recuperar estructuras reales
Para prefabs/texturas/componentes usa el typetree real del bundle (UnityPy / AssetRipper / AssetStudio como el conversor), no solo dump.cs/Ghidra. `unity_export_bundle`-style: `pip install UnityPy` y exportar de COPIAS de `BBPC.Content606\transport\<md5>`. Ejemplo ya hecho: Canvas/RawImage/VideoPlayer vía `DumpTree` y `video_ui.py`.


## Recursos reales (todas absolutas)
- **Decompilado Ghidra legible de Assembly-CSharp:** `C:\Users\elpri\Downloads\TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp` (índice: `C:\Users\elpri\Downloads\TODO_ordenado\TODO\LEEME.md`); otros dll: `2_GHIDRA_legible_otros_dll`, `3_ILSPY_otros_dll`; herramientas: `4_herramientas`. Las direcciones tipo `0x2D17640` de los comentarios salen de aquí.
- **dump.cs / script.json 6.0.6 (il2cpp):** `C:\Users\elpri\Downloads\BB_PC\analysis\m0\dumps\6.0.6\` (también `1.0.4\`, `types.csv`, `methods-focus.csv`, `comparison.json`). Export AssetRipper (scripts/prefabs): `C:\Users\elpri\Downloads\BB_PC\analysis\integration-v418\assetripper-export\ExportedProject`.
- **Ghidra 12.1.4:** `C:\Users\elpri\Downloads\BB_PC\ghidra_12.1.4_PUBLIC_20260921` (headless `support\analyzeHeadless.bat`); pipeline propio en `C:\Users\elpri\Downloads\ghidra_pipeline`; logs de flujo en `C:\Users\elpri\Downloads\BB_PC\analysis\freeplay-v411` y `freeplay-audit-v2`. **JADX:** `C:\Users\elpri\Downloads\BB_PC\tools\jadx` (jar headless-mcp) y `C:\Users\elpri\Downloads\jadx-1-5-5`. **Frida:** `C:\Users\elpri\Downloads\frida-server-16.2.1-android-arm64`, `C:\Users\elpri\Downloads\frida-gadget-14.2.14-android-arm.so` (Android; el juego Windows no usa frida). **REA** (rea-agents, MCP opcional): ver `~\.claude\mcp`.
- **APK/XAPK:** `C:\Users\elpri\Downloads\BB_PC\Beat+Battle+Full+Mod+Fight_6.0.6_APKPure.xapk`, `C:\Users\elpri\Downloads\BB_PC\6.0.6.zip`; versiones viejas en `C:\Users\elpri\Downloads\BB_PC\com.happy.game.beat.music.fight.android*`.
- **Logs de red/UI del juego real (hook BBPC-V4, cuenta real) — NUNCA leerlos enteros (5–9 MB):** `C:\Users\elpri\Downloads\BB_PC\LogReal606.txt`, `LogF.txt`, `LogAll.txt`, `LogUI.txt`, `LogPass.txt`, `LogShopown.txt`, `LogReport.txt`, `HTTP_BB.txt`; derivados en `C:\Users\elpri\Downloads\BB_PC\analysis\logreal606`, `network-v412`, `http-role-client-id-606`. Contratos: `C:\Users\elpri\Downloads\BB_PC\docs\network-contracts.md`. Resúmenes de UI/red: `C:\Users\elpri\Downloads\BB_PC\BB_PC fase Freeplay — UI y red observadas en LogReal*.md`.
- **Handoffs/mapas (leer por secciones, con grep):** `C:\Users\elpri\Downloads\BB_PC\BB_PC_HANDOFF_MIGRACION.md`, `C:\Users\elpri\Downloads\BB_PC\HANDOFF-BB_PC-20261105.md`, `C:\Users\elpri\Downloads\BB_PC\ROADMAP_BB_PC.md`, `C:\Users\elpri\Downloads\BB_PC\BBPC_HERRAMIENTAS_ASSETS.md`, `C:\Users\elpri\Downloads\BB_PC\AGENTS.md` (reglas del proyecto de Codex), `C:\Users\elpri\Downloads\BB_PC\docs\gameplay-map.md`, `C:\Users\elpri\Downloads\BB_PC\docs\checkpoint-actual.md`, `C:\Users\elpri\Downloads\BB_PC\docs\next-functions.md`, `C:\Users\elpri\Downloads\BB_PC\LOADING_SPINNER_NOTES.md`, `C:\Users\elpri\Downloads\BB_PC\REVIVE_PORT_NOTES.md`, `C:\Users\elpri\Downloads\BB_PC\BF_TICKET_LOTTERY_NOTES.md`, `C:\Users\elpri\Downloads\BB_PC\Notas418.md`.
- **Skills (`~\.claude\skills`):** `reverse-engineer-anything` (flujo RE: úsalo para binarios/bundles/APK), `ponytail` (cambio mínimo y seguro), `caveman`/`i-have-adhd` (respuestas breves). Cárgalos con la herramienta Skill cuando aplique.
- **Cuenta de prueba / API:** en Windows hace falta `PROBE_PROXY` (Psiphon) para CDN/API; el port habla con el servidor real (`RecoveredServiceClient*`). Catálogo en `%USERPROFILE%\AppData\LocalLow\DefaultCompany\BB_PC\nnwc_stages.json`.

## Política de tokens (obligatoria)
- Prohibido leer enteros: logs (`Log*.txt`, Player.log, Editor.log), `PORTING_NOTES.md`, dump.cs, `types.csv`, `comparison.json`, `*.md` >300 líneas, exports de AssetRipper. Usa `grep -n`/`Select-String` con patrón específico, `head`/`tail`, o Read con offset/limit.
- Si hace falta digerir algo grande (logs de Frida/red, handoff, decompilado de una clase), delega al **explorador (haiku)**: que lo transcriba/resuma con rutas y líneas, máx. 40 líneas. El agente principal y el obrero trabajan sobre ese resumen.
- Sin sondeos a ciegas: una build/prueba = una espera larga útil; no lances 10 consultas de estado.


## Material de referencia local (_ref) — dentro del proyecto
Carpeta `C:\Users\elpri\Downloads\BB_PC\unity\BB_PC\_ref\` (ignorada por git). El usuario descomprime ahí los zips que le da la sesión MCP; si falta algo, ejecuta `python _mcp_data\scripts\check_paths.py` y avisa.
- `_ref\MAPA_DEL_PORT.md` — mapa original↔port (SeasonPanel/VS, carga de bundles, endpoints, archivos del port). Léelo primero (secciones 1, 2, 4; la 5 con grep).
- `_ref\frida\FLUJO_BUNDLES_CDN.md`, `_ref\frida\RESUMEN_FRIDA.md` — resúmenes de los logs Frida (bundles CDN, HTTP, clics, UDP). Originales completos: `_ref\frida\LogReal.7z`, `LogReal606.7z`, `RealLoguwu.7z` (solo grep vía explorador). Ya existen sin comprimir: `C:\Users\elpri\Downloads\BB_PC\LogReal606.txt`, `LogF.txt`, `LogAll.txt`, `LogUI.txt`.
- `_ref\chat\INDEX.md` + `_ref\chat\logs_y_notas\*` — capturas JSON de la API, notas e informes de sesiones previas.

## Carpeta `analysis` (desorden de agentes anteriores)
`C:\Users\elpri\Downloads\BB_PC\analysis` tiene ~70 carpetas de Codex (integration-v41x, Freeplay-shop-v4.2x, p2-*, p3-*, v41x…): **ignóralas**, son versiones antiguas. Vigentes: `analysis\m0\dumps\6.0.6` (dump.cs/script.json), `analysis\logreal606`, `analysis\typetree` (+`typetree-comparison-5screens.md`), `analysis\t5`, `analysis\integration-v418\assetripper-export`, y `C:\Users\elpri\Downloads\BB_PC\docs\`. Lo que generes nuevo va en `C:\Users\elpri\Downloads\BB_PC\analysis\agent-reports\`.
