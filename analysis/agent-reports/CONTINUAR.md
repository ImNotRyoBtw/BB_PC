# Cómo continuar el port (23-dic-2026)

Guía corta para seguir sin la sesión que hizo esto: una persona, otra IA u otra cuenta. Detalle e historia: `ESTADO_PORT.md`. Reglas de trabajo: `REGLAS_OBRERO.md`.

## Jugar
`C:\Users\elpri\Downloads\BB_PC\Builds\claude-latest\BB_PC.exe`. No necesita Unity ni ninguna suscripción. Sí necesita internet: canciones, catálogo y online salen del servidor oficial.

## Compilar y probar
Unity 2022.3.62f3 con licencia activa, Python 3 y `pip install pillow mcp uvicorn`.

```
python tools/handoff/bbpc_cli.py build
python tools/handoff/bbpc_cli.py test "wait 240; vsmatch sim s29; wait 60; shot" --rebuild --max 700
```

- Las rutas del proyecto y de Unity están al principio de `tools/handoff/unity_mcp.py`: hay que cambiarlas en otra PC.
- La build sale en `%TEMP%\bbpc_mcp\build`; las capturas, en `_mcp_data\shots`.
- `BBPC_SHOT_ASPECT=1` da capturas verticales. Sin `--rebuild` se reutiliza la última build.
- Un solo Unity a la vez. Con 5,7 GB de RAM no caben Unity y otra tarea pesada.

| Modo | Paso del driver |
|---|---|
| VS 1v1 S29 / Legacy II | `vsmatch sim s29`; `s29pka`, `s29pkb`, `s29pkc` (el rival gana las dos fases) |
| 3v3 S29 / Legacy II | `teamvs sim29`, `teamvs sim29pk` |
| Trial, WorldBoss, BossFight | `trialsim`, `wbsim`, `bossmatch` con `BBPC_BOSS_SIM=1` |
| Rival humano local (UDP) | `tools/legacy/vs_human_sim.py` |
| Eventos | `holidaysim`, `holidayopen` |

Las variables `BBPC_*_REAL` envían peticiones reales que cambian la cuenta: no usarlas sin querer hacerlo.

## Si el juego se actualiza
1. **Error 38 "too lower version":** el servidor subió la versión mínima. Arranque con `BBPC_APP_VERSION=<versión nueva>`; si funciona, cambie el valor por defecto en `RecoveredServiceClient.AppVersion`.
2. **Temporada nueva:** mirar `season_theme` en `battle/season`. 6 es Legacy (S29). Un número nuevo necesita leer el binario nuevo: `VSSeasonModel.ThemeType` en el dump.
3. **APK nuevo:** Il2CppDumper da `dump.cs`; comparar con `analysis\m0\dumps\6.1`. Decompilar solo las clases que cambian.
4. **Efecto o cofre desconocido:** el móvil lo guarda en `Android/data/com.happy.game.beat.music.fight.android/files` (nombre = MD5 de la URL). Ver `cache-android-6.1-20261222.md`.

## Evidencia (fuera de git, no borrar)
En `C:\Users\elpri\Downloads\BB_PC\`:
- `analysis\m0\dumps\6.0.6` y `6.1`; `analysis\m0\ghidra-6.1`; decompilado legible de 6.0.6 en `C:\Users\elpri\Downloads\TODO_ordenado`.
- `analysis\phone-6.1-20261222`: capturas, dos vídeos y bundles de una partida real de S29. Muestra el apodo de una cuenta: no publicar.
- `LogReal606.txt` y similares: red del juego real. Contienen datos de cuenta: no publicar.

## Falta, por utilidad
1. **Partida real con el port en rango alto**, con fases PK de Legacy. Todo Legacy se ha visto solo en simulación.
2. **3v3 real de S29**: no hay captura. Se supone que usa los mismos efectos que 1v1.
3. **Evento `christmas_2026`** (abre hacia el 25-dic): reclamar e intercambiar envían el POST real y nunca se han probado.
4. **Legacy, tipos NPC y Defense**: sin bundles; aparecerán en la caché del móvil al jugar.
5. **Sonidos**: el registro dice que suenan; nadie los ha comparado de oído.
6. **Canciones**: re-auditar las que fallaban por tiempo de conversión (`_mcp_data/scripts/overnight_*`).
7. Lo abierto en cada informe con fecha 20261222 y 20261223 de esta carpeta.
