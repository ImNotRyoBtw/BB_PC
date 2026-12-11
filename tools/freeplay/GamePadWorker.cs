using System;using System.IO;using System.Linq;using System.Text;using System.Collections.Generic;using System.Security.Cryptography;
using AssetStudio;using Newtonsoft.Json;using Newtonsoft.Json.Linq;using SixLabors.ImageSharp;using SixLabors.ImageSharp.PixelFormats;
// GamePad (skins de notas) converter: android_keyboard_note_* (KeyBoardNoteConfig) y android_keyboard_effect_* (KeyBoardEffectConfig),
// CDN mtools/beatmusic/resource/<name>, md5 de gamepad/list (rewards[].arrow/click_effect.animation) o de user.arrow/click_effect.animation.
// Exe aparte (patron StickerWorker/EntryEffectWorker): no toca files.json ni la cache de packs de canciones. Solo lee objetos serializados.
// Args: job.json {bundle,md5} outDir schema.bundle. Salida: gamepad.json + sprites/*.png + result.json.
// Esquema de clips = mismo que Recovered606/note-effects.json (canales con coeff cubicos de la curva streamed); si aparece una propiedad
// no mapeada la conversion FALLA (el runtime vuelve al aspecto por defecto) en vez de lanzar a mitad de partida.
class GamePadWorker
{
 static AssetsManager manager;static Dictionary<ClassIDType,TypeTree> trees;static string output;
 static Dictionary<AssetStudio.Object,JObject> fields=new Dictionary<AssetStudio.Object,JObject>();
 static Dictionary<string,JObject> spriteOut=new Dictionary<string,JObject>();
 static JArray warnings=new JArray();
 static string Id(AssetStudio.Object o){return o.assetsFile.fileName+":"+o.m_PathID;}
 static string Hash(byte[] bytes){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
 static string Md5(byte[] bytes){using(var h=MD5.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
 static uint Crc(string s){uint crc=0xffffffff;foreach(byte b in Encoding.UTF8.GetBytes(s)){crc^=b;for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}return crc^0xffffffff;}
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
  data=JObject.FromObject(o.ToType(tree));fields[o]=data;return data;
 }
 static JToken Col(JToken c){return new JArray(c["r"]??c["R"],c["g"]??c["G"],c["b"]??c["B"],c["a"]??c["A"]);}
 static JToken V2(JToken v){if(v==null)return null;return new JArray(v["x"]??v["X"],v["y"]??v["Y"]);}

 // ---- Decodificador ETC2_RGBA8 (EAC alfa + bloque ETC2 RGB) gestionado: el nativo Texture2DDecoder de AssetStudio lanza AccessViolation con los atlas
 // 'sactx-*-ETC2' de las skins nuevas (S21+). Se decodifica a RGBA32 y se sustituye la textura antes de exportar los sprites.
 static readonly int[][] Etc1Tab={new[]{2,8},new[]{5,17},new[]{9,29},new[]{13,42},new[]{18,60},new[]{24,80},new[]{33,106},new[]{47,183}};
 static readonly int[] TDist={3,6,11,16,23,32,41,64};
 static readonly int[][] EacTab={new[]{-3,-6,-9,-15,2,5,8,14},new[]{-3,-7,-10,-13,2,6,9,12},new[]{-2,-5,-8,-13,1,4,7,12},new[]{-2,-4,-6,-13,1,3,5,12},new[]{-3,-6,-8,-12,2,5,7,11},new[]{-3,-7,-9,-11,2,6,8,10},new[]{-4,-7,-8,-11,3,6,7,10},new[]{-3,-5,-8,-11,2,4,7,10},new[]{-2,-6,-8,-10,1,5,7,9},new[]{-2,-5,-8,-10,1,4,7,9},new[]{-2,-4,-8,-10,1,3,7,9},new[]{-2,-5,-7,-10,1,4,6,9},new[]{-3,-4,-7,-10,2,3,6,9},new[]{-1,-2,-3,-10,0,1,2,9},new[]{-4,-6,-8,-9,3,5,7,8},new[]{-3,-5,-7,-9,2,4,6,8}};
 static int Cl(int v){return v<0?0:v>255?255:v;}
 static int E4(int v){return (v<<4)|v;}
 static int E5(int v){return (v<<3)|(v>>2);}
 static int E6(int v){return (v<<2)|(v>>4);}
 static int E7(int v){return (v<<1)|(v>>6);}
 static int SignExt3(int v){return v>=4?v-8:v;}
 // Devuelve 16 colores RGB (k=x*4+y) de un bloque ETC2 de 8 bytes en d[o..o+7].
 static void EtcRgb(byte[] d,int o,int[] rgb)
 {
  int b0=d[o],b1=d[o+1],b2=d[o+2],b3=d[o+3];bool diff=((b3>>1)&1)!=0,flip=(b3&1)!=0;
  uint msbs=(uint)((d[o+4]<<8)|d[o+5]),lsbs=(uint)((d[o+6]<<8)|d[o+7]);
  int mode=0; // 0 ETC1, 1 T, 2 H, 3 planar
  int r1=0,g1=0,bb1=0,r2=0,g2=0,bb2=0;
  if(!diff){r1=E4(b0>>4);r2=E4(b0&15);g1=E4(b1>>4);g2=E4(b1&15);bb1=E4(b2>>4);bb2=E4(b2&15);}
  else
  {
   int R=b0>>3,G=b1>>3,B=b2>>3,dR=SignExt3(b0&7),dG=SignExt3(b1&7),dB=SignExt3(b2&7);
   if(R+dR<0||R+dR>31)mode=1;else if(G+dG<0||G+dG>31)mode=2;else if(B+dB<0||B+dB>31)mode=3;
   else{r1=E5(R);g1=E5(G);bb1=E5(B);r2=E5(R+dR);g2=E5(G+dG);bb2=E5(B+dB);}
  }
  if(mode==3)
  {
   int RO=(b0>>1)&63,GO=((b0&1)<<6)|((b1>>1)&63),BO=((b1&1)<<5)|(b2&0x18)|((b2&3)<<1)|((b3>>7)&1);
   int RH=(((b3>>2)&31)<<1)|(b3&1),GH=d[o+4]>>1,BH=((d[o+4]&1)<<5)|(d[o+5]>>3),RV=((d[o+5]&7)<<3)|(d[o+6]>>5),GV=((d[o+6]&31)<<2)|(d[o+7]>>6),BV=d[o+7]&63;
   RO=E6(RO);GO=E7(GO);BO=E6(BO);RH=E6(RH);GH=E7(GH);BH=E6(BH);RV=E6(RV);GV=E7(GV);BV=E6(BV);
   for(int x=0;x<4;x++)for(int y=0;y<4;y++){rgb[(x*4+y)*3]=Cl((x*(RH-RO)+y*(RV-RO)+4*RO+2)>>2);rgb[(x*4+y)*3+1]=Cl((x*(GH-GO)+y*(GV-GO)+4*GO+2)>>2);rgb[(x*4+y)*3+2]=Cl((x*(BH-BO)+y*(BV-BO)+4*BO+2)>>2);}
   return;
  }
  if(mode==1||mode==2)
  {
   int[][] paint=new int[4][];int dist;
   if(mode==1)
   {
    int R1=(((b0>>3)&3)<<2)|(b0&3),G1=b1>>4,B1=b1&15,R2=b2>>4,G2=b2&15,B2=b3>>4;dist=TDist[(((b3>>2)&3)<<1)|(b3&1)];
    R1=E4(R1);G1=E4(G1);B1=E4(B1);R2=E4(R2);G2=E4(G2);B2=E4(B2);
    paint[0]=new[]{R1,G1,B1};paint[1]=new[]{Cl(R2+dist),Cl(G2+dist),Cl(B2+dist)};paint[2]=new[]{R2,G2,B2};paint[3]=new[]{Cl(R2-dist),Cl(G2-dist),Cl(B2-dist)};
   }
   else
   {
    int R1=(b0>>3)&15,G1=((b0&7)<<1)|((b1>>4)&1),B1=(b1&8)|((b1&3)<<1)|((b2>>7)&1),R2=(b2>>3)&15,G2=((b2&7)<<1)|(b3>>7),B2=(b3>>3)&15;
    int v1=(R1<<8)|(G1<<4)|B1,v2=(R2<<8)|(G2<<4)|B2;dist=TDist[(b3&4)|((b3&1)<<1)|(v1>=v2?1:0)];
    R1=E4(R1);G1=E4(G1);B1=E4(B1);R2=E4(R2);G2=E4(G2);B2=E4(B2);
    paint[0]=new[]{Cl(R1+dist),Cl(G1+dist),Cl(B1+dist)};paint[1]=new[]{Cl(R1-dist),Cl(G1-dist),Cl(B1-dist)};paint[2]=new[]{Cl(R2+dist),Cl(G2+dist),Cl(B2+dist)};paint[3]=new[]{Cl(R2-dist),Cl(G2-dist),Cl(B2-dist)};
   }
   for(int k=0;k<16;k++){int idx=(int)((((msbs>>k)&1)<<1)|((lsbs>>k)&1));for(int c=0;c<3;c++)rgb[k*3+c]=paint[idx][c];}
   return;
  }
  int cw1=(b3>>5)&7,cw2=(b3>>2)&7;
  for(int x=0;x<4;x++)for(int y=0;y<4;y++)
  {
   int k=x*4+y;bool second=flip?y>=2:x>=2;int[] tab=Etc1Tab[second?cw2:cw1];int idx=(int)((((msbs>>k)&1)<<1)|((lsbs>>k)&1));
   int mod=(idx&2)!=0?-tab[idx&1]:tab[idx&1];
   rgb[k*3]=Cl((second?r2:r1)+mod);rgb[k*3+1]=Cl((second?g2:g1)+mod);rgb[k*3+2]=Cl((second?bb2:bb1)+mod);
  }
 }
 static byte[] DecodeEtc2A8(byte[] data,int w,int h)
 {
  var outp=new byte[w*h*4];var rgb=new int[48];
  int bw=(w+3)/4,bh=(h+3)/4;
  for(int by=0;by<bh;by++)for(int bx=0;bx<bw;bx++)
  {
   int o=(by*bw+bx)*16;if(o+16>data.Length)throw new InvalidDataException("ETC2A8 truncado len="+data.Length+" w="+w+" h="+h);
   int baseA=data[o],mul=data[o+1]>>4,tbl=data[o+1]&15;ulong bits=0;for(int i=2;i<8;i++)bits=(bits<<8)|data[o+i];
   EtcRgb(data,o+8,rgb);
   for(int x=0;x<4;x++)for(int y=0;y<4;y++)
   {
    int px=bx*4+x,py=by*4+y;if(px>=w||py>=h)continue;int k=x*4+y;
    int a=Cl(baseA+mul*EacTab[tbl][(int)((bits>>(45-3*k))&7)]);
    int q=(py*w+px)*4;outp[q]=(byte)rgb[k*3];outp[q+1]=(byte)rgb[k*3+1];outp[q+2]=(byte)rgb[k*3+2];outp[q+3]=(byte)a;
   }
  }
  return outp;
 }
 // AssetStudio 0.16.47 interpreta mal Texture2D de Unity 2022.3 (campos nuevos m_MipsStripped/m_IgnoreMipmapLimit...): image_data queda con tamano 1 y m_StreamData null.
 // Se rehace image_data desde el typetree del bundle (StreamData apunta al .resS del archivo o "image data" inline) y se decodifica ETC2_RGBA8 en gestionado.
 static void PatchTexture(Texture2D t)
 {
  var d=Data(t);byte[] data=null;var inline=d["image data"];
  if(inline!=null&&inline.Type==JTokenType.String&&((string)inline).Length>0)data=Convert.FromBase64String((string)inline);
  else if(inline!=null&&inline.Type==JTokenType.Array&&inline.Count()>0)data=inline.Select(x=>(byte)(int)x).ToArray();
  if(data==null)
  {
   var sd=d["m_StreamData"];if(sd==null||(int)sd["size"]==0)return;
   t.image_data=new ResourceReader((string)sd["path"],t.assetsFile,(long)sd["offset"],(int)sd["size"]);data=t.image_data.GetData();
  }
  else t.image_data=new ResourceReader(new BinaryReader(new MemoryStream(data)),0,data.Length);
  if(t.m_TextureFormat==TextureFormat.ETC2_RGBA8)
  {
   byte[] rgba=DecodeEtc2A8(data,t.m_Width,t.m_Height);
   t.m_TextureFormat=TextureFormat.RGBA32;t.m_MipCount=1;t.image_data=new ResourceReader(new BinaryReader(new MemoryStream(rgba)),0,rgba.Length);
  }
 }
 // Sprite -> PNG con relleno al rect completo (igual que StickerWorker). Devuelve el id (clave en "sprites").
 static string ExportSprite(Sprite s)
 {
  string id=Id(s);if(spriteOut.ContainsKey(id))return id;
  using(var img=s.GetImage())
  {
   if(img==null)throw new InvalidDataException("Sprite decoder failed: "+id);
   string file="sprites/"+Hash(Encoding.UTF8.GetBytes(id)).Substring(0,24)+".png";Directory.CreateDirectory(Path.Combine(output,"sprites"));
   int w=(int)Math.Ceiling(s.m_Rect.width),h=(int)Math.Ceiling(s.m_Rect.height);var off=s.m_RD.textureRectOffset;int x0=(int)Math.Floor(off.X),top=h-img.Height-(int)Math.Floor(off.Y);
   using(var padded=new Image<Bgra32>(w,h)){for(int yy=0;yy<img.Height;yy++)for(int xx=0;xx<img.Width;xx++)if(xx+x0>=0&&xx+x0<w&&yy+top>=0&&yy+top<h)padded[xx+x0,yy+top]=img[xx,yy];padded.SaveAsPng(Path.Combine(output,file));}
   spriteOut[id]=new JObject{["id"]=id,["name"]=s.m_Name,["file"]=file,["w"]=w,["h"]=h,["pivot"]=new JArray(s.m_Pivot.X,s.m_Pivot.Y),["ppu"]=s.m_PixelsToUnits,["border"]=new JArray(s.m_Border.X,s.m_Border.Y,s.m_Border.Z,s.m_Border.W)};
   return id;
  }
 }
 static string SpriteOf(AssetStudio.Object owner,JToken ptr)
 {
  var o=Resolve(owner,ptr);Sprite s=o as Sprite;return s==null?null:ExportSprite(s);
 }
 static readonly string[] Props={"m_SizeDelta.x","m_SizeDelta.y","m_Pivot.x","m_Pivot.y","m_AnchoredPosition.x","m_AnchoredPosition.y","m_Color.a","m_Color.r","m_Color.g","m_Color.b","m_Sprite"};
 static readonly string[] KnownProps={"m_SizeDelta.x","m_SizeDelta.y","m_Pivot.x","m_Pivot.y","m_AnchoredPosition.x","m_AnchoredPosition.y","m_LocalScale.x","m_LocalScale.y","m_LocalScale.z","m_Color.r","m_Color.g","m_Color.b","m_Color.a","m_Sprite"};
 // Clip -> {name,duration,loop,sprites[ids],channels[{property,keys[{time,coeff}]}]} (esquema de note-effects.json). Solo path 0 (el Animator cuelga del propio objeto UI).
 static JObject ExportClip(AnimationClip c,Dictionary<uint,string> pathMap)
 {
  var raw=JObject.FromObject(new {muscle=c.m_MuscleClip,frames=c.m_MuscleClip.m_Clip.m_StreamedClip.ReadData(),bindings=c.m_ClipBindingConstant});
  var clip=raw["muscle"]["m_Clip"];int packed=(int)clip["m_StreamedClip"]["curveCount"];int streamed=(packed&0xffff)+(packed>>16);
  if((int)clip["m_DenseClip"]["m_CurveCount"]!=0)throw new NotSupportedException("Dense curves: "+c.m_Name);
  var names=new List<string>();var chPaths=new List<string>();var constant=clip["m_ConstantClip"]["data"];
  foreach(var b in raw["bindings"]["genericBindings"])
  {
   int type=(int)b["typeID"];uint attr=(uint)b["attribute"];
   uint bpath=(uint)b["path"];string childPath=null;
   if(bpath!=0&&!pathMap.TryGetValue(bpath,out childPath)){int slots=type==4?(attr==2?4:3):1;for(int q=0;q<slots;q++){names.Add(null);chPaths.Add(null);}warnings.Add("clip "+c.m_Name+": binding de hijo (path "+bpath+") sin objeto en el prefab, ignorado");continue;}
   if(type==4&&attr==3){names.Add("m_LocalScale.x");names.Add("m_LocalScale.y");names.Add("m_LocalScale.z");chPaths.Add(childPath);chPaths.Add(childPath);chPaths.Add(childPath);continue;}
   if(type==4){int slots=attr==2?4:3;for(int q=0;q<slots;q++){names.Add(null);chPaths.Add(null);}warnings.Add("clip "+c.m_Name+": binding de Transform attr "+attr+" ignorado");continue;}
   string found=null;foreach(var p in Props)if(Crc(p)==attr)found=p;
   if(found==null)throw new NotSupportedException("clip "+c.m_Name+": propiedad no mapeada type="+type+" attr="+attr);
   names.Add(found);chPaths.Add(childPath);
  }
  var channels=new JArray();
  for(int i=0;i<names.Count;i++)
  {
   if(names[i]==null)continue;
   var keys=new JArray();
   if(i>=streamed)keys.Add(new JObject{["time"]=0,["coeff"]=new JArray(0,0,0,constant[i-streamed])});
   else foreach(var f in raw["frames"]){double t=(double)f["time"];if(double.IsInfinity(t)||double.IsNaN(t)||t>1e20)continue;foreach(var k in f["keyList"])if((int)k["index"]==i)keys.Add(new JObject{["time"]=Math.Max(0,t),["coeff"]=k["coeff"]});}
   if(keys.Count==0)throw new InvalidDataException("clip "+c.m_Name+": canal sin keys "+names[i]);
   var chn=new JObject{["property"]=names[i],["keys"]=keys};if(chPaths[i]!=null)chn["path"]=chPaths[i];channels.Add(chn);
  }
  var sprites=new JArray();
  foreach(var p in c.m_ClipBindingConstant.pptrCurveMapping){Sprite sp;if(p.m_PathID==0&&p.m_FileID==0){sprites.Add(null);continue;}if(p.TryGet(out sp))sprites.Add(ExportSprite(sp));else sprites.Add(null);}
  return new JObject{["name"]=c.m_Name,["duration"]=raw["muscle"]["m_StopTime"],["loop"]=raw["muscle"]["m_LoopTime"],["sprites"]=sprites,["channels"]=channels};
 }
 // Prefab UI de una pieza (keyObject / hit / hold / transparency): rect + Image inicial + clip del primer Animator.
 // laneName: para controladores con varios clips (HoldNode: leftHold/DownHold/UpHold/RightHold) elige el del carril.
 // Datos de un GameObject UI: rect + Image (sprite/color/enabled) + Animator (si lo hay).
 static JObject Base(AssetStudio.Object owner,GameObject go,out Animator anim)
 {
  var res=new JObject{["name"]=go.m_Name};anim=null;
  foreach(var cp in go.m_Components)
  {
   AssetStudio.Object comp;if(!cp.TryGet(out comp))continue;
   if(comp is Animator)anim=(Animator)comp;
   else if(comp.type==ClassIDType.RectTransform){var d=Data(comp);if(d["m_AnchorMin"]==null){warnings.Add("pieza "+go.m_Name+": RectTransform sin campos");continue;}res["aMin"]=V2(d["m_AnchorMin"]);res["aMax"]=V2(d["m_AnchorMax"]);res["pos"]=V2(d["m_AnchoredPosition"]);res["size"]=V2(d["m_SizeDelta"]);res["pivot"]=V2(d["m_Pivot"]);res["scale"]=new JArray(d["m_LocalScale"]["x"]??d["m_LocalScale"]["X"],d["m_LocalScale"]["y"]??d["m_LocalScale"]["Y"]);}
   else if(comp.type==ClassIDType.MonoBehaviour){var d=Data(comp);if(d["m_Sprite"]!=null&&d["m_Color"]!=null){res["sprite"]=SpriteOf(comp,d["m_Sprite"]);res["color"]=Col(d["m_Color"]);res["imageType"]=d["m_Type"];res["enabled"]=d["m_Enabled"];}}
  }
  return res;
 }
 // Descendientes (preorden) con su ruta relativa ("A/B"): Unity identifica los bindings de hijos por CRC32 de esa ruta.
 static void Kids(AssetStudio.Object owner,GameObject go,string prefix,JArray list,Dictionary<uint,string> map,int depth)
 {
  if(depth>8)return;
  foreach(var cp in go.m_Components)
  {
   AssetStudio.Object comp;if(!cp.TryGet(out comp)||comp.type!=ClassIDType.RectTransform)continue;
   var d=Data(comp);var ch=d["m_Children"];if(ch==null)continue;
   foreach(var ptr in ch)
   {
    var tr=Resolve(comp,ptr);if(tr==null)continue;var td=Data(tr);var cgo=Resolve(tr,td["m_GameObject"]) as GameObject;if(cgo==null)continue;
    Animator an2;var cj=Base(tr,cgo,out an2);string path=prefix.Length==0?cgo.m_Name:prefix+"/"+cgo.m_Name;
    cj["path"]=path;var gd=Data(cgo);cj["active"]=gd["m_IsActive"]!=null?(JToken)gd["m_IsActive"]:(JToken)1;
    map[Crc(path)]=path;list.Add(cj);Kids(tr,cgo,path,list,map,depth+1);
   }
  }
 }
 // Prefab UI de una pieza (keyObject / hit / hold / transparency): rect + Image inicial + clip del primer Animator + hijos.
 // laneName: para controladores con varios clips (HoldNode: leftHold/DownHold/UpHold/RightHold) elige el del carril.
 static JObject Piece(AssetStudio.Object owner,JToken ptr,string[] laneNames)
 {
  var o=Resolve(owner,ptr);if(o==null)return null;
  GameObject go=o as GameObject;if(go==null){var comp=o as Component;if(comp!=null&&comp.m_GameObject.TryGet(out go)){}}
  if(go==null)throw new InvalidDataException("pieza sin GameObject: "+Id(o));
  Animator anim;var res=Base(owner,go,out anim);
  var kids=new JArray();var map=new Dictionary<uint,string>();Kids(owner,go,"",kids,map,0);if(kids.Count>0)res["children"]=kids;
  if(anim!=null)
  {
   AssetStudio.Object ctlObj;if(anim.m_Controller.TryGet(out ctlObj)){
    var cd=Data(ctlObj);var list=new List<AnimationClip>();
    foreach(var cptr in cd["m_AnimationClips"]){var ac=Resolve(ctlObj,cptr) as AnimationClip;if(ac!=null)list.Add(ac);}
    AnimationClip pick=null;if(list.Count==1)pick=list[0];else if(laneNames!=null)foreach(var n in laneNames){pick=list.FirstOrDefault(x=>string.Equals(x.m_Name,n,StringComparison.OrdinalIgnoreCase));if(pick!=null)break;}
    if(pick!=null)res["clip"]=ExportClip(pick,map);else if(list.Count>0)warnings.Add("controller "+ctlObj.m_PathID+": "+list.Count+" clips ("+string.Join(",",list.Select(x=>x.m_Name))+") y ninguno coincide con el carril");
   }
  }
  return res;
 }
 static JObject Sub(AssetStudio.Object owner,JToken info,string[] holdNames)
 {
  var r=new JObject{["head"]=SpriteOf(owner,info["head"]),["line"]=SpriteOf(owner,info["line"]),["tail"]=SpriteOf(owner,info["tail"]),["effect"]=Col(info["effect"])};
  r["hit"]=Piece(owner,info["hit"],null);r["hold"]=Piece(owner,info["hold"],holdNames);return r;
 }
 static void Main(string[] args)
 {
  try
  {
   var job=JObject.Parse(File.ReadAllText(args[0]));output=Path.GetFullPath(args[1]);Directory.CreateDirectory(output);string bundle=(string)job["bundle"],expected=(string)job["md5"];
   if(!string.IsNullOrEmpty(expected)&&Md5(File.ReadAllBytes(bundle))!=expected.ToLowerInvariant())throw new InvalidDataException("GamePad MD5 mismatch");
   manager=new AssetsManager();manager.LoadFiles(bundle);var template=new AssetsManager();template.LoadFiles(args[2]);
   trees=template.assetsFileList.SelectMany(f=>f.Objects).Where(o=>o.serializedType!=null&&o.serializedType.m_Type!=null&&o.serializedType.m_Type.m_Nodes!=null&&o.serializedType.m_Type.m_Nodes.Count>0).GroupBy(o=>o.type).ToDictionary(g=>g.Key,g=>g.First().serializedType.m_Type);
   var all=manager.assetsFileList.SelectMany(f=>f.Objects).ToArray();foreach(var tx in all.OfType<Texture2D>())PatchTexture(tx);
   MonoBehaviour cfgObj=null;JObject cfg=null;string kind=null;
   foreach(var mb in all.OfType<MonoBehaviour>()){if(mb.m_Name!="keyboard_note"&&mb.m_Name!="keyboard_effect")continue;var d=Data(mb);if(d["keyUIDict"]!=null){cfgObj=mb;cfg=d;kind="note";}else if(d["keyEffectDict"]!=null){cfgObj=mb;cfg=d;kind="effect";}}
   if(cfgObj==null)throw new InvalidDataException("KeyBoardNoteConfig/KeyBoardEffectConfig no encontrado");
   var result=new JObject{["version"]="6.0.6",["kind"]=kind,["converterVersion"]=2,["bundleMd5"]=string.IsNullOrEmpty(expected)?"":expected};
   string[] holdNames={"leftHold","DownHold","UpHold","RightHold"};
   var lanes=new JArray();
   if(kind=="note")
   {
    var dict=cfg["keyUIDict"];var ks=dict["m_keys"];var vs=dict["m_values"];
    for(int i=0;i<ks.Count();i++)
    {
     var v=vs[i];var lane=new JObject{["key"]=ks[i],["imgType"]=v["imgType"]};
     lane["keyObject"]=Piece(cfgObj,v["keyObject"],null);
     lane["normal"]=Sub(cfgObj,v["normal"],new[]{holdNames[(int)ks[i]%4],holdNames[(int)ks[i]%4]+"_Copy"});lane["transparency"]=Sub(cfgObj,v["transparency"],new[]{holdNames[(int)ks[i]%4],holdNames[(int)ks[i]%4]+"_Copy"});
     lanes.Add(lane);
    }
    result["headNoteSize"]=V2(cfg["headNoteSize"]);
   }
   else
   {
    var dict=cfg["keyEffectDict"];var ks=dict["m_keys"];var vs=dict["m_values"];
    for(int i=0;i<ks.Count();i++)
    {
     var v=vs[i];var lane=new JObject{["key"]=ks[i],["behindKeyboard"]=v["behindKeyboard"],["withKeyboardColor"]=v["withKeyboardColor"]};
     lane["hit"]=Piece(cfgObj,v["hit"],null);lane["hold"]=Piece(cfgObj,v["hold"],null);lane["transparency"]=Piece(cfgObj,v["transparency"],null);
     lanes.Add(lane);
    }
   }
   result["lanes"]=lanes;result["sprites"]=new JArray(spriteOut.Values);result["warnings"]=warnings;
   File.WriteAllText(Path.Combine(output,"gamepad.json"),result.ToString(Formatting.None));
   File.WriteAllText(Path.Combine(output,"result.json"),new JObject{["success"]=true,["kind"]=kind,["sprites"]=spriteOut.Count,["lanes"]=lanes.Count,["warnings"]=warnings}.ToString());
  }
  catch(Exception e){Directory.CreateDirectory(args[1]);File.WriteAllText(Path.Combine(args[1],"result.json"),new JObject{["success"]=false,["error"]=e.GetType().Name+": "+e.Message}.ToString());Console.Error.WriteLine(e.ToString());Environment.ExitCode=2;}
 }
}
