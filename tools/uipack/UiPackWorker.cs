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
 // ParticleSystem (world-space en prefabs de UI, p.ej. ruleta EX Void Matt bajo un SortingGroup, sin UIParticle): typetree crudo + renderer + materiales -> particles.json (RecoveredStageParticles lo crea en runtime).
 static readonly JObject partNodes=new JObject();static readonly Dictionary<string,JObject> partMats=new Dictionary<string,JObject>();static readonly Dictionary<Texture2D,string> partTex=new Dictionary<Texture2D,string>();
 static string PartTexture(Texture2D t)
 {
  string f;if(partTex.TryGetValue(t,out f))return f;
  f="ptextures/"+Safe(t.m_Name)+"__"+t.m_PathID.ToString("x")+".png";Directory.CreateDirectory(Path.Combine(output,"ptextures"));
  using(var png=t.ConvertToStream(ImageFormat.Png,true)){if(png==null)throw new InvalidDataException("Texture decode failed: "+t.m_Name);File.WriteAllBytes(Path.Combine(output,f),png.ToArray());}
  partTex[t]=f;return f;
 }
 static string PartMaterial(AssetStudio.Object owner,JToken ptr)
 {
  var m=Resolve(owner,ptr) as Material;if(m==null)return null;string id=m.assetsFile.fileName+":"+m.m_PathID;if(partMats.ContainsKey(id))return id;
  string shader="?";Shader sh;if(m.m_Shader.TryGet(out sh))shader=sh.m_ParsedForm!=null&&!string.IsNullOrEmpty(sh.m_ParsedForm.m_Name)?sh.m_ParsedForm.m_Name:sh.m_Name;
  var props=JObject.FromObject(m.m_SavedProperties);var colors=new JObject();var floats=new JObject();var texs=new JArray();
  foreach(var c in props["m_Colors"])colors[(string)c["Key"]]=new JArray(c["Value"]["r"]??c["Value"]["R"],c["Value"]["g"]??c["Value"]["G"],c["Value"]["b"]??c["Value"]["B"],c["Value"]["a"]??c["Value"]["A"]);
  foreach(var f in props["m_Floats"])floats[(string)f["Key"]]=f["Value"];
  foreach(var kv in m.m_SavedProperties.m_TexEnvs)
  {
   Texture2D tex=null;Texture tx;if(kv.Value.m_Texture.TryGet(out tx))tex=tx as Texture2D;if(tex==null)continue;
   texs.Add(new JObject{{"prop",kv.Key},{"file",PartTexture(tex)},{"scale",new JArray(kv.Value.m_Scale.X,kv.Value.m_Scale.Y)},{"offset",new JArray(kv.Value.m_Offset.X,kv.Value.m_Offset.Y)}});
  }
  partMats[id]=new JObject{{"id",id},{"name",m.m_Name},{"shader",shader},{"shaderPid",m.m_Shader.m_PathID},{"colors",colors},{"floats",floats},{"textures",texs}};
  return id;
 }

 // Malla del bundle (ParticleSystemRenderer render mode Mesh con m_Mesh.m_FileID==0): vertices/uv0/colors/indices a pmeshes/<pathid>.json (RecoveredStageParticles la carga).
 static void PartMesh(AssetStudio.Object owner,JToken ptr)
 {
  try
  {
   var mesh=Resolve(owner,ptr) as Mesh;if(mesh==null){Warn("malla no resuelta: "+ptr.ToString(Newtonsoft.Json.Formatting.None));return;}
   string dir=Path.Combine(output,"pmeshes");Directory.CreateDirectory(dir);
   int vc=(int)mesh.m_VertexCount;
   var o=new JObject{{"name",mesh.m_Name},{"vertexCount",vc},{"vertices",new JArray((object)((mesh.m_Vertices??new float[0]).Cast<object>()))},{"uv0",new JArray((object)((mesh.m_UV0??new float[0]).Cast<object>()))},{"colors",new JArray((object)((mesh.m_Colors??new float[0]).Cast<object>()))},{"indices",new JArray(mesh.m_Indices.Select(i=>(long)i))}};
   var sm=new JArray();foreach(var s in mesh.m_SubMeshes)sm.Add(new JArray(s.firstByte,s.indexCount,s.topology,s.firstVertex,s.vertexCount));o["subMeshes"]=sm;
   File.WriteAllText(Path.Combine(dir,mesh.m_PathID+".json"),o.ToString(Newtonsoft.Json.Formatting.None));
  }
  catch(Exception e){Warn("malla "+ptr.ToString(Newtonsoft.Json.Formatting.None)+": "+e.Message);}
 }

 // SubModule: el PPtr del emisor es un ParticleSystem (PathID > 2^53 pierde precision en JSON->double): se anade emitterId = "<archivo>:<pathid>" (comparable con psId).
 static void SubIds(JObject sys,string psId)
 {
  var sm=sys["SubModule"] as JObject;if(sm==null||sm["subEmitters"]==null)return;string pre=psId.Substring(0,psId.LastIndexOf(':')+1);
  foreach(JObject e in sm["subEmitters"]){var em=e["emitter"];if(em!=null&&(int)em["m_FileID"]==0&&(long)em["m_PathID"]!=0)e["emitterId"]=pre+(long)em["m_PathID"];}
 }
 static void PartComponent(AssetStudio.Object c,GameObject go)
 {
  string key="go"+go.m_PathID;var n=partNodes[key] as JObject;if(n==null){n=new JObject{{"name",go.m_Name}};partNodes[key]=n;}
  try
  {
   if(c.type==ClassIDType.ParticleSystem){n["particleSystem"]=Data(c);n["psId"]=c.assetsFile.fileName+":"+c.m_PathID;SubIds((JObject)n["particleSystem"],(string)n["psId"]);}
   else{var d=Data(c);var m=d["m_Mesh"] as JObject;if(m!=null){m["pid"]=m["m_PathID"];if((int)m["m_FileID"]==0&&(long)m["m_PathID"]!=0){m["file"]="pmeshes/"+(long)m["m_PathID"]+".json";PartMesh(c,m);}}n["particleRenderer"]=d;n["particleMaterial"]=d["m_Materials"].Count()>0?PartMaterial(c,d["m_Materials"][0]):null;n["particleTrailMaterial"]=d["m_Materials"].Count()>1?PartMaterial(c,d["m_Materials"][1]):null;n["particleSorting"]=new JObject{{"order",d["m_SortingOrder"]},{"layer",d["m_SortingLayerID"]}};}
  }
  catch(InvalidDataException e){Warn("particulas "+go.m_Name+": "+e.Message);}
 }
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
  if(fi!=0)
  {
   // Referencias a otro CAB (p.ej. CAB-0f1722 de toastmessage con Background/UIMask): se resuelven si el bundle esta cargado via BBPC_UI_DEPS.
   var exl=owner.assetsFile.m_Externals;
   if(exl!=null&&fi-1<exl.Count)
   {
    string en=System.IO.Path.GetFileName(exl[fi-1].pathName);if(string.IsNullOrEmpty(en))en=exl[fi-1].fileName;
    foreach(var xf in manager.assetsFileList)if(string.Equals(xf.fileName,en,StringComparison.OrdinalIgnoreCase)||string.Equals(xf.fileName,exl[fi-1].fileName,StringComparison.OrdinalIgnoreCase))
    {AssetStudio.Object xv;if(xf.ObjectsDic.TryGetValue(id,out xv))return xv;}
   }
   Warn("external reference file="+fi+" id="+id+" from "+owner.type+" "+owner.m_PathID);return null;
  }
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
   // GetImage returns the alpha-trimmed textureRect; pad it to the full m_Rect at textureRectOffset (as StagePackWorker does) so Image stretches the original frame, not the trimmed one.
   var offset=s.m_RD.textureRectOffset;int pw=(int)Math.Ceiling(s.m_Rect.width),ph=(int)Math.Ceiling(s.m_Rect.height),px=(int)Math.Floor(offset.X),py=ph-img.Height-(int)Math.Floor(offset.Y);
   using(var padded=(img.Width==pw&&img.Height==ph)?null:new Image<SixLabors.ImageSharp.PixelFormats.Bgra32>(pw,ph))
   using(var ms=new MemoryStream()){
    if(padded==null)img.SaveAsPng(ms);
    else{for(int yy=0;yy<img.Height;yy++)for(int xx=0;xx<img.Width;xx++)if(xx+px>=0&&xx+px<pw&&yy+py>=0&&yy+py<ph)padded[xx+px,yy+py]=img[xx,yy];padded.SaveAsPng(ms);}
    var bytes=ms.ToArray();File.WriteAllBytes(Path.Combine(output,file),bytes);
    assets[id]=new JObject{{"id",id},{"name",s.m_Name},{"type","Sprite"},{"path",file},{"sha256",Hash(bytes)},{"resource","file:"+md5+"/"+file},{"ppu",s.m_PixelsToUnits},{"border",new JArray(s.m_Border.X,s.m_Border.Y,s.m_Border.Z,s.m_Border.W)},{"pivot",new JArray(s.m_Pivot.X,s.m_Pivot.Y)},{"rect",new JArray(s.m_Rect.x,s.m_Rect.y,s.m_Rect.width,s.m_Rect.height)}};
    sprites++;}
  }
  return id;
 }
 static string SpriteRef(AssetStudio.Object owner,JToken ptr)
 {
  var o=Resolve(owner,ptr) as Sprite;return o==null?"":Export(o);
 }
 // Fonts live in the external font_assets bundle (CAB-62586c4f...): pathID -> name/Resources path (same fonts, already extracted).
 static readonly Dictionary<long,string[]> extFonts=new Dictionary<long,string[]>{
  {4969962359865170450L,new[]{"chatlong-zrro3","Recovered606/Fonts/resources.assets_912"}},
  {-1728366689007755146L,new[]{"FORTE","Recovered606/Fonts/resources.assets_913"}},
  {8205276534984544055L,new[]{"CLASH FONT_CN_REGULAR FINAL","Recovered606/Fonts/resources.assets_914"}},
  {-8002349129444488859L,new[]{"BAUHS93","Recovered606/Fonts/sharedassets1.assets_9"}},
  {-4022992263703020938L,new[]{"28 DAYS LATER","Recovered606/Fonts/sharedassets2.assets_146"}},
  {-2267543893878553763L,new[]{"ARLRDBD","Recovered606/Fonts/sharedassets3.assets_407"}}};
 static string FontRef(AssetStudio.Object owner,JToken ptr)
 {
  if(ptr!=null&&ptr.Type!=JTokenType.Null&&(int)ptr["m_FileID"]!=0)
  {
   string[] e;if(!extFonts.TryGetValue((long)ptr["m_PathID"],out e)){if((long)ptr["m_PathID"]==10102L)return "unity default resources:10102";Warn("external font not mapped: "+(long)ptr["m_PathID"]);return "";}
   string eid="Font:"+Safe(e[0]);if(!assets.ContainsKey(eid))assets[eid]=new JObject{{"id",eid},{"name",e[0]},{"type","Font"},{"resource",e[1]}};return eid;
  }
  var f=Resolve(owner,ptr) as AssetStudio.Font;if(f==null){Warn("font ptr unresolved: "+(ptr==null?"null":ptr.ToString(Newtonsoft.Json.Formatting.None)));return "";}
  string res;if(!fonts.TryGetValue(f.m_Name,out res)){Warn("font without port equivalent: "+f.m_Name);return "";}
  string id="Font:"+Safe(f.m_Name);if(!assets.ContainsKey(id))assets[id]=new JObject{{"id",id},{"name",f.m_Name},{"type","Font"},{"resource",res}};return id;
 }
 static string TRef(AssetStudio.Object owner,JToken ptr){var t=Resolve(owner,ptr);return t==null?"":"t"+t.m_PathID;}
 static bool Flag(JToken t){return t!=null&&(int)t!=0;}

 // ---- Refs a Sprite desde campos de MonoBehaviour (bgSprites, sprites de estado...) y transicion del Button ----
 static bool IsPtr(JToken t){var o=t as JObject;return o!=null&&o["m_PathID"]!=null&&o["m_FileID"]!=null;}
 static AssetStudio.Object ResolveQ(AssetStudio.Object owner,JToken ptr)
 {
  if(ptr==null||ptr.Type==JTokenType.Null||(long)ptr["m_PathID"]==0)return null;
  if((int)ptr["m_FileID"]==0)return Resolve(owner,ptr);
  var exl=owner.assetsFile.m_Externals;int fi=(int)ptr["m_FileID"];long id=(long)ptr["m_PathID"];
  if(exl==null||fi-1>=exl.Count)return null;
  string en=System.IO.Path.GetFileName(exl[fi-1].pathName);if(string.IsNullOrEmpty(en))en=exl[fi-1].fileName;
  foreach(var xf in manager.assetsFileList)if(string.Equals(xf.fileName,en,StringComparison.OrdinalIgnoreCase)||string.Equals(xf.fileName,exl[fi-1].fileName,StringComparison.OrdinalIgnoreCase)){AssetStudio.Object xv;if(xf.ObjectsDic.TryGetValue(id,out xv))return xv;}
  return null;
 }
 static void CollectSprites(AssetStudio.Object owner,JToken t,string path,Dictionary<string,List<string>> res,List<string> order,int depth)
 {
  if(depth>6||t==null)return;
  if(IsPtr(t)){var sp=ResolveQ(owner,t) as Sprite;List<string> l;if(!res.TryGetValue(path,out l)){l=new List<string>();res[path]=l;order.Add(path);}l.Add(sp==null?"":Export(sp));return;}
  var o=t as JObject;
  if(o!=null){foreach(var p in o.Properties()){if(p.Name=="m_Script"||p.Name=="m_GameObject"||p.Name=="m_Father")continue;CollectSprites(owner,p.Value,path==""?p.Name:path+"."+p.Name,res,order,depth+1);}return;}
  var a=t as JArray;
  if(a!=null&&a.Count>0&&(a[0] is JObject||a[0] is JArray))foreach(var e in a)CollectSprites(owner,e,path,res,order,depth+1);
 }
 static JArray MbSprites(AssetStudio.Object c,JObject md,string cls)
 {
  var res=new Dictionary<string,List<string>>();var order=new List<string>();var r=new JArray();
  CollectSprites(c,md,"",res,order,0);
  foreach(var path in order)
  {
   var ids=res[path];if(!ids.Any(x=>x!=""))continue;
   var names=new JArray();foreach(var id in ids)names.Add(id==""?"":(string)assets[id]["name"]);
   r.Add(new JObject{{"component",cls},{"field",path},{"sprites",names},{"ids",new JArray(ids)}});
  }
  return r;
 }
 static JArray Col(JToken c){return c==null?new JArray(1f,1f,1f,1f):A(c,"rgba");}
 static JObject ButtonTransition(AssetStudio.Object c,JObject md)
 {
  var cb=md["m_Colors"];var ss=md["m_SpriteState"];
  var t=new JObject{{"mode",md["m_Transition"]!=null?(int)md["m_Transition"]:0}};
  if(cb!=null)t["colors"]=new JObject{{"normal",Col(cb["m_NormalColor"])},{"highlighted",Col(cb["m_HighlightedColor"])},{"pressed",Col(cb["m_PressedColor"])},{"selected",Col(cb["m_SelectedColor"])},{"disabled",Col(cb["m_DisabledColor"])},{"multiplier",cb["m_ColorMultiplier"]!=null?(float)cb["m_ColorMultiplier"]:1f},{"fade",cb["m_FadeDuration"]!=null?(float)cb["m_FadeDuration"]:0.1f}};
  if(ss!=null)t["sprites"]=new JObject{{"highlighted",SpriteRef(c,ss["m_HighlightedSprite"])},{"pressed",SpriteRef(c,ss["m_PressedSprite"])},{"selected",SpriteRef(c,ss["m_SelectedSprite"])},{"disabled",SpriteRef(c,ss["m_DisabledSprite"])}};
  return t;
 }

 // ---- Animation (AnimationClip curves -> anim.json). Streamed = Hermite keys, Dense = per-frame samples (linear), Constant = single key. ----
 static readonly JArray clipList=new JArray(),animList=new JArray(),bgList=new JArray();
 static readonly HashSet<string> clipDone=new HashSet<string>();
 static readonly List<GameObject> bgRoots=new List<GameObject>();
 static readonly string[] NamedProps={"m_Color.r","m_Color.g","m_Color.b","m_Color.a","m_Enabled","m_FillAmount","m_Alpha","m_IsActive","m_AnchoredPosition.x","m_AnchoredPosition.y","m_SizeDelta.x","m_SizeDelta.y","m_Pivot.x","m_Pivot.y","m_FlipX","m_FlipY"};
 static uint Crc(string path){uint crc=0xffffffff;foreach(byte b in Encoding.UTF8.GetBytes(path)){crc^=b;for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}return crc^0xffffffff;}
 static Dictionary<uint,string> PathsOf(GameObject root)
 {
  var r=new Dictionary<uint,string>();r[Crc("")]="";PathVisit(root.m_Transform,"",r);return r;
 }
 static void PathVisit(Transform t,string path,Dictionary<uint,string> r)
 {
  foreach(var ptr in t.m_Children){Transform ct;GameObject cg;if(!ptr.TryGet(out ct)||!ct.m_GameObject.TryGet(out cg))continue;string p=path==""?cg.m_Name:path+"/"+cg.m_Name;r[Crc(p)]=p;PathVisit(ct,p,r);}
 }
 static string[] BindingProps(int type,uint attr,bool ptr)
 {
  if(ptr)return new[]{"m_Sprite"};
  if((type==4||type==224)&&(attr==1||attr==3||attr==4)){string stem=attr==1?"m_LocalPosition":attr==3?"m_LocalScale":"localEulerAnglesRaw";return new[]{stem+".x",stem+".y",stem+".z"};}
  if((type==4||type==224)&&attr==2)return new[]{"m_LocalRotation.x","m_LocalRotation.y","m_LocalRotation.z","m_LocalRotation.w"};
  foreach(var n in NamedProps)if(Crc(n)==attr)return new[]{n};
  return null;
 }
 static JObject ClipJson(AnimationClip c,Dictionary<uint,string> paths)
 {
  var raw=JObject.FromObject(new {muscle=c.m_MuscleClip,frames=c.m_MuscleClip.m_Clip.m_StreamedClip.ReadData(),bindings=c.m_ClipBindingConstant});
  var clip=raw["muscle"]["m_Clip"];int streamed=(int)clip["m_StreamedClip"]["curveCount"],dense=(int)clip["m_DenseClip"]["m_CurveCount"],cursor=0;
  var constant=clip["m_ConstantClip"]["data"];var dc=clip["m_DenseClip"];int frames=(int)dc["m_FrameCount"];float rate=(float)dc["m_SampleRate"],begin=(float)dc["m_BeginTime"];var samples=dc["m_SampleArray"];
  var tracks=new JArray();var sprites=new JArray();
  foreach(var binding in raw["bindings"]["genericBindings"])
  {
   uint pathHash=(uint)binding["path"];string path;bool resolved=paths.TryGetValue(pathHash,out path);
   bool ptr=(int)binding["isPPtrCurve"]!=0;int type=(int)binding["typeID"];uint attr=(uint)binding["attribute"];
   var props=BindingProps(type,attr,ptr);
   if(props==null){Warn("clip "+c.m_Name+": binding sin mapa type="+type+" attr="+attr);cursor++;continue;}
   if(!resolved){cursor+=props.Length;continue;}
   foreach(var prop in props)
   {
    var keys=new JArray();bool linear=false;int cur=cursor;
    if(cursor<streamed)
    {
     foreach(var frame in raw["frames"]){double time=(double)frame["time"];if(double.IsInfinity(time)||time>1e20)continue;foreach(var key in frame["keyList"].Where(k=>(int)k["index"]==cur))
      {
       if(ptr){int index=(int)(float)key["value"];var pp=c.m_ClipBindingConstant.pptrCurveMapping[index];Sprite sp;keys.Add(new JObject{{"t",Math.Max(0,time)},{"s",pp.TryGet(out sp)?Export(sp):""}});}
       else{float iv=(float)key["inSlope"],ov=(float)key["outSlope"];bool step=float.IsInfinity(iv)||float.IsInfinity(ov);keys.Add(new JArray(Math.Max(0,time),(float)key["value"],step?0f:iv,step?0f:ov,step?1:0));}
      }}
    }
    else if(cursor<streamed+dense)
    {
     if(ptr){Warn("clip "+c.m_Name+": sprite denso ignorado");cursor++;continue;}
     linear=true;int ci=cursor-streamed;for(int f=0;f<frames;f++)keys.Add(new JArray(begin+f/rate,(float)samples[f*dense+ci],0f,0f,0));
    }
    else
    {
     int index2=cursor-streamed-dense;float v=(float)constant[index2];
     if(ptr){var pp2=c.m_ClipBindingConstant.pptrCurveMapping[(int)v];Sprite sp2;keys.Add(new JObject{{"t",0},{"s",pp2.TryGet(out sp2)?Export(sp2):""}});}
     else keys.Add(new JArray(0,v,0f,0f,0));
    }
    if(ptr){var ts=new JArray();var ss=new JArray();foreach(JObject k in keys){ts.Add(k["t"]);ss.Add(k["s"]);}sprites.Add(new JObject{{"path",path},{"type",type},{"t",ts},{"s",ss}});}
    else{var tt=new JArray();var vv=new JArray();var ii=new JArray();var oo=new JArray();var st=new JArray();foreach(JArray k in keys){tt.Add(k[0]);vv.Add(k[1]);ii.Add(k[2]);oo.Add(k[3]);st.Add(k[4]);}tracks.Add(new JObject{{"path",path},{"type",type},{"prop",prop},{"linear",linear},{"t",tt},{"v",vv},{"i",ii},{"o",oo},{"step",st}});}
    cursor++;
   }
  }
  return new JObject{{"name",c.m_Name},{"rate",c.m_SampleRate},{"start",raw["muscle"]["m_StartTime"]},{"duration",raw["muscle"]["m_StopTime"]},{"loop",Flag(raw["muscle"]["m_LoopTime"])},{"tracks",tracks},{"sprites",sprites},{"events",c.m_Events.Length}};
 }
 // Layer-0 state machine: states (clip, speed, transitions). The runtime follows only exit-time transitions without conditions.
 static void ExportAnimator(GameObject go,Animator an,string objectId,AssetStudio.Object ctl)
 {
  var ac=ctl as AnimatorController;if(ac==null){Warn("animator sin AnimatorController: "+go.m_Name);return;}
  var paths=PathsOf(go);var d=Data(ac);var names=new Dictionary<uint,string>();foreach(var x in d["m_TOS"])names[(uint)x["Key"]]=(string)x["Value"];
  var machines=d["m_Controller"]["m_StateMachineArray"];var m=machines[0]["data"];var states=new JArray();
  foreach(var wrapper in m["m_StateConstantArray"])
  {
   var st=wrapper["data"];string clipName="";var bt=st["m_BlendTreeConstantArray"];
   if(bt.Any()){var nodes=bt[0]["data"]["m_NodeArray"];if(bt.Count()!=1||nodes.Count()!=1)Warn("blend tree no trivial: "+ac.m_Name);var cl=Resolve(ac,d["m_AnimationClips"][(int)nodes[0]["data"]["m_ClipID"]]) as AnimationClip;
    if(cl!=null){clipName=cl.m_Name;if(clipDone.Add(objectId+"|"+cl.m_Name)){var cj=ClipJson(cl,paths);cj["owner"]=objectId;clipList.Add(cj);}}}
   var trs=new JArray();foreach(var tw in st["m_TransitionConstantArray"]){var tr=tw["data"];trs.Add(new JObject{{"dest",(int)tr["m_DestinationState"]},{"exitTime",(float)tr["m_ExitTime"]},{"hasExitTime",Flag(tr["m_HasExitTime"])},{"conditions",tr["m_ConditionConstantArray"].Count()},{"duration",(float)tr["m_TransitionDuration"]}});}
   states.Add(new JObject{{"name",names.ContainsKey((uint)st["m_NameID"])?names[(uint)st["m_NameID"]]:""},{"clip",clipName},{"speed",(float)st["m_Speed"]},{"transitions",trs}});
  }
  animList.Add(new JObject{{"owner",objectId},{"name",go.m_Name},{"controller",ac.m_Name},{"defaultState",(int)m["m_DefaultState"]},{"states",states}});
 }
 static JObject BgNode(GameObject go)
 {
  var gd=Data(go);var t=Data(go.m_Transform);var n=new JObject{{"name",go.m_Name},{"active",Flag(gd["m_IsActive"])},{"position",A(t["m_LocalPosition"],"xyz")},{"rotation",A(t["m_LocalRotation"],"xyzw")},{"scale",A(t["m_LocalScale"],"xyz")}};
  foreach(var p in gd["m_Component"])
  {
   var c=Resolve(go,p["component"]??p);if(c==null)continue;
   if(c.type==ClassIDType.SpriteRenderer){var sr=Data(c);n["renderer"]=new JObject{{"sprite",SpriteRef(c,sr["m_Sprite"])},{"color",A(sr["m_Color"],"rgba")},{"flipX",Flag(sr["m_FlipX"])},{"flipY",Flag(sr["m_FlipY"])},{"enabled",Flag(sr["m_Enabled"])},{"sortingOrder",(int)sr["m_SortingOrder"]},{"drawMode",(int)sr["m_DrawMode"]},{"size",A(sr["m_Size"],"xy")}};}
   else if(c is Animator){string oid="bg"+go.m_PathID;try{ExportAnimator(go,(Animator)c,oid,Resolve(c,Data(c)["m_Controller"]));n["animator"]=oid;}catch(Exception e){Warn("animacion bg "+go.m_Name+": "+e.Message);}}
  }
  var kids=new JArray();
  foreach(var cp in go.m_Transform.m_Children){Transform ct;GameObject cg;if(cp.TryGet(out ct)&&ct.m_GameObject.TryGet(out cg))kids.Add(BgNode(cg));}
  n["children"]=kids;return n;
 }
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
  var shadows=new JArray();var mbSprites=new JArray();string loc=null;JObject textObj=null;
  foreach(var c in comps)
  {
   string cls=ClassOf(c);
   if(c.type==ClassIDType.Canvas){var d=Data(c);item["canvas"]=true;scripts.Add("Canvas");item["canvasSettings"]=new JObject{{"enabled",Flag(d["m_Enabled"])},{"mode",(int)d["m_RenderMode"]},{"sortingOrder",(int)d["m_SortingOrder"]},{"targetDisplay",0},{"overrideSorting",Flag(d["m_OverrideSorting"])}};continue;}
   if(c.type==ClassIDType.CanvasRenderer||c.type==ClassIDType.CanvasGroup){continue;}
   if(c is Animator)
   {
    var d=Data(c);var ctl=Resolve(c,d["m_Controller"]);var clips=new JArray();
    var ac=ctl as AnimatorController;if(ac!=null)foreach(var cp in ac.m_AnimationClips){AnimationClip clip;if(cp.TryGet(out clip))clips.Add(clip.m_Name);}
    try{ExportAnimator(go,(Animator)c,"go"+go.m_PathID,ctl);}catch(Exception e){Warn("animacion "+go.m_Name+": "+e);}
    animators.Add(new JObject{{"object",go.m_Name},{"controller",ctl is NamedObject?((NamedObject)ctl).m_Name:""},{"clips",clips}});scripts.Add("Animator");continue;
   }
   if(c.type==ClassIDType.SpriteRenderer){var sr=Data(c);item["renderer"]=new JObject{{"sprite",SpriteRef(c,sr["m_Sprite"])},{"color",A(sr["m_Color"],"rgba")},{"flipX",Flag(sr["m_FlipX"])},{"flipY",Flag(sr["m_FlipY"])},{"enabled",Flag(sr["m_Enabled"])},{"sortingOrder",(int)sr["m_SortingOrder"]},{"drawMode",(int)sr["m_DrawMode"]},{"size",A(sr["m_Size"],"xy")}};scripts.Add("SpriteRenderer");continue;}
   if(c.type==ClassIDType.SortingGroup){var sg=Data(c);item["sortingGroup"]=(int)sg["m_SortingOrder"];scripts.Add("SortingGroup");continue;}
   if(c.type==ClassIDType.ParticleSystem||c.type==ClassIDType.ParticleSystemRenderer){PartComponent(c,go);scripts.Add(c.type.ToString());continue;}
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
     scripts.Add("UnityEngine.UI.Button");item["button"]=true;item["buttonTransition"]=ButtonTransition(c,md);var tg=Resolve(c,md["m_TargetGraphic"]);GameObject tgo;
     if(tg is MonoBehaviour&&((MonoBehaviour)tg).m_GameObject.TryGet(out tgo)&&tgo!=go)item["buttonTarget"]="go"+tgo.m_PathID;break;
    }
    case "Coffee.UIEffects.UIShadow":case ".UIShadow":
    {
     scripts.Add("Coffee.UIEffects.UIShadow");
     shadows.Add(new JObject{{"enabled",Flag(md["m_Enabled"])},{"style",(int)md["m_Style"]},{"color",A(md["m_EffectColor"],"rgba")},{"distance",A(md["m_EffectDistance"],"xy")},{"useGraphicAlpha",Flag(md["m_UseGraphicAlpha"])},{"blur",md["m_BlurFactor"]!=null?(float)md["m_BlurFactor"]:1f}});break;
    }
    case ".LocalizedText":case "Universal.Modules.Base.LocalizedText":loc=(string)md["key"];scripts.Add(cls);break;
    case "UnityEngine.UI.HorizontalLayoutGroup":case "UnityEngine.UI.VerticalLayoutGroup":case "UnityEngine.UI.GridLayoutGroup":
    {
     scripts.Add(cls);var pd=md["m_Padding"];bool grid=cls.EndsWith("GridLayoutGroup");
     item["layout"]=new JObject{{"enabled",Flag(md["m_Enabled"])},{"kind",grid?2:cls.EndsWith("HorizontalLayoutGroup")?0:1},{"alignment",(int)md["m_ChildAlignment"]},{"startCorner",grid?(int)md["m_StartCorner"]:0},{"startAxis",grid?(int)md["m_StartAxis"]:0},{"constraint",grid?(int)md["m_Constraint"]:0},{"constraintCount",grid?(int)md["m_ConstraintCount"]:0},{"padding",new JArray((int)pd["m_Left"],(int)pd["m_Right"],(int)pd["m_Top"],(int)pd["m_Bottom"])},{"spacing",grid?A(md["m_Spacing"],"xy"):new JArray((float)md["m_Spacing"],0f)},{"cellSize",grid?A(md["m_CellSize"],"xy"):new JArray(0,0)},{"flags",grid?new JArray(false,false,false,false,false,false,false):new JArray(Flag(md["m_ChildForceExpandWidth"]),Flag(md["m_ChildForceExpandHeight"]),Flag(md["m_ChildControlWidth"]),Flag(md["m_ChildControlHeight"]),Flag(md["m_ChildScaleWidth"]),Flag(md["m_ChildScaleHeight"]),Flag(md["m_ReverseArrangement"]))}};break;
    }
    case "UnityEngine.UI.Mask":scripts.Add(cls);item["mask"]=Flag(md["m_Enabled"]);item["maskGraphic"]=Flag(md["m_ShowMaskGraphic"]);break;
    case "UnityEngine.UI.ContentSizeFitter":scripts.Add(cls);item["fit"]=new JArray((int)md["m_HorizontalFit"],(int)md["m_VerticalFit"]);break;
    case "UnityEngine.UI.LayoutElement":
     scripts.Add(cls);item["layoutElement"]=new JObject{{"enabled",Flag(md["m_Enabled"])},{"ignore",Flag(md["m_IgnoreLayout"])},{"priority",(int)md["m_LayoutPriority"]},{"sizes",new JArray((float)md["m_MinWidth"],(float)md["m_MinHeight"],(float)md["m_PreferredWidth"],(float)md["m_PreferredHeight"],(float)md["m_FlexibleWidth"],(float)md["m_FlexibleHeight"])}};break;
    case "UnityEngine.UI.ScrollRect":
     scripts.Add(cls);item["scroll"]=new JObject{{"content",TRef(c,md["m_Content"])},{"viewport",TRef(c,md["m_Viewport"])},{"horizontal",Flag(md["m_Horizontal"])},{"vertical",Flag(md["m_Vertical"])},{"inertia",Flag(md["m_Inertia"])},{"movement",(int)md["m_MovementType"]},{"elasticity",(float)md["m_Elasticity"]},{"deceleration",(float)md["m_DecelerationRate"]},{"sensitivity",(float)md["m_ScrollSensitivity"]}};break;
    case "UnityEngine.UI.Slider":
     scripts.Add(cls);item["slider"]=new JObject{{"fillRect",TRef(c,md["m_FillRect"])},{"handleRect",TRef(c,md["m_HandleRect"])},{"min",(float)md["m_MinValue"]},{"max",(float)md["m_MaxValue"]},{"value",(float)md["m_Value"]},{"wholeNumbers",Flag(md["m_WholeNumbers"])},{"interactable",Flag(md["m_Interactable"])},{"direction",(int)md["m_Direction"]}};break;
    case "UnityEngine.UI.CanvasScaler":
     scripts.Add(cls);item["scaler"]=new JObject{{"mode",(int)md["m_UiScaleMode"]},{"resolution",A(md["m_ReferenceResolution"],"xy")},{"match",(float)md["m_MatchWidthOrHeight"]},{"ppu",(float)md["m_ReferencePixelsPerUnit"]}};break;
    case "UnityEngine.UI.GraphicRaycaster":case ".GraphicRaycaster":scripts.Add("UnityEngine.UI.GraphicRaycaster");break;
    default:{scripts.Add(cls);var mbs=MbSprites(c,md,cls);foreach(var e in mbs)mbSprites.Add(e);break;}
   }
  }
  if(textObj!=null)textObj["key"]=loc;
  if(shadows.Count>0)item["shadows"]=shadows;
  if(mbSprites.Count>0)item["mbSprites"]=mbSprites;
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
   if(vb!=null&&vb["m_values"]!=null)foreach(var v in vb["m_values"]){var g=Resolve(mb,v["prefab"]) as GameObject;if(g!=null){bgs.Add(g.m_Name);bgRoots.Add(g);}}
   if(vb!=null&&vb["m_keys"]!=null)info["vsPanelBgKeys"]=vb["m_keys"];
   info["vsPanelBgPrefabs"]=bgs;
  }
  return names;
 }
 public static int Run(string[] args)
 {
  string bundle=args[0];output=Path.GetFullPath(args[1]);md5=args[2].ToLowerInvariant();Directory.CreateDirectory(output);
  var roots=new List<string>();for(int i=3;i<args.Length;i++)roots.Add(args[i]);
  manager=new AssetsManager();var load=new List<string>{bundle};var deps=Environment.GetEnvironmentVariable("BBPC_UI_DEPS");if(!string.IsNullOrEmpty(deps))foreach(var dp in deps.Split(new char[]{';'}))if(dp.Length>0)load.Add(dp);manager.LoadFiles(load.ToArray()); // BBPC_UI_DEPS: bundles con los MonoScript externos (toastmessage...)
  Console.WriteLine("Files="+manager.assetsFileList.Count+" Objects="+manager.assetsFileList.Sum(f=>f.Objects.Count));
  var info=new JObject();if(roots.Count==0)roots=RootsFromHotfix(info);
  if(roots.Count==0) // paquetes sueltos (cover_res_pack de la tienda): prefabs sin padre del bundle
  {
   foreach(var f in manager.assetsFileList)foreach(var o in f.Objects.OfType<GameObject>()){Transform t=o.m_Transform,up;if(t!=null&&!t.m_Father.TryGet(out up))roots.Add(o.m_Name);}
  }
  if(roots.Count==0)throw new InvalidDataException("No UI roots (SeasonHotfixSo missing and none given)");
  var scenes=new JArray();
  foreach(var name in roots.Distinct())
  {
   var go=FindRoot(name);if(go==null)throw new InvalidDataException("Root prefab not found: "+name);
   var list=new JArray();Convert(go,"",list);scenes.Add(new JObject{{"name",name},{"objects",list}});Console.WriteLine("Scene "+name+" objects="+list.Count);
  }
  foreach(var g in bgRoots)bgList.Add(new JObject{{"name",g.m_Name},{"root",BgNode(g)}});
  File.WriteAllText(Path.Combine(output,"pad.v5"),"1");
  if(partNodes.Count>0)Directory.CreateDirectory(Path.Combine(output,"pmeshes"));File.WriteAllText(Path.Combine(output,"particles.v1"),partNodes.Count>0?"1":"none");if(partNodes.Count>0)File.WriteAllText(Path.Combine(output,"particles.json"),new JObject{{"version",1},{"nodes",partNodes},{"materials",new JArray(partMats.Values)}}.ToString(Formatting.None),new UTF8Encoding(false));
  File.WriteAllText(Path.Combine(output,"anim.json"),new JObject{{"clips",clipList},{"animators",animList},{"bgs",bgList}}.ToString(Formatting.None),new UTF8Encoding(false));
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
