using System;using System.IO;using System.Linq;using System.Text;using System.Collections.Generic;using System.Security.Cryptography;
using AssetStudio;using Newtonsoft.Json;using Newtonsoft.Json.Linq;using SixLabors.ImageSharp;using SixLabors.ImageSharp.PixelFormats;
// Stage particle converter: exports ParticleSystem/ParticleSystemRenderer typetree + materials of a stage bundle to particles.json (+ptextures/).
// Separate exe: StagePackWorker.exe hash keys packs-v2; this one runs lazily only for packs whose result.json.skipped lists ParticleSystem. Args: job.json outDir schema.bundle.
class StageParticleWorker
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
 static string Safe(string name){return System.Text.RegularExpressions.Regex.Replace(name,"[^A-Za-z0-9_.-]","_");}
 static string ExportTexture(Texture2D texture)
 {
  string file;if(atlases.TryGetValue(texture,out file))return file;
  file="ptextures/"+Hash(Encoding.UTF8.GetBytes(Id(texture))).Substring(0,32)+".png";Directory.CreateDirectory(Path.Combine(output,"ptextures"));
  using(var png=texture.ConvertToStream(ImageFormat.Png,true)){if(png==null)throw new InvalidDataException("Texture decode failed: "+texture.m_Name);File.WriteAllBytes(Path.Combine(output,file),png.ToArray());}
  atlases.Add(texture,file);return file;
 }
 static string ExportMaterial(AssetStudio.Object owner,JToken ptr)
 {
  var o=Resolve(owner,ptr);Material m=o as Material;if(m==null)return null;string id=Id(m);if(materialOut.ContainsKey(id))return id;
  string shader="?";Shader sh;if(m.m_Shader.TryGet(out sh))shader=sh.m_ParsedForm!=null&&!string.IsNullOrEmpty(sh.m_ParsedForm.m_Name)?sh.m_ParsedForm.m_Name:sh.m_Name;
  var props=JObject.FromObject(m.m_SavedProperties);var colors=new JObject();var floats=new JObject();var texs=new JArray();
  foreach(var c in props["m_Colors"])colors[(string)c["Key"]]=new JArray(c["Value"]["r"]??c["Value"]["R"],c["Value"]["g"]??c["Value"]["G"],c["Value"]["b"]??c["Value"]["B"],c["Value"]["a"]??c["Value"]["A"]);
  foreach(var f in props["m_Floats"])floats[(string)f["Key"]]=f["Value"];
  foreach(var kv in m.m_SavedProperties.m_TexEnvs)
  {
   Texture2D tex=null;Texture tx;if(kv.Value.m_Texture.TryGet(out tx))tex=tx as Texture2D;if(tex==null)continue;
   texs.Add(new JObject{["prop"]=kv.Key,["file"]=ExportTexture(tex),["scale"]=new JArray(kv.Value.m_Scale.X,kv.Value.m_Scale.Y),["offset"]=new JArray(kv.Value.m_Offset.X,kv.Value.m_Offset.Y)});
  }
  materialOut[id]=new JObject{["id"]=id,["name"]=m.m_Name,["shader"]=shader,["shaderPid"]=m.m_Shader.m_PathID,["colors"]=colors,["floats"]=floats,["textures"]=texs};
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
 // UVModule mode 1 (Sprites): el typetree solo trae PPtr<Sprite>. Se anade a cada entrada tex (atlas, ptextures/), texRect [x,y,w,h] (origen abajo-izq, como Sprite.Create), pivot (normalizado) y ppu.
 static void SpriteInfo(JObject sys)
 {
  var uv=sys["UVModule"] as JObject;if(uv==null||uv["sprites"]==null)return;
  foreach(JObject e in uv["sprites"])
  {
   try
   {
    var sp=Resolve(owner0,e["sprite"]) as Sprite;if(sp==null){Warn("UVModule sprite no resuelto");continue;}
    Texture2D tex=null;Texture tx;if(sp.m_RD.texture.TryGet(out tx))tex=tx as Texture2D;if(tex==null){Warn("UVModule sprite sin textura: "+sp.m_Name);continue;}
    var r=sp.m_RD.textureRect;
    e["tex"]=ExportTexture(tex);e["texRect"]=new JArray(r.x,r.y,r.width,r.height);e["pivot"]=new JArray(sp.m_Pivot.X,sp.m_Pivot.Y);e["ppu"]=sp.m_PixelsToUnits;e["name"]=sp.m_Name;
   }
   catch(Exception ex){Warn("UVModule sprite: "+ex.Message);}
  }
 }
 static AssetStudio.Object owner0;
 static JObject Entry(GameObject go,JObject sys,AssetStudio.Object pr,string psId)
 {
  SubIds(sys,psId);owner0=go;SpriteInfo(sys);JObject r=new JObject{["name"]=go.m_Name,["psId"]=psId,["particleSystem"]=sys};
  if(pr!=null){JObject d=Data(pr);var m=d["m_Mesh"] as JObject;if(m!=null){m["pid"]=m["m_PathID"];if((int)m["m_FileID"]==0&&(long)m["m_PathID"]!=0){m["file"]="pmeshes/"+(long)m["m_PathID"]+".json";PartMesh(pr,m);}}r["particleRenderer"]=d;r["particleMaterial"]=d["m_Materials"].Count()>0?ExportMaterial(pr,d["m_Materials"][0]):null;r["particleTrailMaterial"]=d["m_Materials"].Count()>1?ExportMaterial(pr,d["m_Materials"][1]):null;r["particleSorting"]=new JObject{["order"]=d["m_SortingOrder"],["layer"]=d["m_SortingLayerID"]};}
  return r;
 }
 static void Main(string[] args)
 {
  try
  {
   var job=JObject.Parse(File.ReadAllText(args[0]));output=Path.GetFullPath(args[1]);Directory.CreateDirectory(output);Directory.CreateDirectory(Path.Combine(output,"pmeshes"));string bundle=(string)job["bundle"];
   manager=new AssetsManager();manager.LoadFiles(bundle);var template=new AssetsManager();template.LoadFiles(args[2]);
   trees=template.assetsFileList.SelectMany(f=>f.Objects).Where(o=>o.serializedType!=null&&o.serializedType.m_Type!=null&&o.serializedType.m_Type.m_Nodes!=null&&o.serializedType.m_Type.m_Nodes.Count>0).GroupBy(o=>o.type).ToDictionary(g=>g.Key,g=>g.First().serializedType.m_Type);
   var nodes=new JObject();var renderers=new Dictionary<long,AssetStudio.Object>();
   foreach(var f in manager.assetsFileList)foreach(var o in f.Objects.Where(x=>x.type==ClassIDType.ParticleSystemRenderer)){GameObject g;try{g=Resolve(o,Data(o)["m_GameObject"]) as GameObject;}catch(InvalidDataException){continue;}if(g!=null)renderers[g.m_PathID]=o;}
   foreach(var f in manager.assetsFileList)foreach(var o in f.Objects.Where(x=>x.type==ClassIDType.ParticleSystem))
   {
    JObject sys;try{sys=Data(o);}catch(InvalidDataException e){Warn("ParticleSystem "+Id(o)+" "+e.Message);continue;}
    GameObject go=Resolve(o,sys["m_GameObject"]) as GameObject;if(go==null)continue;
    AssetStudio.Object pr;renderers.TryGetValue(go.m_PathID,out pr);
    try{nodes[Id(go)]=Entry(go,sys,pr,Id(o));}catch(InvalidDataException e){Warn("ParticleSystemRenderer "+Id(go)+" "+e.Message);}
   }
   var result=new JObject{["version"]=1,["nodes"]=nodes,["materials"]=new JArray(materialOut.Values),["warnings"]=warnings};
   File.WriteAllText(Path.Combine(output,"particles.json"),result.ToString(Formatting.None));
   File.WriteAllText(Path.Combine(output,"particles-result.json"),new JObject{["success"]=true,["nodes"]=nodes.Count,["materials"]=materialOut.Count,["warnings"]=warnings}.ToString());
  }
  catch(Exception e){Directory.CreateDirectory(args[1]);File.WriteAllText(Path.Combine(args[1],"particles-result.json"),new JObject{["success"]=false,["error"]=e.GetType().Name+": "+e.Message}.ToString());Console.Error.WriteLine(e.ToString());Environment.ExitCode=2;}
 }
}
