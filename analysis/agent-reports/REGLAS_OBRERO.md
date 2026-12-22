# Reglas comunes de los obreros (léelas enteras)

## Zona y git
- Repo: C:\Users\elpri\Downloads\BB_PC\unity\BB_PC. Responde en español y breve. Nunca digas PASS.
- Zona MCP ABIERTA (usuario, 22-dic): puedes corregir, mejorar, optimizar y añadir cosas en conversor/roles/video/manifest cuando sea necesario, sin pedir permiso, documentándolo en tu informe.
- Toca solo tus archivos. Haz `git add <tus archivos>`, NUNCA `git add -A`.
- Pie de commit: "Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>".

## Build y pruebas
- Lock de build OBLIGATORIO: solo el atomico `bbpc_build.lockdir` (seccion "Lock ATOMICO" mas abajo). Nunca dos BB_PC.exe a la vez.
- Usa pocos shells y nada de bucles de polling. Una prueba = un comando foreground con timeout ≥ 900000 ms. Comprueba `df -h /c` antes.
- Comando de prueba (capturas VERTICALES, proporción real):
  `BBPC_SHOT_ASPECT=1 python C:\Users\elpri\Downloads\BB_PC\tools\handoff\bbpc_cli.py test "wait 60; wait 60; wait 60; wait 60; wait 60; wait 60; click X Y; wait 10; shot; ..." --rebuild --max 900`
  - Las capturas salen ~444x960. Los clics van en coordenadas de 1280x720: x_click = x_captura/444*1280 e y_click = y_captura/960*720.
  - Ejemplos: VS ≈ (390,697), tienda ≈ (900,697).
  - Pasos del driver (RecoveredTestDriver.cs): wait, shot, click, drag, scroll, openpass, passscroll, role…
- POST reales (reclamar, comprar, tirar, equipar): NUNCA en pruebas. Pon el log `[BBPC.X] POST ... body=` antes de cada uno.

## Fidelidad (el usuario rechaza lo inventado)
- Nada de placeholders creados por código. Si no puedes portar algo con sus assets originales, deja el botón sin acción (como mucho un log) y documéntalo.
- Fuentes de verdad:
  - Ghidra (solo grep/offset): C:\Users\elpri\Downloads\TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp
  - Bundles originales: C:\Users\elpri\Downloads\BB_PC\analysis\aa_android\ (lightdialogN, heavydialogN, vspass*, summondialog…) y UI base data.unity3d/sharedassets* (typetree en C:\Users\elpri\Downloads\BB_PC\analysis\typetree_api).
  - UiPackWorker (W\tools\uipack; compílalo desde ahí; dependencias con BBPC_UI_DEPS) convierte prefabs a pack.
  - Textos: tabla de localización spanish(es) del port.
- ANTES de terminar, compara cada captura tuya con la foto original equivalente (mismas proporciones) y lista en el informe las diferencias que sigan.

## Cierre
- Entrega el informe (SubagentHandback) antes del turno 100, con un commit WIP previo.
- Copia la build: `cp -rf "$TEMP/bbpc_mcp/build/." C:/Users/elpri/Downloads/BB_PC/Builds/claude-latest/`
- Informe de ≤25 líneas, punto por punto: qué cambió, qué se vio en la captura y qué difiere aún.

## Herramientas extra de RE
- El Ghidra legible ya trae los literales inline: grep de la clave o ruta (p. ej. "use_diamonds_levelup") sobre `1_GHIDRA_legible_Assembly-CSharp` lleva a quien la usa.
- `C:\Users\elpri\Downloads\BB_PC\analysis\m0\dumps\6.0.6\stringliteral.json` (1,5 MB, 17 555 literales con dirección): lista completa de claves i18n, rutas de API y claves Addressable. Grep de un patrón (p. ej. `"/beatmusic/`), nunca leerlo entero.
- `script.json` (108 MB, en la misma carpeta) mapea VA → método/firma. Úsalo para resolver direcciones sueltas (FUN_xxx, trazas de Frida) con grep de la dirección. NUNCA lo leas entero.

## Ajustes del usuario
- Las pruebas comparten PlayerPrefs con el usuario (HKCU\Software\DefaultCompany\BB_PC). No pulses los ajustes (engranaje). El 30-nov un clic de prueba dejó la música apagada (BGM=0). Si un clic tuyo cae ahí, avisa.

## Lock ATÓMICO (desde 30-nov tarde; sustituye al lock de archivo)
El lock de archivo tenía carreras: dos obreros lo creaban a la vez y se pisaban pruebas.
- Para coger el lock: `mkdir "$TEMP/bbpc_build.lockdir" 2>/dev/null && echo <nombre> > "$TEMP/bbpc_build.lockdir/owner"`.
  - Si el mkdir falla, otro obrero lo tiene: espera y reintenta. Antes de cada reintento haz una espera larga (sleep 300 en foreground, no en background).
  - Antes de esperar, mira si el dueño sigue vivo: si no hay Unity.exe ni BB_PC.exe y el owner tiene más de 40 min (ls -la --time-style=+%H:%M), es un lock huérfano. Avisa al coordinador en vez de borrarlo tú.
- Para liberarlo: `rm -rf "$TEMP/bbpc_build.lockdir"`, solo si el owner es tuyo.
- No dejes shells esperando en background: al terminar tu encargo no debe quedar ningún proceso tuyo vivo.

## Prohibido medir o adivinar lo que está en el original (2-dic)
Colores, tamaños, tiempos, posiciones, textos, curvas o animaciones NUNCA se miden en una foto ni se adivinan. Siempre salen de alguna de estas fuentes:
1. **Prefab o typetree:** UnityPy en `C:\Users\elpri\Downloads\BB_PC\analysis\typetree_api`, sobre los bundles de `analysis\aa_android` o la UI base `data.unity3d/sharedassets*`. Da los Color, RectTransform, Animator/clips y campos de MonoBehaviour.
2. **Código:** Ghidra legible, más `dump.cs`, `script.json` y `stringliteral.json`.
3. **Red:** logs reales (`LogReal606`, `HTTP_BB`, `uploads\logs_frida_v2\LOG_NET_v*.txt`) y el APK original.
Las fotos solo sirven para COMPARAR el resultado. Si de verdad no está en ninguna fuente, dilo en el informe como "no encontrado" en vez de rellenarlo.
4. **Si el Ghidra legible no basta** (por ejemplo, la decompilación sale como basura):
   - **Ghidra local headless:** `C:\Users\elpri\Downloads\BB_PC\ghidra_12.1.4_PUBLIC_20260921\support\analyzeHeadless.bat`, con el pipeline de `C:\Users\elpri\Downloads\ghidra_pipeline`, para re-decompilar una función concreta.
   - **Lado Java del APK:** JADX en `C:\Users\elpri\Downloads\BB_PC\tools\jadx` o en `C:\Users\elpri\Downloads\jadx-1-5-5`.
   - **APK:** `C:\Users\elpri\Downloads\BB_PC\6.0.6.zip` y el `.xapk`.

## Regla de copia (5-dic)
- Copiar a Builds\claude-latest SOLO mientras tienes el lock (antes de borrarlo): si no, otro obrero vacía %TEMP%\bbpc_mcp\build y la copia queda a medias. Agrupa varios cambios por compilación.
- Árbol compartido: NUNCA dejar en Assets código que no compile (rompe la build de todos). WIP que no compila → _mcp_data\wip\ hasta que compile.

## Búsquedas grandes (6-dic, usuario)
- Para leer mucho (logs Frida, dump.cs, Ghidra extenso) pide al jefe un explorador (haiku) en tu informe o haz greps muy acotados; la RE que necesites para implementar la sigues haciendo tú.
- RAM del portátil: 5,7 GB. Máximo 2 obreros a la vez; nada de bucles/procesos de espera extra; cierra BB_PC.exe tras cada prueba.

- (11-dic) El lock bbpc_build.lockdir es obligatorio también para CUALQUIER `bbpc_cli.py test` (sin --rebuild): driver, Player.log y build se comparten en %TEMP%/bbpc_mcp. Dos pruebas a la vez mezclan pasos y capturas.
- (11-dic) `bbpc_cli.py build` BORRA %TEMP%/bbpc_mcp al terminar: para copiar a Builds/claude-latest compila con `test "wait 10; shot" --rebuild` y copia antes de soltar el lock. Disco C: al 96%: no dejes copias ni descargas grandes en TEMP.

- (11-dic) Arranque online medido: la home queda usable ~6-8,5 s tras abrir BB_PC.exe (antes 9-10 s; `wait 240` es muy conservador). Para `play` con driver se recomienda `wait 40` como minimo; no probado de extremo a extremo (si sale 'catalogo propio aun no recibido', sube a 60-90).

## Ajustes 22-dic
- Un solo proceso pesado a la vez en toda la maquina (Unity, BB_PC, Ghidra headless, cargas grandes de UnityPy): todos usan el mismo lock `bbpc_build.lockdir`.
- Informes SOLO en `analysis/agent-reports/` del repo; 1-3 lineas al final de `analysis/agent-reports/ESTADO_PORT.md`.
- No cierres procesos que no hayas abierto tu (javaw.exe es del usuario).
- Partidas reales de VS: el usuario autorizo (22-dic) 1-2 partidas 1v1 con la cuenta del port y botplay, solo para grabar datos Legacy; las juega SOLO el agente de Legacy. Los demas: simulador y GET. Auids y tokens siempre redactados.
- Builds solo en `Builds\claude-latest`, nunca carpetas nuevas.
