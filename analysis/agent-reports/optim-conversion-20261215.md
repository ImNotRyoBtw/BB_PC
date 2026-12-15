# Optimizacion conversion en frio (15-dic-2026)

Conclusion: el conversor ya estaba optimizado (atlas decodificado una vez por Texture2D, recorte nativo por UV sin PNG por sprite, PNG de atlas en hasta 3 hilos, nivel 1 filtro None). No hay ganancia significativa que preserve la salida; NO se cambio el algoritmo.

Medicion (Aoq/ejE, 126 atlas 2048^2, 152 MB; maquina de 2 nucleos logicos, 2,8 GB libres):
| fase | tiempo |
|---|---|
| total conversion (warm, worker aislado) | 23-24 s (en frio con el juego abierto: 78 s) |
| sprites (pared) | 20 s |
| decodificar ASTC (hilo principal) | 10 s CPU |
| encode PNG (suma de hilos) | 26 s CPU (deflate ~17 s) |
| load / clips+ctrl | 1,3 / 1,3 s |
Decode + encode = 36 s CPU sobre 2 nucleos = ~18 s: el worker ya esta limitado por CPU. Paralelizar la decodificacion no ayuda (hay 2 nucleos y ya corren decode + 2 hilos de encode). La diferencia 78 s vs 24 s en frio es contencion con el juego/descarga (CPU/RAM/disco/antivirus), no del algoritmo.

Probado y descartado: escritor PNG propio (RGBA8, filter None, DeflateStream Fastest): encode 26 s -> 26 s CPU (deflate 17,4 s igual que ImageSharp; copia 3,9 s + adler 3,4 s), y los bytes cambian. Revertido.
Duplicados de atlas: 0 de 126 (md5), nada que cachear por contenido.

Cambio dejado: solo instrumentacion `timing.sprites_atlasEncodeCpu` en result.json. Salida identica: los 126 PNG, source.json y todos los ficheros del pack son byte a byte iguales antes/despues (solo difiere result.json por los tiempos).

Palancas reales restantes (cambian salida o fuera de zona): atlas a media resolucion o PNG sin compresion (+2 GB disco), convertir con prioridad baja mientras se juega, o solapar la descarga con la conversion del bundle ya bajado.
