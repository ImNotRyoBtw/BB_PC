# Estructura de la cache del juego original 6.1 (Android/data/<pkg>/files), 22-dic-2026

Solo nombres de carpeta, cantidad y tamano (KB). Sacado por adb, sin leer contenido.

```
. | 5 archivos | 111498 KB | ej: c05c96c15f68631fbcaa0dea78575b4a.bpmd
./PNVpaidAds | 0 archivos | 4 KB | ej: 
./Unity | 0 archivos | 11 KB | ej: 
./asset | 20 archivos | 20840 KB | ej: 0140e583fda639f41a71e283b340e4d6
./caches | 74 archivos | 5008 KB | ej: -1014751875
./config | 0 archivos | 3495 KB | ej: 
./config/gameui | 2 archivos | 3444 KB | ej: 5b807b675a9de8657339d960bde99aba
./config/playroom | 1 archivos | 48 KB | ej: 19847cced68751a43353387f3d69d896
./download | 0 archivos | 33718 KB | ej: 
./download/adventure | 0 archivos | 2959 KB | ej: 
./download/adventure/current | 3 archivos | 2956 KB | ej: 2c2c67ae9db544735e288ea91aaea0be
./download/introduce | 8 archivos | 20956 KB | ej: 1d1b78b8a7215c765bbf54277136bd15
./download/introduce_pages | 4 archivos | 9800 KB | ej: 49e646b187e1ea466187c0f81afd45ca
./gamepad | 0 archivos | 1519 KB | ej: 
./gamepad/arrow | 1 archivos | 1508 KB | ej: f5d0868ae5d975f36b735be6b61cf86b
./gamepad/clickeffect | 1 archivos | 8 KB | ej: 8637517586f4f9d829fcb4cc192f41eb
./holiday | 0 archivos | 3235 KB | ej: 
./holiday/dialog | 4 archivos | 2956 KB | ej: 15a5ee59d2f7c9e75ca8daa90fcb13f1
./holiday/texture | 1 archivos | 276 KB | ej: 12bb127c5dd153f97d92063547f39736
./il2cpp | 1 archivos | 13807 KB | ej: unity.ver
./lottery | 0 archivos | 8959 KB | ej: 
./lottery/dialog | 3 archivos | 8956 KB | ej: 548ba4361fc4539f7d37624c907f0d9d
./mb | 0 archivos | 155 KB | ej: 
./mb/crashinfo | 0 archivos | 4 KB | ej: 
./mb/other | 1 archivos | 63 KB | ej: mraid_js.txt
./mb/other/omsdk | 1 archivos | 44 KB | ej: om_js_content.txt
./mb/res | 0 archivos | 85 KB | ej: 
./mb/res/.mbridge700 | 0 archivos | 67 KB | ej: 
./mb/res/.mbridge700/mb | 0 archivos | 64 KB | ej: 
./mb/res/.mbridge700/mb/config | 6 archivos | 39 KB | ej: exc_log.kva
./mb/res/.mbridge700/mb/config/mbridge | 1 archivos | 12 KB | ej: 719deb98be9cd83993a65274c0c5102e
./mb/res/.mbridge700/mb/res | 0 archivos | 21 KB | ej: 
./mb/res/.mbridge700/mb/res/html | 0 archivos | 4 KB | ej: 
./mb/res/.mbridge700/mb/res/img | 0 archivos | 4 KB | ej: 
./mb/res/.mbridge700/mb/res/picasso | 0 archivos | 4 KB | ej: 
./mb/res/.mbridge700/mb/res/res | 0 archivos | 4 KB | ej: 
./mb/res/.mbridge700/mb/res/xml | 0 archivos | 4 KB | ej: 
./mb/res/Movies | 0 archivos | 14 KB | ej: 
./mb/res/Movies/mb | 0 archivos | 11 KB | ej: 
./mb/res/Movies/mb/res | 0 archivos | 7 KB | ej: 
./mb/res/Movies/mb/res/.MBridge_VC | 0 archivos | 4 KB | ej: 
./role | 0 archivos | 1474 KB | ej: 
./role/emoji | 1 archivos | 104 KB | ej: 3173c8363190b58b805035bc14ef2486
./role/entryeffect | 1 archivos | 136 KB | ej: 9bc845aa3195428b36c9a7b151ec2389
./role/win | 0 archivos | 1231 KB | ej: 
./role/win/action | 2 archivos | 1228 KB | ej: 1dd9c6035f45d0779fd3e11b3fe5f692
./season | 0 archivos | 9465 KB | ej: 
./season/dialog | 2 archivos | 2268 KB | ej: 026b9870f573d6fbe2bba716d1b1efc1
./season/hotfix | 0 archivos | 7194 KB | ej: 
./season/hotfix/attract | 1 archivos | 3324 KB | ej: 60dc2aea580b7815482f018f0e62d367
./season/hotfix/main | 1 archivos | 2308 KB | ej: 6b6391d1ebdcb65d3bbe09d14cc9c035
./season/hotfix/teamvs | 1 archivos | 1560 KB | ej: a96d1cc19ab32b9285ee0e55a4504ced
./story | 0 archivos | 4 KB | ej: 
./vs | 0 archivos | 3135 KB | ej: 
./vs/data | 1 archivos | 48 KB | ej: temp_r
./vs/pkslider | 2 archivos | 3084 KB | ej: 6ebf81c18ece7450b61bad974d859e57
```

## Regla de nombres (confirmada)
- `SimpleAssetBundleManager.GetAssetFilePath(url)` 0x26421A4 = carpeta + "/" + `MD5Helper.GetMD5Hash(url)`. Comprobado con 9 de 19 archivos del celular; de los otros 10 no hay URL con que comparar.
- Carpetas: `AssetPathCenter` (dump 6.1:9649). `<md5>.bpm` / `.bpmd` en la raiz: `CacheManager.Write(md5, fileType)`.
- El port guarda por md5 del CONTENIDO (el que manda el servidor) y lo verifica al bajar, todo en `BBPC.Content606/transport`. Se deja asi: cambiarlo obligaria a bajar todo otra vez.

## Limpieza automatica (portada 23-dic)
- Original: LoadingPresenter llama a `SimpleAssetBundleManager.TryClean` y `CacheManager.TryClean` (0x2C9698C). Por defecto (`AssetCacheConfig`): por espacio = true, por cantidad = false, 300 MB, minimo 8, maximo 40, 15 por pasada. Orden: ultimo acceso.
- Port: `RecoveredCachePrune.CleanLowSpace`, llamado al empezar `RecoveredStageContent.PrepareCore`. Con < 300 MB libres conserva 8 bundles, 16 mp3 y 8 packs-v2 (los mas recientes) y lo que se esta cargando.
- Probado: compilacion completa del runtime fuera de Unity y prueba de la logica en carpeta temporal (sin accion con espacio real; dry-run; 100 MB forzados). Sin probar dentro del juego.
- Difiere: no lee las claves `il_clean_*` del servidor; no hay limpieza de `ui-v1`, `aa-v1` ni `entry-effects` por espacio; no se porto `TryCleanStoryVideo` ni `AdventureAssetManager.TryClean`.
- Variables: `BBPC_FORCE_FREE_MB=<n>`, `BBPC_PRUNE_DRYRUN=1`.
