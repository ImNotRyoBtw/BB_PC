# Revisión 1B: personajes, cámara, partida normal y VS contra Ghidra (23-dic)

Detalle método a método: `1B-personajes-vs.tsv` (425 métodos, los mismos que dump.cs 6.0.6 para estas clases y sus anidados).

| Clase | IGUAL | CORREGIDA | DISTINTA | FALTA | DUDA | NO APLICA |
|---|---|---|---|---|---|---|
| GameRoleAnimationPresenter | 12 | 16 | 0 | 0 | 0 | 10 |
| GameCameraPresenter | 2 | 3 | 0 | 0 | 0 | 2 |
| CountdownSpritePresenter | 18 | 0 | 0 | 0 | 0 | 0 |
| PrefabsList | 7 | 1 | 0 | 0 | 0 | 8 |
| VSRoleAnimationPresenter | 41 | 5 | 0 | 1 | 0 | 49 |
| FightPrefabsList | 5 | 1 | 2 | 0 | 0 | 1 |
| PlayRoomResultNodes | 8 | 2 | 0 | 0 | 0 | 1 |
| VSPlayRoomPresenter | 77 | 3 | 1 | 0 | 0 | 21 |
| OnlineVSPlayRoomPresenter | 95 | 6 | 2 | 1 | 1 | 23 |
| **Total 425** | 265 | 37 | 5 | 2 | 1 | 115 |

## Corregido (de más a menos visible)
1. Canción normal: GF y BF por defecto o equipados (MatchTs), la GF ya no corta su canto, el rival repite la animación durante un hold, `bg_normal` cuando la canción no trae fondo, extras (`others`) desde el principio y cartel "Hit it! / Don't Hit!". `7b05895`
2. VS 1v1, Trial y 3v3: cámara propia del 1v1 (x 0/-1/+1 en 0,5 s, tamaño 5), sin GF, y los ambients de la canción no cambian personajes. `63de3fd`
3. Puntuación enviada de VS, 3v3 y WorldBoss: ahora es la del marcador (suelo 0 y tope en cada golpe). Antes se sumaban las cuentas y salía menos si se empezaba fallando. `a91787d`
4. VS y Trial: el icono de la barra de vida late con cada golpe. `ad7fb62`
5. BossFight y WorldBoss: se quita el BF de la canción, que sobraba junto a los jugadores, y jefe, fondo y GF cambian cada uno por su cuenta. `199b643`
6. BossFight y WorldBoss: las notas de cambio de rol pasan al siguiente personaje propio. `cce685d`
7. Sala privada: si el rival se va, sus notas siguen visibles. `cd80f31`
8. VS contra registro: 800 ms antes de la cuenta atrás, y nada si hay efectos de entrada (antes siempre 1000). `ad7fb62`
9. Registro de la partida VS: los fallos llevan el instante de la nota y el combo se apunta también al fallar. `08d6e37`

## Sin corregir
- FALTA: decoraciones de la sala privada o de clan dentro de la partida (`InstantiateBgByIndex` 0x2D6ACA8). El port solo las pone en la sala.
- FALTA: sincronización de monedas por red en 1v1 (`GetCoinCount` 0x2D3CCF0, `VSScoreChangePresenter`).
- DISTINTA: tres métodos de VS sin su parte de Coin Frenzy o gigantes S19 (0x2D36600, 0x2D3D820, 0x2D4EE80).
- DISTINTA: en BossFight y WorldBoss los compañeros se quedan en su primer personaje (0x2C0D2A8, 0x2A895AC).
- DUDA: umbrales para ocultar las notas del rival por latencia (0x2D3589C). El original los lee de la configuración del servidor; no hay captura con esas claves y el port usa los valores por defecto (150 ms, 5 malas, 1 buena).
- Marcados NO APLICA porque son de otra temporada o modo que el port no tiene: GodSlay/gigantes (S19), contador de combos (S13) y Coin Frenzy.

## Pruebas
Todo con botplay y partidas simuladas; ninguna partida real ni envío al servidor. Capturas en `_mcp_data/shots`.

| Prueba | Capturas | Visto |
|---|---|---|
| Canción mLV/mXb | `20261223_204835_1`, `205838_1..5` | Cartel "Hit it!", extras, GF y BF cantando, cámara |
| Canción 4M8/j6E (sin fondo) | `212624_1..3` | Sale `bg_normal` |
| `vsmatch sim s29` | `210745_6..7`, `214545_1..7` | Sin GF, el icono de vida crece con cada golpe, resultado 2000-1557 |
| `teamvs sim29` | `211517_1..4` | Igual que `20261222_213939` |
| BossFight simulado | `213815_1..4`, `215045_1..4` | Ya no está el BF de la canción que se ve en `20261222_220134_3` |

Sin ver en el juego: giro de la cámara del 1v1 (x ±1 en 0,5 s), cambio de personaje en BossFight/WorldBoss (el rol simulado solo tiene uno), WorldBoss y Trial tras los cambios, sala privada con el rival fuera, puntuación enviada cuando hay fallos, GF equipada propia, arranque del VS con efectos de entrada y repetición de la animación del rival en holds.

En el VS sin efectos de entrada, READY aparece con la página rota aún abriéndose (`214545_1`). La espera de 800 ms sale de Ghidra; no hay vídeo del original en ese caso (los que hay llevan efectos).

El fondo y los personajes ahora se mueven también durante la cuenta atrás (`SampleWaiting`): en el original su Animator sigue en marcha y solo el tic de Idle espera a que empiece la canción (0x2D11054). Por eso en BossFight el edificio morado, parado en las capturas del día 22, ya ha pasado de largo al empezar.

En la prueba de 3v3 salieron dos errores `[BBPC.Legacy] win_animation ... legacy_resolution_config count=0`. No se investigó la causa ni si ya salían antes.
