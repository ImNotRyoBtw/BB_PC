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
 // AssetStudio 0.16.47 parsea mal el Texture2D crunched (formatos 64/65) de 2022.3: image_data de 1 byte y m_StreamData null, asi que el unpack nunca recibia datos. El typetree si trae m_StreamData: se repone image_data desde el .resS y la ruta normal de AssetStudio (sprites y particulas) decodifica.
 static void FixCrunch()
 {
  var rfr=(System.Collections.IDictionary)typeof(AssetsManager).GetField("resourceFileReaders",BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance).GetValue(manager);
  var field=typeof(Texture2D).GetField("image_data");
  foreach(var sf in manager.assetsFileList)foreach(var o in sf.Objects)
  {
   var t=o as Texture2D;if(t==null||(t.m_TextureFormat!=TextureFormat.ETC_RGB4Crunched&&t.m_TextureFormat!=TextureFormat.ETC2_RGBA8Crunched))continue;
   try
   {
    var sd=Data(t)["m_StreamData"];if(sd==null)continue;string path=(string)sd["path"];long off=(long)sd["offset"],size=(long)sd["size"];
    if(size<=0||string.IsNullOrEmpty(path)||(t.image_data!=null&&t.image_data.Size>=size))continue;
    foreach(System.Collections.DictionaryEntry kv in rfr){var rr=kv.Value as BinaryReader;if(rr==null||!string.Equals(Path.GetFileName(System.Convert.ToString(kv.Key)),Path.GetFileName(path),StringComparison.OrdinalIgnoreCase)||off+size>rr.BaseStream.Length)continue;field.SetValue(t,new ResourceReader(rr,off,(int)size));break;}
   }
   catch(Exception ex){Console.Error.WriteLine("WARN FixCrunch "+t.m_Name+": "+ex.Message);}
  }
 }
 static byte[] StreamEtc2(Texture2D t)
 {
  try
  {
   var sdj=Data(t)["m_StreamData"];string sdPath=sdj==null?null:(string)sdj["path"];long sdOff=sdj==null?0:(long)sdj["offset"],sdSize=sdj==null?0:(long)sdj["size"];if(sdSize==0||string.IsNullOrEmpty(sdPath))return null;
   int need=((t.m_Width+3)/4)*((t.m_Height+3)/4)*16;if(sdSize<need)return null;
   var rfr=(System.Collections.IDictionary)typeof(AssetsManager).GetField("resourceFileReaders",BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance).GetValue(manager);
   string want=Path.GetFileName(sdPath);
   foreach(System.Collections.DictionaryEntry kv in rfr){var rr=kv.Value as BinaryReader;if(rr==null||!string.Equals(Path.GetFileName(System.Convert.ToString(kv.Key)),want,StringComparison.OrdinalIgnoreCase))continue;
    if(sdOff+need>rr.BaseStream.Length)return null;rr.BaseStream.Position=sdOff;var raw=rr.ReadBytes(need);return raw.Length<need?null:EtcDec.DecodeRgba8(raw,t.m_Width,t.m_Height);}
  }catch(Exception ex){Console.Error.WriteLine("WARN StreamEtc2 "+t.m_Name+": "+ex.Message);}
  return null;
 }
 static string PartTexture(Texture2D t)
 {
  string f;if(partTex.TryGetValue(t,out f))return f;
  // AssetStudio 0.16.47 deja image_data truncado (1B) en ETC2_RGBA8 con m_StreamData en .resS y Texture2DDecoderNative revienta con 0xC0000005 (no capturable): se recupera mip0 del .resS con m_StreamData (offset/size) y el decodificador gestionado EtcDec; si no se puede, se rechaza antes de decodificar (el llamador lo registra como WARN y sigue).
  if(t.m_TextureFormat==TextureFormat.ETC2_RGBA8&&(t.image_data==null||t.image_data.Size<((t.m_Width+3)/4)*((t.m_Height+3)/4)*16))
  {
   f="ptextures/"+Safe(t.m_Name)+"__"+t.m_PathID.ToString("x")+".png";
   byte[] px=StreamEtc2(t);
   if(px==null)throw new InvalidDataException("Texture decode failed: "+t.m_Name+" (ETC2_RGBA8 truncada "+(t.image_data==null?0:t.image_data.Size)+"B, "+t.m_Width+"x"+t.m_Height+")");
   Directory.CreateDirectory(Path.Combine(output,"ptextures"));
   int W=t.m_Width,H=t.m_Height;
   using(var img=new Image<SixLabors.ImageSharp.PixelFormats.Bgra32>(W,H))
   {
    for(int y=0;y<H;y++){int row=H-1-y;for(int x=0;x<W;x++){int i=(row*W+x)*4;img[x,y]=new SixLabors.ImageSharp.PixelFormats.Bgra32(px[i+2],px[i+1],px[i],px[i+3]);}}
    using(var ms=new MemoryStream()){img.SaveAsPng(ms);File.WriteAllBytes(Path.Combine(output,f),ms.ToArray());}
   }
   partTex[t]=f;return f;
  }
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
 static readonly Dictionary<string,string> fonts=new Dictionary<string,string>{{"chatlong-zrro3","Recovered606/Fonts/resources.assets_912"},{"FORTE","Recovered606/Fonts/resources.assets_913"},{"CLASH FONT_CN_REGULAR FINAL","Recovered606/Fonts/resources.assets_914"},{"321PERFECT","Recovered606/Fonts/font_321PERFECT"},{"BAUHS93","Recovered606/Fonts/sharedassets1.assets_9"},{"28 DAYS LATER","Recovered606/Fonts/sharedassets2.assets_146"}};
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
 // Texture2DDecoderNative.DecodeETC2A8 lanza AccessViolation con ciertos atlas ETC2 (logo S28): con legacyCorruptedStateExceptionsPolicy se captura y se decodifica en gestionado (EtcDec).
 static readonly Dictionary<Texture2D,byte[]> etcCache=new Dictionary<Texture2D,byte[]>();
 [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions][System.Security.SecurityCritical]
 static Image<SixLabors.ImageSharp.PixelFormats.Bgra32> GetImageSafe(Sprite s)
 {
  if(TruncatedEtc2(s))return ManagedImage(s);
  try{var im=s.GetImage();FillMeshSeams(s,im);return im;}
  catch(AccessViolationException){Console.Error.WriteLine("WARN native ETC2 decode crashed; managed fallback: "+s.m_Name);return ManagedImage(s);}
 }
 // Material propio de un SpriteRenderer de fondo (p.ej. "Snow" con Custom/SnowOnTexture en Christmas_re_VSBG): shader + floats. Sprites-Default (built-in 10753) no se emite. Listas paralelas: el runtime usa JsonUtility.
 static JObject SpriteMat(AssetStudio.Object owner,JObject sr)
 {
  var l=sr["m_Materials"];var m=l==null||!l.Any()?null:Resolve(owner,l[0]) as Material;if(m==null||m.m_Shader.m_PathID==10753)return null;
  string sh="?";try{Shader shader;if(m.m_Shader.TryGet(out shader))sh=shader.m_ParsedForm!=null?shader.m_ParsedForm.m_Name:shader.m_Name;}catch(Exception){}
  var k=new JArray();var v=new JArray();foreach(var f in m.m_SavedProperties.m_Floats){k.Add(f.Key);v.Add(f.Value);}
  return new JObject{{"shader",sh},{"name",m.m_Name},{"floatNames",k},{"floatValues",v}};
 }
 // Malla Tight sin atlas: AssetStudio recorta con los triangulos y deja una linea de pixeles vacios en las aristas interiores (barra renwujiandutiao_0). UGUI Image dibuja el rect completo: se rellenan desde la textura
 // los pixeles vacios que tienen contenido a ambos lados; el contorno del recorte no cambia.
 static readonly Dictionary<Texture2D,Image<SixLabors.ImageSharp.PixelFormats.Bgra32>> seamTex=new Dictionary<Texture2D,Image<SixLabors.ImageSharp.PixelFormats.Bgra32>>();
 static void FillMeshSeams(Sprite s,Image<SixLabors.ImageSharp.PixelFormats.Bgra32> im)
 {
  Texture2D tex;if(im==null||s.m_RD.settingsRaw.packed!=0||(s.m_SpriteAtlas!=null&&!s.m_SpriteAtlas.IsNull)||!s.m_RD.texture.TryGet(out tex))return;
  var r=s.m_RD.textureRect;int x0=(int)Math.Floor(r.x),y1=(int)Math.Ceiling(r.y+r.height);
  int w=im.Width,h=im.Height;var hole=new List<int>();Func<int,int,bool> on=(x,y)=>x>=0&&y>=0&&x<w&&y<h&&im[x,y].A>200;
  for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(im[x,y].A<200&&((on(x-1,y)&&on(x+1,y))||(on(x,y-1)&&on(x,y+1))||(on(x-1,y-1)&&on(x+1,y+1))||(on(x-1,y+1)&&on(x+1,y-1))))hole.Add(y*w+x);
  if(hole.Count==0)return;Image<SixLabors.ImageSharp.PixelFormats.Bgra32> src;
  if(!seamTex.TryGetValue(tex,out src)){src=tex.ConvertToImage(true);seamTex[tex]=src;}if(src==null)return;
  int top=src.Height-y1;foreach(int i in hole){int x=i%w,y=i/w,sx=x+x0,sy=y+top;if(sx>=0&&sy>=0&&sx<src.Width&&sy<src.Height&&src[sx,sy].A>im[x,y].A)im[x,y]=src[sx,sy];}
 }
 // AssetStudio 0.16.47 lee mal algunos Texture2D de 2022.3 (image_data de 1 byte): el decodificador nativo lee fuera de rango y devuelve basura o crashea.
 static bool TruncatedEtc2(Sprite s)
 {
  Texture2D tex=null;SpriteAtlas atlas;SpriteAtlasData ad;
  if(s.m_SpriteAtlas!=null&&s.m_SpriteAtlas.TryGet(out atlas)&&atlas.m_RenderDataMap.TryGetValue(s.m_RenderDataKey,out ad))ad.texture.TryGet(out tex);else s.m_RD.texture.TryGet(out tex);
  return tex!=null&&tex.m_TextureFormat==TextureFormat.ETC2_RGBA8&&(tex.image_data==null||tex.image_data.Size<((tex.m_Width+3)/4)*((tex.m_Height+3)/4)*16);
 }
 static Image<SixLabors.ImageSharp.PixelFormats.Bgra32> ManagedImage(Sprite s)
 {
  Texture2D tex=null;Rectf rect=s.m_RD.textureRect;
  SpriteAtlas atlas;SpriteAtlasData ad;
  if(s.m_SpriteAtlas!=null&&s.m_SpriteAtlas.TryGet(out atlas)&&atlas.m_RenderDataMap.TryGetValue(s.m_RenderDataKey,out ad)){ad.texture.TryGet(out tex);rect=ad.textureRect;}
  else s.m_RD.texture.TryGet(out tex);
  if(tex==null||tex.m_TextureFormat!=TextureFormat.ETC2_RGBA8)throw new NotSupportedException("managed fallback only ETC2_RGBA8: "+s.m_Name);
  byte[] px;if(!etcCache.TryGetValue(tex,out px)){var raw=tex.image_data.GetData();int need=((tex.m_Width+3)/4)*((tex.m_Height+3)/4)*16;
  // AssetStudio 0.16.47 lee mal el Texture2D de este atlas (image_data de 1 byte, sin m_StreamData): se toma el .resS del bundle desde el offset 0 (heuristica: solo se llega aqui cuando la lectura normal dejaba datos truncados y antes crasheaba el decodificador nativo).
  if(raw==null||raw.Length<need){raw=null;var rfr=(System.Collections.IDictionary)typeof(AssetsManager).GetField("resourceFileReaders",BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance).GetValue(manager);foreach(System.Collections.DictionaryEntry kv in rfr){var rr=kv.Value as BinaryReader;if(rr!=null&&rr.BaseStream.Length>=need){rr.BaseStream.Position=0;raw=rr.ReadBytes(need);Console.Error.WriteLine("WARN texture data from resS "+kv.Key);break;}}if(raw==null){var sb=new StringBuilder();foreach(System.Collections.DictionaryEntry kv in rfr){var rr=kv.Value as BinaryReader;sb.Append(kv.Key+":"+(rr!=null?rr.BaseStream.Length:-1)+";");}throw new InvalidDataException("texture data not found for "+s.m_Name+" need="+need+" readers="+sb);}}
  px=EtcDec.DecodeRgba8(raw,tex.m_Width,tex.m_Height);etcCache[tex]=px;}
  int W=tex.m_Width,H=tex.m_Height,x0=(int)Math.Floor(rect.x),w=(int)Math.Ceiling(rect.width),h=(int)Math.Ceiling(rect.height),top=(int)Math.Floor(H-rect.y-rect.height);
  var img=new Image<SixLabors.ImageSharp.PixelFormats.Bgra32>(w,h);
  for(int oy=0;oy<h;oy++){int row=H-1-(top+oy);if(row<0||row>=H)continue;for(int ox=0;ox<w;ox++){int xx=x0+ox;if(xx<0||xx>=W)continue;int i=(row*W+xx)*4;img[ox,oy]=new SixLabors.ImageSharp.PixelFormats.Bgra32(px[i+2],px[i+1],px[i],px[i+3]);}}
  return img;
 }
 static string Export(Sprite s){try{return ExportRaw(s);}catch(Exception ex){Console.WriteLine("WARN sprite no exportable "+s.m_Name+" ("+ex.GetType().Name+")");return "";}}
 static string ExportRaw(Sprite s)
 {
  string id=SpriteId(s);if(assets.ContainsKey(id))return id;
  string file="Sprites/"+Safe(s.m_Name)+"__"+s.m_PathID.ToString("x")+".png";Directory.CreateDirectory(Path.Combine(output,"Sprites"));
  using(var img=GetImageSafe(s))
  {
   if(img==null)throw new InvalidDataException("Sprite decode failed: "+s.m_Name);
   // GetImage returns the alpha-trimmed textureRect; pad it to the full m_Rect at textureRectOffset (as StagePackWorker does) so Image stretches the original frame, not the trimmed one.
   var offset=s.m_RD.textureRectOffset;int pw=(int)Math.Ceiling(s.m_Rect.width),ph=(int)Math.Ceiling(s.m_Rect.height),px=(int)Math.Floor(offset.X),py=ph-img.Height-(int)Math.Floor(offset.Y);
   using(var padded=(img.Width==pw&&img.Height==ph)?null:new Image<SixLabors.ImageSharp.PixelFormats.Bgra32>(pw,ph))
   using(var ms=new MemoryStream()){
    if(padded==null)img.SaveAsPng(ms,PngOpts());
    else{for(int yy=0;yy<img.Height;yy++)for(int xx=0;xx<img.Width;xx++)if(xx+px>=0&&xx+px<pw&&yy+py>=0&&yy+py<ph)padded[xx+px,yy+py]=img[xx,yy];padded.SaveAsPng(ms,PngOpts());}
    var bytes=ms.ToArray();File.WriteAllBytes(Path.Combine(output,file),bytes);
    assets[id]=new JObject{{"id",id},{"name",s.m_Name},{"type","Sprite"},{"path",file},{"sha256",Hash(bytes)},{"resource","file:"+md5+"/"+file},{"ppu",s.m_PixelsToUnits},{"border",new JArray(s.m_Border.X,s.m_Border.Y,s.m_Border.Z,s.m_Border.W)},{"pivot",new JArray(s.m_Pivot.X,s.m_Pivot.Y)},{"rect",new JArray(s.m_Rect.x,s.m_Rect.y,s.m_Rect.width,s.m_Rect.height)}};
    sprites++;}
  }
  return id;
 }
 // RawImage.m_Texture que apunta a un Texture2D del propio bundle (p.ej. el "?" de RecommendDialog): se exporta a Textures/*.png y se registra como asset Texture2D.
 static string RawTextureRef(AssetStudio.Object owner,JToken ptr)
 {
  var t=Resolve(owner,ptr) as Texture2D;if(t==null)return "";
  string id="Tex:"+Safe(t.m_Name)+"_"+t.m_PathID;if(assets.ContainsKey(id))return id;
  string file="Textures/"+Safe(t.m_Name)+"__"+t.m_PathID.ToString("x")+".png";Directory.CreateDirectory(Path.Combine(output,"Textures"));
  using(var png=t.ConvertToStream(ImageFormat.Png,true))
  {
   if(png==null)throw new InvalidDataException("Texture decode failed: "+t.m_Name);
   var bytes=png.ToArray();File.WriteAllBytes(Path.Combine(output,file),bytes);
   assets[id]=new JObject{{"id",id},{"name",t.m_Name},{"type","Texture2D"},{"path",file},{"sha256",Hash(bytes)},{"resource","file:"+md5+"/"+file}};
  }
  return id;
 }
 // Nivel 1 + filtro None (como StagePackWorker; mismos pixeles, codifica mucho mas rapido, ficheros algo mayores).
 static SixLabors.ImageSharp.Formats.Png.PngEncoder PngOpts(){var o=new SixLabors.ImageSharp.Formats.Png.PngEncoder();o.CompressionLevel=(SixLabors.ImageSharp.Formats.Png.PngCompressionLevel)1;o.FilterMethod=SixLabors.ImageSharp.Formats.Png.PngFilterMethod.None;return o;}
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
  {-4485258429237736660L,new[]{"321PERFECT","Recovered606/Fonts/font_321PERFECT"}},
 {-2267543893878553763L,new[]{"ARLRDBD","Recovered606/Fonts/sharedassets3.assets_407"}}};
 static string FontRef(AssetStudio.Object owner,JToken ptr)
 {
  if(ptr!=null&&ptr.Type!=JTokenType.Null&&(int)ptr["m_FileID"]!=0)
  {
   string[] e;if(!extFonts.TryGetValue((long)ptr["m_PathID"],out e))return "";
   string eid="Font:"+Safe(e[0]);if(!assets.ContainsKey(eid))assets[eid]=new JObject{{"id",eid},{"name",e[0]},{"type","Font"},{"resource",e[1]}};return eid;
  }
  var f=Resolve(owner,ptr) as AssetStudio.Font;if(f==null)return "";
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
 static readonly string[] NamedProps={"m_Color.r","m_Color.g","m_Color.b","m_Color.a","m_Enabled","m_FillAmount","m_Alpha","m_IsActive","m_AnchoredPosition.x","m_AnchoredPosition.y","m_SizeDelta.x","m_SizeDelta.y","m_Pivot.x","m_Pivot.y","m_FlipX","m_FlipY","m_EffectColor.r","m_EffectColor.g","m_EffectColor.b","m_EffectColor.a"};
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
  var clip=raw["muscle"]["m_Clip"];long cc=(long)clip["m_StreamedClip"]["curveCount"];int streamed=(int)(cc&0xffff)+(int)((cc>>16)&0xffff)/* Unity 2022: ushort curveCount + ushort discreteCurveCount (AssetStudio lo lee como un int) */,dense=(int)clip["m_DenseClip"]["m_CurveCount"],cursor=0;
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
   if(c.type==ClassIDType.SpriteRenderer){var sr=Data(c);n["renderer"]=new JObject{{"sprite",SpriteRef(c,sr["m_Sprite"])},{"color",A(sr["m_Color"],"rgba")},{"flipX",Flag(sr["m_FlipX"])},{"flipY",Flag(sr["m_FlipY"])},{"enabled",Flag(sr["m_Enabled"])},{"sortingOrder",(int)sr["m_SortingOrder"]},{"drawMode",(int)sr["m_DrawMode"]},{"size",A(sr["m_Size"],"xy")}};var sm=SpriteMat(c,sr);if(sm!=null)n["renderer"]["material"]=sm;}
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
   if(c.type==ClassIDType.Camera)
   {
    var d=Data(c);var cam=new JObject{{"enabled",Flag(d["m_Enabled"])},{"orthographic",Flag(d["orthographic"])},{"orthographicSize",d["orthographic size"]!=null?(float)d["orthographic size"]:0f},{"clearFlags",(int)d["m_ClearFlags"]},{"backgroundColor",A(d["m_BackGroundColor"],"rgba")},{"cullingMask",(long)(uint)d["m_CullingMask"]["m_Bits"]},{"depth",(float)d["m_Depth"]},{"nearClip",(float)d["near clip plane"]},{"farClip",(float)d["far clip plane"]}};
    try{var rt=Resolve(c,d["m_TargetTexture"]);if(rt!=null){var rd=Data(rt);cam["targetTexture"]=new JObject{{"name",rt is NamedObject?((NamedObject)rt).m_Name:""},{"width",(int)rd["m_Width"]},{"height",(int)rd["m_Height"]},{"depth",rd["m_DepthFormat"]!=null?(int)rd["m_DepthFormat"]:0}};}}catch(Exception e){Warn("targetTexture "+go.m_Name+": "+e.Message);}
    item["camera"]=cam;scripts.Add("Camera");continue;
   }
   if(c.type==ClassIDType.SpriteRenderer){var sr=Data(c);item["renderer"]=new JObject{{"sprite",SpriteRef(c,sr["m_Sprite"])},{"color",A(sr["m_Color"],"rgba")},{"flipX",Flag(sr["m_FlipX"])},{"flipY",Flag(sr["m_FlipY"])},{"enabled",Flag(sr["m_Enabled"])},{"sortingOrder",(int)sr["m_SortingOrder"]},{"drawMode",(int)sr["m_DrawMode"]},{"size",A(sr["m_Size"],"xy")}};scripts.Add("SpriteRenderer");continue;}
   if(c.type==ClassIDType.SortingGroup){var sg=Data(c);item["sortingGroup"]=(int)sg["m_SortingOrder"];scripts.Add("SortingGroup");continue;}
   if(c.type==ClassIDType.ParticleSystem||c.type==ClassIDType.ParticleSystemRenderer){try{PartComponent(c,go);}catch(Exception pe){warnings.Add("particle omitido "+go.m_Name+": "+pe.Message);}scripts.Add(c.type.ToString());continue;}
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
     string rawTex=RawTextureRef(c,md["m_Texture"]);
     item["rawImage"]=new JObject{{"pending",""},{"texture",rawTex},{"enabled",Flag(md["m_Enabled"])},{"color",A(md["m_Color"],"rgba")},{"raycast",Flag(md["m_RaycastTarget"])},{"uv",new JArray((float)uv["x"],(float)uv["y"],(float)uv["width"],(float)uv["height"])}};break;
    }
    case ".AspectRatioFitter":case "UnityEngine.UI.AspectRatioFitter":
    {
     scripts.Add("UnityEngine.UI.AspectRatioFitter");item["aspect"]=new JObject{{"mode",(int)md["m_AspectMode"]},{"ratio",(float)md["m_AspectRatio"]},{"enabled",Flag(md["m_Enabled"])}};break;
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
    case "Pages.MainRoom.Component.RectTransformSpriteScaler": // {parentX,parentY,posX,posY,posZ,sizeX,sizeY,sizeZ}
     scripts.Add(cls);{var v=new JArray();foreach(var pair in new[]{new[]{"referencedParentSize","xy"},new[]{"referencedSelfPos","xyz"},new[]{"referencedSelfSize","xyz"}})foreach(var n in A(md[pair[0]],pair[1]))v.Add(n);item["spriteScaler"]=v;}break;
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
 // SeasonIntroductionBackgroundRenderTexture.prefab: mundo de sprites (camara ortografica -> RenderTexture) que el runtime reconstruye desde anim.json bgs[].
 static void FlattenBg(JObject n,int parent,JArray list)
 {
  int idx=list.Count;var f=new JObject{{"name",n["name"]},{"active",n["active"]},{"parent",parent},{"position",n["position"]},{"rotation",n["rotation"]},{"scale",n["scale"]}};
  if(n["renderer"]!=null)f["renderer"]=n["renderer"];if(n["animator"]!=null)f["animator"]=n["animator"];
  list.Add(f);var kids=n["children"] as JArray;if(kids!=null)foreach(var k in kids)FlattenBg((JObject)k,idx,list);
 }
 static void IntroBackgrounds(JObject info)
 {
  foreach(var f in manager.assetsFileList)foreach(var mb in f.Objects.OfType<MonoBehaviour>())
  {
   MonoScript s;if(!mb.m_Script.TryGet(out s)||s.m_ClassName!="SeasonIntroductionBackgroundRenderTexture")continue;
   var bd=Data(mb);var bg=Resolve(mb,bd["prefab"]) as GameObject;if(bg!=null&&!bgRoots.Contains(bg)){bgRoots.Add(bg);info["introBgPrefab"]=bg.m_Name;}
  }
 }
 public static int Run(string[] args)
 {
  string bundle=args[0];output=Path.GetFullPath(args[1]);md5=args[2].ToLowerInvariant();Directory.CreateDirectory(output);
  var roots=new List<string>();for(int i=3;i<args.Length;i++)roots.Add(args[i]);
  manager=new AssetsManager();var load=new List<string>{bundle};var deps=Environment.GetEnvironmentVariable("BBPC_UI_DEPS");if(string.IsNullOrEmpty(deps)){try{var sib=Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(bundle)),"toastmessage_assets_all_*.bundle");if(sib.Length>0&&Path.GetFileName(bundle).IndexOf("toastmessage_assets_all_",StringComparison.Ordinal)!=0)deps=sib[0];}catch(Exception){}} // por defecto: el CAB comun (toastmessage) junto al bundle de entrada, si existe: ahi viven los MonoScript de UnityEngine.UI de lightdialog28 y similares
  if(!string.IsNullOrEmpty(deps))foreach(var dp in deps.Split(new char[]{';'}))if(dp.Length>0)load.Add(dp);manager.LoadFiles(load.ToArray());FixCrunch(); // BBPC_UI_DEPS: bundles con los MonoScript externos (toastmessage...)
  Console.WriteLine("Files="+manager.assetsFileList.Count+" Objects="+manager.assetsFileList.Sum(f=>f.Objects.Count));
  var info=new JObject();if(roots.Count==0)roots=RootsFromHotfix(info);
  // Sin SeasonHotfixSo (packs de tienda: cover_res_pack): raices = GameObjects cuyo Transform no tiene padre (prefab raiz del bundle).
  if(roots.Count==0)foreach(var f in manager.assetsFileList)foreach(var tr in f.Objects.OfType<Transform>()){Transform up;GameObject g;if(!tr.m_Father.TryGet(out up)&&tr.m_GameObject.TryGet(out g))roots.Add(g.m_Name);}
  if(roots.Count==0)throw new InvalidDataException("No UI roots (SeasonHotfixSo missing and none given)");
  var scenes=new JArray();
  foreach(var rawName0 in roots.Distinct())
  {
   // sufijo "?" = raiz opcional (p.ej. LogoS<n> del titulo de temporada): si no existe se omite.
   var rawName=rawName0;
   // raiz "sprites:all" = bundle de solo Sprites (background_pack de HolidaySpriteReplacer): exporta todos los Sprite y una escena vacia (Load exige >=1 escena).
   if(rawName=="sprites:all"){foreach(var f in manager.assetsFileList)foreach(var sp in f.Objects.OfType<Sprite>())Export(sp);scenes.Add(new JObject{{"name","Sprites"},{"objects",new JArray()}});Console.WriteLine("Sprites only");continue;}
   // raiz "config:all" = bundle PlayRoomConfig de evento (*26Config): todos los Sprite (coin, coin-h) + AudioClip a audio/<nombre>.wav (AudioClipConverter, como EntryEffectWorker). Sin escenas con objetos (Load exige >=1).
   // raiz "av:all" = VideoClip -> videos/<nombre>.mp4 y AudioClip -> audio/<nombre>.wav (p.ej. attractEffectOverride S<n>_ATTRACT: Video + BGM). No anade escena.
   if(rawName=="av:all"){foreach(var f in manager.assetsFileList){foreach(var vc in f.Objects.OfType<VideoClip>()){try{var vb=vc.m_VideoData.GetData();if(vb==null||vb.Length==0)throw new InvalidDataException("empty video");Directory.CreateDirectory(Path.Combine(output,"videos"));File.WriteAllBytes(Path.Combine(output,"videos",Safe(vc.m_Name)+".mp4"),vb);Console.WriteLine("Video "+vc.m_Name+" "+vb.Length);}catch(Exception ex){Console.WriteLine("WARN video "+vc.m_Name+" ("+ex.GetType().Name+": "+ex.Message+")");}}foreach(var ac in f.Objects.OfType<AudioClip>()){try{var wav=new AssetStudio.AudioClipConverter(ac).ConvertToWav();if(wav==null||wav.Length==0)throw new InvalidDataException("empty wav");Directory.CreateDirectory(Path.Combine(output,"audio"));File.WriteAllBytes(Path.Combine(output,"audio",Safe(ac.m_Name)+".wav"),wav);Console.WriteLine("Audio "+ac.m_Name+" "+wav.Length);}catch(Exception ex){Console.WriteLine("WARN audio "+ac.m_Name+" ("+ex.GetType().Name+": "+ex.Message+")");}}}continue;}
   if(rawName=="config:all"){foreach(var f in manager.assetsFileList){foreach(var sp in f.Objects.OfType<Sprite>())Export(sp);foreach(var ac in f.Objects.OfType<AudioClip>()){try{var wav=new AssetStudio.AudioClipConverter(ac).ConvertToWav();if(wav==null||wav.Length==0)throw new InvalidDataException("empty wav");Directory.CreateDirectory(Path.Combine(output,"audio"));File.WriteAllBytes(Path.Combine(output,"audio",Safe(ac.m_Name)+".wav"),wav);Console.WriteLine("Audio "+ac.m_Name+" "+wav.Length);}catch(Exception ex){Console.WriteLine("WARN audio "+ac.m_Name+" ("+ex.GetType().Name+": "+ex.Message+")");}}}scenes.Add(new JObject{{"name","Config"},{"objects",new JArray()}});Console.WriteLine("Config only");continue;}
   // prefijo "bg:" = prefab de SpriteRenderers (fondo VS de evento, <X>_VSBG): va a anim.json bgs[] ademas de scenes[] (Load exige >=1 escena).
   if(rawName.StartsWith("bg:")){var bgo=FindRoot(rawName.Substring(3));if(bgo==null)throw new InvalidDataException("Bg prefab not found: "+rawName);if(!bgRoots.Contains(bgo))bgRoots.Add(bgo);Console.WriteLine("Bg "+bgo.m_Name);rawName=rawName.Substring(3);}
   bool optional=rawName.EndsWith("?");string name=rawName.TrimEnd(new char[]{'?'});
   var go=FindRoot(name);if(go==null&&optional)continue;if(go==null)throw new InvalidDataException("Root prefab not found: "+name);
   var list=new JArray();Convert(go,"",list);scenes.Add(new JObject{{"name",name},{"objects",list}});Console.WriteLine("Scene "+name+" objects="+list.Count);
  }
  IntroBackgrounds(info);
  foreach(var g in bgRoots)
  {
   var node=BgNode(g);bgList.Add(new JObject{{"name",g.m_Name},{"root",node}});
   // JsonUtility corta la recursion a ~7 niveles: copia plana (padre por indice) para los fondos de introduccion.
   if(info["introBgPrefab"]!=null&&(string)info["introBgPrefab"]==g.m_Name){var flat=new JArray();FlattenBg(node,-1,flat);File.WriteAllText(Path.Combine(output,"bg_flat.json"),new JObject{{"nodes",flat}}.ToString(Formatting.None),new UTF8Encoding(false));}
  }
  File.WriteAllText(Path.Combine(output,"pad.v5"),"1");File.WriteAllText(Path.Combine(output,"crunch.v1"),"1");File.WriteAllText(Path.Combine(output,"srmat.v1"),"1");File.WriteAllText(Path.Combine(output,"scaler.v1"),"1");
  if(partNodes.Count>0)Directory.CreateDirectory(Path.Combine(output,"pmeshes"));File.WriteAllText(Path.Combine(output,"particles.v1"),partNodes.Count>0?"1":"none");if(partNodes.Count>0)File.WriteAllText(Path.Combine(output,"ptex.v1"),"1");if(partNodes.Count>0)File.WriteAllText(Path.Combine(output,"particles.json"),new JObject{{"version",1},{"nodes",partNodes},{"materials",new JArray(partMats.Values)}}.ToString(Formatting.None),new UTF8Encoding(false));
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

// Decodificador gestionado ETC2 RGBA8 (EAC alpha + ETC2 RGB: individual/diferencial/T/H/planar). Salida BGRA; fila 0 = primera fila de datos (inferior en Unity).
static class EtcDec
{
 static readonly int[][] EacT=new int[][]{new int[]{-3,-6,-9,-15,2,5,8,14},new int[]{-3,-7,-10,-13,2,6,9,12},new int[]{-2,-5,-8,-13,1,4,7,12},new int[]{-2,-4,-6,-13,1,3,5,12},new int[]{-3,-6,-8,-12,2,5,7,11},new int[]{-3,-7,-9,-11,2,6,8,10},new int[]{-4,-7,-8,-11,3,6,7,10},new int[]{-3,-5,-8,-11,2,4,7,10},new int[]{-2,-6,-8,-10,1,5,7,9},new int[]{-2,-5,-8,-10,1,4,7,9},new int[]{-2,-4,-8,-10,1,3,7,9},new int[]{-2,-5,-7,-10,1,4,6,9},new int[]{-3,-4,-7,-10,2,3,6,9},new int[]{-1,-2,-3,-10,0,1,2,9},new int[]{-4,-6,-8,-9,3,5,7,8},new int[]{-3,-5,-7,-9,2,4,6,8}};
 static readonly int[][] EtcT=new int[][]{new int[]{2,8},new int[]{5,17},new int[]{9,29},new int[]{13,42},new int[]{18,60},new int[]{24,80},new int[]{33,106},new int[]{47,183}};
 static readonly int[] Dist=new int[]{3,6,11,16,23,32,41,64};
 static int Cl(int v){return v<0?0:(v>255?255:v);}
 static int E4(int v){return (v<<4)|v;}
 static int E5(int v){return (v<<3)|(v>>2);}
 public static byte[] DecodeRgba8(byte[] d,int w,int h)
 {
  var o=new byte[w*h*4];int bw=(w+3)/4,bh=(h+3)/4;
  var rgb=new int[16*3];
  for(int by=0;by<bh;by++)for(int bx=0;bx<bw;bx++)
  {
   int off=(by*bw+bx)*16;if(off+16>d.Length)return o;
   DecodeRgb(d,off+8,rgb);
   int b0=d[off],mult=d[off+1]>>4,tbl=d[off+1]&15;ulong bits=0;for(int i=2;i<8;i++)bits=(bits<<8)|d[off+i];
   for(int i=0;i<16;i++)
   {
    int x=i>>2,y=i&3;int idx=(int)((bits>>(45-3*(x*4+y)))&7);int a=Cl(b0+EacT[tbl][idx]*mult);
    int px=bx*4+x,py=by*4+y;if(px>=w||py>=h)continue;int q=(py*w+px)*4;
    int k=(x*4+y)*3;
    o[q]=(byte)rgb[k];o[q+1]=(byte)rgb[k+1];o[q+2]=(byte)rgb[k+2];o[q+3]=(byte)a;
   }
  }
  return o;
 }
 // outc: 16 pixeles (indice x*4+y) como B,G,R.
 static void DecodeRgb(byte[] d,int p,int[] outc)
 {
  int b0=d[p],b1=d[p+1],b2=d[p+2],b3=d[p+3];
  int msbw=(d[p+4]<<8)|d[p+5],lsbw=(d[p+6]<<8)|d[p+7];
  bool diff=(b3&2)!=0,flip=(b3&1)!=0;
  int r1,g1,bl1,r2,g2,bl2;
  if(!diff){r1=E4(b0>>4);r2=E4(b0&15);g1=E4(b1>>4);g2=E4(b1&15);bl1=E4(b2>>4);bl2=E4(b2&15);}
  else
  {
   int R=b0>>3,G=b1>>3,B=b2>>3,dr=b0&7,dg=b1&7,db=b2&7;if(dr>3)dr-=8;if(dg>3)dg-=8;if(db>3)db-=8;
   int R2=R+dr,G2=G+dg,B2=B+db;
   if(R2<0||R2>31){TMode(b0,b1,b2,b3,msbw,lsbw,outc);return;}
   if(G2<0||G2>31){HMode(b0,b1,b2,b3,msbw,lsbw,outc);return;}
   if(B2<0||B2>31){Planar(d,p,outc);return;}
   r1=E5(R);g1=E5(G);bl1=E5(B);r2=E5(R2);g2=E5(G2);bl2=E5(B2);
  }
  int t1=b3>>5,t2=(b3>>2)&7;
  for(int i=0;i<16;i++)
  {
   int x=i>>2,y=i&3;bool sub2=flip?(y>=2):(x>=2);int[] tb=EtcT[sub2?t2:t1];
   int idx=(((msbw>>i)&1)<<1)|((lsbw>>i)&1);int m=(idx&2)!=0?-tb[idx&1]:tb[idx&1];
   int rr=sub2?r2:r1,gg=sub2?g2:g1,bb=sub2?bl2:bl1;
   outc[i*3]=Cl(bb+m);outc[i*3+1]=Cl(gg+m);outc[i*3+2]=Cl(rr+m);
  }
 }
 static void Paint(int[] cr,int[] cg,int[] cb,int msbw,int lsbw,int[] outc)
 {
  for(int i=0;i<16;i++){int idx=(((msbw>>i)&1)<<1)|((lsbw>>i)&1);outc[i*3]=cb[idx];outc[i*3+1]=cg[idx];outc[i*3+2]=cr[idx];}
 }
 static void TMode(int b0,int b1,int b2,int b3,int msbw,int lsbw,int[] outc)
 {
  int r1=E4(((b0>>3)&3)<<2|(b0&3)),g1=E4(b1>>4),bl1=E4(b1&15),r2=E4(b2>>4),g2=E4(b2&15),bl2=E4(b3>>4);
  int dd=Dist[(((b3>>2)&3)<<1)|(b3&1)];
  Paint(new int[]{r1,Cl(r2+dd),r2,Cl(r2-dd)},new int[]{g1,Cl(g2+dd),g2,Cl(g2-dd)},new int[]{bl1,Cl(bl2+dd),bl2,Cl(bl2-dd)},msbw,lsbw,outc);
 }
 static void HMode(int b0,int b1,int b2,int b3,int msbw,int lsbw,int[] outc)
 {
  int R1=(b0>>3)&15,G1=((b0&7)<<1)|((b1>>4)&1),B1=(b1&8)|((b1&3)<<1)|((b2>>7)&1),R2=(b2>>3)&15,G2=((b2&7)<<1)|((b3>>7)&1),B2=(b3>>3)&15;
  int da=((b3&4)|((b3&1)<<1))|(((R1<<8|G1<<4|B1)>=(R2<<8|G2<<4|B2))?1:0);int dd=Dist[da];
  int r1=E4(R1),g1=E4(G1),bl1=E4(B1),r2=E4(R2),g2=E4(G2),bl2=E4(B2);
  Paint(new int[]{Cl(r1+dd),Cl(r1-dd),Cl(r2+dd),Cl(r2-dd)},new int[]{Cl(g1+dd),Cl(g1-dd),Cl(g2+dd),Cl(g2-dd)},new int[]{Cl(bl1+dd),Cl(bl1-dd),Cl(bl2+dd),Cl(bl2-dd)},msbw,lsbw,outc);
 }
 static void Planar(byte[] d,int p,int[] outc)
 {
  int b0=d[p],b1=d[p+1],b2=d[p+2],b3=d[p+3],b4=d[p+4],b5=d[p+5],b6=d[p+6],b7=d[p+7];
  int ro=(b0&0x7E)>>1,go=((b0&1)<<6)|((b1&0x7E)>>1),bo=((b1&1)<<5)|(b2&0x18)|((b2&3)<<1)|((b3>>7)&1);
  int rh=((b3&0x7C)>>1)|(b3&1),gh=(b4>>1)&0x7F,bh=((b4&1)<<5)|((b5>>3)&0x1F);
  int rv=((b5&7)<<3)|(b6>>5),gv=((b6&0x1F)<<2)|(b7>>6),bv=b7&0x3F;
  ro=(ro<<2)|(ro>>4);rh=(rh<<2)|(rh>>4);rv=(rv<<2)|(rv>>4);go=(go<<1)|(go>>6);gh=(gh<<1)|(gh>>6);gv=(gv<<1)|(gv>>6);bo=(bo<<2)|(bo>>4);bh=(bh<<2)|(bh>>4);bv=(bv<<2)|(bv>>4);
  for(int i=0;i<16;i++){int x=i>>2,y=i&3;outc[i*3]=Cl((x*(bh-bo)+y*(bv-bo)+4*bo+2)>>2);outc[i*3+1]=Cl((x*(gh-go)+y*(gv-go)+4*go+2)>>2);outc[i*3+2]=Cl((x*(rh-ro)+y*(rv-ro)+4*ro+2)>>2);}
 }
}
