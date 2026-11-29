# SeasonDialog: gaps 7-10 (original vs port) - 29-nov-2026
Solo lectura. Fuentes: Ghidra _global\RankEffectController.c (VA 0x272A450), _global\RewardBar.c, Pages\MainRoom\Reward\StarBoosterPresenterWithName.c, pack.json (escenas), RecoveredSeasonDialog.cs, RecoveredRarity.cs, RecoveredUiBuilder.cs:86.

(7) Brillo giratorio por rango
- Es un RankEffectController (script en RewardBar, scene RewardBar del pack). Hijos "1".."4" con ParticleSystem (MagicDust, Dust, OrbGlow). No es el brillo de misiones.
- Mapeo Ghidra TryActivityEffect: 400 -> "1" (platinum); 500 y 550 -> "2" (diamond); 600 y 800 -> "3" (master/BeatGod, el giratorio); 700 -> "4" (legend, con OrbGlow+Dust).
- Port RecoveredSeasonDialog.cs:150 activa el hijo correcto, pero el contenido es ParticleSystem y el port no tiene runtime de partículas (pendiente 2 de CLAUDE.md). Resultado: no se ve brillo.
- Pack: objetos "1","2","3","4" con scripts ["ParticleSystem","ParticleSystemRenderer"], "MagicDust" bajo cada uno (transformId t6204854791932737054, t6039700472860359734, t8179380477374154448, t-422845036408394387). No he confirmado si el giro viene de un módulo rotation del ParticleSystem (no lo he leído del typetree).

(8) Letra "S"
- Viene de rarity_v2 del rol (rank_rewards[].reward.role). Ejemplo en seasonnn_R.txt: rarity 5, rarity_v2 20 (bf_s28_bird, bf_s28_nikku...).
- Nodo: BFCover/RarityIcon (RawImage/Image, sprite inicial "r"). RecoveredRarity.cs:23-24: v2 20 -> bg "2k", icono "s".
- Causa en port: el pack NO contiene sprites "s", "1k", "2k", "3k", "u" (búsqueda en pack.json solo devuelve "r" y "bk"). RecoveredRarity.Find devuelve null -> icon.enabled=false y bg sin cambiar. Comentario de RecoveredBattleTeamDialog.cs:42 dice que estos sprites viven en sharedassets3, no en el bundle. Hipótesis fuerte, no probada en Player.

(9) "Micrófono de diamante" en dos líneas
- Prefab NameText (cell de recompensa): text bestFit=true, minSize 10, maxSize 22, horizontal 0 (Wrap), alignment 1, layoutElement sizes -1. En KeepsakeRewardBar: size 40, bestFit, minSize 10, maxSize 40, lineSpacing 1.1, alignment 4.
- Port: RecoveredUiBuilder.cs:86 copia bestFit/min/max/horizontal del pack, así que la config es igual. RecoveredSeasonDialog.Cell (líneas 200, 185-205) solo cambia nm.text y activa el nodo; no reajusta. No he encontrado la causa exacta (posible: el texto se refit antes de tener el rect/activo, o el nodo de bonus usa la escena KeepsakeRewardBar que el port no construye). Pendiente de probar en Player.

(10) Icono Star Booster "x0"
- Objeto "StarBooster" (sprite "jiasuka_7579631514268908894", script Pages.MainRoom.Reward.StarBoosterPresenterWithName) bajo Reward > KeepsakeRewardBar. Hijos del mismo padre: BFCover, Diamond, StarShield, DecorCover, Obtained.
- Campo de /season: "star_boost": {"count": 317} (seasonnn_R.txt, raíz data). Es el contador del usuario, no el bonus de la barra.
- StarBoosterPresenterWithName.RefreshRewardDisplay (VA 0x295DC30) está vacío en Ghidra; el texto/sprite gris-color se decide en _global\StarBoosterPresenter.c (16 funciones, 32 KB, no leído). Sprites gris/color: no localizados en el pack (solo aparece "jiasuka").
- Port: RecoveredSeasonDialog.cs no referencia StarBooster, Booster ni bonus_point; RecoveredVsHome.cs:92 oculta StarBoosterPresenter. Keepsake está off (línea 93).

Qué cambiar en el port
- 1. Exportar/cargar sprites "s","1k","2k","3k","u","ex1..6" desde sharedassets3 (no están en el pack) y aplicarlos en RecoveredRarity.Apply.
- 2. Verificar que RarityIcon de cover se active en tipo 2 (RecoveredSeasonDialog.cs:202) tras cargar sprite.
- 3. Portar runtime de ParticleSystem (o sustituir por animación) para RankEffectController "1".."4" (pendiente 2).
- 4. Confirmar si el giro es módulo rotation del ParticleSystem en el typetree del bundle.
- 5. Revisar bestFit en NameText de bonus: forzar refit tras activar el nodo (Canvas.ForceUpdateCanvases).
- 6. Leer StarBoosterPresenter.c (_global) para la regla gris/color y texto "x N".
- 7. Portar el bloque StarBooster del KeepsakeRewardBar usando star_boost.count de /season.
- 8. Confirmar en Player la barra de bonus points (no encontrada en RecoveredSeasonDialog.cs).
