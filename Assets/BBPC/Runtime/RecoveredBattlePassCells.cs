using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Equivalent binding from 6.0.6 RefreshCellView/SetTaskToRewardContainer and container-mapping.json.
    // Role/GF, NameBox and Decor use DTO images; rarity and other reward types remain pending.
    internal static class RecoveredBattlePassCells
    {
        private static RecoveredUiData cellsData;
        internal static float CellHeight=372f;
        // EnhancedScroller de RewardScroll (typetree heavydialog3): spacing 0, padding top 87. GetCellViewSize (0x29D5260): 372 normal, 602 la ultima (Extra).
        internal const float TopPadding=87f,ExtraHeight=602f;
        internal static RecoveredUiData CellsData()
        {
            if(cellsData!=null)return cellsData;
            var resource=Resources.Load<TextAsset>("RecoveredBattlePassCells606/dialogs");
            if(resource==null)throw new InvalidOperationException("Missing original BattlePass cells");
            return cellsData=JsonUtility.FromJson<RecoveredUiData>(resource.text);
        }
        internal static void Apply(Transform dialog, RecoveredBattlePassData pass, Camera camera, Action<RecoveredTaskPeriodItem,int,Button> claim=null, bool preserveScroll=false, Action vip=null)
        {
            RecoveredBattlePassHelpers.PromoteReached(pass);
            int unlocking=RecoveredBattlePassHelpers.UnlockingIndex(pass);
            var parent=dialog.Find("Rewards/RewardScroll/Viewport/Content") as RectTransform;
            if(parent==null)throw new InvalidOperationException("Missing original BattlePass content");
            var scroll=dialog.Find("Rewards/RewardScroll").GetComponent<ScrollRect>();
            if(scroll!=null)scroll.StopMovement();
            var position=parent.anchoredPosition;
            for(int i=parent.childCount-1;i>=0;i--)
            {
                var child=parent.GetChild(i).gameObject;child.SetActive(false);
                if(Application.isPlaying)UnityEngine.Object.Destroy(child);else UnityEngine.Object.DestroyImmediate(child);
            }
            var data=CellsData();
            var scene=Array.Find(data.scenes,s=>s.name=="BattlePassRewardCell");
            if(scene==null)throw new InvalidOperationException("Missing BattlePassRewardCell scene");
            int count=0;
            // Scroller 0x29D52C4 uses ordinary reward cells and a separate extra-reward cell.
            foreach(var level in pass.level_tasks??Array.Empty<RecoveredBattlePassLevel>())
            {
                if(level==null)continue;
                var tree=RecoveredUiBuilder.Build(data,scene,parent,camera);
                RecoveredUiBuilder.UseAuthoredLayoutRoot(tree,scene.name,parent);
                var cell=tree.Root.transform as RectTransform;
                cell.anchoredPosition=new Vector2(0,-TopPadding-count*cell.sizeDelta.y);
                var label=cell.Find("Rank/Text").GetComponent<Text>();label.text=(level.level+1).ToString();
                // Number sprites require their native digit binding; retain the authored Text fallback.
                cell.Find("Rank/Numbers").gameObject.SetActive(false);
                // BattlePassRewardCell.RefreshCellView: UnlockedMask active while unlockingLevel.level <= cell level.
                cell.Find("CellMask").gameObject.SetActive(count>=unlocking);
                BindContainer(data,cell.Find("Free"),level.free,false,pass.has_purchased);
                BindContainer(data,cell.Find("VIpPass"),level.vip,true,pass.has_purchased);
                BindClaim(cell.Find("Free"),level.free,0,claim);
                BindClaim(cell.Find("VIpPass"),level.vip,0,pass.has_purchased?claim:null);
                count++;
            }
            // EnhancedScroller is not available in the port; retain authored cell height in ScrollRect.
            var height=scene.objects[0].rect[7];CellHeight=height;
            var extraScene=Array.Find(data.scenes,s=>s.name=="BattlePassExtraRewardCell");
            if(extraScene!=null)
            {
                var extra=RecoveredUiBuilder.Build(data,extraScene,parent,camera);
                RecoveredUiBuilder.UseAuthoredLayoutRoot(extra,extraScene.name,parent);
                var rect=(RectTransform)extra.Root.transform;
                rect.sizeDelta=new Vector2(rect.sizeDelta.x,ExtraHeight);rect.anchoredPosition=new Vector2(0,-TopPadding-count*height);
                var bonus=pass.bonus??Array.Empty<RecoveredTaskPeriodItem>();
                int received=0;RecoveredTaskPeriodItem available=null;
                foreach(var task in bonus)if(task!=null){if(task.status==2)received++;else if(task.status==1&&available==null)available=task;}
                // RefreshCellView RVA 0x2AF27A8 also exposes a level-based fallback when no task has status1.
                int unlocked=((pass.level_tasks?.Length??0)+bonus.Length)>0?RecoveredBattlePassProgress.From(pass).DisplayLevel:0;
                bool full=unlocked>=(pass.level_tasks?.Length??0);
                rect.Find("CellMask").gameObject.SetActive(!full);
                // BattlePassExtraRewardCell: I18N("received") + " {0}/<color=#FC411A>{1}</color>".
                var recvText=rect.Find("Background/BG/exParent/ReveivedText").GetComponent<Text>();recvText.supportRichText=true;
                recvText.text=RecoveredLocalization.Text("received","Received")+" "+received+"/<color=#FC411A>"+bonus.Length+"</color>";
                var vipBtn=rect.Find("Background/VipPassBtn");vipBtn.gameObject.SetActive(!pass.has_purchased);
                var vipLabel=vipBtn.GetComponentInChildren<Text>(true);if(vipLabel!=null)vipLabel.text=RecoveredLocalization.Text("VIP_passbonus",vipLabel.text);
                var vipButton=vipBtn.GetComponent<Button>();if(vipButton!=null){vipButton.onClick.RemoveAllListeners();vipButton.onClick.AddListener(()=>vip?.Invoke());}
                var button=rect.Find("Background/BG/exParent/ReveiceBtn").GetComponent<Button>();
                bool showReceive=received<bonus.Length&&(available!=null||(pass.level_tasks?.Length??0)+received<unlocked);
                button.gameObject.SetActive(showReceive);
                button.interactable=claim!=null&&full&&pass.has_purchased&&available!=null&&!string.IsNullOrEmpty(available.tid)&&available.need_ad==0;
                button.onClick.RemoveAllListeners();
                var selected=available;
                button.onClick.AddListener(()=>{if(button.interactable)claim(selected,0,button);});
                parent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,TopPadding+count*height+ExtraHeight);
            }
            else parent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,TopPadding+count*height);
            // Resolve new content/viewport bounds before restoring the existing list's offset.
            LayoutRebuilder.ForceRebuildLayoutImmediate(parent);
            Canvas.ForceUpdateCanvases();
            parent.anchoredPosition=preserveScroll?position:Vector2.zero;
            if(scroll!=null)
            {
                scroll.StopMovement();
                if(!preserveScroll)scroll.verticalNormalizedPosition=1;
            }
            Canvas.ForceUpdateCanvases();
        }
        private static void BindClaim(Transform container,RecoveredTaskPeriodItem task,int type,Action<RecoveredTaskPeriodItem,int,Button> claim)
        {
            foreach(var button in container.GetComponentsInChildren<Button>(true))
            {
                button.onClick.RemoveAllListeners();
                button.interactable=claim!=null&&task!=null&&task.status==1&&task.need_ad==0&&!string.IsNullOrEmpty(task.tid)&&button.name=="ReceiveBtn";
                var target=button;
                button.onClick.AddListener(()=>{if(target.interactable)claim(task,type,target);});
            }
        }
        // DiamondImage.SetDiamond, native-expanded 0x2AF4E48 and serialized DiamondTextures order.
        internal static int DiamondIndex(int quantity)
        {
            if(quantity<=0)return 0;
            if(quantity<=100)return (quantity-1)/25;
            if(quantity<=150)return 4;
            if(quantity<=250)return 5;
            if(quantity<=1500)return 6;
            if(quantity<=3000)return 7;
            if(quantity<=7000)return 8;
            return quantity<=12000?9:10;
        }
        private static readonly long[] DiamondSprites={3205420759337366382,-1572751035783244487,-2146947574363465261,-7766419136579984734,-7869597558075028958,-88553308187825991,-326585753505158145,-8803654637615215888,-1020985930838149902,-6168142473530558835,-956927641279571672};
        // AbstractBattlePassRewardView.UpdateLockStatus (0x29D1C04): status 2 -> received mask, no lock; VIP row without VIP -> lock, no receive;
        // status 1 -> receive button; status 0 -> lock.
        internal static void SetState(Transform view,Transform mask,RecoveredTaskPeriodItem task,bool vipRow,bool hasVip)
        {
            bool done=task.status==2,vipLocked=vipRow&&!hasVip&&!done;
            bool receive=!done&&!vipLocked&&task.status==1;
            if(mask!=null)mask.gameObject.SetActive(done);
            var lockIcon=view.Find("LockIcon");if(lockIcon!=null)lockIcon.gameObject.SetActive(!done&&(vipLocked||task.status==0));
            var rb=view.Find("ReceiveBtn");if(rb!=null)rb.gameObject.SetActive(receive&&task.need_ad==0);
            var ab=view.Find("ADReceiveBtn");if(ab!=null)ab.gameObject.SetActive(receive&&task.need_ad!=0);
            foreach(var button in view.GetComponentsInChildren<Button>(true))button.interactable=false;
        }
        private static void BindCosmetic(RecoveredUiData data,Transform container,RecoveredTaskPeriodItem task,RecoveredTaskReward reward,bool vipRow,bool hasVip)
        {
            string variant=null,title=null,path=null;SongImage image=null;
            switch(reward.type)
            {
                case (int)RecoveredRewardType.Role: variant="Role";title=reward.role?.title;image=reward.role?.icon;path="RateBg/BFCover/BFIcon";break;
                case (int)RecoveredRewardType.Border: variant="NameBox";title=reward.name_box?.box_title;image=reward.name_box?.fore_box;path="RateBg/Image";break;
                case (int)RecoveredRewardType.Decor: variant="Decor";title=reward.decor?.title;image=reward.decor?.icon;path="RateBg/DecorCover/DecorIcon";break;
            }
            if(variant==null||image==null){Debug.Log("[BBPC.Pass] recompensa tipo "+reward.type+" sin vista portada (oculta)");container.gameObject.SetActive(false);return;}
            container.gameObject.SetActive(true);
            var view=container.Find(variant);view.gameObject.SetActive(true);
            view.Find("RoleName").GetComponent<Text>().text=title??"";
            foreach(var node in view.GetComponentsInChildren<Transform>(true))if(node.name=="UpgradeIcon"||node.name=="Upgrade"||node.name=="MAX")node.gameObject.SetActive(false);
            var rate=view.Find("RateBg");
            foreach(var node in view.GetComponentsInChildren<Transform>(true))if(node.name=="Cover Override"||node.name=="LoadingIndicator")node.gameObject.SetActive(false);
            var rolePath=variant=="Role"?rate.Find("BFCover"):null;
            if(rolePath!=null)
            {
                // type 2 = skin (Role): rarity frame/icon from the original sprite set (RecoveredRarity has the sharedassets3 fallback).
                var ri=rolePath.Find("RarityIcon");
                RecoveredRarity.Apply(data,rolePath.GetComponent<Image>(),ri!=null?ri.GetComponent<Image>():null,reward.role,true);
            }
            else foreach(var node in view.GetComponentsInChildren<Transform>(true))if(node.name=="RarityIcon")node.gameObject.SetActive(false);
            if(variant=="Decor")
            {
                // type 5 = accessory: location icon (IconImage) as in the claim dialog, DecorIcon fitted into DecorCover.
                var location=rate.Find("DecorCover/IconImage")?.GetComponent<Image>();
                if(location!=null){location.sprite=RecoveredRewardSprites.DecorLocation(reward.decor);location.gameObject.SetActive(true);location.enabled=location.sprite!=null;}
            }
            Transform mask=null;foreach(var node in view.GetComponentsInChildren<Transform>(true))if(node.name=="RoleMask"){mask=node;break;}
            SetState(view,mask,task,vipRow,hasVip);
            var host=container.GetComponentInParent<RecoveredFrontend>();
            var cache=host.GetComponent<RecoveredCoverCache>()??host.gameObject.AddComponent<RecoveredCoverCache>();
            var raw=view.Find(path).GetComponent<RawImage>();
            raw.gameObject.SetActive(true); // BFIcon/DecorIcon/Image vienen inactivos en el prefab: con el binding inactivo la descarga asincrona se descartaba (isActiveAndEnabled)
            var binding=raw.gameObject.GetComponent<RecoveredCoverBinding>()??raw.gameObject.AddComponent<RecoveredCoverBinding>();
            // fitParent: keep the icon inside its authored cover (skins/accessories came out at native size).
            if(variant!="NameBox"){binding.fitBox=new Vector2(270f,260f);binding.useAuthoredBox=true;} // BFCoverNetImage/DecorCoverNetImage.LoadWithIndicator: wi=270 hi=260 fijos (0x43870000/0x43820000), ajuste uniforme; useAuthoredBox solo recentra en el centro authored (pivote 0.5: igual que sizeDelta)
            Debug.Log("[BBPC.Pass] cell "+variant+" type="+reward.type+" title="+title+" roleType="+(reward.role!=null?reward.role.type.ToString():"-")+" rarity="+(reward.role!=null?reward.role.rarity+"/"+reward.role.rarity_v2:"-")+" img="+RecoveredCoverCache.PublicUrl(image));
            binding.Bind(cache,image,raw,null,true,variant!="NameBox");
        }
        internal static void BindContainer(RecoveredUiData data,Transform container,RecoveredTaskPeriodItem task,bool vipRow,bool hasVip)
        {
            foreach(Transform variant in container)variant.gameObject.SetActive(false);
            var rewards=task?.rewards;
            if(rewards==null||rewards.Length!=1||rewards[0]==null)
            {container.gameObject.SetActive(false);return;}
            if(rewards[0].type!=1)
            {
                BindCosmetic(data,container,task,rewards[0],vipRow,hasVip);return;
            }
            container.gameObject.SetActive(true);
            var diamond=container.Find("Diamond");diamond.gameObject.SetActive(true);
            diamond.Find("Number/DiamondNumber").GetComponent<Text>().text="+"+rewards[0].quantity;
            var cover=diamond.Find("Bg/Cover").GetComponent<Image>();
            cover.sprite=RecoveredUiBuilder.Asset<Sprite>(data,"CAB-d4ae4a224753834d14d1971b7cbfabf3:"+DiamondSprites[DiamondIndex(rewards[0].quantity)]);
            cover.preserveAspect=false;
            diamond.Find("Bg/Cover Override").gameObject.SetActive(false);
            diamond.Find("Bg/LoadingIndicator").gameObject.SetActive(false);
            SetState(diamond,diamond.Find("Bg/DiamondMask"),task,vipRow,hasVip);
            // Battle-pass claims go through BindClaim (task/battle/reward), never the check-in route.
        }
    }
}
