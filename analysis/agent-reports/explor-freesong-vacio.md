# Free song sin stage (200 {"data":{}}) — original (Ghidra legible)
Fuente: TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp\_global\ (no hay archivo FreeStageBtn; el botón es openCommendButton de HomePageTopView).
1. FreeSongHelper::LoadFreeModel(ReportResultModel) VA=0x2D9CEF4 (FreeSongHelper.c:199-355): IsFreePlayModelReady.Value = (model.+0x70.+0x10.+0x20 != 0), es decir, hay stage o no. Si no hay, queda en false.
2. HomePageTopView::Start VA=0x2D8ED3C (HomePageTopView.c ~l.370-400): openCommendButton.SetActive(IsFreePlayModelReady.Value). Con false OCULTA el botón; se suscribe a IsFreePlayModelReady (b__29_10) para reaparecer.
3. Por tanto la respuesta a "¿oculta el botón?" es SÍ (en el original, sin stage el botón no se muestra).
4. FreeSongHelper::CanShowFreeDialog VA=0x2D9D320 (FreeSongHelper.c:406+): devuelve false si IsFreePlayModelReady=false o FreePlayModel/subcampos nulos. FreeSongRegistry::ShouldShow VA=0x2913130 usa esto, así que el diálogo automático no sale.
5. HomePageTopView b__29_8 VA=0x2D91B0C (HomePageTopView.__c.c:185-250): al pulsar, SE_Tap y DialogTool::CreateRecommendDialog("refer") (VA=0x2CEC770). No comprueba stage; solo se llega si el botón está visible.
6. RecommendDialog::LoadFreeData VA=0x2D9F6A0 (sin cuerpo útil; MoveNext en RecommendDialog._LoadFreeData_d__21.c): muestra LoadingMask, llama FreeSongHelper.LoadFreeModel(3) y, en una rama de fallo, CreateErrorDialog (c.l.~195) con callbacks b__21_0/b__21_1. No pude determinar con certeza si la rama de error cubre el caso "data vacío" o solo fallos de red.
7. Toast: no encontré ninguno en estas rutas. Lo que sí hay es el diálogo de error del punto 6 (no verificado si aplica).
Limitación: decompilado con muchos casts y state machines (MoveNext); las conclusiones 1-5 salen de lectura directa, la 6 es parcial.
