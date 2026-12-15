# Addressables: resolucion clave -> bundle -> pack (15-dic-2026)

## Hallazgo (corrige la premisa)
El original NO tiene catalogo remoto ni CDN de Addressables.
- `assets/aa/settings.json` (APK 6.0.6, Addressables 1.22.3): solo `AddressablesMainContentCatalog` = `{RuntimePath}/catalog.json` (local), sin hash/url remotos.
- Catalogo: 738 internalIds, 72 bundles `assets/aa/Android/*.bundle` (52 MB, dentro del APK), 173 prefabs direccionables.
- LogReal606: todas las cargas son `AssetBundle.LoadFromFileAsync("jar:file://...base.apk!/assets/aa/Android/...")`; 0 coincidencias de catalog/UpdateCatalogs. Ghidra: sin LoadContentCatalogAsync/RemoteLoadPath/UpdateCatalogs.
- Los bundles por URL+md5 (cover_res_pack, resource_pack) son otra via (SimpleAssetBundleManager -> `RecoveredUiPacks.Ensure`), ya portada.
- NO son Addressables (no los resuelve esto): `BeingSummonedPresenter` (MonoBehaviour en la escena de build `BeingSummonedRoom`, data.unity3d), `HugeKillConfigs` (ScriptableObject referenciado por escena/prefab), `RoleGodMode` (componente), `Texture/Node/HugeKill_*` (LegacyResourcesProvider = Resources). Su ruta es data.unity3d/sharedassets con `analysis\typetree_api`.
- Los 33 bundles locales (de 72) sin pack convertido eran la causa real de "sin prefab" (bossassaultdialog, lightdialog*, heavydialog2/3/10, otherdialog, dialog, basedialog, worldfactiondialog...).

## Implementacion
- `Tools/uipack/aa_index.py <catalog.json> <index.json>` -> `StreamingAssets/Recovered606/Addressables/index.json` (key, name, bundle, hash, deps).
- `Assets/BBPC/Runtime/RecoveredAddressables.cs`: `Resolve(key|nombre)`, `Ensure(key, cb(pack, scene))`. Busca el bundle en aa-v1 persistente, `StreamingAssets/Recovered606/Addressables/Android` (los 72 bundles, gitignored), `BBPC_AA_DIR`, APK/XAPK (`BBPC_APK` o `aa-v1/*.apk`; extrae bajo demanda). Convierte con UiPackWorker (roots = todos los prefabs del bundle; si falla reintenta solo con el pedido) a `ui-v1/<hash del nombre del bundle>` (misma clave que los packs existentes). Si el pack existente no trae el prefab, lo reconvierte. Motivo de fallo en `LastError` y log `[BBPC.Addressables]`.
- `RecoveredUiPacks`: `ConvertBundle` partido en `RunWorker`; nuevos `ConvertLocal`, `UiRoot`, `ConverterDir`, `Forget`.
- Driver: paso `aa <clave> [segundos]` (construye el prefab en la pagina VS).
- Uso: `yield return RecoveredAddressables.Ensure("BossAssaultDialog", (pack, scene) => RecoveredUiBuilder.Build(pack, scene, parent, cam));`

## Pruebas (Development Build, driver)
- BossAssaultDialog: convertido desde cero y mostrado (captura 20261215_172631_2.jpg), arte original, textos placeholder sin datos.
- SummonIntroductionDialogForBattle (pack d652b8af ya existente, ruta "reconvertir si falta"): log OK; no visible en captura (tapado por Boss).
- RoleChallengeDisplayDialog (lightdialog11): la 1a prueba fallo porque BattleBFTeamEditDialog (mismo bundle) tumba UiPackWorker (0xC0000005); con un solo root convierte (22 objetos). Con el reintento: RoleChallengeDisplayDialog convierte y se muestra (captura 20261215_173051_1.jpg, arte original; textos placeholder).

## Limites / pendiente
- BattleBFTeamEditDialog crashea UiPackWorker (arreglar en el worker).
- Tras el reintento el pack de ese bundle solo trae el prefab pedido; pedir otro del mismo bundle reconvierte (una vez mas) y sustituye el pack.
- Packs persistentes anteriores a la marca pad.v5 no se tocan aqui.
- Ningun call-site existente migrado a `Ensure`; los obreros deben llamarlo en vez de "sin prefab".
