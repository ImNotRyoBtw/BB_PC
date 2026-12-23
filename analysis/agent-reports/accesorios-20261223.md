# Accesorios (decoraciones de rol): colocación, errores y equipar — 23-dic

Encargo: que los accesorios se vean en su sitio, no den errores y se puedan equipar.

## 1. "No se ponen": causas

- **Tocar otra celda cortaba la conversión.** Un accesorio nuevo tarda 1-5 s en convertirse. Cada toque cancelaba el anterior y mataba el conversor, así que el siguiente intento empezaba de cero. En el log del usuario, ganso, pin y oso no llegaron a cargarse en el lugar 9.
- **El BF entero desaparecía** mientras cargaba el accesorio. En el original (`RoleDecorRolePart.LoadRole`, `RoleDecorBasePart.Load`) el rol sigue en pantalla y solo ese lugar muestra su rueda.
- **Se leían las decoraciones del BF equivocado.** Son de la cuenta: `DecorManager.RefreshProfileModel` 0x298D74C las toma del BF equipado y `CustomBfPanel.LoadRoleWithDecor` las aplica a cualquier BF en vista previa, con las anclas de ese BF. El port usaba las del BF en vista previa.
- **Cerrar la página a mitad de carga podía dejar un bundle bloqueado** toda la sesión (la corrutina moría con el bundle marcado "en preparación"). Visto en el código, no reproducido.

## 2. Colocación

Revisado contra el binario y sin diferencias: suma de anclas y pivote (`UpdateLocalPosition` 0x26348FC, `FindAnimationPivotTransform` 0x2632B38), orden de dibujo (`UpdateSpriteRenderer` 0x263461C) y posición del contenedor. Los sprites, pivotes y tamaños de los cuatro accesorios y de bf_temp coinciden con sus bundles.

`ResizeIfNeed` 0x2D730FC estaba aproximado; ahora sigue la fórmula del original. **(sin probar)**: ningún rol probado pasa del tope. En la ruleta y los diálogos temáticos sigue el ajuste anterior, porque no está comprobada la escala de su contenedor.

No hay captura del original con accesorios puestos para comparar.

## 3. Errores de consola

El log del usuario tiene un error de accesorios: `Win32Exception` en `Process.Kill()`, cuando el conversor acababa justo antes de cancelarlo. Lo corrigió el agente de tienda en 5c87453. Además, los accesorios de Skins ya no se cancelan.

## 4. Equipar y quitar

Portado `OnCellUsed` 0x2C3EF98 → `_OnUseClick_d__37` 0x2C410C8 → `UpdateBFAsync` 0x2CC3EDC:

- Cambia lo local, muestra la máscara de carga, hace un solo POST y relee perfil y lista. Si falla, sale el diálogo de error y no se deshace lo local, como en el original.
- Si el BF en vista previa no es el equipado, pregunta antes: el mismo envío equipa los dos.
- Quitar manda `{"type":0}` en ese lugar.
- Elegir un BF también manda ahora las decoraciones de la cuenta, limitadas a los lugares de ese BF.

Diferencia: la pregunta usa el diálogo de avisos con el mismo texto, no el prefab `DecorAlertDialog`.

**El envío real no se ha probado.** Solo se han mirado los cuerpos, con `BBPC_DRYRUN_TEAM=1`.

## 5. Qué se ha visto

Capturas verticales. La primera tanda (182157) es de una build anterior al último cambio de 91a36e9 (el envío corre en el frontend para que la máscara se quite aunque se cierre la página); la prueba en frío, la canción y el 1v1 son de 91a36e9.

0 excepciones en el log de la primera tanda, la canción y el 1v1. De la prueba en frío no se guardó el Player.log. Ningún envío a `role/config` en la primera tanda; en las demás no se equipó nada.

- **Skins, bf_temp** (20261223_182157_1 a 5): cuatro accesorios tocados seguidos en el lugar 9 y queda el último; equipar pin en el 9, ganso en el 7 y quitar el del 9. Cuerpos en el log: `"9":{"type":1,"did":"deco_pin"}`; luego 7 y 9 juntos; luego `"9":{"type":0}`.
- **Skins, boss_huggywuggy** (20261223_182157_6 a 8): lleva el ganso de la cuenta en su propio lugar 7, oso en el 9, y la pregunta al elegir con otro BF equipado.
- **Skins en frío** (20261223_182728): con oso y pin fuera de la caché, el BF sigue visible y el oso acaba saliendo. La captura del pin se hizo a los 2 s y aún no estaba.
- **Canción normal 5Q71/Vpo8** (20261223_183014): bf_temp con ganso y pin, en el mismo sitio que en Skins.
- **1v1 simulado s29** (20261223_183332): oso y ganso en los dos jugadores, espejados con su rol. Anclas de rol simuladas.

- **Tanda final, build de 8d3cdd9** (20261223_184704), 0 excepciones y ningún envío:
  - Equipar pin y quitarlo. Al quitar, "No Accessories" queda marcada; antes seguía con "Elegir" y otro toque repetía el envío.
  - Aceptar la pregunta con boss_huggywuggy: un solo cuerpo con ese BF, ganso en el 7 y oso en el 9.
  - Editor de equipo: el BF de pago se sigue viendo tras el cambio en la vista previa compartida. Ruleta y diálogos temáticos no se han vuelto a mirar.

Menos cobertura de la pedida (dos BF y cuatro accesorios en cada sitio): en canción, un BF y dos accesorios, con un anuncio tapando parte de la pantalla; en 1v1, dos BF y dos accesorios.

En canción y 1v1 los accesorios se ponen con `BBPC_SIM_DECOR=1`: la cuenta no tiene ninguno puesto.

## 6. Qué falta

- Equipar y quitar con envío real, y el caso de fallo del servidor.
- La rueda de carga de cada lugar no se ve: cae detrás del botón "+". Según el prefab, en el original también (rueda con orden -200, canvas de los botones con orden 10), así que no se ha cambiado.
- La máscara de carga durante el envío no se ha visto: sin envío dura un instante.
- GF equipada en canción normal y decoraciones del editor de equipo: sin empezar.
- Visto de paso, de otra zona: el anuncio EX de la tienda salió encima de la partida en la canción normal (20261223_183014). La canción la lanzó el driver poco después del arranque.
