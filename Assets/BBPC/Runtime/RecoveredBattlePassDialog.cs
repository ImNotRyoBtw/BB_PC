using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // BattlePassDialog extras (6.0.6 Ghidra): FinalSBF (RefreshFinalReward 0x29D4CE8, last level VIP task), VipPassBtn,
    // BattlePassDiamondBuyNextBar (UpdateBuyNextBarTransform 0x29D57D8) + BattlePassManager.TryExchangeDiamondForNextLevel (0x266A35C).
    public sealed partial class RecoveredHomeDialogs
    {
        internal void BindBattlePassExtras(RecoveredBattlePassData pass)
        {
            if(!IsOpen||root.name!="BattlePassDialog")return;
            int request=generation;
            var data=RecoveredBattlePassCells.CellsData();
            // FinalSBF: last level's VIP reward (locked without VIP), same container binding as the VIP column.
            var finalBox=root.transform.Find("TopPanel/FinalSBF");
            var levels=pass.level_tasks;
            if(finalBox!=null&&levels!=null&&levels.Length>0)
            {
                var container=finalBox.Find("BattlePassReward");
                finalBox.gameObject.SetActive(true);
                if(container!=null)RecoveredBattlePassCells.BindContainer(data,container,levels[levels.Length-1].vip,true,pass.has_purchased);
            }
            // VipPassBtn: Awake hides it when VIP is owned. The VIP dialog is not ported: placeholder + log.
            var vip=root.transform.Find("TopPanel/TopPanelRight/VipPassBtn");
            if(vip!=null)
            {
                vip.gameObject.SetActive(!pass.has_purchased);
                var label=vip.GetComponentInChildren<Text>(true);
                if(label!=null)label.text=RecoveredLocalization.Text("VIP_passbonus",label.text);
                var button=vip.GetComponent<Button>();
                if(button!=null){button.interactable=true;button.onClick.RemoveAllListeners();button.onClick.AddListener(ShowBattlePassVip);}
            }
            // NextByDiamond bar between the last reached level and the next one.
            var bar=root.transform.Find("Rewards/NextByDiamond");
            if(bar!=null)
            {
                bool full=RecoveredBattlePassHelpers.IsFullLevelUnlocked(pass);
                bar.gameObject.SetActive(!full);
                if(!full)
                {
                    int cost=RecoveredBattlePassHelpers.NextLevelCost(pass);
                    foreach(var text in bar.GetComponentsInChildren<Text>(true))text.text=cost.ToString();
                    var track=bar.GetComponent<RecoveredBattlePassBuyBar>()??bar.gameObject.AddComponent<RecoveredBattlePassBuyBar>();
                    track.Setup(root.transform.Find("Rewards/RewardScroll/Viewport/Content") as RectTransform,root.transform.Find("Rewards/RewardScroll/Viewport") as RectTransform,
                        RecoveredBattlePassHelpers.UnlockingIndex(pass),RecoveredBattlePassCells.CellHeight);
                    var buy=bar.GetComponentInChildren<Button>(true);
                    if(buy==null){var host2=bar.Find("Diamond");buy=(host2!=null?host2.gameObject:bar.gameObject).AddComponent<Button>();}
                    buy.interactable=true;buy.onClick.RemoveAllListeners();
                    buy.onClick.AddListener(()=>OnBuyNextBattlePassLevel(pass,cost,request));
                    Debug.Log("[BBPC.Pass] NextByDiamond cost="+cost+" unlockingLevel="+RecoveredBattlePassHelpers.UnlockingIndex(pass)+" point="+pass.point+" pbd="+pass.point_by_diamond);
                }
            }
        }

        // BattlePassDialog.OnClickVipPassBtn (0x29D...): BattlePassProductHelper.ShowBuyPassDialog("vip_pass","enter_refer","battle_pass_top").
        // Aqui se abre el SubscribeDialog original (heavydialog4); la compra (suscripcion de tienda) no esta portada: Subscribe no hace nada.
        internal void ShowBattlePassVip()
        {
            if(!IsOpen)return;
            RecoveredBattlePassVipDialog.Open(host,host.transform);
        }

        private void OnBuyNextBattlePassLevel(RecoveredBattlePassData pass,int cost,int request)
        {
            if(!Current(request)||!pendingClaims.Add("exchange"))return;
            cost=RecoveredBattlePassHelpers.NextLevelCost(pass); // como el original: DiamondForNextRank vivo al pulsar
            string message=RecoveredLocalization.Text("use_diamonds_levelup","Use _$$_ gems to unlock the next level reward of Battle Pass?").Replace("_$$_",cost.ToString());
            if(RecoveredBattlePassVipDialog.OpenTips(host,host.transform,message,()=>StartCoroutine(ExchangeBattlePass(pass,cost,request)),()=>pendingClaims.Remove("exchange"))==null)
                pendingClaims.Remove("exchange");
        }

        private IEnumerator ExchangeBattlePass(RecoveredBattlePassData pass,int cost,int request)
        {
            var wealth=host.Services.Account.Wealth;
            if(wealth!=null&&wealth.diamond<cost)
            {
                Debug.Log("[BBPC.Pass] gemas insuficientes ("+wealth.diamond+"<"+cost+"): el original ofrece ir a la tienda");
                pendingClaims.Remove("exchange");
                if(Current(request))RecoveredBattlePassVipDialog.OpenTips(host,host.transform,RecoveredLocalization.Text("gem_not_enough","Not enough gems. Go to purchase?"),()=>Debug.Log("[BBPC.Pass] gemas insuficientes: ir a la tienda no portado desde el pase"),null);
                yield break;
            }
            RecoveredBattlePassExchangeData result=null;
            using(RecoveredClaimLoading.Begin(host.transform,host.PortraitCamera))
                yield return host.Services.ExchangeBattlePassLevel(pass.bid,cost,pass.point,value=>result=value);
            if(result!=null){Debug.Log("[BBPC.Pass] exchange ok cost="+result.cost+" point="+result.point);pass.point=result.point;}
            RecoveredBattlePassData refreshed=null;
            yield return host.Services.FetchBattlePass(value=>refreshed=value);
            pendingClaims.Remove("exchange");
            if(Current(request)&&refreshed!=null){BindBattlePassProgress(refreshed);BindBattlePassRewards(refreshed);}
            yield return host.Services.RefreshWealth(WealthRefreshTrigger.Reward,value=>{});
        }
    }

    // Keeps NextByDiamond on the boundary between the last reached level and the next one while the list scrolls
    // (UpdateBuyNextBarTransform/WithScroller); hidden while that boundary is outside the viewport.
    public sealed class RecoveredBattlePassBuyBar : MonoBehaviour
    {
        private RectTransform content,viewport,rect;private int level;private float height,topPadding=RecoveredBattlePassCells.TopPadding;
        public void Setup(RectTransform contentRect,RectTransform viewportRect,int unlockingLevel,float cellHeight,float padding=RecoveredBattlePassCells.TopPadding)
        {topPadding=padding;content=contentRect;viewport=viewportRect;level=unlockingLevel;height=cellHeight;rect=(RectTransform)transform;Place();}
        private void LateUpdate(){Place();}
        private void Place()
        {
            if(content==null||viewport==null||rect==null)return;
            var parent=rect.parent as RectTransform;if(parent==null)return;
            // Boundary in content space is -level*cellHeight below the content top (cells anchored top-left, as in Apply).
            Vector3 world=content.TransformPoint(new Vector3(0,-(topPadding+level*height),0));
            Vector3 local=parent.InverseTransformPoint(world);
            float top=local.y+rect.rect.height*.5f-parent.rect.yMax;
            rect.anchoredPosition=new Vector2(rect.anchoredPosition.x,top);
            Vector3 inView=viewport.InverseTransformPoint(world);
            bool visible=inView.y<=viewport.rect.yMax&&inView.y>=viewport.rect.yMin;
            foreach(Transform child in transform)if(child.gameObject.activeSelf!=visible)child.gameObject.SetActive(visible);
        }
    }
}
