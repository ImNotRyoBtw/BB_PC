using System;using System.IO;using System.Linq;using System.Text;using System.Collections.Generic;using System.Security.Cryptography;using System.Reflection;
using AssetStudio;using Newtonsoft.Json;using Newtonsoft.Json.Linq;using SixLabors.ImageSharp;
// UI pack sidecar: reads a UI AssetBundle (Android CDN, e.g. S28_config) with its own typetrees and writes a RecoveredUiData pack.json + Sprites/*.png.
// Never executes bundle scripts. Usage: UiPackWorker.exe <bundle> <outDir> <md5> [rootName ...]
//   no rootName => roots are taken from the SeasonHotfixSo ScriptableObject (seasonPanelOverride, bossFightPrepareOverride).
// AssetStudio DLLs are resolved from ..\StageConverter (shared with StagePackWorker; not duplicated).
class UiConv
{
 static AssetsManager manager;static string output,md5;static int sprites;
 static readonly Dictionary<string,string> sha=new Dictionary<string,string>();
 static readonly Dictionary<AssetStudio.Object,JObject> cache=new Dictionary<AssetStudio.Object,JObject>();
 static readonly Dictionary<string,JObject> assets=new Dictionary<string,JObject>();
 static readonly JArray animators=new JArray();static readonly JArray warnings=new JArray();
 // Font name -> Resources path of the original font already extracted for the port (navigation.json assets).
 static readonly Dictionary<string,string> fonts=new Dictionary<string,string>{{"chatlong-zrro3","Recovered606/Fonts/resources.assets_912"},{"FORTE","Recovered606/Fonts/resources.assets_913"},{"CLASH FONT_CN_REGULAR FINAL","Recovered606/Fonts/resources.assets_914"}};
 static string Hash(byte[] b){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
 static string Safe(string n){return System.Text.RegularExpressions.Regex.Replace(n??"","[^A-Za-z0-9_.-]","_");}
 static void Warn(string s){Console.Error.WriteLine("WARN "+s);warnings.Add(s);}
 static JObject Data(AssetStudio.Object o)
 {
  JObject d;if(cache.TryGetValue(o,out d))return d;
  TypeTree tree=o.serializedType!=null?o.serializedType.m_Type:null;if(tree==null||tree.m_Nodes==null||tree.m_Nodes.Count==0)throw new InvalidDataException("No typetree: "+o.type+" "+o.m_PathID);
  d=JObject.FromObject(o.ToType(tree));cache[o]=d;return d;
 }
 static AssetStudio.Object Resolve(AssetStudio.Object owner,JToken ptr)
 {
  if(ptr==null||ptr.Type==JTokenType.Null)return null;
  int fi=(int)ptr["m_FileID"];long id=(long)ptr["m_PathID"];if(id==0)return null;
  if(fi!=0){Warn("external reference file="+fi+" id="+id+" from "+owner.type+" "+owner.m_PathID);return null;}
  AssetStudio.Object v;return owner.assetsFile.ObjectsDic.TryGetValue(id,out v)?v:null;
 }
 static string ClassOf(AssetStudio.Object o)
 {
  var mb=o as MonoBehaviour;if(mb==null)return o.type.ToString();
  MonoScript s;if(!mb.m_Script.TryGet(out s))return "?";
  return string.IsNullOrEmpty(s.m_Namespace)?"."+s.m_ClassName:s.m_Namespace+"."+s.m_ClassName;
 }
 static JArray A(JToken v,string keys){var r=new JArray();foreach(var k in keys)r.Add(v[k.ToString()]!=null?(float)v[k.ToString()]:0f);return r;}
 static string Pack(string name){return name;}
 static string SpriteId(Sprite s){return "Sprite:"+Safe(s.m_Name)+"_"+s.m_PathID;}
 static string Export(Sprite s)
 {
  string id=SpriteId(s);if(assets.ContainsKey(id))return id;
  string file="Sprites/"+Safe(s.m_Name)+"__"+s.m_PathID.ToString("x")+".png";Directory.CreateDirectory(Path.Combine(output,"Sprites"));
  using(var img=s.GetImage())
  {
   if(img==null)throw new InvalidDataException("Sprite decode failed: "+s.m_Name);
   using(var ms=new MemoryStream()){img.SaveAsPng(ms);var bytes=ms.ToArray();File.WriteAllBytes(Path.Combine(output,file),bytes);
    assets[id]=new JObject{{"id",id},{"name",s.m_Name},{"type","Sprite"},{"path",file},{"sha256",Hash(bytes)},{"resource","file:"+md5+"/"+file},{"ppu",s.m_PixelsToUnits},{"border",new JArray(s.m_Border.X,s.m_Border.Y,s.m_Border.Z,s.m_Border.W)},{"pivot",new JArray(s.m_Pivot.X,s.m_Pivot.Y)},{"rect",new JArray(s.m_Rect.x,s.m_Rect.y,s.m_Rect.width,s.m_Rect.height)}};
    sprites++;}
  }
  return id;
 }
 static string SpriteRef(AssetStudio.Object owner,JToken ptr)
 {
  var o=Resolve(owner,ptr) as Sprite;return o==null?"":Export(o);
 }
 static string FontRef(AssetStudio.Object owner,JToken ptr)
 {
  var f=Resolve(owner,ptr) as AssetStudio.Font;if(f==null)return "";
  string res;if(!fonts.TryGetValue(f.m_Name,out res)){Warn("font without port equivalent: "+f.m_Name);return "";}
  string id="Font:"+Safe(f.m_Name);if(!assets.ContainsKey(id))assets[id]=new JObject{{"id",id},{"name",f.m_Name},{"type","Font"},{"resource",res}};return id;
 }
 static bool Flag(JToken t){return t!=null&&(int)t!=0;}
 static JObject Convert(GameObject go,string parentTransformId,JArray list)
 {
  var gd=Data(go);var item=new JObject();var scripts=new JArray();
  Transform tr=null;var comps=new List<AssetStudio.Object>();
  foreach(var p in gd["m_Component"]){var c=Resolve(go,p["component"]??p);if(c==null)continue;if(c is Transform)tr=(Transform)c;else comps.Add(c);}
  if(tr==null)throw new InvalidDataException("GameObject without transform: "+go.m_Name);
  var td=Data(tr);bool rect=tr.type==ClassIDType.RectTransform;
  item["id"]="go"+go.m_PathID;item["name"]=go.m_Name;item["active"]=Flag(gd["m_IsActive"]);item["transformId"]="t"+tr.m_PathID;item["parent"]=parentTransformId;
  var kids=new JArray();var kidGos=new List<GameObject>();
  foreach(var cp in td["m_Children"]){var ct=Resolve(tr,cp) as Transform;GameObject cg;if(ct!=null&&ct.m_GameObject.TryGet(out cg)){kids.Add("t"+ct.m_PathID);kidGos.Add(cg);}}
  item["children"]=kids;item["position"]=A(td["m_LocalPosition"],"xyz");item["rotation"]=A(td["m_LocalRotation"],"xyzw");item["scale"]=A(td["m_LocalScale"],"xyz");
  item["rect"]=rect?new JArray(A(td["m_AnchorMin"],"xy").Concat(A(td["m_AnchorMax"],"xy")).Concat(A(td["m_AnchoredPosition"],"xy")).Concat(A(td["m_SizeDelta"],"xy")).Concat(A(td["m_Pivot"],"xy"))):new JArray();
  item["canvas"]=false;item["button"]=false;item["mask"]=false;item["maskGraphic"]=false;item["sourceHash"]="";
  var shadows=new JArray();string loc=null;JObject textObj=null;
  foreach(var c in comps)
  {
   string cls=ClassOf(c);
   if(c.type==ClassIDType.Canvas){var d=Data(c);item["canvas"]=true;scripts.Add("Canvas");item["canvasSettings"]=new JObject{{"enabled",Flag(d["m_Enabled"])},{"mode",(int)d["m_RenderMode"]},{"sortingOrder",(int)d["m_SortingOrder"]},{"targetDisplay",0},{"overrideSorting",Flag(d["m_OverrideSorting"])}};continue;}
   if(c.type==ClassIDType.CanvasRenderer||c.type==ClassIDType.CanvasGroup){continue;}
   if(c is Animator)
   {
    var d=Data(c);var ctl=Resolve(c,d["m_Controller"]);var clips=new JArray();
    var ac=ctl as AnimatorController;if(ac!=null)foreach(var cp in ac.m_AnimationClips){AnimationClip clip;if(cp.TryGet(out clip))clips.Add(clip.m_Name);}
    animators.Add(new JObject{{"object",go.m_Name},{"controller",ctl is NamedObject?((NamedObject)ctl).m_Name:""},{"clips",clips}});scripts.Add("Animator");continue;
   }
   if(!(c is MonoBehaviour)){scripts.Add(c.type.ToString());continue;}
   var md=Data(c);
   switch(cls)
   {
    case ".Image":case "UnityEngine.UI.Image":
    {
     scripts.Add("UnityEngine.UI.Image");
     item["image"]=new JObject{{"sprite",SpriteRef(c,md["m_Sprite"])},{"color",A(md["m_Color"],"rgba")},{"enabled",Flag(md["m_Enabled"])},{"raycast",Flag(md["m_RaycastTarget"])},{"preserve",Flag(md["m_PreserveAspect"])},{"clockwise",Flag(md["m_FillClockwise"])},{"fillCenter",Flag(md["m_FillCenter"])},{"useSpriteMesh",Flag(md["m_UseSpriteMesh"])},{"type",(int)md["m_Type"]},{"fillMethod",(int)md["m_FillMethod"]},{"fillOrigin",(int)md["m_FillOrigin"]},{"fill",(float)md["m_FillAmount"]},{"ppuMultiplier",md["m_PixelsPerUnitMultiplier"]!=null?(float)md["m_PixelsPerUnitMultiplier"]:1f}};
     break;
    }
    case ".Text":case "UnityEngine.UI.Text":
    {
     scripts.Add("UnityEngine.UI.Text");var fd=md["m_FontData"];
     textObj=new JObject{{"enabled",Flag(md["m_Enabled"])},{"value",(string)md["m_Text"]},{"font",FontRef(c,fd["m_Font"])},{"size",(int)fd["m_FontSize"]},{"style",(int)fd["m_FontStyle"]},{"alignment",(int)fd["m_Alignment"]},{"bestFit",Flag(fd["m_BestFit"])},{"minSize",(int)fd["m_MinSize"]},{"maxSize",(int)fd["m_MaxSize"]},{"rich",Flag(fd["m_RichText"])},{"lineSpacing",(float)fd["m_LineSpacing"]},{"horizontal",(int)fd["m_HorizontalOverflow"]},{"vertical",(int)fd["m_VerticalOverflow"]},{"color",A(md["m_Color"],"rgba")},{"raycast",Flag(md["m_RaycastTarget"])}};
     item["text"]=textObj;break;
    }
    case ".RawImage":case "UnityEngine.UI.RawImage":
    {
     scripts.Add("UnityEngine.UI.RawImage");var uv=md["m_UVRect"];
     // The port has no extractable texture for the NetImage placeholder; the texture stays empty (RawImage disabled until NetImage fills it, as in the port's own Versus page).
     item["rawImage"]=new JObject{{"pending",""},{"texture",""},{"enabled",Flag(md["m_Enabled"])},{"color",A(md["m_Color"],"rgba")},{"raycast",Flag(md["m_RaycastTarget"])},{"uv",new JArray((float)uv["x"],(float)uv["y"],(float)uv["width"],(float)uv["height"])}};break;
    }
    case ".Button":case "UnityEngine.UI.Button":
    {
     scripts.Add("UnityEngine.UI.Button");item["button"]=true;var tg=Resolve(c,md["m_TargetGraphic"]);GameObject tgo;
     if(tg is MonoBehaviour&&((MonoBehaviour)tg).m_GameObject.TryGet(out tgo)&&tgo!=go)item["buttonTarget"]="go"+tgo.m_PathID;break;
    }
    case "Coffee.UIEffects.UIShadow":case ".UIShadow":
    {
     scripts.Add("Coffee.UIEffects.UIShadow");
     shadows.Add(new JObject{{"enabled",Flag(md["m_Enabled"])},{"style",(int)md["m_Style"]},{"color",A(md["m_EffectColor"],"rgba")},{"distance",A(md["m_EffectDistance"],"xy")},{"useGraphicAlpha",Flag(md["m_UseGraphicAlpha"])},{"blur",md["m_BlurFactor"]!=null?(float)md["m_BlurFactor"]:1f}});break;
    }
    case ".LocalizedText":loc=(string)md["key"];scripts.Add(cls);break;
    case "UnityEngine.UI.GraphicRaycaster":case ".GraphicRaycaster":scripts.Add("UnityEngine.UI.GraphicRaycaster");break;
    default:scripts.Add(cls);break;
   }
  }
  if(textObj!=null)textObj["key"]=loc;
  if(shadows.Count>0)item["shadows"]=shadows;
  item["scripts"]=scripts;list.Add(item);
  foreach(var kg in kidGos)Convert(kg,(string)item["transformId"],list);
  return item;
 }
 static GameObject FindRoot(string name)
 {
  foreach(var f in manager.assetsFileList)foreach(var o in f.Objects.OfType<GameObject>())
  {
   if(o.m_Name!=name)continue;Transform t=o.m_Transform;if(t==null)continue;
   Transform up;if(!t.m_Father.TryGet(out up))return o;
  }
  return null;
 }
 static GameObject RootOfBehaviour(AssetStudio.Object owner,JToken ptr)
 {
  var mb=Resolve(owner,ptr) as MonoBehaviour;if(mb==null)return null;GameObject g;if(!mb.m_GameObject.TryGet(out g))return null;
  Transform t=g.m_Transform,up;while(t!=null&&t.m_Father.TryGet(out up))t=up;GameObject r;return t!=null&&t.m_GameObject.TryGet(out r)?r:g;
 }
 static List<string> RootsFromHotfix(JObject info)
 {
  var names=new List<string>();
  foreach(var f in manager.assetsFileList)foreach(var mb in f.Objects.OfType<MonoBehaviour>())
  {
   MonoScript s;if(!mb.m_Script.TryGet(out s)||s.m_ClassName!="SeasonHotfixSo")continue;
   var d=Data(mb);info["hotfixSo"]=mb.m_Name;
   foreach(var key in new[]{"seasonPanelOverride","bossFightPrepareOverride"})
   {
    var r=RootOfBehaviour(mb,d[key]);if(r!=null){names.Add(r.m_Name);info[key]=r.m_Name;}
   }
   // vsPanelBgOverride: SerializableDictionary<int,{bgSprite,prefab}>: report the prefab names (SpriteRenderer backgrounds, not UI).
   var bgs=new JArray();var vb=d["vsPanelBgOverride"];
   if(vb!=null&&vb["m_values"]!=null)foreach(var v in vb["m_values"]){var g=Resolve(mb,v["prefab"]) as GameObject;if(g!=null)bgs.Add(g.m_Name);}
   info["vsPanelBgPrefabs"]=bgs;
  }
  return names;
 }
 public static int Run(string[] args)
 {
  string bundle=args[0];output=Path.GetFullPath(args[1]);md5=args[2].ToLowerInvariant();Directory.CreateDirectory(output);
  var roots=new List<string>();for(int i=3;i<args.Length;i++)roots.Add(args[i]);
  manager=new AssetsManager();manager.LoadFiles(bundle);
  Console.WriteLine("Files="+manager.assetsFileList.Count+" Objects="+manager.assetsFileList.Sum(f=>f.Objects.Count));
  var info=new JObject();if(roots.Count==0)roots=RootsFromHotfix(info);
  if(roots.Count==0)throw new InvalidDataException("No UI roots (SeasonHotfixSo missing and none given)");
  var scenes=new JArray();
  foreach(var name in roots.Distinct())
  {
   var go=FindRoot(name);if(go==null)throw new InvalidDataException("Root prefab not found: "+name);
   var list=new JArray();Convert(go,"",list);scenes.Add(new JObject{{"name",name},{"objects",list}});Console.WriteLine("Scene "+name+" objects="+list.Count);
  }
  var pack=new JObject{{"sourceVersion","6.0.6"},{"scenes",scenes},{"assets",new JArray(assets.Values)}};
  File.WriteAllText(Path.Combine(output,"pack.json"),pack.ToString(Formatting.None),new UTF8Encoding(false));
  info["md5"]=md5;info["scenes"]=new JArray(roots.Distinct());info["sprites"]=sprites;info["animators"]=animators;info["warnings"]=warnings;
  File.WriteAllText(Path.Combine(output,"result.json"),info.ToString(Formatting.Indented),new UTF8Encoding(false));
  Console.WriteLine("OK sprites="+sprites+" warnings="+warnings.Count);return 0;
 }
}
class UiPackWorker
{
 static string shared;static readonly Dictionary<string,Assembly> loaded=new Dictionary<string,Assembly>();
 static Assembly Resolver(object s,ResolveEventArgs e)
 {
  string n=new AssemblyName(e.Name).Name;string p=Path.Combine(shared,n+".dll");Assembly a;if(loaded.TryGetValue(n,out a))return a;if(!File.Exists(p))return null;a=Assembly.LoadFrom(p);loaded[n]=a;return a;
 }
 static int Main(string[] args)
 {
  if(args.Length<3){Console.Error.WriteLine("Usage: UiPackWorker <bundle> <outDir> <md5> [root...]");return 2;}
  // Reference DLLs live in the sibling StageConverter folder (set via env or default ..\StageConverter).
  shared=Environment.GetEnvironmentVariable("BBPC_ASSETSTUDIO_DIR");
  if(string.IsNullOrEmpty(shared))shared=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","StageConverter"));
  AppDomain.CurrentDomain.AssemblyResolve+=Resolver;
  // Native decoder (Texture2DDecoderNative.dll) is looked up through PATH.
  Environment.SetEnvironmentVariable("PATH",Path.Combine(shared,"x64")+";"+shared+";"+Environment.GetEnvironmentVariable("PATH"));
  try{return Go(args);}catch(Exception e){Console.Error.WriteLine("FAIL "+e);return 1;}
 }
 static int Go(string[] args){return UiConv.Run(args);}
}
