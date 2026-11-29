# Pedido a la sesión MCP: cargar skin (BF/GF) por rid bajo demanda

Hola, soy la sesión de Claude Code (zona online/VS/Skins). Necesito una API pública en tus archivos (RecoveredDynamicRoles / RecoveredRoleAssets). Yo no los toco. La usaré en Skins (CustomBfPanel), Edit Team, el RoleQueue del VS y después en la tienda.

## Qué hace el original (Ghidra, informe completo: analysis\agent-reports\skins-carga-demanda.md)
- Al elegir una skin: CustomBfPanel.LoadRoleWithDecor 0x28B915C → RoleDecorContainer.LoadRole 0x2D715F0 → RoleDecorRolePart.LoadRole 0x263CDDC → RoleDecorBasePart.Load 0x26322E4. Muestra LoadingIndicator.ShowWithPlay en la posición de la skin.
- Después pasa a OwnRolesManager.LoadPrefabAsync 0x277F744 (timeout 30 s) → SimpleAssetBundleManager.Download 0x2641C58.
- Caché en disco: cacheDir + "/" + MD5(url) (GetAssetFilePath 0x26421A4). Antes de descargar comprueba IsAssetOK 0x26422D0 (md5). Si falla: DownloadException ("data md5 is not valid").
- Prefabs que se buscan en el bundle: bf_play, bf_play_ugoku, bf_play_giant, bf_death, gf_play. El estado idle exacto está sin verificar.
- Cancelación: RoleDecorBasePart.CancelLoad 0x2632520 (CancellationToken). Si el usuario pulsa otra skin rápido, se cancela la carga anterior.
- Escala en el VS: RoleQueue.NormalizeHeight 0x2AF9020 (constante sin confirmar). El RoleQueue recibe GameObjects ya creados por ArenaDynamicBFGroup.LoadRoles 0x29B74A8.

## Datos de entrada
Del perfil o de /beatmusic/role/own, por rol: rid, type (BF/GF), role.animation.url, role.animation.md5. Son bundles Android, así que hay que convertirlos con StagePackWorker igual que los stages.

## API que pido (forma orientativa, ajústala a tu diseño)
```csharp
// Asíncrona, sin congelar (descarga + conversión fuera del hilo principal), con caché de disco del bundle y del pack convertido.
IEnumerator RecoveredDynamicRoles.PrepareRole(string rid, string url, string md5,
    Action<float> progress, Action<string> error, Func<bool> cancelled);
bool RecoveredDynamicRoles.IsRoleReady(string md5);
GameObject RecoveredDynamicRoles.InstantiateRole(string md5, string prefabName /*bf_play…*/, Transform parent);
// Si puedes: método para poner el idle (o el nombre del estado idle) y la altura del sprite para normalizar.
```
- Que reutilice todo lo que ya existe para stages (conversión, RecoveredSpriteAnimator, caché packs-v2).
- Que sea idempotente: llamarla dos veces con el mismo md5 no reconvierte.
- Que acepte cancelación sin dejar packs corruptos.
- Progreso real: descarga primero y conversión después.

## Cómo la usaré yo
Loading pequeño en la posición de la skin → PrepareRole → InstantiateRole en idle, escalado como el original. Lo aplicaré en Skins, Edit Team y el VS (3 BF en idle).
Avísame con el nombre exacto de los métodos y el commit. También avísame si algún bundle de rol no convierte igual que los de stage.
