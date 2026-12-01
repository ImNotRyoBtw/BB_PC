# Feedback usuario 30-nov 21h (build claude-latest b8a7746)

OK: reclamar del leaderboard parece funcionar. SE de la nav bar no confirmado.

1. Free song: el botón desapareció porque stage/free devolvió data {}. El usuario nunca la usó.
   - Original: si está gastada, sale un CONTADOR "vuelve pronto", no se oculta.
   - Hay que verificar: qué devuelve stage/free gastada vs sin canción, y el contador del botón/diálogo.
   - Comprobar también si alguna prueba hizo POST stage/unlocking (en Player.log actual no hay ninguno).
2. Tienda, primera apertura: unos ~0,5 s se ve TODA vacía; no es la silueta del original. Lo que importa son los primeros FRAMES.
3. Super bundles: el clic no hace nada.
   - 3 fotos en uploads\Shop (20:29-20:30): diálogo de compra del super bundle, estado poseído, y adónde lleva pulsar el icono de la skin cuando ya está poseída.
4. Comprar lottery: falta la animación del regalo.
5. Edit Team: no hay bf click (sonido/anim al tocar el BF).
6. Tamaño de skins: el port sigue usando tamaño incorrecto.
   - El pájaro en el original es más pequeño; en Team Edit está más normalizado.
   - EXIGENCIA: nada de hardcode, arreglar el CONVERSOR (causa raíz: PPU / pivot / escala del prefab / cámara).
7. Cambio de nombre: sigue sin funcionar, y sin sus SE.
8. Report:
   - En Player-prev.log hubo report OK (gain_diamond=25).
   - PERO el port bloquea el report si hubo revive (UsedLocalRevive, en RecoveredFrontend.cs:805 y RecoveredResultPanel.cs:161). El original SÍ reporta aunque se reviva: corregir siguiendo el flujo original del revive.
9. Rango: se refería al BRILLO/PARTÍCULAS detrás del rango (RankEffectController + UIParticle), no a una animación del botón. Hace falta un runtime de ParticleSystem (ver rank-effects.md).
10. La cuenta del port es de prueba, creada en el port. Entrar con cuentas de Beat Battle existentes aún no está implementado (pendiente futuro).
11. Disco lleno: ver qué ocupa.
