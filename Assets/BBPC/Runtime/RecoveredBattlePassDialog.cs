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
                if(button!=null){button.interactable=true;button.onClick.RemoveAllListeners();button.onClick.AddListener(ShowBattlePassVipPlaceholder);}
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

        private void ShowBattlePassVipPlaceholder()
        {
            Debug.Log("[BBPC.Pass] VipPassBtn: dialogo VIP (vip_pass/enter_refer=battle_pass_extra) aun no portado");
            ShowSimpleConfirm("VIP: pendiente de portar (compra de suscripcion).",null,false);
        }

        private void OnBuyNextBattlePassLevel(RecoveredBattlePassData pass,int cost,int request)
        {
            if(!Current(request)||!pendingClaims.Add("exchange"))return;
            cost=RecoveredBattlePassHelpers.NextLevelCost(pass); // como el original: DiamondForNextRank vivo al pulsar
            string message=RecoveredLocalization.Text("use_diamonds_levelup","Use _$$_ gems to unlock the next level reward of Battle Pass?").Replace("_$$_",cost.ToString());
            ShowSimpleConfirm(message,()=>StartCoroutine(ExchangeBattlePass(pass,cost,request)),true,()=>pendingClaims.Remove("exchange"));
        }

        private IEnumerator ExchangeBattlePass(RecoveredBattlePassData pass,int cost,int request)
        {
            var wealth=host.Services.Account.Wealth;
            if(wealth!=null&&wealth.diamond<cost)
            {
                Debug.Log("[BBPC.Pass] gemas insuficientes ("+wealth.diamond+"<"+cost+"): el original ofrece ir a la tienda");
                pendingClaims.Remove("exchange");
                if(Current(request))ShowSimpleConfirm(RecoveredLocalization.Text("gem_not_enough","Not enough gems. Go to purchase?"),null,false);
                yield break;
            }
            RecoveredBattlePassExchangeData result=null;
            using(RecoveredClaimLoading.Begin(host.transform,host.PortraitCamera))
                yield return host.Services.ExchangeBattlePassLevel(pass.bid,cost,pass.point,value=>result=value);
            if(result!=null){Debug.Log("[BBPC.Pass] exchange ok cost="+result.cost+" point="+result.point);pass.point=result.point;}
            RecoveredBattlePassData refreshed=null;
            yield return host.Services.FetchBattlePass(value=>refreshed=value);
            pendingClaims.Remove("exchange");
            if(Current(request)&&refreshed!=null){BindBattlePassProgress(refreshed);BindBattlePassRewards(refreshed);host.BattlePassBar?.Apply(refreshed);}
            yield return host.Services.RefreshWealth(WealthRefreshTrigger.Reward,value=>{});
        }

        // Minimal alert (BaseDialog CreateAlertDialog equivalent): message + OK (+ Cancel). Child of the open dialog, so Close() removes it.
        private void ShowSimpleConfirm(string message,Action ok,bool withCancel,Action cancelled=null)
        {
            if(!IsOpen)return;
            var shade=new GameObject("BBPCAlert",typeof(RectTransform),typeof(Image));
            shade.transform.SetParent(root.transform,false);
            var shadeRect=(RectTransform)shade.transform;shadeRect.anchorMin=Vector2.zero;shadeRect.anchorMax=Vector2.one;shadeRect.sizeDelta=Vector2.zero;
            shade.GetComponent<Image>().color=new Color(0,0,0,.65f);
            var box=new GameObject("Box",typeof(RectTransform),typeof(Image));box.transform.SetParent(shade.transform,false);
            var boxRect=(RectTransform)box.transform;boxRect.anchorMin=new Vector2(.08f,.36f);boxRect.anchorMax=new Vector2(.92f,.64f);boxRect.sizeDelta=Vector2.zero;
            box.GetComponent<Image>().color=new Color(.1f,.1f,.2f,1f);
            var text=new GameObject("Text",typeof(RectTransform),typeof(Text));text.transform.SetParent(box.transform,false);
            var textRect=(RectTransform)text.transform;textRect.anchorMin=new Vector2(.05f,.38f);textRect.anchorMax=new Vector2(.95f,.95f);textRect.sizeDelta=Vector2.zero;
            var label=text.GetComponent<Text>();label.font=font;label.text=message;label.alignment=TextAnchor.MiddleCenter;label.color=Color.white;
            label.resizeTextForBestFit=true;label.resizeTextMinSize=20;label.resizeTextMaxSize=60;
            Action<string,float,float,Color,Action> make=(caption,x0,x1,color,act)=>
            {
                var b=new GameObject(caption,typeof(RectTransform),typeof(Image),typeof(Button));b.transform.SetParent(box.transform,false);
                var r=(RectTransform)b.transform;r.anchorMin=new Vector2(x0,.06f);r.anchorMax=new Vector2(x1,.32f);r.sizeDelta=Vector2.zero;
                b.GetComponent<Image>().color=color;
                var t=new GameObject("T",typeof(RectTransform),typeof(Text));t.transform.SetParent(b.transform,false);
                var tr=(RectTransform)t.transform;tr.anchorMin=Vector2.zero;tr.anchorMax=Vector2.one;tr.sizeDelta=Vector2.zero;
                var tt=t.GetComponent<Text>();tt.font=font;tt.text=caption;tt.alignment=TextAnchor.MiddleCenter;tt.color=Color.white;tt.resizeTextForBestFit=true;tt.resizeTextMinSize=16;tt.resizeTextMaxSize=50;
                b.GetComponent<Button>().onClick.AddListener(()=>{UnityEngine.Object.Destroy(shade);act?.Invoke();});
            };
            string okText=RecoveredLocalization.Text("ok","OK"),cancelText=RecoveredLocalization.Text("cancel","Cancel");
            if(withCancel){make(cancelText,.08f,.46f,new Color(.45f,.2f,.2f),cancelled);make(okText,.54f,.92f,new Color(.9f,.5f,.05f),ok);}
            else make(okText,.3f,.7f,new Color(.9f,.5f,.05f),ok);
        }
    }

    // Keeps NextByDiamond on the boundary between the last reached level and the next one while the list scrolls
    // (UpdateBuyNextBarTransform/WithScroller); hidden while that boundary is outside the viewport.
    public sealed class RecoveredBattlePassBuyBar : MonoBehaviour
    {
        private RectTransform content,viewport,rect;private int level;private float height;
        public void Setup(RectTransform contentRect,RectTransform viewportRect,int unlockingLevel,float cellHeight)
        {content=contentRect;viewport=viewportRect;level=unlockingLevel;height=cellHeight;rect=(RectTransform)transform;Place();}
        private void LateUpdate(){Place();}
        private void Place()
        {
            if(content==null||viewport==null||rect==null)return;
            var parent=rect.parent as RectTransform;if(parent==null)return;
            // Boundary in content space is -level*cellHeight below the content top (cells anchored top-left, as in Apply).
            Vector3 world=content.TransformPoint(new Vector3(0,-level*height,0));
            Vector3 local=parent.InverseTransformPoint(world);
            float top=local.y+rect.rect.height*.5f-parent.rect.yMax;
            rect.anchoredPosition=new Vector2(rect.anchoredPosition.x,top);
            Vector3 inView=viewport.InverseTransformPoint(world);
            bool visible=inView.y<=viewport.rect.yMax&&inView.y>=viewport.rect.yMin;
            foreach(Transform child in transform)if(child.gameObject.activeSelf!=visible)child.gameObject.SetActive(visible);
        }
    }
}
