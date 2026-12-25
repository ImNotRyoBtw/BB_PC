# Comparación del port con Beat Battle 6.1 original (25-dic-2026)

Original: 6.1 en un Android 15 virtual, 720x1616, cuenta invitada nueva, inglés. Capturas y vídeos en `C:\Users\elpri\Downloads\BB_PC\analysis\phone-6.1-virtual\` (fuera de git).
Las medidas del original están en píxeles de 720x1616. "px/s" y tiempos salen de medir fotogramas del vídeo, no de mirar.

Las notas se tocaron con un guion que lee la carta y pulsa con `input tap` / `input swipe` dentro del teléfono.

El port se ejecutó a 360x808 (la mitad exacta de 720x1616). Diferencias que no cuentan: el port está en español y con otra cuenta (otro BF, flechas en vez de círculos), y su servidor le da la variante de interfaz "white" (READY/SET/GO, SICK), mientras que a la cuenta nueva le da la "black" (PREPARE/HOLD/START!, PERFECT). Con una ventana más alargada que 414x896 el port deja una franja negra arriba y abajo; en su ventana normal no aparece.

Estado: **igual** = visto igual en los dos; **corregido y visto** = arreglado y vuelto a ver en el port; **corregido sin ver** = arreglado, falta verlo; **distinto** = sigue distinto.

## 1. Partida normal (Headache)

| Pantalla | Original 6.1 | Port | Evidencia | Estado |
|---|---|---|---|---|
| Canción cargada: personajes | Quietos (dos capturas a 7 s idénticas) | Se movían desde la revisión 1B; ahora quietos hasta que arranca la canción | `h1-1`, `h1-2`; `port/h1/cd` | corregido y visto (b399cd8) |
| Canción cargada: avisos | "Custom BF ON" y "Custom GF ON" a la derecha | No salían; ahora salen, con ON u OFF según la canción | `h4-a`; `port/h2/prep` | corregido y visto (, 0x28761A0) |
| Cuenta atrás | 4 tiempos (0,5 s cada uno a 120 bpm), se aclara y 1 s más hasta la nota 0 | 4 tiempos de 0,5 s, se aclara a los 2,0 s, personajes en marcha a los 3,1 s | `headache-muerte.mp4`; `port/h1/cd` | igual |
| Velocidad de notas | 1008,6 px/s = 1160 unidades/s con `speed` 1,16 | 1162 unidades/s | `cd.py`; `port/h1/burst` | igual |
| Teclas y carriles | Primer carril a 110 unidades del borde | 110 unidades | mismas capturas | igual |
| Notas por encima del marcador y del combo | Sí | Sí | `ref_h6_*`; `port/h2/burst` | igual |
| Cámara y fondo a mitad de canción | A los 22,6 s mira al BF y a los 26,4 s al rival | Mismo encuadre en los mismos segundos | `ref_h6_22613`, `ref_h6_26410` | igual |
| Barra de progreso: icono de inicio | Gris al cargar y encendido en cuanto empieza | Se quedaba gris; ahora se enciende | `ref_h6_10620`; `port/h2/burst` | corregido y visto (49c6c5b) |
| Puntaje y combo | 18 puntos y combo 6 a los 10,6 s; 240 y 80 a los 26,4 s | Los mismos valores | mismas capturas | igual |
| Holds soltados pronto (130, 200 y 20 ms de 250) | No quitan vida ni cortan el combo: 936 puntos y 3/3 | Misma regla en el código; no se ha jugado a mano en el port | `h6.mp4` | por ver en el port |
| Muerte: tiempos | 3-2-1 desde los 2 s, un número por segundo, "Close" a los 5,2 s | 3 a los 2,0 s, 2 a los 3,0, 1 a los 4,0 y "Cerrar" a los 5,0 | `headache-muerte.mp4`; `port/dead` | igual |
| Muerte: dibujo central | Animación del BF Revive: calamar y luego "RETRY?" | Un corazón roto fijo; ahora la animación | `dm1`; `port/dead` | corregido sin ver |
| Muerte: oscurecido | Brillo 0,28 y detrás se ven los avisos Custom | 0,40 y sin avisos; ahora con las dos capas | `dead_o`; `port/dead/f040` | corregido sin ver |
| Resultado: insignias | FULL COMBO, NEW RECORD y estrella de favorito | No salían; FULL COMBO y favorito ya salen. NEW RECORD depende de la respuesta del servidor | `h4-r1`; `port/h2/res1` | corregido y visto, menos NEW RECORD |
| Resultado: lista | Franja negra "OTHER HITS", estrella, cascos o botón de anuncio, una fila cada 240 unidades | Sin franja, estrella, cascos ni anuncio, y filas cada 236; ahora igual | `h4-r1`; `port/h2/res1` | corregido y visto |
| Resultado: botón NEXT | Juega la primera de la lista | No estaba; ahora está y abre la primera de la lista | `h4-r1`; `port/h2/next` | corregido y visto |
| Resultado: botón de subir | Aparece al bajar por la lista | No estaba | 0x2863F40 (no se capturó en el teléfono) | corregido sin ver |
| Resultado: gemas y ruleta | +15, ruleta x10 a x25, "+300" | No sale con botplay porque el reporte está bloqueado | `h4-r1` | por ver en el port |
| Resultado al morir | 3 cascos grises, 0 puntos y +0 gemas | Sin probar: cerrar la muerte enviaría un reporte real | `h3-resultado-muerte` | por ver en el port |
