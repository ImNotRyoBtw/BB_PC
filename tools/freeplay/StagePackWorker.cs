using System;using System.IO;using System.Linq;using System.Text;using System.Collections.Generic;using System.Security.Cryptography;
using AssetStudio;using Newtonsoft.Json;using Newtonsoft.Json.Linq;using SixLabors.ImageSharp;using SixLabors.ImageSharp.PixelFormats;
// Windows sidecar: reads Unity serialized objects, never executes the Android bundle or scripts.
class StagePackWorker
{
 static int atlasDone,atlasTotal,sprDone,sprTotal;static void Prog(int d,int t,string ph){Console.WriteLine("PROGRESS "+d+"/"+t+" "+ph);Console.Out.Flush();}static System.Diagnostics.Stopwatch swAll=System.Diagnostics.Stopwatch.StartNew(),swDec=new System.Diagnostics.Stopwatch(),swPng=new System.Diagnostics.Stopwatch(),swIo=new System.Diagnostics.Stopwatch(),swSpr=new System.Diagnostics.Stopwatch();static long lastMs,encMs;static JObject timing=new JObject();static void Mark(string n){long t=swAll.ElapsedMilliseconds;timing[n]=t-lastMs;lastMs=t;}
 static System.Threading.SemaphoreSlim atlasSlots=new System.Threading.SemaphoreSlim(Math.Max(2,Math.Min(4,Environment.ProcessorCount)));static List<System.Threading.Tasks.Task> atlasTasks=new List<System.Threading.Tasks.Task>();static void WaitAtlases(){try{System.Threading.Tasks.Task.WaitAll(atlasTasks.ToArray());}catch(AggregateException ae){throw ae.InnerExceptions[0];}}
 /* Level 1 + filter None by default (BBPC_PNGFILTER=adaptive|sub to override; decode in runtime 3.9x faster than adaptive, files +7..12%). Previously level 1 + adaptive filter: same pixels as the default encoder (level 6), ~40% faster encode, files ~20% larger (measured on RLNk/YDVe: 47 MB -> 56 MB). */static SixLabors.ImageSharp.Formats.Png.PngEncoder PngOpts(){var o=new SixLabors.ImageSharp.Formats.Png.PngEncoder();o.CompressionLevel=(SixLabors.ImageSharp.Formats.Png.PngCompressionLevel)1;string pf=Environment.GetEnvironmentVariable("BBPC_PNGFILTER");o.FilterMethod=pf=="adaptive"?SixLabors.ImageSharp.Formats.Png.PngFilterMethod.Adaptive:pf=="sub"?SixLabors.ImageSharp.Formats.Png.PngFilterMethod.Sub:SixLabors.ImageSharp.Formats.Png.PngFilterMethod.None;return o;}
 static AssetsManager manager;static Dictionary<ClassIDType,TypeTree> trees;static string output;
 static HashSet<AssetStudio.Object> selected=new HashSet<AssetStudio.Object>();static Dictionary<AssetStudio.Object,JObject> fields=new Dictionary<AssetStudio.Object,JObject>();
 static Dictionary<Texture2D,string> atlases=new Dictionary<Texture2D,string>();
 static Dictionary<string,string> atlasHashes=new Dictionary<string,string>();
 static string Id(AssetStudio.Object o)=>o.assetsFile.fileName+":"+o.m_PathID;
 static string Hash(byte[] bytes,bool md5=false){using(HashAlgorithm h=md5?(HashAlgorithm)MD5.Create():SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
 static string Safe(string name)=>System.Text.RegularExpressions.Regex.Replace(name,"[^A-Za-z0-9_.-]","_");
 static AssetStudio.Object Resolve(AssetStudio.Object owner,JToken ptr)
 {
  int fi=(int)ptr["m_FileID"];long id=(long)ptr["m_PathID"];if(id==0)return null;
  var file=fi==0?owner.assetsFile:manager.assetsFileList.SingleOrDefault(f=>f.fileName==owner.assetsFile.m_Externals[fi-1].fileName);
  if(file==null||!file.ObjectsDic.TryGetValue(id,out var value))throw new InvalidDataException("External object unresolved: "+Id(owner)+" file="+fi+" object="+id);return value;
 }
 static JObject Data(AssetStudio.Object o)
 {
  if(fields.TryGetValue(o,out var data))return data;
  TypeTree tree=o.serializedType?.m_Type;if(tree?.m_Nodes==null||tree.m_Nodes.Count==0)tree=trees[o.type];
  data=JObject.FromObject(o.ToType(tree));if(o.reader.Position-o.reader.byteStart!=o.byteSize)throw new InvalidDataException("Schema did not consume object: "+Id(o));fields.Add(o,data);return data;
 }
 static GameObject ExportedRoot(string name)
 {
  // AssetBundle.LoadAsset resolves exported entries, not arbitrary equally named children.
  var matches=manager.assetsFileList.SelectMany(f=>f.Objects.OfType<AssetBundle>()).SelectMany(b=>b.m_Container)
   .Where(p=>string.Equals(Path.GetFileNameWithoutExtension(p.Key.Replace('\\','/')),name,StringComparison.OrdinalIgnoreCase))
   .Select(p=>p.Value.asset.TryGet(out AssetStudio.Object o)?o as GameObject:null).Where(g=>g!=null).Distinct().ToArray();
  /* Same-named exported prefabs in different asset folders: AssetBundle.LoadAsset(name) cannot tell them apart. Accepted only when their node trees are identical (ids/sprite refs ignored), so whichever one Unity returns is the same actor; any real difference is still rejected. */
   if(matches.Length>1&&matches.Select(g=>System.Text.RegularExpressions.Regex.Replace(Node(g).ToString(Formatting.None),"\"(id|sprite|source)\":\"[^\"]*\",?","")).Distinct().Count()==1)matches=new[]{matches[0]};
   /* ASSUMPTION (unverified against the Unity runtime): with different same-named prefabs the first entry in container (path-sorted) order is taken, as a name lookup in the bundle's asset map would. */
   if(matches.Length>1){Console.Error.WriteLine("Ambiguous exported prefab "+name+": using first container entry of "+matches.Length);matches=new[]{matches[0]};}
   if(matches.Length>1)throw new InvalidDataException("Ambiguous exported prefab identity: "+name+" -> "+string.Join(" | ",manager.assetsFileList.SelectMany(f=>f.Objects.OfType<AssetBundle>()).SelectMany(b=>b.m_Container).Where(p=>string.Equals(Path.GetFileNameWithoutExtension(p.Key.Replace('\\','/')),name,StringComparison.OrdinalIgnoreCase)).Select(p=>p.Key+"#"+(p.Value.asset.TryGet(out AssetStudio.Object ao)?ao.m_PathID.ToString()+":"+ao.type:"?"))));
  return matches.SingleOrDefault();
 }
 static void Visit(AssetStudio.Object o)
 {
  if(o==null||!selected.Add(o))return;
  if(o is GameObject go){foreach(var ptr in Data(go)["m_Component"]){curGo=go;Visit(Resolve(go,ptr["component"]??ptr));}return;}
  if(o is Transform transform){if(o.type==ClassIDType.RectTransform&&transform.m_GameObject.TryGet(out GameObject rgo)){var vu3=VU(rgo);if(vu3["rects"]==null)vu3["rects"]=new JObject();vu3["rects"][rgo.m_Name]=J(Data(o));}foreach(var ptr in transform.m_Children)if(ptr.TryGet(out Transform child)&&child.m_GameObject.TryGet(out GameObject cg))Visit(cg);return;}
  if(o is Animator animator){if(animator.m_Controller.TryGet(out RuntimeAnimatorController controller))Visit(controller);return;}
  if(o is AnimatorOverrideController aocv){if(aocv.m_Controller.TryGet(out RuntimeAnimatorController bcv))Visit(bcv);foreach(var ovv in aocv.m_Clips)if(ovv.m_OverrideClip.TryGet(out AnimationClip ocv))Visit(ocv);return;}
  if(o is AnimatorController ac){foreach(var ptr in ac.m_AnimationClips)if(ptr.TryGet(out AnimationClip clip))Visit(clip);Data(o);return;}
  if(o is AnimationClip animation){if(animation.m_Events.Length>0)throw new NotSupportedException("Animation callbacks require a verified adapter: "+animation.m_Name);foreach(var ptr in animation.m_ClipBindingConstant.pptrCurveMapping)if(ptr.TryGet(out Sprite sprite))Visit(sprite);return;}
  if(o is Sprite)return;
  if(o is MonoBehaviour uib&&uib.m_Script.TryGet(out MonoScript uis)&&(uis.m_ClassName=="RawImage"||uis.m_ClassName=="CanvasScaler"||uis.m_ClassName=="GraphicRaycaster")){Skip(uis.m_ClassName);if(uis.m_ClassName=="RawImage"){var vu=VU(curGo);vu["rawImage"]=J(Data(uib));try{var dd=Data(uib);var tx=Resolve(uib,dd["m_Texture"]);if(tx!=null)vu["renderTexture"]=J(Data(tx));}catch(Exception){}}return;}
   if(o.type==ClassIDType.Canvas||o.type==ClassIDType.CanvasRenderer||o.type==ClassIDType.CanvasGroup||o.type==ClassIDType.ParticleSystem||o.type==ClassIDType.ParticleSystemRenderer||o.type.ToString()=="VideoPlayer"){Skip(o.type.ToString());if(o.type==ClassIDType.Canvas)VU(curGo)["canvas"]=J(Data(o));if(o.type.ToString()=="VideoPlayer"){var vu2=VU(curGo);vu2["player"]=J(Data(o));string want=RootName(curGo)+"_video";foreach(var x in o.assetsFile.Objects)if(x is TextAsset ta&&ta.m_Name==want){Directory.CreateDirectory(Path.Combine(output,"videos"));string vf="videos/"+ta.m_Name+".mp4";File.WriteAllBytes(Path.Combine(output,vf),ta.m_Script);vu2["file"]=vf;vu2["bytes"]=ta.m_Script.Length;}}return;}
   if(o is MonoBehaviour behavior){BossExtra(behavior);return;}
  if(o.type==ClassIDType.SpriteRenderer){var sr=Data(o);if((int)sr["m_DrawMode"]<0||(int)sr["m_DrawMode"]>2||(int)sr["m_MaskInteraction"]!=0||(int)sr["m_SortingLayerID"]!=0||sr["m_Materials"].Count()!=1)throw new NotSupportedException("Sprite renderer draw/mask/layer/material adapter required: "+Id(o)+" draw="+sr["m_DrawMode"]+" mask="+sr["m_MaskInteraction"]+" layer="+sr["m_SortingLayerID"]+" materials="+sr["m_Materials"].Count());Visit(Resolve(o,sr["m_Sprite"]));foreach(var ptr in sr["m_Materials"])Visit(Resolve(o,ptr));return;}
  if(o is Material material)
  {
   if(material.m_Name!="Sprites-Default"||material.m_Shader.m_PathID!=10753){string sh="?";try{if(material.m_Shader.TryGet(out Shader shader))sh=shader.m_ParsedForm?.m_Name??shader.m_Name;}catch(Exception){}string pj="";try{pj=Newtonsoft.Json.JsonConvert.SerializeObject(material.m_SavedProperties);if(pj.Length>700)pj=pj.Substring(0,700);}catch(Exception){}Skip("Material:"+sh+":"+material.m_Name);return;}
   var props=JObject.FromObject(material.m_SavedProperties);
   foreach(var f in props["m_Floats"])if((float)f["Value"]!=0)throw new NotSupportedException("Nondefault sprite material float: "+f["Key"]);
   foreach(var c in props["m_Colors"])foreach(var channel in ((JObject)c["Value"]).Properties())if((float)channel.Value!=1)throw new NotSupportedException("Nonwhite sprite material color");
   foreach(var tex in props["m_TexEnvs"])if(!(bool)tex["Value"]["m_Texture"]["IsNull"])throw new NotSupportedException("Material texture override");return;
  }
  {GameObject cgo=curGo;string owner=cgo!=null?cgo.m_Name+" (components: "+string.Join(",",Data(cgo)["m_Component"].Select(p=>{var r=Resolve(cgo,p["component"]??p);if(r is MonoBehaviour mb&&mb.m_Script.TryGet(out MonoScript ms)){var dd=Data(mb);if(dd["m_Texture"]!=null){var tx=Resolve(mb,dd["m_Texture"]);return "RawImage texture="+(tx==null?"unresolved":tx.type+" "+((tx as NamedObject)?.m_Name??"")+" "+Id(tx));}}if(r is MonoBehaviour mb2&&mb2.m_Script.TryGet(out MonoScript ms2))return "MonoBehaviour<"+ms2.m_ClassName+">:"+Newtonsoft.Json.JsonConvert.SerializeObject(Data(mb2)).Substring(0,Math.Min(600,Newtonsoft.Json.JsonConvert.SerializeObject(Data(mb2)).Length));return r==null?"?":r.type.ToString();}))+")":"?";string extra="";try{extra+=" TREE="+DumpTree(curGo);}catch(Exception ex){extra+=" treeerr="+ex.Message;}try{var vids=o.assetsFile.Objects.Where(x=>x.type.ToString().Contains("Video")).Take(6).Select(x=>x.type+" "+Id(x)+" "+Newtonsoft.Json.JsonConvert.SerializeObject(Data(x)).Substring(0,Math.Min(500,Newtonsoft.Json.JsonConvert.SerializeObject(Data(x)).Length)));extra+=" VIDEO_OBJECTS=["+string.Join(" | ",vids)+"]";}catch(Exception ex){extra+=" videoscan="+ex.Message;}throw new NotSupportedException("Component requires a verified Windows adapter: "+o.type+" "+Id(o)+" on "+owner+extra);}
 }
 static JArray discardedCurves=new JArray();static GameObject curGo;static JObject videoUi=new JObject();static string RootName(GameObject g){Transform t=g.m_Transform;while(t!=null&&t.m_Father.TryGet(out Transform up))t=up;return t!=null&&t.m_GameObject.TryGet(out GameObject r)?r.m_Name:g.m_Name;}static JObject VU(GameObject g){string n=RootName(g);if(videoUi[n]==null)videoUi[n]=new JObject();return (JObject)videoUi[n];}static JToken J(object d){return JToken.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(d));}static Dictionary<string,int> skippedComps=new Dictionary<string,int>();static void Skip(string n){int c;skippedComps.TryGetValue(n,out c);skippedComps[n]=c+1;}
  static string DumpTree(GameObject go)
  {
   Transform tr=go.m_Transform;while(tr!=null&&tr.m_Father.TryGet(out Transform up))tr=up;
   if(tr==null||!tr.m_GameObject.TryGet(out GameObject root))return "noroot";
   var sb=new StringBuilder();
   DumpRec(sb,root,0);return sb.ToString();
  }
  static void DumpRec(StringBuilder sb,GameObject g,int d)
  {
   {var comps=Data(g)["m_Component"].Select(p=>{var r=Resolve(g,p["component"]??p);return r==null?"?":r is MonoBehaviour mb&&mb.m_Script.TryGet(out MonoScript ms)?ms.m_ClassName:r.type.ToString();});sb.Append(new string('.',d)+g.m_Name+"["+string.Join(",",comps)+"] ");Transform t=g.m_Transform;if(t!=null)foreach(var c in t.m_Children)if(c.TryGet(out Transform ct)&&ct.m_GameObject.TryGet(out GameObject cg))DumpRec(sb,cg,d+1);}
  }
  static JObject BossExtra(MonoBehaviour obj)
 {
  if(!obj.m_Script.TryGet(out MonoScript script)||script.m_ClassName!="BossExtraConfig"||script.m_Namespace!=""||!(script.m_AssemblyName=="Assembly-CSharp"||script.m_AssemblyName=="Assembly-CSharp.dll"))
   throw new NotSupportedException("MonoBehaviour requires a verified Windows adapter: "+Id(obj)+" "+(script==null?"unresolved script":script.m_Namespace+"."+script.m_ClassName));
  // 6.0.6 TypeDef1288: a data-only MonoBehaviour, one int at runtime +0x20.
  // Constructor 0x270E3C8 sets default10. Serialized samples contain14; never replace it with a guessed layer.
  byte[] raw=obj.GetRawData();using(var reader=new BinaryReader(new MemoryStream(raw)))
  {
   reader.BaseStream.Position=28;int count=reader.ReadInt32();if(count<0||count>raw.Length-32)throw new InvalidDataException("BossExtraConfig header");
   string name=Encoding.UTF8.GetString(reader.ReadBytes(count));reader.BaseStream.Position=(reader.BaseStream.Position+3)&~3L;
   int order=reader.ReadInt32();if(name!=obj.m_Name||reader.BaseStream.Position!=reader.BaseStream.Length||order<short.MinValue||order>short.MaxValue)throw new InvalidDataException("BossExtraConfig schema/endianness mismatch");
   return new JObject{["source"]=Id(obj),["script"]=Id(script),["orderInLayer"]=order,["enabled"]=raw[12]!=0};
  }
 }
 static JObject MatJson(Material m)
 {
  if(m==null||(m.m_Name=="Sprites-Default"&&m.m_Shader.m_PathID==10753))return null;
  string sh="?";try{if(m.m_Shader.TryGet(out Shader shader))sh=shader.m_ParsedForm?.m_Name??shader.m_Name;}catch(Exception){}
  var props=JObject.FromObject(m.m_SavedProperties);var fl=new JObject();var co=new JObject();
  foreach(var f in props["m_Floats"])fl[(string)f["Key"]]=(float)f["Value"];
  foreach(var c in props["m_Colors"]){var v=(JObject)c["Value"];co[(string)c["Key"]]=Vec(v,"rgba");}
  return new JObject{["shader"]=sh,["name"]=m.m_Name,["floats"]=fl,["colors"]=co};
 }
 static JArray Vec(JToken value,string keys="xyz")=>new JArray(keys.Select(k=>value[k.ToString()]??value[char.ToUpperInvariant(k).ToString()]));
 static uint Crc(string path){uint crc=0xffffffff;foreach(byte b in Encoding.UTF8.GetBytes(path)){crc^=b;for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}return crc^0xffffffff;}
 static Dictionary<uint,string> Paths(GameObject root)
 {
  var result=new Dictionary<uint,string>();Action<Transform,string> visit=null;
  visit=(t,path)=>{uint crc=Crc(path);if(result.TryGetValue(crc,out string old)&&old!=path)throw new InvalidDataException("Animation path hash collision");result[crc]=path;foreach(var ptr in t.m_Children)if(ptr.TryGet(out Transform child)&&child.m_GameObject.TryGet(out GameObject cg))visit(child,path==""?cg.m_Name:path+"/"+cg.m_Name);};visit(root.m_Transform,"");return result;
 }
 static JObject ExportSprite(Sprite s){swSpr.Start();try{return ExportSprite0(s);}finally{swSpr.Stop();}}
 static JObject ExportSprite0(Sprite s)
 {
  var rd=s.m_RD;
  // Verified unpacked SpriteRenderer family: preserve the atlas, native UV rectangle and triangle mesh.
  // Decode ASTC once per texture instead of once per animation frame. Packed/rotated cases retain the old path.
  if(rd.settingsRaw.packed==0&&(s.m_SpriteAtlas==null||s.m_SpriteAtlas.IsNull)&&rd.alphaTexture.IsNull&&rd.texture.TryGet(out Texture2D texture)&&
     Math.Abs(rd.uvTransform.X-s.m_PixelsToUnits)<.001f&&Math.Abs(rd.uvTransform.Z-s.m_PixelsToUnits)<.001f&&
     Math.Abs(rd.uvTransform.Y-(s.m_Rect.x+s.m_Rect.width*s.m_Pivot.X))<.05f&&Math.Abs(rd.uvTransform.W-(s.m_Rect.y+s.m_Rect.height*s.m_Pivot.Y))<.05f)
  {
   /* float noise like 807.0001 over an 807 px texture; Sprite.Create clips the rect to the texture anyway */if(s.m_Rect.x<-.01f||s.m_Rect.y<-.01f||s.m_Rect.x+s.m_Rect.width>texture.m_Width+.01f||s.m_Rect.y+s.m_Rect.height>texture.m_Height+.01f)throw new InvalidDataException("Native sprite atlas rectangle outside texture: "+s.m_Name+" rect="+s.m_Rect.x+","+s.m_Rect.y+","+s.m_Rect.width+","+s.m_Rect.height+" texture="+texture.m_Width+"x"+texture.m_Height);
   if(!atlases.TryGetValue(texture,out string file))
   {
    file="textures/"+Hash(Encoding.UTF8.GetBytes(Id(texture))).Substring(0,32)+".png";Directory.CreateDirectory(Path.Combine(output,"textures"));
    atlasSlots.Wait();bool started=false;try{swDec.Start();var atlasImg=texture.ConvertToImage(true);swDec.Stop();if(atlasImg==null)throw new InvalidDataException("Native atlas failed decoding");string fullPath=Path.Combine(output,file);/* PNG encode (85% of the time) is pure CPU on an in-memory image: encoded on up to 3 worker threads, bytes identical to the sequential encoder. */atlasTasks.Add(System.Threading.Tasks.Task.Run(()=>{try{byte[] pngBytes;var swE=System.Diagnostics.Stopwatch.StartNew();using(atlasImg)using(var ms=new MemoryStream()){atlasImg.Save(ms,PngOpts());pngBytes=ms.ToArray();}System.Threading.Interlocked.Add(ref encMs,swE.ElapsedMilliseconds);File.WriteAllBytes(fullPath,pngBytes);lock(atlasHashes)atlasHashes[file]=Hash(pngBytes);int ad=System.Threading.Interlocked.Increment(ref atlasDone);Prog(ad,Math.Max(ad,atlasTotal),(sprTotal>0&&sprDone>=sprTotal)?"atlases":"atlasenc");}finally{atlasSlots.Release();}}));started=true;}finally{if(!started){swDec.Stop();atlasSlots.Release();}}
    atlases.Add(texture,file);atlasTotal=atlases.Count;
   }
   var vertices=new JArray();var triangles=new JArray();var vd=rd.m_VertexData;
   if(vd==null||vd.m_Channels[0].format!=0||vd.m_Channels[0].dimension!=3||rd.m_SubMeshes.Length!=1||rd.m_SubMeshes[0].topology!=0||rd.m_Bindpose.Length!=0)throw new NotSupportedException("Native sprite geometry/skin requires adapter");
   var channel=vd.m_Channels[0];var stream=vd.m_Streams[channel.stream];
   for(int i=0;i<vd.m_VertexCount;i++){int offset=checked((int)(stream.offset+stream.stride*i+channel.offset));float x=BitConverter.ToSingle(vd.m_DataSize,offset),y=BitConverter.ToSingle(vd.m_DataSize,offset+4),z=BitConverter.ToSingle(vd.m_DataSize,offset+8);if(float.IsNaN(x)||float.IsNaN(y)||float.IsInfinity(x)||float.IsInfinity(y)||z!=0)throw new NotSupportedException("Nonplanar/nonfinite sprite mesh");vertices.Add(new JArray(x,y));}
   var sub=rd.m_SubMeshes[0];for(int i=0;i<sub.indexCount;i++){ushort index=BitConverter.ToUInt16(rd.m_IndexBuffer,checked((int)sub.firstByte+i*2));if(index>=vertices.Count)throw new InvalidDataException("Sprite triangle index outside vertices");triangles.Add(index);}
   return new JObject{["id"]=Id(s),["resource"]=file,["sha256"]="",/* filled after WaitAtlases */["pivot"]=new JArray(s.m_Pivot.X,s.m_Pivot.Y),["ppu"]=s.m_PixelsToUnits,["border"]=new JArray(s.m_Border.X,s.m_Border.Y,s.m_Border.Z,s.m_Border.W),["rect"]=new JArray(s.m_Rect.x,s.m_Rect.y,s.m_Rect.width,s.m_Rect.height),["vertices"]=vertices,["triangles"]=triangles};
  }
  using(var img=s.GetImage())
  {
   if(img==null)throw new InvalidDataException("Sprite decoder failed: "+Id(s));
   var offset=s.m_RD.textureRectOffset;
   if(s.m_SpriteAtlas!=null&&s.m_SpriteAtlas.TryGet(out SpriteAtlas atlas)&&atlas.m_RenderDataMap.TryGetValue(s.m_RenderDataKey,out SpriteAtlasData ad))offset=ad.textureRectOffset;
   int w=(int)Math.Ceiling(s.m_Rect.width),h=(int)Math.Ceiling(s.m_Rect.height),x=(int)Math.Floor(offset.X),top=h-img.Height-(int)Math.Floor(offset.Y);
   /* Diagnosed on TTTTKKKKright_3: textureRect 675.92x753.92 at y=.576 decodes to 677x755 over a 676x753 rect (fractional border), top=-2. The 2 clipped rows are the sub-pixel fringe, so the tolerance is 2 px on top only. */if(x<0||top< -2||x+img.Width>w+1||top+img.Height>h+1)throw new InvalidDataException("Sprite trim needs review: "+Id(s)+" name="+s.m_Name+" rect="+s.m_Rect.width+"x"+s.m_Rect.height+" img="+img.Width+"x"+img.Height+" off="+offset.X+","+offset.Y+" w="+w+" h="+h+" x="+x+" top="+top);
   string file="sprites/"+Hash(Encoding.UTF8.GetBytes(Id(s))).Substring(0,32)+".png";Directory.CreateDirectory(Path.Combine(output,"sprites"));
   using(var padded=new Image<Bgra32>(w,h)){for(int yy=0;yy<img.Height;yy++)for(int xx=0;xx<img.Width;xx++)if(xx+x>=0&&xx+x<w&&yy+top>=0&&yy+top<h)padded[xx+x,yy+top]=img[xx,yy];padded.SaveAsPng(Path.Combine(output,file));}
   return new JObject{["id"]=Id(s),["resource"]=file,["sha256"]=Hash(File.ReadAllBytes(Path.Combine(output,file))),["pivot"]=new JArray(s.m_Pivot.X,s.m_Pivot.Y),["ppu"]=s.m_PixelsToUnits,["border"]=new JArray(s.m_Border.X,s.m_Border.Y,s.m_Border.Z,s.m_Border.W)};
  }
 }
 static JObject ExportClip(AnimationClip c,Dictionary<uint,string> paths)
 {
  var raw=JObject.FromObject(new {muscle=c.m_MuscleClip,frames=c.m_MuscleClip.m_Clip.m_StreamedClip.ReadData(),bindings=c.m_ClipBindingConstant});
  var clip=raw["muscle"]["m_Clip"];int streamed=(int)clip["m_StreamedClip"]["curveCount"],dense=(int)clip["m_DenseClip"]["m_CurveCount"],cursor=0;
  var tracks=new JArray();var floats=new JArray();var constant=clip["m_ConstantClip"]["data"];
  foreach(var binding in raw["bindings"]["genericBindings"])
  {
   uint pathHash=(uint)binding["path"];bool unresolved=!paths.TryGetValue(pathHash,out string path);
   bool pointer=(int)binding["isPPtrCurve"]!=0;int type=(int)binding["typeID"];uint attribute=(uint)binding["attribute"];
   int dimensions=pointer?1:type==4?(attribute==2?4:3):1;
   string[] properties;
   if(pointer){if(type!=212)throw new NotSupportedException("Non-sprite pointer animation");properties=new[]{"m_Sprite"};}
   else if(type==4&&(attribute==1||attribute==2||attribute==3||attribute==4)){string stem=attribute==1?"m_LocalPosition":attribute==2?"m_LocalRotation":attribute==3?"m_LocalScale":"localEulerAnglesRaw";properties="xyzw".Take(dimensions).Select(k=>stem+"."+k).ToArray();}
   else if(type==212){var candidate=new[]{"m_Color.r","m_Color.g","m_Color.b","m_Color.a","m_Enabled","m_FlipX","m_FlipY","m_SortingOrder"}.SingleOrDefault(x=>Crc(x)==attribute);if(candidate==null)throw new NotSupportedException("Sprite float binding: "+attribute);properties=new[]{candidate};}
   else if(type==1&&attribute==Crc("m_IsActive"))properties=new[]{"m_IsActive"};
   else if(type==224){properties=new[]{"rect"};unresolved=true;/* RectTransform curve (Canvas UI, skipped by the converter): keeps its slot, discarded like a missing path. */}
   else throw new NotSupportedException("Animation binding: "+type+"/"+attribute);
    /* Unity's Animator silently ignores a binding whose transform path does not exist under the animated root; its curves still occupy their slots. */
    if(unresolved){discardedCurves.Add(new JObject{["clip"]=c.m_Name,["pathHash"]=pathHash,["type"]=type,["attribute"]=attribute,["curves"]=properties.Length});cursor+=properties.Length;continue;}
   foreach(var property in properties)
   {
    var keys=new JArray();
    if(cursor<streamed)
    {
     foreach(var frame in raw["frames"]){double time=(double)frame["time"];if(double.IsInfinity(time)||time>1e20)continue;foreach(var key in frame["keyList"].Where(k=>(int)k["index"]==cursor))
      {if(pointer){int index=(int)(float)key["value"];if(c.m_ClipBindingConstant.pptrCurveMapping[index].m_PathID==0&&c.m_ClipBindingConstant.pptrCurveMapping[index].m_FileID==0){keys.Add(new JObject{["time"]=Math.Max(0,time),["sprite"]=null});continue;}if(!c.m_ClipBindingConstant.pptrCurveMapping[index].TryGet(out Sprite sprite))throw new InvalidDataException("Clip sprite not found: clip="+c.m_Name+" index="+index+"/"+c.m_ClipBindingConstant.pptrCurveMapping.Length+" fileID="+c.m_ClipBindingConstant.pptrCurveMapping[index].m_FileID+" pathID="+c.m_ClipBindingConstant.pptrCurveMapping[index].m_PathID+" file="+c.assetsFile.fileName);keys.Add(new JObject{["time"]=Math.Max(0,time),["sprite"]=Id(sprite)});}else keys.Add(new JObject{["time"]=Math.Max(0,time),["value"]=key["value"],["inSlope"]=key["inSlope"]??0,["outSlope"]=key["outSlope"]??0});}}
    }
    else if(cursor<streamed+dense)
    {
     throw new NotSupportedException("Dense animation curve interpolation requires a verified adapter");
    }
    else{if(pointer)throw new NotSupportedException("Constant sprite pointer");keys.Add(new JObject{["time"]=0,["value"]=constant[cursor-streamed-dense],["inSlope"]=0,["outSlope"]=0});}
    if(keys.Count==0)throw new InvalidDataException("Empty animation track");
    if(!pointer)foreach(JObject key in keys)foreach(string slope in new[]{"inSlope","outSlope"}){float value=(float)key[slope];if(float.IsNaN(value))throw new InvalidDataException("NaN animation tangent");if(float.IsInfinity(value)){key[slope=="inSlope"?"infiniteIn":"infiniteOut"]=true;key[slope]=0;}}
    if(pointer)tracks.Add(new JObject{["path"]=path,["keys"]=keys});else floats.Add(new JObject{["path"]=path,["target"]=type==4?"Transform":type==1?"GameObject":"SpriteRenderer",["property"]=property,["keys"]=keys});cursor++;
   }
  }
  return new JObject{["id"]=Id(c),["name"]=c.m_Name,["rate"]=c.m_SampleRate,["duration"]=raw["muscle"]["m_StopTime"],["loop"]=raw["muscle"]["m_LoopTime"],["keys"]=new JArray(),["tracks"]=tracks,["floats"]=floats};
 }
 static JObject Node(GameObject go)
 {
  var data=Data(go);var t=Data(go.m_Transform);var node=new JObject{["id"]=Id(go),["name"]=go.m_Name,["position"]=Vec(t["m_LocalPosition"]),["rotation"]=Vec(t["m_LocalRotation"],"xyzw"),["scale"]=Vec(t["m_LocalScale"]),["active"]=(bool)data["m_IsActive"],["children"]=new JArray()};
  foreach(var ptr in go.m_Transform.m_Children)if(ptr.TryGet(out Transform child)&&child.m_GameObject.TryGet(out GameObject cg))((JArray)node["children"]).Add(Node(cg));
  foreach(var ptr in data["m_Component"])
  {
   var o=Resolve(go,ptr["component"]??ptr);
   if(o.type==ClassIDType.SpriteRenderer){var sr=Data(o);var sprite=Resolve(o,sr["m_Sprite"]);node["hasRenderer"]=true;node["renderer"]=new JObject{["sprite"]=sprite==null?"":Id(sprite),["color"]=Vec(sr["m_Color"],"rgba"),["flipX"]=sr["m_FlipX"],["flipY"]=sr["m_FlipY"],["drawMode"]=sr["m_DrawMode"],["tileMode"]=sr["m_SpriteTileMode"]??0,["size"]=sr["m_Size"]==null?new JArray(0,0):Vec(sr["m_Size"],"xy"),["enabled"]=(bool)sr["m_Enabled"],["sortingOrder"]=sr["m_SortingOrder"],["sortingLayer"]=sr["m_SortingLayerID"]};if(sr["m_Materials"]!=null&&sr["m_Materials"].Count()>0){var mj=MatJson(Resolve(o,sr["m_Materials"][0]) as Material);if(mj!=null)node["renderer"]["material"]=mj;}}
   if(o is Animator an&&an.m_Controller.TryGet(out RuntimeAnimatorController ac))
   {
    node["controller"]=Id(ac);var settings=Data(an);var keep=settings["m_KeepAnimatorControllerStateOnDisable"]??settings["m_KeepAnimatorStateOnDisable"];
    if(keep==null)throw new NotSupportedException("Animator disable-state schema unresolved");
    node["hasAnimatorSettings"]=true;node["animatorEnabled"]=(int)settings["m_Enabled"]!=0;node["keepAnimatorState"]=(bool)keep;
   }
   if(o is MonoBehaviour mb&&!(mb.m_Script.TryGet(out MonoScript uis2)&&(uis2.m_ClassName=="RawImage"||uis2.m_ClassName=="CanvasScaler"||uis2.m_ClassName=="GraphicRaycaster")))node["bossExtra"]=BossExtra(mb);
  }
  return node;
 }
 static void CameraConfig(JObject stage)
 {
  var candidates=manager.assetsFileList.SelectMany(f=>f.Objects.OfType<MonoBehaviour>()).Where(o=>o.m_Name=="New Configuration Obj").ToArray();
  if(candidates.Length==0)return;if(candidates.Length!=1&&candidates.Select(c=>Convert.ToBase64String(c.GetRawData())).Distinct().Count()!=1)throw new InvalidDataException("Ambiguous camera configuration: "+string.Join(" | ",candidates.Select(c=>Id(c)+" len="+c.GetRawData().Length+" md5="+BitConverter.ToString(System.Security.Cryptography.MD5.Create().ComputeHash(c.GetRawData())).Replace("-","").Substring(0,8))));var obj=candidates[0];
  if(!obj.m_Script.TryGet(out MonoScript script)||script.m_Namespace!="PlayRoom.Animators"||script.m_ClassName!="ConfigurationObj")throw new NotSupportedException("Camera configuration script unresolved");
  // Exact serialized field order from 6.0.6 ConfigurationObj; require full byte consumption.
  using(var reader=new BinaryReader(new MemoryStream(obj.GetRawData())))
  {
   reader.BaseStream.Position=28;int length=reader.ReadInt32();string name=Encoding.UTF8.GetString(reader.ReadBytes(length));reader.BaseStream.Position=(reader.BaseStream.Position+3)&~3L;if(name!=obj.m_Name)throw new InvalidDataException("Camera object header");
   int count=reader.ReadInt32();if(count<1||count>30)throw new InvalidDataException("Camera position count");var positions=new JArray();for(int i=0;i<count;i++){float x=reader.ReadSingle(),y=reader.ReadSingle();if(float.IsNaN(x)||float.IsNaN(y)||float.IsInfinity(x)||float.IsInfinity(y))throw new InvalidDataException("Camera position nonfinite");positions.Add(new JArray(x,y));}
   if(reader.ReadInt32()!=count)throw new InvalidDataException("Camera size count");var sizes=new JArray();for(int i=0;i<count;i++){float size=reader.ReadSingle();if(size<=0||float.IsInfinity(size)||float.IsNaN(size))throw new InvalidDataException("Camera size invalid");sizes.Add(size);}
   if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidDataException("Camera configuration trailing bytes");stage["cameraPositions"]=positions;stage["cameraSizes"]=sizes;stage["cameraConfigSource"]=Id(obj);
  }
 }
 static void Main(string[] args)
 {
  try
  {
   var job=JObject.Parse(File.ReadAllText(args[0]));output=Path.GetFullPath(args[1]);Directory.CreateDirectory(output);string bundle=(string)job["bundle"],expected=(string)job["item"]["stage"]["game_config"]["asset"]["md5"];
   if(Hash(File.ReadAllBytes(bundle),true)!=expected)throw new InvalidDataException("Asset transport MD5 mismatch");
   manager=new AssetsManager();manager.LoadFiles(bundle);Console.WriteLine("Files="+manager.assetsFileList.Count+" Objects="+manager.assetsFileList.Sum(f=>f.Objects.Count)+" 64bit="+Environment.Is64BitProcess);var template=new AssetsManager();template.LoadFiles(args[2]);trees=template.assetsFileList.SelectMany(f=>f.Objects).Where(o=>o.serializedType?.m_Type?.m_Nodes?.Count>0).GroupBy(o=>o.type).ToDictionary(g=>g.Key,g=>g.First().serializedType.m_Type);
   Mark("load");Prog(1,1,"load");var cfg=job["item"]["stage"]["game_config"];/* GameConfigure.OtherList: extra actor prefabs, exported like the other roles (OtherAnimator per entry). GroupList (int[]) has no consumer in 6.0.6 besides its getter: carried as data only. */var required=new[]{"bfs","bosses","gfs","bgs","others"}.SelectMany(key=>cfg[key]==null?Enumerable.Empty<string>():cfg[key].Values<string>()).Where(n=>n!="NoAnimation").Distinct().ToArray();var roots=new Dictionary<string,GameObject>();var prefabs=new JArray();
   foreach(var name in required)
   {
    var exported=ExportedRoot(name);
    if(exported!=null){roots.Add(name,exported);Visit(exported);}
    else{string resource=(string)job["fallbacks"]?[name];if(string.IsNullOrEmpty(resource)){if((bool?)job["optionalRoots"]==true)continue;throw new NotSupportedException("Original root unavailable: "+name);}prefabs.Add(new JObject{["name"]=name,["resource"]=resource});}
   }
   if((bool?)job["optionalRoots"]==true&&roots.Count==0&&prefabs.Count==0)throw new NotSupportedException("Original root unavailable: "+string.Join(",",required));var assets=new JArray();var clips=new JArray();var controllers=new JArray();
   foreach(var entry in roots)
   {
    var root=entry.Value;prefabs.Add(new JObject{["name"]=entry.Key,["source"]=Id(root),["root"]=Node(root)});
    foreach(var animator in selected.OfType<Animator>().Where(an=>an.m_GameObject.TryGet(out GameObject ag)&&IsDescendant(root.m_Transform,ag.m_Transform)))
    {
     /* An Animator with no controller assigned does nothing in Unity: nothing to export. */if(!animator.m_Controller.TryGet(out RuntimeAnimatorController unassigned))continue;
      AnimatorController controller=null;var ovMap=new Dictionary<string,AnimationClip>();{RuntimeAnimatorController rt0=null;animator.m_Controller.TryGet(out rt0);controller=rt0 as AnimatorController;var aoc0=rt0 as AnimatorOverrideController;if(aoc0!=null){RuntimeAnimatorController bco=null;aoc0.m_Controller.TryGet(out bco);controller=bco as AnimatorController;foreach(var ov0 in aoc0.m_Clips){AnimationClip oo=null,nn=null;if(ov0.m_OriginalClip.TryGet(out oo)&&ov0.m_OverrideClip.TryGet(out nn))ovMap[Id(oo)]=nn;}}}
     if(!animator.m_GameObject.TryGet(out GameObject ago)||!animator.m_Controller.TryGet(out RuntimeAnimatorController runtime)||controller==null)throw new NotSupportedException("Animator controller adapter: object="+Id(animator)+" go="+(animator.m_GameObject.TryGet(out GameObject dg)?dg.m_Name:"?")+" controller="+(animator.m_Controller.TryGet(out RuntimeAnimatorController dc)?dc.GetType().Name+":"+dc.m_Name:"null/unresolved"));
     var paths=Paths(ago);foreach(var ptr in controller.m_AnimationClips){if(!ptr.TryGet(out AnimationClip clip))continue;AnimationClip ec=ovMap.ContainsKey(Id(clip))?ovMap[Id(clip)]:clip;if(!clips.Any(c=>(string)c["id"]==Id(ec)))clips.Add(ExportClip(ec,paths));}
     string cid=Id(runtime);if(controllers.Any(c=>(string)c["id"]==cid))continue;
     var d=Data(controller);var names=d["m_TOS"].ToDictionary(x=>(uint)x["Key"],x=>(string)x["Value"]);var machines=d["m_Controller"]["m_StateMachineArray"];if(machines.Count()>1&&d["m_Controller"]["m_LayerArray"].Select(l=>(int)l["data"]["m_StateMachineIndex"]).Distinct().Count()!=machines.Count())throw new NotSupportedException("Multiple animator layers");/* Extra layers (own state machine, e.g. legs): exported as controllers "<id>#L<n>"; the runtime plays each layer in parallel. */for(int mi=0;mi<machines.Count();mi++){var states=new JArray();
     foreach(var wrapper in machines[mi]["data"]["m_StateConstantArray"]){var state=wrapper["data"];var bt=state["m_BlendTreeConstantArray"];if(!bt.Any()){if(state["m_TransitionConstantArray"].Any())throw new NotSupportedException("Empty state transitions require adapter");states.Add(new JObject{["name"]=names[(uint)state["m_NameID"]],["clip"]="",["speed"]=state["m_Speed"],["mirror"]=state["m_Mirror"],["transitions"]=new JArray()});continue;}if(bt.Count()!=1||bt[0]["data"]["m_NodeArray"].Count()!=1)throw new NotSupportedException("Animator blend tree");var clip0=Resolve(controller,d["m_AnimationClips"][(int)bt[0]["data"]["m_NodeArray"][0]["data"]["m_ClipID"]]);var clip=ovMap.ContainsKey(Id(clip0))?(AssetStudio.Object)ovMap[Id(clip0)]:clip0;var transitions=new JArray();foreach(var tw in state["m_TransitionConstantArray"]){var tr=tw["data"];/* Crossfade duration (0.25 s default) is accepted: sprite swaps cannot blend, the next state starts at the exit time; only conditions/offset/no-exit-time stay rejected. */if(tr["m_ConditionConstantArray"].Any()||!(bool)tr["m_HasExitTime"]||(float)tr["m_TransitionOffset"]!=0)throw new NotSupportedException("Animator conditional/blended transition requires adapter: controller="+controller.m_Name+" state="+names[(uint)state["m_NameID"]]+" conditions="+tr["m_ConditionConstantArray"].Count()+" exitTime="+tr["m_HasExitTime"]+" duration="+tr["m_TransitionDuration"]+" offset="+tr["m_TransitionOffset"]);transitions.Add(new JObject{["destination"]=tr["m_DestinationState"],["exitTime"]=tr["m_ExitTime"]});}states.Add(new JObject{["name"]=names[(uint)state["m_NameID"]],["clip"]=Id(clip),["speed"]=state["m_Speed"],["mirror"]=state["m_Mirror"],["transitions"]=transitions});}
     controllers.Add(new JObject{["id"]=cid+(mi==0?"":"#L"+mi),["name"]=controller.m_Name+(mi==0?"":"#L"+mi),["defaultState"]=machines[mi]["data"]["m_DefaultState"],["states"]=states});}
    }
   }
   Mark("visit_clips_ctrl");Prog(1,1,"visit");sprTotal=selected.OfType<Sprite>().Count();assets=new JArray(selected.OfType<Sprite>().OrderBy(s=>Id(s),StringComparer.Ordinal).Select(sp=>{var r=ExportSprite(sp);sprDone++;if((sprDone&15)==0||sprDone==sprTotal)Prog(sprDone,sprTotal,"sprites");return r;}));
   Prog(atlasDone,Math.Max(atlasDone,atlasTotal),"atlases");swPng.Start();WaitAtlases();foreach(JObject atlasAsset in assets)if(atlasHashes.TryGetValue((string)atlasAsset["resource"],out string atlasSha))atlasAsset["sha256"]=atlasSha;swPng.Stop();Mark("sprites");timing["sprites_atlasDecode"]=swDec.ElapsedMilliseconds;timing["sprites_atlasEncodeCpu"]=encMs;timing["sprites_atlasPngEncode"]=swPng.ElapsedMilliseconds;timing["sprites_atlasWrite"]=swIo.ElapsedMilliseconds;timing["sprites_total"]=swSpr.ElapsedMilliseconds;var meta=job["item"]["stage"];if((float?)job["cameraSize"]!=5)throw new NotSupportedException("Camera configuration adapter required");var stage=new JObject{["sid"]=meta["sid"],["aid"]=meta["aid"],["bundleMd5"]=expected,["assetFlag"]=meta["asset_flag"],["assetFlagKnown"]=true,["cameraSize"]=job["cameraSize"]};foreach(var key in new[]{"bfs","bosses","gfs","bgs"})stage[key]=cfg[key].DeepClone();stage["others"]=cfg["others"]==null?new JArray():cfg["others"].DeepClone();stage["groups"]=cfg["groups"]==null?new JArray():cfg["groups"].DeepClone();
   CameraConfig(stage);var result=new JObject{["version"]="6.0.6",["converterVersion"]=2,["stage"]=stage,["assets"]=assets,["clips"]=clips,["controllers"]=controllers,["prefabs"]=prefabs};{var vl=new JArray();foreach(var pr in videoUi.Properties()){var v=(JObject)pr.Value;if(v["file"]==null||v["canvas"]==null||v["rects"]==null||v["rects"]["Video"]==null)continue;var rv=v["rects"]["Video"];var rt=v["renderTexture"];vl.Add(new JObject{["prefab"]=pr.Name,["file"]=v["file"],["rtWidth"]=rt==null?1280:rt["m_Width"],["rtHeight"]=rt==null?720:rt["m_Height"],["size"]=new JArray(rv["m_SizeDelta"]["x"],rv["m_SizeDelta"]["y"]),["scale"]=new JArray(rv["m_LocalScale"]["x"],rv["m_LocalScale"]["y"]),["order"]=v["canvas"]["m_SortingOrder"],["looping"]=v["player"]["m_Looping"]});}if(vl.Count>0)result["videos"]=vl;}Mark("build_json");Prog(1,1,"json");File.WriteAllText(Path.Combine(output,"source.json"),result.ToString(Formatting.None));Mark("write_source");Prog(1,1,"done");timing["total"]=swAll.ElapsedMilliseconds;Console.WriteLine("TIMING "+timing.ToString(Formatting.None));File.WriteAllText(Path.Combine(output,"result.json"),new JObject{["success"]=true,["sprites"]=assets.Count,["textures"]=atlases.Count,["clips"]=clips.Count,["prefabs"]=prefabs.Count,["objects"]=selected.Count,["videoUi"]=videoUi,["skipped"]=string.Join(",",skippedComps.Select(k=>k.Key+"x"+k.Value)),["discardedCurves"]=discardedCurves,["timing"]=timing,["sourceSha256"]=Hash(File.ReadAllBytes(Path.Combine(output,"source.json")))}.ToString());
  }
  catch(Exception e){Directory.CreateDirectory(args[1]);File.WriteAllText(Path.Combine(args[1],"result.json"),new JObject{["success"]=false,["error"]=e.GetType().Name+": "+e.Message}.ToString());Console.Error.WriteLine(e.ToString());Environment.ExitCode=2;}
 }
 static bool IsDescendant(Transform root,Transform current){if(root==current)return true;return current.m_Father.TryGet(out Transform parent)&&IsDescendant(root,parent);}
}
