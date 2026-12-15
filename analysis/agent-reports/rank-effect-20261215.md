# Escala del efecto de rango (15 dic 2026)
Fuente: typetree data.unity3d (UnityPy, UIParticle.m_Scale3D.x; script en el scratchpad, equivalente a analysis\typetree_api\scripts).
| Escena (level) | RankEffectController | god Partical |
|---|---|---|
| BossFight sala/carga/end (13,14,16,27) | 80 | 100 |
| WorldBoss Loading (17), RoomEnd (sharedassets18) | 80 | 100 |
| TeamVs Loading (21), End (sharedassets23/26) | 80 | 100 |
| Trial/CorruptInfoCell (GodLoad*, level7/10/14/21) | 80 | 100 |
| VS Loading (level10 Canvas30 RoleRankInfo) / VS Result (level9) | 100 | 100 |
| VersusPanel RankBar (sharedassets3) | 150 | 150 |
| VersusPanel PreSeasonRankPanel | 500 | 350 |
Aplicado: WB Loading/End, TeamVsMatch/End, TrialLoading = 80f; VsLoading = 100f (antes 150 por defecto). VsHome/RankChange/MasterChange/SeasonDialog/Record no tocados (RankChange/MasterChange usan 150 por defecto; su prefab no se midio).
Partical god (ball, rank>=800): original 100 en todos salvo VersusPanel (150/350); ApplyGodParticles solo se llama desde SeasonDialog (no portado en cargas/resultados).

## Verificacion
- Build --rebuild compilo y corrio con BBPC_FORCE_RANK=550 (nodo "2"). Log `[BBPC.RankFx] effects/2 ... particulas=24`. Capturas _mcp_data\shots\20261215_031729_2.jpg (WorldBoss Loading sim `wbsim`): iconos de rango con brillo contenido, proporcionado (sin halo gigante como con 150). Son capturas a escala de pantalla completa, no de cerca.
- NO verificado: VS loading (`vsload` quedo tapado por el popup de check-in), TeamVs, RoomEnd, comparacion con captura original (no hay foto de corona en _ref).
- Foco/clics: NO probado. El driver hace clics via EventSystem (no Input.GetMouseButton), no hay inyeccion de teclado/raton real; probar clics en carriles exigiria SendInput real sobre el escritorio del usuario (no hecho).
