using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BBPC.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Windows presentation. Get More uses the evidenced direct reward endpoint; gains remain server-owned.
    public sealed class RecoveredResultPanel : MonoBehaviour
    {
        public RecoveredStageResult CurrentResult { get; private set; }
        public string ReportStatus { get; private set; }
        public RecoveredReportResultData ConfirmedReport { get; private set; }
        private RecoveredFrontend frontend;
        private GameObject root;
        private Text reward;
        private Font font;
        private bool claimingReward, rewardAttempted;
        private string reportClientId, rewardStatus;
        private Text factorStrip, getMoreLabel, baseDiamondLabel, claimedLabel;
        private RectTransform rewardRoot, rewardBar, rewardCursor;
        private GameObject claimedImage, rewardDiamondImage;
        private Button getMore;
        private float factorStarted;
        public int SelectedFactorIndex { get; private set; }
        public int? ConfirmedRewardGain { get; private set; }
        private readonly List<GameObject> rows = new List<GameObject>();
        private RecoveredRecommendation displayedRecommendation;
        private RecoveredCoverCache covers;
        private RecoveredDiamondRewardDialog diamondDialog;
        private GameObject obtained;
        private Text appendDiamondsTextObtained;

        public void Build(RecoveredFrontend owner)
        {
            if (root != null) return;
            frontend = owner;
            var room = owner.PlayRoom;
            font = room.ResultDifficultyText.font;
            var header = room.ResultHeader.Find("ResultHeadView").transform;
            reward = Label(header, "Windows confirmed reward", 700, 200, 20);
            reward.resizeTextForBestFit = true;
            reward.resizeTextMinSize = 16;
            reward.resizeTextMaxSize = 20;
            rewardRoot = room.ResultHeader.Find("GetDiamonds").GetComponent<RectTransform>();
            rewardBar = rewardRoot.Find("SlidingRewardBar").GetComponent<RectTransform>();
            rewardCursor = rewardBar.Find("Cursor").GetComponent<RectTransform>();
            baseDiamondLabel = rewardRoot.Find("DiaImage/DiaText").GetComponent<Text>();
            getMore = rewardRoot.Find("GetMoreButton").GetComponent<Button>();
            getMoreLabel = getMore.transform.Find("DiaImage/DiaText").GetComponent<Text>();
            rewardDiamondImage = getMore.transform.Find("DiaImage").gameObject;
            claimedImage = getMore.transform.Find("GetImage").gameObject;
            claimedLabel = claimedImage.transform.Find("Text")?.GetComponent<Text>();
            diamondDialog = gameObject.AddComponent<RecoveredDiamondRewardDialog>();
            obtained = room.ResultHeader.Find("Obtained");
            appendDiamondsTextObtained = room.ResultHeader.Find("appendDiamondsTextObtained")?.GetComponent<Text>();
            // TODO: recover ResultDiamondPart's serialized Obtained (0x48) and
            // appendDiamondsTextObtained (0x40) prefab references/layout (dump TDI 2271).
            // Neither node is in gameplay.json; retain the recovered GetImage/GetDiaImage state.
            getMore.transform.Find("ADImage").gameObject.SetActive(true);
            // Keep authored geometry of the original reward controls.
            factorStrip = Label(header, "Windows reward factors", 950, 60, 22);
            getMore.onClick.RemoveAllListeners(); getMore.onClick.AddListener(ClaimSelectedReward);
            rewardRoot.gameObject.SetActive(false);
            root = new GameObject("Windows result recommendations", typeof(RectTransform));
            root.transform.SetParent(room.ResultView.Find("Content").transform, false);
            var headerHeight=Math.Abs(header.GetComponent<RectTransform>().sizeDelta.y);
            Place(root.GetComponent<RectTransform>(), headerHeight, 0);
            root.GetComponent<RectTransform>().sizeDelta=new Vector2(Math.Abs(owner.Data.row.objects[0].rect[6]),0);
            covers=owner.GetComponent<RecoveredCoverCache>()??owner.gameObject.AddComponent<RecoveredCoverCache>();
            root.SetActive(false);
            headFavorite=room.ResultHeader.Find("FavoritesButton").GetComponent<Button>();headFavorite.interactable=true;headFavorite.onClick.RemoveAllListeners();
            headFavorite.onClick.AddListener(()=>{var song=frontend.Selection.Song;if(song!=null)frontend.FullCatalog?.ToggleFavorite(song);});
            var next=room.ResultView.Find("NextButton").GetComponent<Button>();next.interactable=true;next.onClick.RemoveAllListeners();
            next.onClick.AddListener(()=>{var first=displayedRecommendation?.Stages.FirstOrDefault(x=>x?.stage!=null);if(first==null)return;RecoveredSoundManager.PlayOneShot("SE_Tap");PlayRow(first);}); // PlayNext 0x28650DC: la primera recomendada; sin ninguna no hace nada
            pageUp=room.ResultView.Find("PageUpButton");var up=pageUp.GetComponent<Button>();up.interactable=true;up.onClick.RemoveAllListeners();
            scroll=room.ResultView.Find("ScrollView").GetComponent<ScrollRect>();up.onClick.AddListener(()=>{movingUp=true;scroll.StopMovement();}); // PageUp 0x2864B3C
        }
        private const float CellSize=220,Spacing=20; // ResultViewController.GetCellViewSize 0x286423C (220) + separacion del EnhancedScroller (medida en la 6.1: una fila cada 240)
        private bool favoritesHooked;private Button headFavorite;private GameObject pageUp;private ScrollRect scroll;private bool movingUp;private readonly List<(SongItem item,Image image)> rowFavorites=new List<(SongItem,Image)>();
        private void SetFavorite(Image image,SongMetadata song){if(image!=null&&song!=null)image.sprite=RecoveredUiBuilder.Asset<Sprite>(frontend.Data,frontend.FullCatalog!=null&&frontend.FullCatalog.IsFavorite(song)?"resources.assets:1618":"resources.assets:1511");}
        private void RefreshFavorites()
        {
            if(root==null)return;if(!favoritesHooked&&frontend.FullCatalog!=null){favoritesHooked=true;frontend.FullCatalog.FavoritesChanged+=RefreshFavorites;}
            SetFavorite(headFavorite.transform.Find("FavoriteImageImage")?.GetComponent<Image>(),frontend.Selection.Song);
            foreach(var entry in rowFavorites)SetFavorite(entry.image,entry.item.stage);
        }
        // Update 0x2863F40: "subir" visible con el contenido desplazado mas de 1; al pulsarlo se acerca a 0 un 10 % por fotograma y cualquier toque lo corta.
        private void UpdatePageUp()
        {
            if(scroll==null||root==null||!root.activeInHierarchy)return;var content=scroll.content;bool down=content.anchoredPosition.y>1;
            if(pageUp.activeSelf!=down&&!(movingUp&&down))pageUp.SetActive(down);if(!down||Input.anyKeyDown)movingUp=false;
            if(movingUp){pageUp.SetActive(false);content.anchoredPosition=Vector2.Lerp(content.anchoredPosition,Vector2.zero,.1f);}
        }
        private void PlayRow(SongItem item){if(RecoveredCatalogView.IsAdGated(item))item.restriction.unlock_status=true; /* igual que el boton de anuncio de la lista principal */frontend.ShowCatalog();frontend.FullCatalog?.Select(item,true);}

        public void SetOpen(bool open)
        {
            if (root == null) return;
            root.SetActive(open);
            if (!open) diamondDialog.Dismiss();
            reward.gameObject.SetActive(false);
            factorStrip.gameObject.SetActive(false);
            rewardRoot.gameObject.SetActive(open && ConfirmedReport != null);
            if (open) Refresh();
        }

        public void BeginResult(RecoveredStageResult result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (root == null) throw new InvalidOperationException("Build the result panel before showing a result");
            diamondDialog.Dismiss();
            CurrentResult = result; ConfirmedReport = null;
            claimingReward=false;rewardAttempted=false;reportClientId=null;rewardStatus=null;
            ConfirmedRewardGain=null;SelectedFactorIndex=0;factorStarted=Time.unscaledTime;
            ReportStatus = "Reporte pendiente";
            SetOpen(true);
        }

        public bool IsCurrent(RecoveredStageResult result)
        {
            return result != null && ReferenceEquals(CurrentResult, result) &&
                ReferenceEquals(frontend.PlayRoom.Result, result) && frontend.PlayRoom.State == RecoveredPlayState.Results &&
                frontend.Phase == FrontendPhase.ResultRoom;
        }

        public void SetReportStatus(RecoveredStageResult result, string message, RecoveredReportResultData confirmed = null)
        {
            if (!IsCurrent(result)) return;
            if(ConfirmedReport==null&&confirmed!=null)
            {reportClientId=frontend.Services.LastReportClientId;factorStarted=Time.unscaledTime;}
            ReportStatus = message; ConfirmedReport = confirmed; Refresh();
        }

        public void Close()
        {
            CurrentResult = null; ConfirmedReport = null;
            SetOpen(false);
        }

        public void Refresh()
        {
            if (root == null || CurrentResult == null) return;
            reward.text = ReportStatus + "\nDiamantes ganados: " + (ConfirmedReport?.gain_diamond?.ToString(CultureInfo.InvariantCulture) ?? "—") +
                "\nMultiplicador: " + (ConfirmedReport?.multiple_factor?.ToString(CultureInfo.InvariantCulture) ?? "—");
            if(!string.IsNullOrEmpty(rewardStatus))reward.text += "\n"+rewardStatus;
            if(ConfirmedReport==null&&ReportStatus!="Reporte pendiente")frontend.ShowUnavailable(ReportStatus);
            frontend.PlayRoom.ResultHeader.Find("RecordImg").SetActive(ConfirmedReport?.new_record==true);RefreshFavorites();
            RefreshFactors();
            RefreshRecommendations(frontend.Services.LastRecommendation);
        }

        internal void RefreshRecommendations(RecoveredRecommendation recommendation)
        {
            if(ReferenceEquals(displayedRecommendation,recommendation))return;
            displayedRecommendation=recommendation;
            foreach (var row in rows) { row.SetActive(false); Destroy(row); }
            rows.Clear();rowFavorites.Clear();
            float y = Spacing;
            if(recommendation!=null)foreach(var item in recommendation.Stages)
            {
                if(item?.stage==null)continue;
                AddRow(item,recommendation.HotSids.Contains(item.stage.sid),ref y);
            }
            var content = frontend.PlayRoom.ResultView.Find("Content").GetComponent<RectTransform>();
            content.sizeDelta = new Vector2(content.sizeDelta.x, -root.GetComponent<RectTransform>().anchoredPosition.y+y+100);
            root.GetComponent<RectTransform>().sizeDelta=new Vector2(root.GetComponent<RectTransform>().sizeDelta.x,y);
        }

        private bool CanClaim()
        {
            var service=frontend.Services;
            return IsCurrent(CurrentResult)&&ConfirmedReport!=null&&ConfirmedReport.multiple_factors!=null&&
                ConfirmedReport.multiple_factors.Length==7&&!rewardAttempted&&!claimingReward&&
                !frontend.PlayRoom.IsLocalSandbox&&!string.IsNullOrEmpty(reportClientId)&&
                reportClientId==service.LastReportClientId&&CurrentResult.sid==service.LastReportSid&&
                CurrentResult.aid==service.LastReportAid&&
                ((RecoveredStorage.Isolated&&service.OfflinePost!=null)||(!frontend.PlayRoom.UsedLocalRevive&&service.Identity.HasPair&&service.TimeSynced&&service.ProfileVerified));
        }
        private void Update()
        {
            UpdatePageUp();
            if(root==null||!root.activeInHierarchy||!IsCurrent(CurrentResult))return;
            if(CanClaim())
            {
                float x=RecoveredResult606.CursorX(Time.unscaledTime-factorStarted);
                SelectedFactorIndex=RecoveredResult606.FactorIndex(x);
                var position=rewardCursor.localPosition;
                position.x=x;
                rewardCursor.localPosition=position;
            }
            RefreshFactors();
        }
        private void RefreshFactors()
        {
            var factors=ConfirmedReport?.multiple_factors;
            if(factors==null||factors.Length==0)factorStrip.text="Multiplicadores pendientes del reporte";
            else
            {
                var labels=new string[factors.Length];
                for(int i=0;i<factors.Length;i++)labels[i]=(i==SelectedFactorIndex?"[":" ")+"×"+factors[i].ToString(CultureInfo.InvariantCulture)+(i==SelectedFactorIndex?"]":" ");
                factorStrip.text=string.Join("   ",labels);
                var names=new[]{"x2 Text Left","x3 Text Left","x4 Text Left","x5 Text","x4 Text","x3 Text","x2 Text"};
                if(factors.Length==names.Length)for(int i=0;i<names.Length;i++)
                    rewardBar.Find(names[i]).GetComponent<Text>().text="X"+factors[i].ToString(CultureInfo.InvariantCulture);
            }
            rewardRoot.gameObject.SetActive(root.activeSelf && ConfirmedReport != null);
            baseDiamondLabel.text="+ "+(ConfirmedReport?.gain_diamond?.ToString(CultureInfo.InvariantCulture)??"—");
            getMore.transform.Find("ADImage").gameObject.SetActive(!ConfirmedRewardGain.HasValue);
            getMore.interactable=CanClaim();
            bool received=ConfirmedRewardGain.HasValue;
            claimedImage.SetActive(received); rewardDiamondImage.SetActive(!received);
            if (obtained != null) obtained.SetActive(received);
            if (appendDiamondsTextObtained != null)
            {
                appendDiamondsTextObtained.gameObject.SetActive(received);
                if (received) appendDiamondsTextObtained.text = "+ " + ConfirmedRewardGain.Value.ToString(CultureInfo.InvariantCulture);
            }
            if(claimedLabel!=null)claimedLabel.text="Reclamadas";
            if(received)
            {
                claimedImage.transform.Find("GetDiaImage").gameObject.SetActive(true);
                var receivedLabel=claimedImage.transform.Find("GetDiaImage/DiaText")?.GetComponent<Text>();
                if(receivedLabel!=null)receivedLabel.text="+ "+ConfirmedRewardGain.Value.ToString(CultureInfo.InvariantCulture);
            }
            if(claimingReward)getMoreLabel.text="Reclamando…";
            else if(rewardAttempted)getMoreLabel.text="Enviada";
            else if(factors!=null&&factors.Length>0&&ConfirmedReport.gain_diamond.HasValue)
                getMoreLabel.text="+ "+(ConfirmedReport.gain_diamond.Value*factors[SelectedFactorIndex]).ToString("0.##",CultureInfo.InvariantCulture);
            else getMoreLabel.text="—";
        }
        private void ClaimSelectedReward()
        {
            if(!CanClaim())return;
            // Capture the index already visible this frame; no speculative freeze or ad provider.
            int index=SelectedFactorIndex;var played=CurrentResult;var clientId=reportClientId;
            rewardAttempted=true;claimingReward=true;rewardStatus="Reclamando recompensa del servidor…";Refresh();
            StartCoroutine(ClaimSelectedRewardFlow(played,clientId,index));
        }
        private IEnumerator ClaimSelectedRewardFlow(RecoveredStageResult played,string clientId,int index)
        {
            // Compatibility request: singleplayer loading is user-observed; the native
            // LoadingDialog field is confirmed for VS, not the inspected non-VS methods.
            using (var loading = RecoveredClaimLoading.Begin(frontend.transform, frontend.PortraitCamera))
            {
            RecoveredRewardResultData answer=null;
            yield return frontend.Services.ClaimReward(index,value=>answer=value);
            if(!IsCurrent(played)||clientId!=reportClientId)yield break;
            claimingReward=false;
            if(answer==null)
            {
                // ResultDiamondPart._LoadCombo 0x2878D70: sin gain_diamond valido -> DialogTool.CreateErrorDialog(I18N "loading_fail_retry","tips","ok", dialog=>dialog.Dismiss()); el boton sigue disponible (reintento = volver a pulsar).
                rewardStatus=null;rewardAttempted=false;loading.Dispose();Refresh();
                RecoveredErrorDialog.Show(frontend,frontend.transform,"loading_fail_retry","Server is busy. Load failed.Tap to retry");
                yield break;}
            ConfirmedRewardGain=answer.gain_diamond;
            rewardStatus="Recompensa confirmada: "+(ConfirmedRewardGain?.ToString(CultureInfo.InvariantCulture)??"—")+" diamantes";Refresh();
            if(RecoveredStorage.Isolated)
            {
                loading.Dispose();
                ShowConfirmedDiamondReward();
                yield break;
            }
            bool refreshed=false;
            yield return frontend.Services.RefreshWealth(WealthRefreshTrigger.Reward,value=>refreshed=value!=null);
            if(!IsCurrent(played)||clientId!=reportClientId)yield break;
            frontend.Services.LogResultEvent(RecoveredReadContracts.ResultReward,refreshed?"wealth-confirmed":"wealth-unconfirmed",ConfirmedRewardGain,refreshed?(int?)frontend.Account.Wealth.diamond:null);
            loading.Dispose();
            ShowConfirmedDiamondReward();
            }
        }

        private void ShowConfirmedDiamondReward()
        {
            if (ConfirmedRewardGain.HasValue)
                diamondDialog.Show(frontend.transform, frontend.PortraitCamera, ConfirmedRewardGain.Value);
        }

        private void AddRow(SongItem item,bool hot,ref float y)
        {
            var row=RecoveredUiBuilder.Build(frontend.Data,frontend.Data.row,root.transform);
            var authored=row.Objects[frontend.Data.row.objects[0].id].GetComponent<RectTransform>();
            float height=Math.Abs(frontend.Data.row.objects[0].rect[7]);
            authored.anchorMin=authored.anchorMax=new Vector2(.5f,1);authored.pivot=new Vector2(.5f,1);
            authored.anchoredPosition=new Vector2(0,-y-(CellSize-height)/2);authored.gameObject.SetActive(true);
            foreach(var go in row.Objects.Values)if(go.TryGetComponent<Button>(out var control)){control.onClick.RemoveAllListeners();control.interactable=false;}
            row.Find("SongText").GetComponent<Text>().text=item.stage.title??"";
            row.Find("ArtistText").GetComponent<Text>().text=item.stage.artist??"";
            row.Find("CoverIcon")?.SetActive(false);
            // Misma celda que la lista principal (SongCellView.RefreshUI 0x286CA48): favorito, cascos y boton de anuncio en las bloqueadas.
            bool locked=RecoveredCatalogView.IsAdGated(item);frontend.FullCatalog?.RefreshStars(row,item,!locked);if(frontend.FullCatalog==null)row.Find("Stars")?.SetActive(false);
            var star=row.Find("FavoriteImageImage")?.GetComponent<Image>();if(star!=null){star.enabled=true;star.gameObject.SetActive(true);SetFavorite(star,item.stage);rowFavorites.Add((item,star));}
            var love=row.Find("FavoritesButton")?.GetComponent<Button>();if(love!=null){love.interactable=true;love.onClick.AddListener(()=>frontend.FullCatalog?.ToggleFavorite(item.stage));}
            row.Find("HotTag")?.SetActive(hot);
            row.Find("NewTag")?.SetActive(item.stage.sub_mark!=null&&item.stage.sub_mark.tag==1);
            RecoveredDifficultyStyles.Apply(frontend.Data,row,item.stage);
            row.Root.AddComponent<RecoveredCoverBinding>().Bind(covers,item.stage.cover,row.Find("CoverIcon")?.GetComponent<RawImage>(),row.Find("DefaultCoverImage"));
            var play=row.Find("PlayButton").GetComponent<Button>();play.interactable=true;
            play.onClick.AddListener(()=>PlayRow(item));play.gameObject.SetActive(!locked);
            var adNode=row.Find("ADButton");if(adNode!=null){adNode.SetActive(locked);if(locked){RecoveredCatalogView.ApplyAdIcon(adNode);var ad=adNode.GetComponent<Button>();if(ad!=null){ad.interactable=true;ad.onClick.AddListener(()=>PlayRow(item));}}}
            rows.Add(row.Root);y+=CellSize+Spacing;
        }
        private Text Label(Transform parent, string name, float y, float height, int size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false);
            Place(go.GetComponent<RectTransform>(), y, height);
            var text = go.GetComponent<Text>(); text.font = font; text.fontSize = size;
            text.color = Color.white; text.alignment = TextAnchor.MiddleCenter; text.supportRichText = false;
            text.raycastTarget = false; return text;
        }
        private static void Place(RectTransform rt, float y, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, 1); rt.pivot = new Vector2(.5f, 1);
            rt.anchoredPosition = new Vector2(0, -y); rt.sizeDelta = new Vector2(780, height);
        }
    }
}
