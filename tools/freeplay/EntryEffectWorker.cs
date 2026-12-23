using System;using System.IO;using System.Linq;using System.Text;using System.Collections.Generic;using System.Security.Cryptography;
using AssetStudio;using Newtonsoft.Json;using Newtonsoft.Json.Linq;using SixLabors.ImageSharp;using SixLabors.ImageSharp.PixelFormats;
// Entry Effect converter (android_entry_effect_* / android_*_effect_* bundles, CDN mtools/beatmusic/animation/<name>, md5 from shop/goods/entryeffect "animation").
// Separate exe on purpose: StagePackWorker.exe's hash is part of the stage pack cache key (files.json), so editing it would invalidate every converted song.
// Reads serialized objects only; never executes the bundle or its scripts. Output: ee.json + sprites/ textures/ audio/ + result.json.
// Args: job.json {bundle,md5} outDir schema.bundle(typetree template, same as StagePackWorker).
class EntryEffectWorker
{
 static AssetsManager manager;static Dictionary<ClassIDType,TypeTree> trees;static string output;
 static Dictionary<AssetStudio.Object,JObject> fields=new Dictionary<AssetStudio.Object,JObject>();
 static Dictionary<Texture2D,string> atlases=new Dictionary<Texture2D,string>();
 static Dictionary<string,JObject> spriteOut=new Dictionary<string,JObject>();
 static Dictionary<string,JObject> materialOut=new Dictionary<string,JObject>();
 static Dictionary<string,JObject> audioOut=new Dictionary<string,JObject>();
 static Dictionary<string,JObject> clipOut=new Dictionary<string,JObject>();
 static Dictionary<string,JObject> controllerOut=new Dictionary<string,JObject>();
 static JArray warnings=new JArray();
 static string Id(AssetStudio.Object o){return o.assetsFile.fileName+":"+o.m_PathID;}
 static void SubIds(JObject sys,string psId)
 {
  var sm=sys["SubModule"] as JObject;if(sm==null||sm["subEmitters"]==null)return;string pre=psId.Substring(0,psId.LastIndexOf(':')+1);
  foreach(JObject e in sm["subEmitters"]){var em=e["emitter"];if(em!=null&&(int)em["m_FileID"]==0&&(long)em["m_PathID"]!=0)e["emitterId"]=pre+(long)em["m_PathID"];}
 }
 static string Hash(byte[] bytes){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
 static string Md5(byte[] bytes){using(var h=MD5.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
 static void Warn(string w){warnings.Add(w);Console.Error.WriteLine("WARN "+w);}
 static AssetStudio.Object Resolve(AssetStudio.Object owner,JToken ptr)
 {
  if(ptr==null)return null;int fi=(int)ptr["m_FileID"];long id=(long)ptr["m_PathID"];if(id==0)return null;
  var file=fi==0?owner.assetsFile:manager.assetsFileList.SingleOrDefault(f=>f.fileName==owner.assetsFile.m_Externals[fi-1].fileName);
  AssetStudio.Object value;if(file==null||!file.ObjectsDic.TryGetValue(id,out value))throw new InvalidDataException("External object unresolved: "+Id(owner)+" file="+fi+" object="+id);return value;
 }
 static JObject Data(AssetStudio.Object o)
 {
  JObject data;if(fields.TryGetValue(o,out data))return data;
  TypeTree tree=o.serializedType!=null&&o.serializedType.m_Type!=null?o.serializedType.m_Type:null;if(tree==null||tree.m_Nodes==null||tree.m_Nodes.Count==0)tree=trees[o.type];
  try{data=JObject.FromObject(o.ToType(tree));}catch(Exception ex){throw new InvalidDataException("Typetree read failed for "+o.type+" "+Id(o)+": "+ex.GetType().Name,ex);}if(o.reader.Position-o.reader.byteStart!=o.byteSize)throw new InvalidDataException("Schema did not consume object: "+Id(o)+" "+o.type);fields.Add(o,data);return data;
 }
 static JArray Vec(JToken value,string keys){return new JArray(keys.Select(k=>value[k.ToString()]??value[char.ToUpperInvariant(k).ToString()]));}
 static uint Crc(string path){uint crc=0xffffffff;foreach(byte b in Encoding.UTF8.GetBytes(path)){crc^=b;for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}return crc^0xffffffff;}
 static string Safe(string name){return System.Text.RegularExpressions.Regex.Replace(name,"[^A-Za-z0-9_.-]","_");}

 static string ExportTexture(Texture2D texture)
 {
  string file;if(atlases.TryGetValue(texture,out file))return file;
  file="textures/"+Hash(Encoding.UTF8.GetBytes(Id(texture))).Substring(0,32)+".png";Directory.CreateDirectory(Path.Combine(output,"textures"));
  using(var png=texture.ConvertToStream(ImageFormat.Png,true)){if(png==null)throw new InvalidDataException("Texture decode failed: "+texture.m_Name);File.WriteAllBytes(Path.Combine(output,file),png.ToArray());}
  atlases.Add(texture,file);return file;
 }
 // Same native-rect path as StagePackWorker.ExportSprite (unpacked sprite over an atlas texture: keep atlas + UV rect + planar mesh).
 // UVModule mode 1 (Sprites): el typetree solo trae PPtr<Sprite>; mismo esquema que StageParticleWorker (tex, texRect origen abajo-izq, pivot, ppu) para RecoveredStageParticles.ApplySprites.
 static void SpriteInfo(AssetStudio.Object owner,JObject sys)
 {
  var uv=sys["UVModule"] as JObject;if(uv==null||uv["sprites"]==null||(int)uv["enabled"]==0||(int)uv["mode"]!=1)return;
  foreach(JObject e in uv["sprites"])
  {
   try
   {
    var sp=Resolve(owner,e["sprite"]) as Sprite;if(sp==null){Warn("UVModule sprite no resuelto");continue;}
    Texture2D tex=null;Texture tx;if(sp.m_RD.texture.TryGet(out tx))tex=tx as Texture2D;if(tex==null){Warn("UVModule sprite sin textura: "+sp.m_Name);continue;}
    var r=sp.m_RD.textureRect;e["tex"]=ExportTexture(tex);e["texRect"]=new JArray(r.x,r.y,r.width,r.height);e["pivot"]=new JArray(sp.m_Pivot.X,sp.m_Pivot.Y);e["ppu"]=sp.m_PixelsToUnits;e["name"]=sp.m_Name;
   }
   catch(Exception ex){Warn("UVModule sprite: "+ex.Message);}
  }
 }
 static string ExportSprite(Sprite s)
 {
  string id=Id(s);if(spriteOut.ContainsKey(id))return id;
  var rd=s.m_RD;Texture2D texture;
  if(rd.settingsRaw.packed==0&&(s.m_SpriteAtlas==null||s.m_SpriteAtlas.IsNull)&&rd.alphaTexture.IsNull&&rd.texture.TryGet(out texture))
  {
   string file=ExportTexture(texture);
   var vertices=new JArray();var triangles=new JArray();var vd=rd.m_VertexData;
   if(vd==null||vd.m_Channels[0].format!=0||vd.m_Channels[0].dimension!=3||rd.m_SubMeshes.Length!=1||rd.m_SubMeshes[0].topology!=0||rd.m_Bindpose.Length!=0)throw new NotSupportedException("Native sprite geometry/skin requires adapter: "+s.m_Name);
   var channel=vd.m_Channels[0];var stream=vd.m_Streams[channel.stream];
   for(int i=0;i<vd.m_VertexCount;i++){int offset=checked((int)(stream.offset+stream.stride*i+channel.offset));float x=BitConverter.ToSingle(vd.m_DataSize,offset),y=BitConverter.ToSingle(vd.m_DataSize,offset+4);vertices.Add(new JArray(x,y));}
   var sub=rd.m_SubMeshes[0];for(int i=0;i<sub.indexCount;i++){ushort index=BitConverter.ToUInt16(rd.m_IndexBuffer,checked((int)sub.firstByte+i*2));triangles.Add(index);}
   spriteOut[id]=new JObject{["id"]=id,["name"]=s.m_Name,["resource"]=file,["sha256"]=Hash(File.ReadAllBytes(Path.Combine(output,file))),["pivot"]=new JArray(s.m_Pivot.X,s.m_Pivot.Y),["ppu"]=s.m_PixelsToUnits,["border"]=new JArray(s.m_Border.X,s.m_Border.Y,s.m_Border.Z,s.m_Border.W),["rect"]=new JArray(s.m_Rect.x,s.m_Rect.y,s.m_Rect.width,s.m_Rect.height),["vertices"]=vertices,["triangles"]=triangles};
   return id;
  }
  using(var img=s.GetImage())
  {
   if(img==null)throw new InvalidDataException("Sprite decoder failed: "+id);
   string file="sprites/"+Hash(Encoding.UTF8.GetBytes(id)).Substring(0,32)+".png";Directory.CreateDirectory(Path.Combine(output,"sprites"));
   int w=(int)Math.Ceiling(s.m_Rect.width),h=(int)Math.Ceiling(s.m_Rect.height);var offset=s.m_RD.textureRectOffset;int x0=(int)Math.Floor(offset.X),top=h-img.Height-(int)Math.Floor(offset.Y);
   using(var padded=new Image<Bgra32>(w,h)){for(int yy=0;yy<img.Height;yy++)for(int xx=0;xx<img.Width;xx++)if(xx+x0>=0&&xx+x0<w&&yy+top>=0&&yy+top<h)padded[xx+x0,yy+top]=img[xx,yy];padded.SaveAsPng(Path.Combine(output,file));}
   spriteOut[id]=new JObject{["id"]=id,["name"]=s.m_Name,["resource"]=file,["sha256"]=Hash(File.ReadAllBytes(Path.Combine(output,file))),["pivot"]=new JArray(s.m_Pivot.X,s.m_Pivot.Y),["ppu"]=s.m_PixelsToUnits,["border"]=new JArray(s.m_Border.X,s.m_Border.Y,s.m_Border.Z,s.m_Border.W)};
   return id;
  }
 }
 static string LocalShaderName(SerializedFile f,long pid)
 {
  try{foreach(var oi in f.m_Objects)if(oi.m_PathID==pid){var r=f.reader;r.Position=oi.byteStart;var b=r.ReadBytes((int)oi.byteSize);var mm=System.Text.RegularExpressions.Regex.Match(Encoding.ASCII.GetString(b),"[A-Za-z][A-Za-z0-9_]{1,30}/[A-Za-z0-9_/ ]{2,40}");return mm.Success?mm.Value:null;}}catch(Exception e){Console.Error.WriteLine("LocalShaderName: "+e.Message);}
  return null;
 }
 static string ExportMaterial(AssetStudio.Object owner,JToken ptr)
 {
  var o=Resolve(owner,ptr);Material m=o as Material;if(m==null)return null;string id=Id(m);if(materialOut.ContainsKey(id))return id;
  string shader="?";Shader sh;if(m.m_Shader.TryGet(out sh))shader=sh.m_ParsedForm!=null&&!string.IsNullOrEmpty(sh.m_ParsedForm.m_Name)?sh.m_ParsedForm.m_Name:sh.m_Name;
  if(shader=="?"&&(int)m.m_Shader.m_FileID==0&&m.m_Shader.m_PathID!=0)shader=LocalShaderName(m.assetsFile,m.m_Shader.m_PathID)??"?"; // Shader del propio bundle (p.ej. Sprites/Color "corrupt"): AssetStudio no lo carga como objeto; el nombre (SerializedShader.m_Name, con '/') se lee de los bytes crudos
  var props=JObject.FromObject(m.m_SavedProperties);var colors=new JObject();var floats=new JObject();var texs=new JArray();
  foreach(var c in props["m_Colors"])colors[(string)c["Key"]]=new JArray(c["Value"]["r"]??c["Value"]["R"],c["Value"]["g"]??c["Value"]["G"],c["Value"]["b"]??c["Value"]["B"],c["Value"]["a"]??c["Value"]["A"]);
  foreach(var f in props["m_Floats"])floats[(string)f["Key"]]=f["Value"];
  foreach(var kv in m.m_SavedProperties.m_TexEnvs)
  {
   Texture2D tex=null;Texture tx;if(kv.Value.m_Texture.TryGet(out tx))tex=tx as Texture2D;if(tex==null)continue;
   texs.Add(new JObject{["prop"]=kv.Key,["file"]=ExportTexture(tex),["scale"]=new JArray(kv.Value.m_Scale.X,kv.Value.m_Scale.Y),["offset"]=new JArray(kv.Value.m_Offset.X,kv.Value.m_Offset.Y),["wrap"]=tex.m_TextureSettings.m_WrapMode});
  }
  materialOut[id]=new JObject{["id"]=id,["name"]=m.m_Name,["shader"]=shader,["colors"]=colors,["floats"]=floats,["textures"]=texs};
  return id;
 }
 static string ExportAudio(AssetStudio.Object owner,JToken ptr)
 {
  var o=Resolve(owner,ptr);AudioClip clip=o as AudioClip;if(clip==null)return null;string id=Id(clip);if(audioOut.ContainsKey(id))return id;
  string file="audio/"+Safe(clip.m_Name)+"_"+Hash(Encoding.UTF8.GetBytes(id)).Substring(0,8)+".wav";
  try
  {
   var conv=new AssetStudio.AudioClipConverter(clip);byte[] wav=conv.ConvertToWav();if(wav==null||wav.Length==0)throw new InvalidDataException("empty wav");
   Directory.CreateDirectory(Path.Combine(output,"audio"));File.WriteAllBytes(Path.Combine(output,file),wav);
   audioOut[id]=new JObject{["id"]=id,["name"]=clip.m_Name,["file"]=file,["sha256"]=Hash(wav),["channels"]=clip.m_Channels,["frequency"]=clip.m_Frequency,["length"]=clip.m_Length};
  }
  catch(Exception e){Warn("audio "+clip.m_Name+": "+e.GetType().Name+" "+e.Message);audioOut[id]=new JObject{["id"]=id,["name"]=clip.m_Name,["error"]=e.Message};}
  return id;
 }

 static readonly string[] SprProps={"m_Color.r","m_Color.g","m_Color.b","m_Color.a","m_Enabled","m_FlipX","m_FlipY","m_SortingOrder","m_Size.x","m_Size.y"};
 static readonly string[] MatNames={"_Color","_BloomingColor","_Scale","_Extrude","_TintColor","_MainTex_ST","_Cutoff","_EmissionColor","_OverlayColor",
  "_Fade","_Front","_Trail","_Density","_Accumulation","_Gather","_Flow","_Stir","_Center","_BaseOpacity","_CloudOpacity","_EdgeFeather","_OverlayID"}; // S29 (materiales de bruma/caras de android corrosion)
 static string MatBinding(uint attribute,out string comp)
 {
  comp=null;foreach(var p in MatNames){if((Crc(p)&0x0FFFFFFFu)==(attribute&0x0FFFFFFFu)){uint nib=attribute>>28;comp="Material";return nib>=4&&nib<=7?p+"."+"rgba"[(int)nib-4]:p;}}return null;
 }
 static string BindingName(int type,uint attribute,int customType,out string comp)
 {
  comp=null;
  if(type==1){comp="GameObject";return attribute==Crc("m_IsActive")?"m_IsActive":null;}
  if(type==4){comp="Transform";switch(attribute){case 1:return "m_LocalPosition";case 2:return "m_LocalRotation";case 3:return "m_LocalScale";case 4:return "localEulerAnglesRaw";}return null;}
  if(type==212)
  {
   foreach(var p in SprProps)if(Crc(p)==attribute){comp="SpriteRenderer";return p;}
   /* Unity material-property binding: low 28 bits = crc32(property) low 28 bits; top nibble 4..7 = color r,g,b,a (floats: 0). Verified on the sonic/ultraman entry_right clips (_Color/_BloomingColor). */
   return MatBinding(attribute,out comp);
  }
  if(type==23||type==199)return MatBinding(attribute,out comp); // MeshRenderer / ParticleSystemRenderer: mismas propiedades de material (los float llevan 8 en el nibble alto)
  if(type==114){foreach(var f in new[]{"containerPosition","containerEulerAngles","containerScale"})foreach(var ax in "xyz"){string n=f+"."+ax;if(Crc(n)==attribute){comp="RoleEntryAnimExtra";return n;}}if(Crc("targetSpriteMaskInteraction")==attribute){comp="RoleEntryAnimExtra";return "targetSpriteMaskInteraction";}return null;} // RoleEntryAnimExtra (dump.cs:1996) floats: crc32 verificado en victim_bf de universe/sonic S28
  if(type==82){foreach(var p in new[]{"m_Enabled","m_Volume","m_Pitch","Mute"})if(Crc(p)==attribute){comp="AudioSource";return p;}return null;}
  if(type==331){foreach(var p in new[]{"m_Enabled","m_AlphaCutoff","m_MaskAlphaCutoff"})if(Crc(p)==attribute){comp="SpriteMask";return p;}return null;}
  if(type==225){foreach(var p in new[]{"m_Alpha","m_Interactable","m_BlocksRaycasts"})if(Crc(p)==attribute){comp="CanvasGroup";return p;}return null;}
  return null;
 }
 static Dictionary<uint,string> Paths(GameObject root)
 {
  var result=new Dictionary<uint,string>();Action<Transform,string> visit=null;
  visit=(t,path)=>{result[Crc(path)]=path;foreach(var ptr in t.m_Children)if(ptr.TryGet(out Transform child)&&child.m_GameObject.TryGet(out GameObject cg))visit(child,path==""?cg.m_Name:path+"/"+cg.m_Name);};visit(root.m_Transform,"");return result;
 }
 static string ExportClip(AnimationClip c,Dictionary<uint,string> paths)
 {
  string cid=Id(c);if(clipOut.ContainsKey(cid))return cid;
  var raw=JObject.FromObject(new {muscle=c.m_MuscleClip,frames=c.m_MuscleClip.m_Clip.m_StreamedClip.ReadData(),bindings=c.m_ClipBindingConstant});
  var clip=raw["muscle"]["m_Clip"];long rawCount=(long)clip["m_StreamedClip"]["curveCount"];int streamed=(int)((rawCount&0xFFFF)+(rawCount>>16))/* 2022.3: ushort curveCount + ushort discreteCurveCount; AssetStudio los lee como un uint y las curvas constantes se perdian */,dense=(int)clip["m_DenseClip"]["m_CurveCount"],cursor=0;
  var curves=new JArray();var sprites=new JArray();var matSwaps=new JArray();var constant=clip["m_ConstantClip"]["data"];
  foreach(var binding in raw["bindings"]["genericBindings"])
  {
   uint pathHash=(uint)binding["path"];string path;bool resolved=paths.TryGetValue(pathHash,out path);
   bool pointer=(int)binding["isPPtrCurve"]!=0;int type=(int)binding["typeID"];uint attribute=(uint)binding["attribute"];int custom=(int)binding["customType"];
   string comp=null,name=null;int dims=1;
   if(pointer)
   {
    if(type==212&&custom==21){comp="SpriteRenderer";name="m_Material";} /* customType 21 = pptr de Material (verificado: pathID apunta a un Material del bundle, no a un Sprite) */
    else if(type==212||type==331){comp=type==212?"SpriteRenderer":"SpriteMask";name="m_Sprite";}
    else Warn("clip "+c.m_Name+": pptr binding type "+type+" skipped");
   }
   else
   {
    name=BindingName(type,attribute,custom,out comp);
    if(name==null)Warn("clip "+c.m_Name+": binding type="+type+" attr="+attribute+" custom="+custom+" unresolved");
    else if(name=="m_LocalPosition"||name=="m_LocalScale"||name=="localEulerAnglesRaw")dims=3;else if(name=="m_LocalRotation")dims=4;
   }
   int slots=pointer?1:dims;
   if(name==null||!resolved){if(name!=null&&!resolved)warnings.Add("clip "+c.m_Name+": path hash "+pathHash+" not under prefab root (ignored like Unity)");cursor+=slots;continue;}
   for(int d=0;d<slots;d++)
   {
    string prop=name;if(dims>1)prop=name+"."+"xyzw"[d];
    var keys=new JArray();
    if(cursor<streamed)
    {
     foreach(var frame in raw["frames"]){double time=(double)frame["time"];if(double.IsInfinity(time)||time>1e20)continue;foreach(var key in frame["keyList"].Where(k=>(int)k["index"]==cursor))
      {
       if(pointer&&name=="m_Material"){int mi=(int)(float)key["value"];var mp=c.m_ClipBindingConstant.pptrCurveMapping[mi];string mid=(mp.m_PathID==0&&mp.m_FileID==0)?null:ExportMaterial(c,new JObject{["m_FileID"]=mp.m_FileID,["m_PathID"]=mp.m_PathID});keys.Add(new JObject{["t"]=Math.Max(0,time),["material"]=mid});}
       else if(pointer){int index=(int)(float)key["value"];var ptr=c.m_ClipBindingConstant.pptrCurveMapping[index];Sprite sp;if(ptr.m_PathID==0&&ptr.m_FileID==0)keys.Add(new JObject{["t"]=Math.Max(0,time),["sprite"]=null});else if(ptr.TryGet(out sp))keys.Add(new JObject{["t"]=Math.Max(0,time),["sprite"]=ExportSprite(sp)});else{Warn("clip "+c.m_Name+": sprite pptr index "+index+" unresolved (fileID "+ptr.m_FileID+" pathID "+ptr.m_PathID+"), exported as null");keys.Add(new JObject{["t"]=Math.Max(0,time),["sprite"]=null});}}
       else{var k2=new JObject{["t"]=Math.Max(0,time),["v"]=key["value"],["i"]=key["inSlope"]??0,["o"]=key["outSlope"]??0};if(name=="targetSpriteMaskInteraction"){float mv=(float)k2["v"];k2["v"]=mv!=0f&&Math.Abs(mv)<1e-30f?BitConverter.ToInt32(BitConverter.GetBytes(mv),0):(int)Math.Round(mv);k2["i"]=0;k2["o"]=0;}/* enum: curva entera (isIntCurve, bits del int) en los clips nuevos, float en los viejos */keys.Add(k2);}
      }}
    }
    else if(cursor<streamed+dense)throw new NotSupportedException("Dense animation curve requires adapter: "+c.m_Name);
    else{if(pointer)throw new NotSupportedException("Constant sprite pointer: "+c.m_Name);keys.Add(new JObject{["t"]=0,["v"]=constant[cursor-streamed-dense],["i"]=0,["o"]=0});}
    if(!pointer)foreach(JObject key in keys)foreach(string slope in new[]{"i","o"}){float value=(float)key[slope];if(float.IsNaN(value))key[slope]=0;else if(float.IsInfinity(value)){key[slope=="i"?"infIn":"infOut"]=true;key[slope]=0;}}
    var entry=new JObject{["path"]=path,["comp"]=comp,["prop"]=prop,["keys"]=keys};
    if(name=="m_Material")matSwaps.Add(entry);else if(pointer)sprites.Add(entry);else curves.Add(entry);cursor++;
   }
  }
  clipOut[cid]=new JObject{["id"]=cid,["name"]=c.m_Name,["rate"]=c.m_SampleRate,["duration"]=raw["muscle"]["m_StopTime"],["loop"]=raw["muscle"]["m_LoopTime"],["curves"]=curves,["sprites"]=sprites,["matSwaps"]=matSwaps};
  return cid;
 }
 static JArray Transitions(JToken list,Dictionary<uint,string> names)
 {
  var transitions=new JArray();if(list==null)return transitions;
  foreach(var tw in list)
  {
   var tr=tw["data"];var conds=new JArray();foreach(var cw in tr["m_ConditionConstantArray"]){var cd=cw["data"];uint ev=(uint)cd["m_EventID"];conds.Add(new JObject{["mode"]=cd["m_ConditionMode"],["param"]=names.ContainsKey(ev)?names[ev]:ev.ToString(),["threshold"]=cd["m_EventThreshold"]});}
   transitions.Add(new JObject{["destination"]=tr["m_DestinationState"],["hasExitTime"]=tr["m_HasExitTime"],["exitTime"]=tr["m_ExitTime"],["duration"]=tr["m_TransitionDuration"],["offset"]=tr["m_TransitionOffset"],["conditions"]=conds});
  }
  return transitions;
 }
 // Controller: states, parameters, transitions with conditions (raw Unity numbers; runtime interprets). Clips resolved against 'paths' of the object that owns the Animator.
 static string ExportController(AnimatorController controller,Dictionary<uint,string> paths)
 {
  string id=Id(controller);if(controllerOut.ContainsKey(id))return id;
  var d=Data(controller);var names=d["m_TOS"].ToDictionary(x=>(uint)x["Key"],x=>(string)x["Value"]);var machines=d["m_Controller"]["m_StateMachineArray"];
  var ps=new JArray();var values=d["m_Controller"]["m_Values"];
  if(values!=null&&values["data"]!=null&&values["data"]["m_ValueArray"]!=null)foreach(var v in values["data"]["m_ValueArray"]){uint nid=(uint)v["m_ID"];ps.Add(new JObject{["name"]=names.ContainsKey(nid)?names[nid]:nid.ToString(),["id"]=nid,["type"]=v["m_TypeID"]??v["m_Type"]});}
  var states=new JArray();
  if(machines.Count()<1)throw new NotSupportedException("Animator without state machine: "+controller.m_Name);
  if(machines.Count()>1)Warn("controller "+controller.m_Name+": "+machines.Count()+" layers, only the first exported");
  foreach(var wrapper in machines[0]["data"]["m_StateConstantArray"])
  {
   var state=wrapper["data"];string clipId="";var bt=state["m_BlendTreeConstantArray"];
   if(bt.Any())
   {
    if(bt.Count()!=1||bt[0]["data"]["m_NodeArray"].Count()!=1)throw new NotSupportedException("Animator blend tree: "+controller.m_Name);
    var clip=Resolve(controller,d["m_AnimationClips"][(int)bt[0]["data"]["m_NodeArray"][0]["data"]["m_ClipID"]]) as AnimationClip;if(clip!=null)clipId=ExportClip(clip,paths);
   }
   var transitions=Transitions(state["m_TransitionConstantArray"],names);
   states.Add(new JObject{["name"]=names.ContainsKey((uint)state["m_NameID"])?names[(uint)state["m_NameID"]]:"?",["clip"]=clipId,["speed"]=state["m_Speed"],["transitions"]=transitions});
  }
  controllerOut[id]=new JObject{["id"]=id,["name"]=controller.m_Name,["defaultState"]=machines[0]["data"]["m_DefaultState"],["parameters"]=ps,["states"]=states,["anyState"]=Transitions(machines[0]["data"]["m_AnyStateTransitionConstantArray"],names)};
  return id;
 }
 // Malla propia (godentry g1/g2): vertices, normales, UV0, colores y un indice por submalla.
 static JObject MeshData(Mesh m)
 {
  int n=m.m_VertexCount;var subs=new JArray();int at=0;foreach(var sub in m.m_SubMeshes){int c=(int)sub.indexCount;subs.Add(new JArray(m.m_Indices.Skip(at).Take(c).Select(x=>(int)x)));at+=c;}
  var r=new JObject{["id"]=Id(m),["name"]=m.m_Name,["count"]=n,["vertices"]=new JArray(m.m_Vertices),["submeshes"]=subs};
  if(m.m_Normals!=null&&m.m_Normals.Length>0)r["normals"]=new JArray(m.m_Normals);if(m.m_UV0!=null&&m.m_UV0.Length>0)r["uv"]=new JArray(m.m_UV0);if(m.m_Colors!=null&&m.m_Colors.Length>0)r["colors"]=new JArray(m.m_Colors);
  return r;
 }
 static JToken PtrId(AssetStudio.Object owner,JToken ptr){var o=Resolve(owner,ptr);return o==null?null:(JToken)Id(o);}
 static JObject Node(GameObject go,Dictionary<string,string> animatorRoots)
 {
  var data=Data(go);var t=Data(go.m_Transform);
  var node=new JObject{["id"]=Id(go),["name"]=go.m_Name,["active"]=(bool)data["m_IsActive"],["layer"]=data["m_Layer"],["position"]=Vec(t["m_LocalPosition"],"xyz"),["rotation"]=Vec(t["m_LocalRotation"],"xyzw"),["scale"]=Vec(t["m_LocalScale"],"xyz"),["children"]=new JArray()};
  if(go.m_Transform.type==ClassIDType.RectTransform){node["rect"]=JToken.FromObject(t);Warn("RectTransform on "+go.m_Name+" (UI effect: exported raw, runtime support pending)");}
  foreach(var ptr in go.m_Transform.m_Children)if(ptr.TryGet(out Transform child)&&child.m_GameObject.TryGet(out GameObject cg))((JArray)node["children"]).Add(Node(cg,animatorRoots));
  foreach(var cp in data["m_Component"])
  {
   var o=Resolve(go,cp["component"]??cp);if(o==null)continue;
   switch(o.type)
   {
    case ClassIDType.SpriteRenderer:
    {
     var sr=Data(o);var sp=Resolve(o,sr["m_Sprite"]) as Sprite;
     node["spriteRenderer"]=new JObject{["sprite"]=sp==null?null:ExportSprite(sp),["color"]=Vec(sr["m_Color"],"rgba"),["flipX"]=sr["m_FlipX"],["flipY"]=sr["m_FlipY"],["drawMode"]=sr["m_DrawMode"],["size"]=sr["m_Size"]==null?null:Vec(sr["m_Size"],"xy"),["enabled"]=sr["m_Enabled"],["sortingOrder"]=sr["m_SortingOrder"],["sortingLayer"]=sr["m_SortingLayerID"],["maskInteraction"]=sr["m_MaskInteraction"],["material"]=sr["m_Materials"].Count()>0?ExportMaterial(o,sr["m_Materials"][0]):null};
     break;
    }
    case ClassIDType.SpriteMask:
    {
     var sm=Data(o);var sp=Resolve(o,sm["m_Sprite"]) as Sprite;
     node["spriteMask"]=new JObject{["sprite"]=sp==null?null:ExportSprite(sp),["enabled"]=sm["m_Enabled"],["alphaCutoff"]=sm["m_MaskAlphaCutoff"]??sm["m_AlphaCutoff"],["isCustomRange"]=sm["m_IsCustomRangeActive"],["frontSortingOrder"]=sm["m_FrontSortingOrder"],["backSortingOrder"]=sm["m_BackSortingOrder"],["frontLayer"]=sm["m_FrontSortingLayerID"],["backLayer"]=sm["m_BackSortingLayerID"],["sortingOrder"]=sm["m_SortingOrder"],["spriteSortPoint"]=sm["m_SpriteSortPoint"]};
     break;
    }
    case ClassIDType.AudioSource:
    {
     var au=Data(o);node["audioSource"]=new JObject{["clip"]=ExportAudio(o,au["m_audioClip"]),["enabled"]=au["m_Enabled"],["playOnAwake"]=au["m_PlayOnAwake"],["volume"]=au["m_Volume"],["pitch"]=au["m_Pitch"],["loop"]=au["Loop"],["mute"]=au["Mute"]};
     break;
    }
    case ClassIDType.ParticleSystem:
    {
     try{var psd=Data(o);node["psId"]=Id(o);SubIds(psd,Id(o));SpriteInfo(o,psd);node["particleSystem"]=psd;}catch(InvalidDataException){node["particlePending"]=o.m_PathID;Warn("ParticleSystem "+Id(o)+" typetree mismatch: fill with ee_fill_particles.py");}break;
    }
    case ClassIDType.ParticleSystemRenderer:
    {
     JObject pr;try{pr=Data(o);}catch(InvalidDataException){node["particleRendererPending"]=o.m_PathID;break;}node["particleRenderer"]=pr;node["particleMaterial"]=pr["m_Materials"].Count()>0?ExportMaterial(o,pr["m_Materials"][0]):null;node["particleSorting"]=new JObject{["order"]=pr["m_SortingOrder"],["layer"]=pr["m_SortingLayerID"]};
     break;
    }
    case ClassIDType.Animator:
    {
     var an=o as Animator;AnimatorController ac;if(an!=null&&an.m_Controller.TryGet(out RuntimeAnimatorController rac)&&(ac=rac as AnimatorController)!=null){node["animator"]=Id(ac);animatorRoots[Id(go)]=Id(ac);node["animatorEnabled"]=(int)Data(o)["m_Enabled"]!=0;}
     break;
    }
    case ClassIDType.SortingGroup:
    {
     var sg=Data(o);node["sortingGroup"]=new JObject{["order"]=sg["m_SortingOrder"],["layer"]=sg["m_SortingLayerID"],["enabled"]=sg["m_Enabled"]};
     break;
    }
    case ClassIDType.MeshFilter:
    {
     var mp=Data(o)["m_Mesh"];bool ext=(int)mp["m_FileID"]!=0;long mid=(long)mp["m_PathID"]; // 10210 = Quad de "unity default resources"; las propias van en meshData
     if(ext&&mid==10210)node["mesh"]="Quad";else{Mesh me=null;try{me=Resolve(o,mp) as Mesh;}catch(InvalidDataException){}if(me!=null&&me.m_Vertices!=null&&me.m_VertexCount>0&&me.m_Indices.Count>0)node["meshData"]=MeshData(me);else Warn("MeshFilter on "+go.m_Name+": malla file="+mp["m_FileID"]+" id="+mid+" no soportada");}
     break;
    }
    case ClassIDType.MeshRenderer:
    {
     var mr=Data(o);node["meshRenderer"]=new JObject{["material"]=mr["m_Materials"].Count()>0?ExportMaterial(o,mr["m_Materials"][0]):null,["enabled"]=mr["m_Enabled"],["sortingOrder"]=mr["m_SortingOrder"]};
     break;
    }
    case ClassIDType.Transform:case ClassIDType.RectTransform:break;
    default:
    {
     if(o is MonoBehaviour){MonoScript gs;if(((MonoBehaviour)o).m_Script.TryGet(out gs)&&gs.m_ClassName=="GroupedAudio"){node["mixerGroupType"]=Data(o)["mixerGroupType"];break;}} /* NMNH.Audio.GroupedAudio.Awake (0x2C6DB5C): AudioSource.outputAudioMixerGroup = AudioManager.MixerGroup[mixerGroupType] */
     string cn=o.type.ToString();if(o is MonoBehaviour){MonoScript ms;cn=((MonoBehaviour)o).m_Script.TryGet(out ms)?"MonoBehaviour<"+ms.m_ClassName+">":"MonoBehaviour";}
     if(node["otherComponents"]==null)node["otherComponents"]=new JArray();((JArray)node["otherComponents"]).Add(cn);Warn("component not exported on "+go.m_Name+": "+cn);
     break;
    }
   }
  }
  return node;
 }
 static GameObject RootOf(GameObject g){Transform t=g.m_Transform;Transform up;while(t!=null&&t.m_Father.TryGet(out up))t=up;GameObject r;return t!=null&&t.m_GameObject.TryGet(out r)?r:g;}
 // Exports the animator controllers of 'root' (relative paths of the GameObject that owns each Animator).
 static void ExportControllers(GameObject root)
 {
  Action<GameObject> visit=null;
  visit=g=>{
   foreach(var cp in Data(g)["m_Component"]){var o=Resolve(g,cp["component"]??cp);Animator an=o as Animator;AnimatorController ac;if(an!=null&&an.m_Controller.TryGet(out RuntimeAnimatorController rac)&&(ac=rac as AnimatorController)!=null)ExportController(ac,Paths(g));}
   foreach(var ptr in g.m_Transform.m_Children)if(ptr.TryGet(out Transform child)&&child.m_GameObject.TryGet(out GameObject cg))visit(cg);
  };visit(root);
 }

 // Modo pkbar (PKSliderResourceManager.LoadEffectConfigAsync: RemoteBundleRequest + GetItem<SliderUIInfoConfig>("slider_config")). Salida: config.json (SliderUIInfo/TitleUIInfo con sprites -> PNG) + result.json. Porta tools/freeplay/pk_bar_convert.py.
 static JToken PkConv(AssetStudio.Object owner,JToken v)
 {
  var o=v as JObject;if(o==null){var arr=v as JArray;if(arr==null)return v;var na=new JArray();foreach(var x in arr)na.Add(PkConv(owner,x));return na;}
  if(o.Count==2&&o["m_FileID"]!=null&&o["m_PathID"]!=null)
  {
   if((long)o["m_PathID"]==0)return JValue.CreateNull();
   var s=Resolve(owner,o) as Sprite;if(s==null)return JValue.CreateNull();
   string file=Safe(s.m_Name)+".png";
   using(var img=s.GetImage()){if(img==null)throw new InvalidDataException("Sprite decoder failed: "+s.m_Name);img.SaveAsPng(Path.Combine(output,file));}
   return new JObject{["file"]=file,["name"]=s.m_Name,["ppu"]=s.m_PixelsToUnits,["pivot"]=new JArray(s.m_Pivot.X,s.m_Pivot.Y),["border"]=new JArray(s.m_Border.X,s.m_Border.Y,s.m_Border.Z,s.m_Border.W)};
  }
  var r=new JObject();foreach(var kv in o)r[kv.Key]=PkConv(owner,kv.Value);return r;
 }
 static void PkBar(string md5)
 {
  var mb=manager.assetsFileList.SelectMany(f=>f.Objects.OfType<MonoBehaviour>()).Where(m=>m.m_Name=="slider_config").ToArray();
  if(mb.Length!=1)throw new InvalidDataException("slider_config count="+mb.Length);
  var d=Data(mb[0]);
  var cfg=new JObject{["sliderUIInfo"]=PkConv(mb[0],d["<SliderUIInfo>k__BackingField"]),["titleUIInfo"]=PkConv(mb[0],d["<TitleUIInfo>k__BackingField"]),["bundleMd5"]=md5};
  File.WriteAllText(Path.Combine(output,"config.json"),cfg.ToString(Formatting.None));
  // SliderUIInfoConfig.PkConfig (+0x28): PkDisplayConfig {displayAnimator, displayTs} = la caja/moneda del PK. null en las 5 barras S28. Su fallo no invalida la barra.
  string display="none";string root=output;
  try{var ptr=d["<PkConfig>k__BackingField"];var pc=ptr==null?null:Resolve(mb[0],ptr) as MonoBehaviour;if(pc!=null){var pd=Data(pc);output=Path.Combine(root,"display");PkDisplay(pc,PkField(pd,"displayAnimator"),(long)PkField(pd,"displayTs"),md5);display="ok";}}
  catch(Exception e){display=e.GetType().Name+": "+e.Message;Console.Error.WriteLine("WARN PkConfig "+e);}
  output=root;
  File.WriteAllText(Path.Combine(output,"result.json"),new JObject{["success"]=true,["kind"]="pk_bar",["pkDisplay"]=display}.ToString());
 }
 static JToken PkField(JObject d,string name){foreach(var kv in d)if(kv.Key==name||kv.Key.Equals("<"+name+">k__BackingField",StringComparison.OrdinalIgnoreCase))return kv.Value;throw new InvalidDataException("PkDisplayConfig."+name+" missing");}
 // PkDisplayConfig -> mismo formato que un Entry Effect (ee.json: prefab del Animator, clips, controller con triggers LEFT/RIGHT/UP); config.animDurationMs = displayTs.
 static void PkDisplay(AssetStudio.Object owner,JToken animatorPtr,long displayTs,string key)
 {
  var target=Resolve(owner,animatorPtr);var an=target as Animator;GameObject go=null;if(an!=null)an.m_GameObject.TryGet(out go);if(go==null)throw new InvalidDataException("PkDisplayConfig.displayAnimator missing");
  Directory.CreateDirectory(output);var animators=new Dictionary<string,string>();
  var result=new JObject{["version"]="6.1",["kind"]="pk_display",["converterVersion"]=1,["bundleMd5"]=key,["config"]=new JObject{["cameraScale"]=1,["animDurationMs"]=displayTs}};
  result["prefab"]=Node(go,animators);ExportControllers(go);
  result["sprites"]=new JArray(spriteOut.Values);result["materials"]=new JArray(materialOut.Values);result["audio"]=new JArray(audioOut.Values);result["clips"]=new JArray(clipOut.Values);result["controllers"]=new JArray(controllerOut.Values);result["warnings"]=warnings;
  File.WriteAllText(Path.Combine(output,"ee.json"),result.ToString(Formatting.None));
  File.WriteAllText(Path.Combine(output,"result.json"),new JObject{["success"]=true,["sprites"]=spriteOut.Count,["clips"]=clipOut.Count,["controllers"]=controllerOut.Count,["warnings"]=warnings}.ToString());
 }
 // Modo pkdisplay: PkDisplayConfig del APK (sin typetree de MonoBehaviour): {file,configPathId,name}. Layout de dump.cs: displayAnimator PPtr (+0x18), displayTs i64 (+0x20).
 static void PkDisplayApk(string file,long pathId,string name)
 {
  var cfg=manager.assetsFileList.Single(f=>f.fileName==file).ObjectsDic[pathId];byte[] raw=cfg.GetRawData();int pos=28;pos+=4+BitConverter.ToInt32(raw,pos);pos=(pos+3)&~3;
  PkDisplay(cfg,new JObject{["m_FileID"]=BitConverter.ToInt32(raw,pos),["m_PathID"]=BitConverter.ToInt64(raw,pos+4)},BitConverter.ToInt64(raw,pos+12),name);
 }
 // Modo legacy (S29, LegacyResolutionConfig "legacy_resolution_config" de resolution.win_animation; VSRoleAssets.LoadWinAsset). Salida: legacy.json (normalAction/collectionAction) + una carpeta
 // por config con el formato de siempre (ee.json): attack/ = execution (S12MidEffectConfig: prefab, controller del rol, AttackIcon) y background/ = MidEffectConfig.bgObject.
 static string ScriptOf(MonoBehaviour m){MonoScript s;return m.m_Script.TryGet(out s)?s.m_ClassName:"?";}
 static void LegacyPart(MonoBehaviour cfgObj,string prefabField,string dir,string md5)
 {
  atlases.Clear();spriteOut.Clear();materialOut.Clear();audioOut.Clear();clipOut.Clear();controllerOut.Clear();warnings=new JArray();string root=output;output=Path.Combine(root,dir);Directory.CreateDirectory(output);
  try
  {
   var cfg=Data(cfgObj);var conf=new JObject();foreach(var kv in cfg){var vo=kv.Value as JObject;if(vo!=null&&vo["m_PathID"]!=null||kv.Key=="m_Name")continue;conf[kv.Key.Replace("<","").Replace(">k__BackingField","")]=kv.Value;}
   var result=new JObject{["version"]="6.1",["kind"]="legacy_"+dir,["converterVersion"]=1,["bundleMd5"]=md5,["config"]=conf};var animators=new Dictionary<string,string>();
   var prefab=Resolve(cfgObj,cfg[prefabField]) as GameObject;if(prefab!=null){result["prefab"]=Node(prefab,animators);ExportControllers(prefab);}
   if(prefabField=="prefab"){var left=Resolve(cfgObj,cfg["prefabOnLeftSide"]) as GameObject;if(left!=null){result["prefabLeft"]=Node(left,animators);ExportControllers(left);}}
   var roleCtl=cfg["roleAnimatorController"]==null?null:Resolve(cfgObj,cfg["roleAnimatorController"]) as AnimatorController;
   if(roleCtl!=null){var rp=new Dictionary<uint,string>();rp[Crc("")]="";result["roleController"]=ExportController(roleCtl,rp);}
   var iconPtr=cfg["<AttackIcon>k__BackingField"];var icon=iconPtr==null?null:Resolve(cfgObj,iconPtr) as Sprite;if(icon!=null)result["attackIcon"]=ExportSprite(icon);
   result["sprites"]=new JArray(spriteOut.Values);result["materials"]=new JArray(materialOut.Values);result["audio"]=new JArray(audioOut.Values);result["clips"]=new JArray(clipOut.Values);result["controllers"]=new JArray(controllerOut.Values);result["warnings"]=warnings;
   File.WriteAllText(Path.Combine(output,"ee.json"),result.ToString(Formatting.None));
   File.WriteAllText(Path.Combine(output,"result.json"),new JObject{["success"]=true,["sprites"]=spriteOut.Count,["materials"]=materialOut.Count,["audio"]=audioOut.Count,["clips"]=clipOut.Count,["controllers"]=controllerOut.Count,["warnings"]=warnings}.ToString());
  }
  finally{output=root;}
 }
 static JObject LegacyAction(MonoBehaviour owner,JToken a,string md5)
 {
  if(a==null)return null;var r=new JObject{["type"]=a["type"],["npcIndex"]=a["npcIndex"]??a["npcId"]};
  var bg=Resolve(owner,a["background"]) as MonoBehaviour;if(bg!=null){bool has=(long)Data(bg)["bgObject"]["m_PathID"]!=0;r["background"]=true;r["backgroundHasPrefab"]=has;if(has&&(int)a["type"]==3)LegacyPart(bg,"bgObject","background",md5);}
  var ex=Resolve(owner,a["execution"]) as MonoBehaviour;if(ex!=null){string cn=ScriptOf(ex);r["execution"]=cn;if(cn=="S12MidEffectConfig"&&(int)a["type"]==4)LegacyPart(ex,"prefab","attack",md5);}
  var de=Resolve(owner,a["defense"]) as MonoBehaviour;if(de!=null){r["defense"]=true;r["defensePlayType"]=Data(de)["playType"];}
  return r;
 }
 static void Legacy(string md5)
 {
  var mb=manager.assetsFileList.SelectMany(f=>f.Objects.OfType<MonoBehaviour>()).Where(m=>m.m_Name=="legacy_resolution_config").ToArray();if(mb.Length!=1)throw new InvalidDataException("legacy_resolution_config count="+mb.Length);
  var d=Data(mb[0]);var o=new JObject{["version"]="6.1",["bundleMd5"]=md5,["normalAction"]=LegacyAction(mb[0],d["normalAction"],md5),["collectionAction"]=LegacyAction(mb[0],d["collectionAction"],md5)};
  File.WriteAllText(Path.Combine(output,"legacy.json"),o.ToString(Formatting.None));File.WriteAllText(Path.Combine(output,"result.json"),new JObject{["success"]=true,["kind"]="legacy"}.ToString());
 }
 // Modo roleeffect: "effect_config" (S12MidEffectConfig) del bundle de un rol (OwnRolesManager._LoadPrefabAsync): solo su seasonID, que decide collectionAction en VSLegacyController.StopLegacySettlement (0x282C6B4).
 static void RoleEffect()
 {
  var mb=manager.assetsFileList.SelectMany(f=>f.Objects.OfType<MonoBehaviour>()).FirstOrDefault(m=>m.m_Name=="effect_config");var r=new JObject{["success"]=true,["kind"]="role_effect",["found"]=mb!=null};
  if(mb!=null){var d=Data(mb);r["script"]=ScriptOf(mb);r["seasonID"]=d["seasonID"];r["playType"]=d["playType"];}
  File.WriteAllText(Path.Combine(output,"result.json"),r.ToString(Formatting.None));
 }
 static void Main(string[] args)
 {
  try
  {
   var job=JObject.Parse(File.ReadAllText(args[0]));output=Path.GetFullPath(args[1]);Directory.CreateDirectory(output);string bundle=(string)job["bundle"],expected=(string)job["md5"];
   if(!string.IsNullOrEmpty(expected)&&Md5(File.ReadAllBytes(bundle))!=expected.ToLowerInvariant())throw new InvalidDataException("Asset transport MD5 mismatch");
   manager=new AssetsManager();manager.LoadFiles(bundle);var template=new AssetsManager();template.LoadFiles(args[2]);
   trees=template.assetsFileList.SelectMany(f=>f.Objects).Where(o=>o.serializedType!=null&&o.serializedType.m_Type!=null&&o.serializedType.m_Type.m_Nodes!=null&&o.serializedType.m_Type.m_Nodes.Count>0).GroupBy(o=>o.type).ToDictionary(g=>g.Key,g=>g.First().serializedType.m_Type);
   if(job["templates"]!=null)foreach(string tp in job["templates"].Values<string>()){var tm=new AssetsManager();tm.LoadFiles(tp);foreach(var g in tm.assetsFileList.SelectMany(f=>f.Objects).Where(o=>o.serializedType!=null&&o.serializedType.m_Type!=null&&o.serializedType.m_Type.m_Nodes!=null&&o.serializedType.m_Type.m_Nodes.Count>0).GroupBy(o=>o.type))if(!trees.ContainsKey(g.Key))trees[g.Key]=g.First().serializedType.m_Type;}
   if((string)job["mode"]=="pkbar"){PkBar(expected);return;}
   if((string)job["mode"]=="legacy"){Legacy(expected);return;}
   if((string)job["mode"]=="roleeffect"){RoleEffect();return;}
   if((string)job["mode"]=="pkdisplay"){PkDisplayApk((string)job["file"],(long)job["configPathId"],(string)job["name"]);return;}
   var cfgs=manager.assetsFileList.SelectMany(f=>f.Objects.OfType<MonoBehaviour>()).Where(m=>m.m_Name=="entry_effect_config"||m.m_Name=="s12_mid_effect_config").ToArray(); // s12_mid_effect_config: S12MidEffectConfig (BaseKillConfig : BaseEffectConfig, mismos campos 0x18..0x58) de los win_animation del PK
   if(job["configPathId"]!=null){long want=(long)job["configPathId"];cfgs=cfgs.Where(m=>m.m_PathID==want&&m.assetsFile.fileName=="resources.assets").ToArray();}
   if(cfgs.Length!=1){
    // Kill divino de Trial / efectos S26-S28: el bundle solo trae HugeKillConfigs. RestoreSkills.GodKillEffect -> HugeKillConfigs.GetKillConfig(killerGod, victimGod) (0x26B02C8); en Trial IsGod=false para ambos -> smallEvenConfig (+0x30).
    var hks=manager.assetsFileList.SelectMany(f=>f.Objects.OfType<MonoBehaviour>()).Where(m=>m.m_Name=="huge_kill_configs"&&job["configPathId"]==null).ToArray();
    if(hks.Length==1){var hkd=Data(hks[0]);var tgt=Resolve(hks[0],hkd["smallEvenConfig"]) as MonoBehaviour;if(tgt!=null)cfgs=new MonoBehaviour[]{tgt};}
   }
   if(cfgs.Length!=1)throw new InvalidDataException("entry_effect_config count="+cfgs.Length);
   var cfgObj=cfgs[0];JObject cfg;
   if(job["configPathId"]!=null){
    /* resources.assets (player build) has no typetree for MonoBehaviours: EntryEffectConfig layout from Ghidra (cameraScale f32, animDurationMs i64, prefab, roleAnimatorController, prefabOnLeftSide PPtrs); flags kept as raw tail for the role-transfer port. */
    byte[] raw=cfgObj.GetRawData();int pos=28;int nl=BitConverter.ToInt32(raw,pos);pos+=4+nl;pos=(pos+3)&~3;
    float camScale=BitConverter.ToSingle(raw,pos);pos+=4;long dur=BitConverter.ToInt64(raw,pos);pos+=8;
    Func<int,JObject> ptr=o2=>new JObject{["m_FileID"]=BitConverter.ToInt32(raw,o2),["m_PathID"]=BitConverter.ToInt64(raw,o2+4)};
    cfg=new JObject{["cameraScale"]=camScale,["animDurationMs"]=dur,["prefab"]=ptr(pos),["roleAnimatorController"]=ptr(pos+12),["prefabOnLeftSide"]=ptr(pos+24)};pos+=36;
    var tail=new byte[raw.Length-pos];Array.Copy(raw,pos,tail,0,tail.Length);cfg["rawTailHex"]=BitConverter.ToString(tail).Replace("-","");
    var names=new JArray();foreach(System.Text.RegularExpressions.Match mm in System.Text.RegularExpressions.Regex.Matches(Encoding.ASCII.GetString(tail),"_[A-Za-z]{3,}"))names.Add(new JObject{["type"]=0,["name"]=mm.Value});cfg["transferredShaderParams"]=names;
   }else cfg=Data(cfgObj);
   // The config MonoBehaviour is a script-less typetree in these bundles? it reads fine through its serialized type (UnityPy/AssetStudio both resolve it).
   var animators=new Dictionary<string,string>();
   GameObject prefab=Resolve(cfgObj,cfg["prefab"]) as GameObject,left=Resolve(cfgObj,cfg["prefabOnLeftSide"]) as GameObject;
   if(prefab==null)throw new InvalidDataException("entry_effect_config.prefab missing");
   var result=new JObject{["version"]="6.0.6",["kind"]="entry_effect",["converterVersion"]=1,["bundleMd5"]=string.IsNullOrEmpty(expected)?(string)job["name"]:expected};
   result["config"]=new JObject{["cameraScale"]=cfg["cameraScale"],["animDurationMs"]=cfg["animDurationMs"],["disableSpriteRendererColorTransfer"]=cfg["disableSpriteRendererColorTransfer"],["disableSpriteRendererTransformTransfer"]=cfg["disableSpriteRendererTransformTransfer"],["disabledSpriteRendererTransformTransferType"]=cfg["disabledSpriteRendererTransformTransferType"],["disableSpriteMaskInteractionTransfer"]=cfg["disableSpriteMaskInteractionTransfer"],["disableSpriteMaterialTransfer"]=cfg["disableSpriteMaterialTransfer"],["disableContainerTransformTransfer"]=cfg["disableContainerTransformTransfer"],["disabledContainerTransformTransferType"]=cfg["disabledContainerTransformTransferType"],["applyInverseTransformOfContainer"]=cfg["applyInverseTransformOfContainer"],["writeUVRectToShader"]=cfg["writeUVRectToShader"],["isGodEntry"]=cfg["isGodEntry"],["transferredShaderParams"]=cfg["transferredShaderParams"]};
   result["prefab"]=Node(prefab,animators);ExportControllers(prefab);
   if(left!=null){result["prefabLeft"]=Node(left,animators);ExportControllers(left);}
   // roleAnimatorController: animates the ROLE (RoleEntryAnim copies the animated target onto the role sprites); its clip paths are relative to the role target.
   var roleCtl=Resolve(cfgObj,cfg["roleAnimatorController"]) as AnimatorController;
   if(roleCtl!=null){
    /* paths unknown until the original role target exists (RoleDecorBasePart.FindAnimationPivotTransform): hash every transform path found in the clip bindings against the prefab AND against the root-only path "" so the tracks resolve; unresolved hashes are reported. */
    var rolePaths=new Dictionary<uint,string>();rolePaths[Crc("")]="";foreach(var kv in Paths(RootOf(prefab)))rolePaths[kv.Key]=kv.Value;
    result["roleController"]=ExportController(roleCtl,rolePaths);
   }
   result["sprites"]=new JArray(spriteOut.Values);result["materials"]=new JArray(materialOut.Values);result["audio"]=new JArray(audioOut.Values);result["clips"]=new JArray(clipOut.Values);result["controllers"]=new JArray(controllerOut.Values);result["warnings"]=warnings;
   File.WriteAllText(Path.Combine(output,"ee.json"),result.ToString(Formatting.None));
   File.WriteAllText(Path.Combine(output,"result.json"),new JObject{["success"]=true,["sprites"]=spriteOut.Count,["materials"]=materialOut.Count,["audio"]=audioOut.Count,["clips"]=clipOut.Count,["controllers"]=controllerOut.Count,["warnings"]=warnings,["sourceSha256"]=Hash(File.ReadAllBytes(Path.Combine(output,"ee.json")))}.ToString());
  }
  catch(Exception e){Directory.CreateDirectory(args[1]);File.WriteAllText(Path.Combine(args[1],"result.json"),new JObject{["success"]=false,["error"]=e.GetType().Name+": "+e.Message}.ToString());Console.Error.WriteLine(e.ToString());Environment.ExitCode=2;}
 }
}
