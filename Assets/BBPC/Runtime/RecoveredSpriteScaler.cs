using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Pages.MainRoom.Component.RectTransformSpriteScaler.Control (Ghidra 0x295E010; 6.1 0x298F9E4): SpriteRenderers dentro de un RectTransform.
    // rx, ry = tamano actual del padre / referencedParentSize; escala = referencedSelfSize * (rx, ry, (rx+ry)/2); posicion = referencedSelfPos * (rx, ry, (rx+ry)/2).
    // La posicion guardada en el prefab no vale: los covers de la tienda la traen con z=-16128 (fuera de camara).
    public sealed class RecoveredSpriteScaler : MonoBehaviour
    {
        public float[] values; // {parentX, parentY, posX, posY, posZ, sizeX, sizeY, sizeZ}
        private void OnEnable() { LateUpdate(); }
        private void LateUpdate()
        {
            if (values == null || values.Length != 8 || !(transform.parent is RectTransform parent) || values[0] == 0f || values[1] == 0f) return;
            var size = parent.rect.size; float rx = size.x / values[0], ry = size.y / values[1], avg = (rx + ry) * 0.5f;
            transform.localScale = new Vector3(values[5] * rx, values[6] * ry, values[7] * avg);
            transform.localPosition = new Vector3(values[2] * rx, values[3] * ry, values[4] * avg);
        }
    }
}
