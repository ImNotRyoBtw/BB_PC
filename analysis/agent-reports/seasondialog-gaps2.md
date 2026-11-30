# SeasonDialog gaps 2 (Beat God icono, salto de línea, ParticleSystem)

## 1. Icono Beat God (800) = cuadrado blanco + "500"
- Sprites existentes: Assets\BBPC\Resources\Recovered606\Sprites\RankIcon_1-1..6-4 (sin nivel 550→6-x, 500→5-x), RankIcon_7 (600), RankIcon_8 (700), RankIcon_9 (800). RankIcon_9.png es correcto (halo + esfera + manos, visto).
- Port (RecoveredSeasonDialog.cs:136 y RecoveredVsHome.cs:79-85): RankIconName(800)="9" → Resources.Load RankIcon_9. Lo asigna al Image raíz de RankImageComponent y lo oculta (enabled = rank<800); luego activa GodImage.
- Original (Ghidra _global\RankImageComponent.c, SetSprite VA=0x2C33CF4): Image raíz enabled = rank<800; GodImage SetActive(799<rank); si rank>=800 RETURN sin tocar sprite. Es decir, el original NO asigna RankIcon_9 a Beat God: usa los sprites del propio prefab GodImage.
- Prefab (analysis\typetree_api\out\base_seasonpanel.txt ~l.344-349, RankImageComponent{rankImage, beatGodObj=GodImage, numText}): GodImage tiene Image con m_Sprite "<ext Sprite 9-x>", hijos HandsImage "q-s", BallImage "9-q" (externos, referencias a sprites de otro asset).
- Causa probable del cuadrado blanco: los sprites 9-x / q-s / 9-q NO están exportados en Recovered606\Sprites (grep: no existen) → Image sin sprite = blanco. No verificado en Unity (UnityPy no disponible con -I; no se leyó el bundle).
- "500": RecoveredSeasonDialog.cs:144 usa rank_num o 500 (default del original RankImageComponent.SetText). Es correcto si rank_info.rank_num viene vacío; no es el icono.
- Falta/origen: exportar sprites 9-x, q-s, 9-q (y el resto de hijos de GodImage) del asset que referencia el prefab (UI base: data\assets\bin\Data\data.unity3d → sharedassets3; typetree con scripts\dump_hier.py + resolver externals con SF=). Alternativa mínima: no usar RankIcon_9 en el root para 800 (el original no lo hace).

## 2. Salto de línea "Micrófono de / Diamante - IV"
- Cadenas i18n (Assets\BBPC\Resources\Localization606\es.json, rank_Diamond = "Micrófono de Diamante"): sin NBSP (U+00A0) ni "\n". Espacios ASCII (0x20).
- Original (Ghidra _global\RankHelper.c GetRankI18NText VA=0x272BCDC, separador literal " - " ASCII): mismo texto y separador que el port (RecoveredSeasonDialog.cs:125). No hay diferencia de cadena.
- Por tanto la diferencia es de layout: fuente, tamaño best-fit o ancho. Port: Text NameText 380x80, bestFit 20–40 (ver log "[BBPC.SeasonDlg] RankNameText" en RecoveredSeasonDialog.cs:153: incluye font, size, rect).
- Hipótesis: la fuente del port (fallback/extFonts) tiene glifos más estrechos o el best-fit elige otro tamaño; con "Micrófono de Diamante" cabiendo en una línea, el wrap cae antes de "-".
- Cambio mínimo propuesto (no aplicado; zona MCP/UI): comparar el log de RankNameText con la fuente del prefab (typetree NameText m_Font). Si solo hace falta igualar el corte: "Diamante - IV" solo en RankName (rango<600) fuerza "Diamante - IV" a una línea. Esto es un parche visual; el correcto es fuente/tamaño del prefab.

## 3. ParticleSystem / RankEffectController
- Port: NO hay runtime de ParticleSystem. Grep en Assets\BBPC\Runtime: solo comentarios ("No portado: particulas de RankEffectController", RecoveredRecordDialog.cs:14, RecoveredSeasonDialog.cs:16/148). RankEffectController solo activa el hijo "1..4" según rango (400→1, 500/550→2, 600/800→3, 700→4); los ParticleSystem no se crean.
- Original: Ghidra _global\RankEffectController.c (2 funciones, 4633 bytes; TryActivityEffect). Zona MCP: solo informado.

## Resumen
- Icono 800: falta exportar sprites hijos de GodImage (9-x, q-s, 9-q); el original no usa RankIcon_9 para >=800.
- Salto de línea: cadena idéntica; es layout (fuente/bestFit); comparar con prefab NameText.
- Partículas: no hay runtime ParticleSystem.
