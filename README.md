# BB_PC — port nativo para Windows de Beat Battle 6.0.6

Port por ingeniería inversa de **Beat Battle (Beat Music) 6.0.6** (Android, Unity IL2CPP) a un proyecto Unity para Windows x64.
El objetivo es la **fidelidad**: cada comportamiento sale del decompilado (Ghidra/dump.cs), del typetree real de los bundles o de logs de red reales, no de suposiciones.

> Proyecto personal de preservación/estudio. Las canciones y personajes se descargan del CDN oficial y se convierten en local. **Ojo:** `Assets/StreamingAssets/Recovered606/UiPacks` sí incluye arte de UI ya convertido desde el APK (≈7 200 archivos) para que el proyecto compile sin el APK.

## Qué funciona

| Área | Estado |
|---|---|
| Freeplay | Catálogo real, descarga de canciones, conversión de stages (sprites, animaciones, partículas, vídeo de fondo), chart `.bpm`, juicio de notas igual al original (75/100/150 ms, holds ±150/±60) |
| VS 1v1 online | Emparejamiento, carga, partida por UDP/WS real, PK, plataformas por rango, resultado con recompensas, reliquias y barra de diamantes |
| Sala privada | Crear/unirse, invitaciones, partida, emojis |
| BossFight | Sala, emparejamiento con replays, partida real (1040→1131), resultados, Boss Assault (vista) |
| WorldBoss / 3v3 / Trial | Flujo completo en simulación con respuestas grabadas; Trial con el rol del maker y kill divino |
| Tienda, pase, misiones, check-in, eventos (ruleta Halloween), Summon, leaderboards, amigos, clan | Pantallas originales convertidas desde los bundles |

Pendiente y detalle de cada área: [`ESTADO_PORT.md`](analysis/agent-reports/ESTADO_PORT.md). Para retomar el proyecto: [`CONTINUAR.md`](analysis/agent-reports/CONTINUAR.md).

## Cómo funciona

```
APK / CDN ──► bundles Android ──► workers de conversión (tools/) ──► packs (PNG + JSON) ──► runtime Unity (Assets/BBPC/Runtime)
                                                                                         ▲
                       API HTTP + WebSocket + UDP del servidor real ─────────────────────┘
```

- **Runtime** (`Assets/BBPC/Runtime/Recovered*.cs`): reconstrucción de pantallas, partida y red. Los comentarios citan la dirección Ghidra de cada comportamiento.
- **Conversores** (`tools/`): `StagePackWorker` (stages), `UiPackWorker` (UI/diálogos), `EntryEffectWorker`, `StageParticleWorker`, `GamePadWorker`, `StickerWorker`. Se compilan con mcs y su `.exe` va en `Assets/StreamingAssets/Recovered606/`.
- **Addressables**: el original solo usa un `catalog.json` local del APK; `RecoveredAddressables` resuelve un prefab por clave y convierte su bundle al pedirlo.
- **Simulación**: `Assets/StreamingAssets/Recovered606/Sim/` contiene respuestas reales grabadas para probar modos online sin tocar el servidor.

## Compilar y probar

Requiere **Unity 2022.3.62f3** (Windows, Mono) y Python 3.

```bash
# compilar + lanzar + driver de pruebas (capturas en _mcp_data/shots)
python tools/handoff/bbpc_cli.py test "wait 240; botplay on; play SID AID timeout=200 start; wait 30; shot" --rebuild
```

El driver (`RecoveredTestDriver.cs`, solo en Development Build) tiene pasos para cada modo: `vssim`, `bossopen`, `bossmatch`, `trialsim`, `wsinject`, `aa <clave>`, `audit`…
Variables útiles: `BBPC_SHOT_ASPECT=1` (capturas verticales), `BBPC_BOSS_SIM=1`, `BBPC_BOSS_MATCH_REAL=1` (partida BossFight real, solo dev).

## Estructura

| Ruta | Contenido |
|---|---|
| `Assets/BBPC/Runtime` | Código del port |
| `Assets/BBPC/Core` | Núcleo sin Unity (reloj de audio, juicio, puntuación) |
| `Assets/StreamingAssets/Recovered606` | Conversores compilados, packs UI propios, datos de simulación |
| `tools/` | Fuentes de los conversores y scripts de extracción |
| `analysis/agent-reports` | Informes de cada tarea (evidencia, qué se portó y qué no) |
| `_mcp_data` | Notas de porting y respuestas de servidor grabadas |
| `.claude/agents` | Definiciones de los agentes usados para el desarrollo |

## Reglas del proyecto

- Nada inventado: sin evidencia (Ghidra, typetree o log real) no se porta; se documenta como pendiente.
- Las acciones online que cambian estado van en *dry-run* salvo autorización explícita.
- No se suben credenciales ni logs crudos de red (`raw*.txt` está en `.gitignore`). Las respuestas grabadas de `Sim/` y `_mcp_data/server_replies` conservan IDs de juego de la cuenta de pruebas.
