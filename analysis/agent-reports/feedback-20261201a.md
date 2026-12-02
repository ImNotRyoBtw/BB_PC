# Feedback usuario 1-dic (madrugada), build claude-latest 4ee9f81
Confirmado por el usuario en el Player:
- Rename: sincroniza con el servidor (aparece en el juego original).
- Cambio de skin: correcto.
- Pin: funciona.
- Leaderboard: se ve bien.
- Beat God: animación correcta.

Pendiente:
1. VS Pass "comprar niveles": hay un PLACEHOLDER. Portar el diálogo original.
2. Tienda vacía al abrir: el usuario deja de pelearlo. Su teoría:
   - En el arranque se pide shop.
   - Se cargan los huecos (super bundles, legacy…).
   - Al abrir la tienda se descargan las imágenes, o se usa la caché si ya están.
   - Opcional: quitar el texto debug "Tienda: consultando…" que sale encima.
3. "Comprobar todo" (catálogo de skins con gemas) sigue con rects AZULES y AMARILLOS vacíos.
4. bf click automático (cada 4.78 s): en el original el temporizador se REINICIA al hacer click manual; en el port no.
5. Leaderboard: muchos nameframes no cargan.
6. Partículas de rango (RecoveredParticleBuilder, rank-effects.md):
   - Crown mic y Diamond mic NO usan las partículas correctas. En el original ambos tienen brillo/partículas por detrás parecidos; en el port no se parecen.
   - Plata/bronce/oro: sin partículas en ninguno de los dos, OK.
   - Platino: partículas correctas, pero el brillo es MÁS GRANDE que en el original.
   - Master y Legendary: partícula correcta, pero demasiado grande/ancha.
   - Beat God: los relámpagos casi no se notan (en el original sí). El brillo de detrás es demasiado grande/largo.
   - En la lista de rank rewards, al hacer scroll (o antes de llegar a Beat God) las partículas se salen del viewport (falta clipping/máscara).
   - Conclusión: escala UIParticle sospechosa (x150 usado) y mapeo de efectos por rango incorrecto.
7. Arrastrado de antes:
   - Lottery sin animación de regalo (RewardAnimationDialog existe pero no se lanza).
   - Rename: el botón "CONFIRM" sin localizar.
   - Probar el report tras revivir (RECORDAR AL USUARIO).
8. Después: más cosas del VS panel / Season panel. Antes, arreglar todos los bugs. Usar subagentes sin contexto como cazadores de bugs.

9. Pin: funciona en el port, pero falta confirmar que sincroniza con el servidor (prueba: entrar con la cuenta del port en el juego original; quedará para dentro de semanas). Login con Google/cuentas existentes: aplazado hasta arreglar los bugs.

10. Keepsake: se reclama AUTOMATICO como las recompensas de rango.
11. Revive original: boton ver anuncio para revivir. Tras revivir: invulnerabilidad temporal y juego PAUSADO hasta que el jugador despausa (falta portar). Con pase VIP el boton sale rojo "free revive" en vez del boton que lleva a VIP. Los revives comprados (SKU -10006, "/10") el usuario nunca los vio. Report tras revive sigue bloqueado hasta flujo fiel.
12. Usuario: no dejarle 1000 cosas para testear; pruebas con capturas propias.

13. Halo de rango: teoria del usuario: en el original el halo esta en una jerarquia (sibling order) inferior, por eso no se pinta encima de otras cosas (p.ej. no invade filas vecinas). Revisar orden de hermanos/sortingOrder del nodo Partical/efectos vs filas en el prefab. Alternativa: el viewport/mask del scroll recorta el halo para que no se vea tanto (comprobar Mask/RectMask2D y padding del viewport en el prefab).

14. ORDEN acordado (1-dic): primero terminar Friends (lista, botones, rivales, search) + interpretador de skins + nombre + clan (texto aunque el boton no sirva) + namebox IDENTICO al original en todas partes. DESPUES: WS (emojis a amigos), private room (room create), WS persistente/keepalive, y probar invitar amigos (el usuario se invita a si mismo).

15. Sala privada (f5a0c57): "Current Songs" muestra "Microfono de Bronce" (texto de rango en vez de canciones: BUG). Faltan roles/skins de jugadores en la sala (burbujas vacias), decor animado, Battle (UDP), custom room, cambiar cancion. Sin fotos de sala en uploads.

16. Toast emoji recibido (62e0092): pendiente: fade de salida 0.3s INVENTADO por el obrero (verificar salida real en PrivateMessageManager), sticker animado android_sticker_* (port usa cover estatico), apilado de varios toasts como en la foto, cola, posicion final, botones responder/ignorar sin accion.
