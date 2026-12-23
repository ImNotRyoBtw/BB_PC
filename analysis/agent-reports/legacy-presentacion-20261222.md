# Legacy II (S29, season_theme 6): presentación en VS 1v1 — 22/23-dic-2026

Continúa `legacy-port-20261222.md` (reglas). Direcciones = VA de la 6.1 (Ghidra = VA + 0x100000). Sin declarar PASS.

## Qué traen los cuatro bundles (typetree completo)
| Bundle | md5 | Contenido |
|---|---|---|
| Resolución madness | `edf783980fffa3c826dc64944910722b` | `LegacyResolutionConfig`: normal = Attack (tipo 4, `S12MidEffectConfig`, 2,6 s), colección = Background (tipo 3) |
| Resolución corrosion | `2f5263cad59ad7fa4614adbdf951fa15` | Igual, ataque de 4 s |
| Barra madness | `df04f0875d0035506a7ce746f2ffa313` | Tipo 2 (dos sliders), marcos animados, rótulo, `PkDisplayConfig` (cofre) |
| Barra corrosion | `0ad5db482eb0508172a665320fbd9d0e` | Igual |

No hay acciones NPC ni Defense en ninguno: no se portan; si llega una, se registra en el log.

## Reglas aplicadas
- **Flujo**: ExecutePk 0x28458E0 → StopLegacySettlement 0x282E840 → cofre 1 s → acciones sin esperar → 0,5 s → fin. Empate: nada. `action_type` no se consulta. El config se busca por la URL de `win_animation` (LoadWinAsset 0x277FAB8).
- **Varias resoluciones** (`PKPhaseModelV2.Info` 0x299BCF4): estrategia 0 = la primera; 1 = la de la facción del ganador (Boss −1, BF 1).
- **Fondo**: solo si el bundle del rol del ganador trae `effect_config` con `seasonID` igual a la temporada (0x282C6B4). Comprobado en CDN: siete roles S29 traen 29; cuatro anteriores no lo traen.
- **Rol del perdedor** (`RoleEntryAnim.DealTransfer` 0x265C6D0): color = auxiliar × original, material clonado + parámetros transferidos, `_UVRect`, posición (x invertida a la izquierda), rotación y escala. Al acabar la animación se destruye el prefab y el tinte sigue durante GhostTime.
- **GhostTime**: AppConfig `ghost_duration`; 20 s por defecto. El vídeo cuadra con 20 s; el valor del servidor no se encontró.
- **Anillo** (SkillTimer, level11): fondo `maojindudinew`, relleno `shujindut` (264), icono del config, sobre la etiqueta de la víctima.
- **Barra por fase**: la manda el `pk_bar` de cada fase; el cliente no elige. En el vídeo: fase 1 madness, fase 2 corrosion.
- **Solape**: el estado de una víctima sigue mientras empieza y se resuelve la fase siguiente (cada lado tiene su víctima). Un ataque nuevo sobre el mismo lado sustituye al anterior.

## Archivos
- `RecoveredLegacyPresentation.cs` (nuevo): carga, fondo, ataque, anillo. Solo 1v1 con tema 6.
- `RecoveredEntryEffectPlayer.cs`: modo víctima, malla Quad, SortingGroup, sprites de partículas.
- `RecoveredPkSliders.cs`: gancho en ExecutePk y carga; barras incluidas en la build. `RecoveredRoomBattle.cs` no hizo falta tocarlo.
- `RecoveredRolePresentation.cs`: evento `BeforeRender` antes de `camera.Render()`.
- Shaders `BBPCS29SpreadingMist`, `BBPCS29BackgroundFog`, `BBPCS29CorrosionParticles`, `BBPCSpritesOverlay` (traducidos del GLSL de los bundles).
- `tools/freeplay/EntryEffectWorker.cs` (fuera de git; el exe sí está versionado): modos `legacy` y `roleeffect`; `UVModule.sprites`; corte de SpriteMask (`m_MaskAlphaCutoff`).
- `StreamingAssets/Recovered606/{Legacy,PkBars}` (9,4 MB).
- Simulación: `tools/legacy/make_legacy_sim.py` → `vsmatch sim s29pka` (boss: pierde y gana) `s29pkb` (BF: gana y pierde) y `s29pkc` (boss: pierde las dos). Marcadas con `_simulacion`; URLs ficticias, md5 reales.

## Fallos encontrados al probar
1. Las 16 caras del fondo no salían: el conversor no exportaba las partículas en modo Sprites.
2. La máscara rosa del rol parpadeaba. `RecoveredRolePresentation.Sample` cambia el sprite y renderiza en la misma llamada; `_UVRect` se escribía después, un fotograma tarde. Ahora se escribe en `BeforeRender`. En el vídeo la máscara sigue al rol en todas las poses.

## Pruebas en el Player (23-dic, build de las 05:16, capturas verticales)
Vídeo de referencia: `analysis/phone-6.1-20261222/vs1_1.mp4` (72-80 s madness, 119-139 s corrosion). No va a git: muestra el apodo.

| Prueba | Visto |
|---|---|
| `s29pka` (izquierda, tipo 2; pierde y gana) | Barra de dos sliders con rótulo LEGACY II, cofre, motosierra, textos, tinte rojo, anillo; en la segunda, corrosion sobre el rival mientras el tinte propio sigue. Máscara presente en las 42 capturas de dos ráfagas (67,4-68,0 s y 72,0-72,6 s) |
| `s29pkb` (derecha, tipo 1; gana y pierde) | Barra de un slider, ataque en espejo, sin fondo al ganar con skin de S28, fondo al ganar el rival, un anillo por lado |
| `s29pkc` (el rival gana las dos, como el vídeo) | Mismo lado dos veces: el rol recupera su aspecto, recibe el segundo ataque y al final queda normal. En esta prueba los cuatro bundles se convirtieron dentro del juego desde `transport` |

Orden y tiempos como en el vídeo: cofre, explosión, niebla, caras, máscara al aclararse la niebla y anillo a los 4 s.
En las capturas de antes de esta build faltan arreglos: las de 01:17-01:22 no tienen caras y la de 01:28 aún pierde la máscara.

**Sonido**: cada ataque trae un `AudioSource` `Sound0` (playOnAwake, sin bucle; volumen 0,8 madness y 1,0 corrosion) con `GroupedAudio` 17500 (MidEffect). El port no tiene AudioMixer: el grupo solo obedece al interruptor SE. Los fondos no traen audio. El log registra `audio: Play` con `mute=False` en los seis ataques de las tres simulaciones, pero **nadie lo ha escuchado**.

### Comprobaciones pedidas de VS humano, con la misma build
- `vsmatch sim s29` completa: notas y rol del rival, aro gris de tecla (tenue, también en los holds), marcador y pantalla de victoria (2000-1557). El reporte queda bloqueado por botplay.
- `vs1210` no arranca solo: necesita `BBPC_SIM_DIR` y una canción de Freeplay ya abierta (`RecoveredTestDriver.cs:184`). Para una partida completa, `vsmatch sim`.
- Rival que suelta un hold antes (copia temporal de la grabación con `ts_hit_end` adelantado): su rastro desaparece al soltar, puntúa menos (1020 frente a 1044 a los 97,9 s) y mi combo es el mismo (685).
- Holds de los dos en la misma tecla a la vez: **no se pudo probar**. Ninguna de las 10 cartas en caché que se pudieron abrir tiene ese caso.
- `RecoveredCachePrune`: sin errores en las cargas.
- Notas falladas en Freeplay (Twiddle Finger, sin botplay): **solo a medias**. Una flecha fallada sigue bajando por debajo de los receptores, pero la canción es densa y el jugador muere a los 1,56 s, así que no se vio el reciclaje ni se comparó juicio y combo. "Hug Me" no está en el catálogo de la cuenta. No se envió ningún reporte.
- Copos en vez de monedas (4f08823): **sin comprobar**; el commit es posterior al arranque de esta build, y en las capturas sigue la moneda dorada.


## Diferencias y pendientes
- No visto nunca: un 1210 real de S29 con fases PK. Las fases son simuladas; del camino en línea falta la descarga con una URL real (la conversión sí se ha probado).
- Sin portar: NPC y Defense (no están en los bundles) y 3v3 (`TeamLegacyController`, fuera del encargo).
- Con la temporada viva en tema 6, las simulaciones de S28 no enseñan su `GeneralKillEffect`: su `win_animation` no es un `LegacyResolutionConfig`. Usar `BBPC_FORCE_THEME=2`.
- `EntryEffects/godentry` se convirtió antes de arreglar el corte de SpriteMask y sigue con valor nulo; habría que regenerarlo. No se ha tocado.
- El efecto de muerte de S28 no se ha vuelto a probar tras los cambios en `RecoveredEntryEffectPlayer` y `RecoveredRolePresentation`.
