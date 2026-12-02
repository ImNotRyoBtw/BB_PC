# Feedback usuario 2-dic: prueba real de la sala privada (port = anfitrión, cliente original entra con el código)

## Red de la sala (lo más grave)
1. El original entró a la sala del port y pulsó Listo; el port lo recibió. Pero a los pocos segundos, en el original salió "room owner left": el servidor dio al port (anfitrión) por desconectado.
2. Después de eso, el port siguió como si estuviera en la sala "consigo mismo" (pintaba al invitado con los datos propios, o no procesó la salida).
3. El emoji enviado en sala desde el port (3020) NO le llegó al original.
4. Choose songs no deja cambiar de Bronce: el 1100 no se envía o no se aplica.

## UI de la sala
5. Faltan o no funcionan: Edit Team, Entry Effect, Copy (código de sala), enviar solicitud de amistad y Customize (abre, pero no hace nada).
6. Botón de amigo: en el cliente original sale el VERDE de "already friend"; en el port, el AZUL de añadir. Hay que usar la relación real.
7. El disco de "Current Songs" gira en el original; en el port no.
8. El icono de rango de "Current Songs" tiene otro tamaño.
9. Choose songs: al scroll le faltan unos px para llegar al final (fila Master).

## Namebox
10. En el original el nombre ocupa casi todo el ancho del nameframe, con margen mínimo a izquierda y derecha. En el port está más separado (se nota en la "T" de la noche). Hay que usar el padding o rect del texto del prefab.

## Rename (ChangeNameDialog)
11. CORREGIDO: en el PORT al hacer clic en el campo se SELECCIONA todo el nombre; en el ORIGINAL NO. Quitar la seleccion automatica.
12. En el original, al borrar el nombre NO sale el placeholder "Enter name..."; en el port sí.

## Más adelante
13. Comprar emojis (tienda de emojis): también se usará en season y entry effect.

Visto bien por el usuario: la skin del invitado no se deformó en la sala; Customize room existe.
