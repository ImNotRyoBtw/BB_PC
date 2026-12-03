# Feedback usuario 2-dic (noche): prueba real 2 jugadores, build fase 3
Fotos nuevas en C:\Users\elpri\Downloads\BB_PC\uploads: "Entry Effect\", "Friends_y_namebox\" (lista amigos con botón invite y los 3 puntitos = eliminar; panel de emojis; emoji enviado), "Test_private_room\", "Private_room_y_emoji\". Solo para COMPARAR, nunca medir.
OK: la sala aguantó >20 s (keepalive arreglado). El emoji del port SÍ llega al original. El disco de Current Songs gira. Cambiar dificultad/grupo en el port cambia en el original.

## A. Sala: red, estados y batalla (crítico)
1. Host port pulsa Iniciar con el original listo: no pasa NADA, el port se queda en la sala. En el original sale la animación de VS (los personajes se mueven de lado a lado y quedan uno a cada lado) y luego carga.
2. Si inicia el original (host original): el port sale de la sala sin hacer nada; en el original queda la barra de carga de canción vacía.
3. El port queda atascado en la pantalla VS online sin poder salir salvo abandonando la sala.
4. Botones "Listo" y "Quitar listo" salen UNO ENCIMA DEL OTRO. Deben alternarse (listo → solo quitar listo; quitar → solo listo). "Quitar listo" no funciona.
5. Edit Team en la sala del port: en el original el estado debe pasar de "Not ready" a "Editing" (status 3) y no cambia.
6. Cambiar skin en el port no se refleja en la vista del original.
7. Si el original sale y la sala se cierra, en el port la sala desaparece sin más; debe salir el aviso tipo "room owner left, tap to exit" + aceptar.
8. Transición al entrar a la sala: en el original una silueta de "fight" (pixeles transparentes) se encoge cubriendo de negro y luego se agranda; el port se teletransporta.

## B. Amigos, invitaciones y emojis
9. Al port NO le llegan emojis de amigos. Desde el port no deja mandar emojis.
10. Lista de amigos sin la división "Recently played with".
11. Los 3 puntitos de cada celda (menú invitar/eliminar) y el globo verde de mensaje (emojis a amigos) no se pueden clicar.
12. Icono de rango: la otra cuenta es "Maestro del ritmo and above" y el port muestra icono de Beat God; en el juego es el de Beat Master.
13. Invitaciones solo llegan si el port está en el Season panel: revisar dónde las habilita el original.
14. El diálogo de invitación queda por DEBAJO de la skin cargada al abrir el Season panel (orden de capas).
15. Aceptar invitación de sala estando en el panel de amigos: las UIs se fusionan (no se cierra el panel).
16. Botón "+" de la sala no hace nada: en el original invita amigos y recently players en línea.

## C. Pulido de sala / diálogos
17. Panel de emojis de sala: en el original se abre con animación de estiramiento (el rectángulo se expande). Al clicar un emoji: SE. Tras enviar: globo junto al personaje con el emoji y sonido. En el port nada de eso.
18. Botón copiar código de sala no funciona. Comprar emojis no funciona.
19. Fondo de sala: se puede cambiar pero no comprar ni guardar (Save).
20. Entry Effect: no deja previsualizar los poseídos (y no se sabe si se verán en partida). El "?" no hace nada. Fotos en uploads\Entry Effect.
21. Mucho sin terminar en general: revisar todo botón muerto.
