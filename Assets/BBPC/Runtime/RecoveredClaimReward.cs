using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    public sealed partial class RecoveredHomeDialogs
    {
        private GameObject rewardRoot;
        private bool rewardStandalone; // premios cobrados fuera de los dialogos de Home (evento): no dependen de la lista abierta
        public void ShowStandaloneRewards(RecoveredTaskReward[] rewards,bool preview){rewardPreview=preview;rewardStandalone=true;ShowClaimRewards(rewards,generation);}
        private bool rewardPreview; // solo pruebas (driver): sin POST ni DealReward
        private System.Collections.IEnumerator AnimateClaimLighting(GameObject popup,Transform lighting)
        {
            // 6.0.6 ResultLighting clip -1410213415492431638, controller 1887317873089241960.
            // Original root Euler Z keys: (0,0), (1.25,-180), (2.5,-360), linear, looping.
            float elapsed=0;
            while(popup!=null&&popup.activeSelf)
            {
                lighting.localRotation=Quaternion.Euler(0,0,-144f*(elapsed%2.5f));
                yield return null;
                elapsed+=Time.deltaTime;
            }
        }
        private void CloseClaimReward()
        {
            if(rewardRoot==null)return;
            rewardRoot.SetActive(false);
            if(Application.isPlaying)Destroy(rewardRoot);else DestroyImmediate(rewardRoot);
            rewardRoot=null;
        }
        private void ShowClaimRewards(RecoveredTaskReward[] rewards,int request,int index=0,bool periodPoints=false)
        {
            if(!rewardPreview&&!rewardStandalone&&index!=0&&!Current(request))return; // index 0 = premio ya cobrado: se aplica y muestra aunque cambie la lista
            CloseClaimReward();
            if(index==0&&rewards!=null&&!rewardPreview){RecoveredDealReward.Apply(host.Services,rewards);StartCoroutine(RecoveredDealReward.Reconcile(host.Services));} // RewardHelper.DealReward
            while(index<(rewards?.Length??0)&&(rewards[index]==null||rewards[index].type==(int)RecoveredRewardType.ActivePoint||rewards[index].type==(int)RecoveredRewardType.EventActivePoint||(periodPoints&&(rewards[index].type==(int)RecoveredRewardType.DailyActivePoint||rewards[index].type==(int)RecoveredRewardType.WeeklyActivePoint))))index++;
            if(index>=(rewards?.Length??0)){rewardPreview=false;rewardStandalone=false;return;}
            var reward=rewards[index];
            var resource=Resources.Load<TextAsset>("RecoveredClaimReward606/dialogs");
            if(resource==null)throw new InvalidOperationException("Missing original claim reward dialog");
            var data=JsonUtility.FromJson<RecoveredUiData>(resource.text);
            var scene=Array.Find(data.scenes,s=>s.name=="GetRewardDialog");
            var tree=RecoveredUiBuilder.Build(data,scene,host.transform,host.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(tree,scene.name,host.transform);
            rewardRoot=tree.Root;rewardRoot.transform.localScale=Vector3.one;
            var canvas=rewardRoot.GetComponentInChildren<Canvas>(true);
            canvas.overrideSorting=true;canvas.sortingOrder=960;
            var mask=RequirePath(rewardRoot.transform,"MaskImage");
            foreach(var name in new[]{"AwardDisplayCell1","AwardDisplayCell2","AwardDisplayCell3"})RequirePath(rewardRoot.transform,name).gameObject.SetActive(false);
            RecoveredGetRewardView.Bind(host,data,mask,reward);
            var button=RequirePath(mask,"GetButton").GetComponent<Button>();
            RequirePath(button.transform,"Text").GetComponent<Text>().text=RecoveredLocalization.Text("receive","RECLAMAR");
            button.interactable=true;button.onClick.RemoveAllListeners();
            int next=index+1;
            button.onClick.AddListener(()=>ShowClaimRewards(rewards,request,next,periodPoints));
            rewardRoot.SetActive(true);Canvas.ForceUpdateCanvases();
            StartCoroutine(AnimateClaimLighting(rewardRoot,RequirePath(mask,"Lighting")));
        }
        // Driver `rewardpreview TYPE [id]`: abre el GetRewardDialog con datos reales de la cuenta (primer rol/decor/nameframe/efecto propios). Sin POST.
        public void PreviewReward(int type,string id)
        {
            var svc=host.Services;var roles=svc.Account.ServerRoles;var user=svc.Account.ServerProfile==null?null:svc.Account.ServerProfile.user;
            var rw=new RecoveredTaskReward{type=type,quantity=2};
            switch((RecoveredRewardType)type)
            {
                case RecoveredRewardType.Diamond:rw.quantity=string.IsNullOrEmpty(id)?100:int.Parse(id);break;
                case RecoveredRewardType.Role:
                    foreach(var c in(roles==null?null:roles.bfs)??new RecoveredCustomRole[0])if(c!=null&&c.role!=null&&(string.IsNullOrEmpty(id)||c.role.rid==id)){rw.role=c.role;break;}
                    break;
                case RecoveredRewardType.Border:rw.name_box=user==null?null:user.name_box;break;
                case RecoveredRewardType.Decor:
                    foreach(var d in(roles==null?null:roles.decors)??new RecoveredOwnedDecor[0])if(d!=null&&d.decor!=null){rw.decor=d.decor;break;}
                    break;
                case RecoveredRewardType.EntryEffect:rw.entry_effect=user!=null&&user.entry_effects!=null&&user.entry_effects.Length>0?user.entry_effects[0]:null;break;
            }
            Debug.Log("[BBPC.Reward] preview type="+type+" role="+(rw.role!=null)+" box="+(rw.name_box!=null)+" decor="+(rw.decor!=null)+" effect="+(rw.entry_effect!=null));
            rewardPreview=true;ShowClaimRewards(new[]{rw},generation);
        }
    }
}
