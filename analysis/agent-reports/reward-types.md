# Tipos de reward y cómo se muestran (solo lectura)
Fuentes: dump.cs:78796 (RewardModel.RewardType), dump.cs:78822 (RewardModel); Ghidra _global/RewardHelper.c, RewardDisplay.c, GetRewardDialog.c.

1. Enum RewardModel.RewardType (JSON `type`): -1 Unknown; 1 Diamond (quantity); 2 Role (role); 3 Border (name_box); 4 StarShield (quantity); 5 Decor (decor); 6 ActivePoint; 7 Emoticon (emoticon); 8 StarBooster; 9 EventActivePoint; 10 EntryEffect; 11 Keepsake; 12 BFDrawTicket; 13/14 Daily/WeeklyActivePoint; 15 Relic, 16 Divinity, 17 GamePadBundle (sin datos).
2. DealReward (RewardHelper.DealReward VA 0x26B4EDC, c:6): 1 → UserInfoManager; 2 → OwnRolesManager; 3 → UserNameManager; 4 → RankHelper + PlayerPrefs `__VS_CURRENT_SHIELD_SAVED__`; 5 → OwnRolesManager + DecorInfo + HintTagHelper.AddNewDecor; 6 → TaskCenterHelper (ReactiveProperty); 8 → VSGameManager (c:430); 9 → TaskCenterHelper (c:458); 12 → UserInfoManager (c:110). 7, 10, 11, 13–17 → default: no suman nada.
3. Diálogo: ShowSingleRewardModelImpl (VA 0x26B5998, c:1638): si reward null o tipo 6/9 → finishHandler y no muestra. IsEX → DialogTool.CreateEXBFLevelUpDialog; si no → CreateGetRewardDialog (dump.cs:187840). withOKSE usa otro par de slots de vtable (0x198/0x1a0 vs 0x178/0x180). Luego SetReward (vtable 0x1f8). Agrupados: ShowRewardModelImpl VA 0x26B58A4, ShowRewardModelsInSingleDialog VA 0x26B5B78.
4. GetRewardDialog (dump.cs:24144): campos nameText 0x78, awardDisplayCells 0x80, rewardDisplay 0x88. RefreshUI VA 0x2678E44 → RewardDisplay.RefreshUI VA 0x2C33068 (RewardDisplay.c:230): busca views[type] (SerializableDictionary en el prefab, no en código) → presenter (BFCover, DecorCover, NameBox, KeepStar, StarBooster, Quantity…). Sprite/texto por tipo: no está en código, hay que leerlo del prefab.
5. 2º botón (Continuar/Equipar/Compartir): NO determinado; depende de DialogTool/BaseDialog (no leído).
6. Port RecoveredClaimReward.cs ShowClaimRewards (l.29): salta 6, 9, null y 13/14 con periodPoints (l.33). Ramas: 1 diamante (l.50), 12 ticket BF (l.60), 3 NameBox (l.69), 5 DecorCover (l.79). Resto (2, 4, 7, 8, 10, 11, 15–17): texto provisional `"Recompensa "+type+" x "+quantity` (l.93). Sin 2º botón. Botón RECLAMAR encadena el siguiente (l.110).
7. Rol (2) sí se trata en RecoveredRewardsDialog.cs:58 (otro flujo), no en ClaimReward.

Qué portar:
- Sprite/texto por tipo desde views del prefab GetRewardDialog (tipos 2, 4, 7, 8, 10, 11, 15–17) en lugar del texto provisional de l.93.
- Rama de rol (2) y StarBooster (8) en ShowClaimRewards.
- Sumas locales de DealReward (4, 8, 9, 12) si el port no las hace al reclamar.
- Confirmar withOKSE (0x198 vs 0x178) para el 2º botón.
- Tipos 6/9: no mostrar, pero sí sumar.
- Revisar ShowEXBFDialogRecursive (VA 0x26B6260) frente a RecoveredRewardsDialog.

Limitación: no verificado sprite/texto exacto por tipo ni el 2º botón.
