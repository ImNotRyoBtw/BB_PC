# Comparación del port con Beat Battle 6.1 original (25-dic-2026)

Original: 6.1 en un Android 15 virtual, 720x1616, cuenta invitada nueva, inglés. Capturas y vídeos en `C:\Users\elpri\Downloads\BB_PC\analysis\phone-6.1-virtual\` (fuera de git).
Las medidas del original están en píxeles de 720x1616. "px/s" y tiempos salen de medir fotogramas del vídeo, no de mirar.

Las notas se tocaron con un guion que lee la carta y pulsa con `input tap` / `input swipe` dentro del teléfono.

| Pantalla | Original 6.1 | Port | Evidencia | Estado |
|---|---|---|---|---|
| Canción cargada, antes de empezar | Oscurecida, personajes quietos, botón play grande; a la derecha "Custom BF ON" y "Custom GF ON" | pendiente | `h1-1`, `h1-2` (idénticas con 7 s de diferencia) | por comparar |
| Cuenta atrás | PREPARE, HOLD, START!; dura 4 tiempos de la canción (240/bpm s) más 1 s antes del ts 0. Al acabar se quita el oscurecido | pendiente | `headache-muerte.mp4`, `adv2m.mp4` | por comparar |
| Velocidad de notas | 1008,6 px/s con `speed` 1,16; 1216,1 con 1,4 | pendiente | `cd.py` sobre los mismos vídeos | por comparar |
| Holds soltados pronto (130, 200 y 20 ms de 250) | No quitan vida ni cortan el combo: 936 puntos y 3/3 al acabar | pendiente | `h6.mp4` | por comparar |
| Muerte | RESTART?, calamar, "FREE REVIVE", cuenta 3-2-1 y luego "Close" | pendiente | `headache-muerte.mp4`, `h2-end` | por comparar |
| Resultado | Al morir: 3 cascos grises, 0 puntos y +0 gemas. Completa: FULL COMBO, NEW RECORD, 588, +15 y ruleta x10 a x25 | pendiente | `h3-resultado-muerte`, `h4-r1` | por comparar |
| Avisos al arrancar | Primera vez del día: "New Sick! BF Avaliable" y al cerrarlo, Check In. Segundo arranque: solo el primero | pendiente | `arranque.mp4`, `a1`, `a3`, `b1` a `b3` | por comparar |
| Aventura: morir | Al cerrar vuelve al panel de aventura, en la misma canción, sin pantalla de resultado | pendiente | `adv2-c2`, `adv3a` | por comparar |
| VS con cuenta nueva | Bloqueado: "UNLOCK AFTER PLAYING n SONGS", 5 canciones. Al llegar a 5 sale el cartel Season 29 | pendiente | `vs1`, `adv2-c2` | por comparar |
