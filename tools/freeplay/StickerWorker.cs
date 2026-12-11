using System;using System.IO;using System.Linq;using System.Text;using System.Security.Cryptography;
using AssetStudio;using Newtonsoft.Json;using Newtonsoft.Json.Linq;using SixLabors.ImageSharp;using SixLabors.ImageSharp.PixelFormats;
// Sticker converter (android_sticker_* bundles, CDN mtools/beatmusic/animation/<name>, md5 de emoticon/list asset.android).
// Cada bundle = prefab "emoji_prefab" (RectTransform + CanvasRenderer + Image) + Sprite + AudioClip emoji_sound (ShowEmoticonComponent.LoadEmojiObj + EmoticonAnimHandler.OnPlaySound).
// Exe aparte (como EntryEffectWorker) para no tocar la cache de packs de canciones. Solo lee objetos serializados.
// Args: bundle outDir [md5]. Salida: sticker.json {width,height,scaleX,scaleY,posX,posY,pivotX,pivotY,sprite,audio} + sticker.png + sticker.wav + result.json.
class StickerWorker
{
 static string Hash(byte[] b){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
 static void Main(string[] args)
 {
  try
  {
   string bundle=args[0],output=Path.GetFullPath(args[1]);Directory.CreateDirectory(output);
   if(args.Length>2&&!string.IsNullOrEmpty(args[2])){string md5;using(var m=MD5.Create())md5=BitConverter.ToString(m.ComputeHash(File.ReadAllBytes(bundle))).Replace("-","").ToLowerInvariant();if(md5!=args[2].ToLowerInvariant())throw new InvalidDataException("Sticker MD5 mismatch");}
   var manager=new AssetsManager();manager.LoadFiles(bundle);
   var all=manager.assetsFileList.SelectMany(f=>f.Objects).ToArray();
   var rt=all.OfType<RectTransform>().FirstOrDefault();Sprite sp=all.OfType<Sprite>().FirstOrDefault();AudioClip clip=all.OfType<AudioClip>().FirstOrDefault();
   if(rt==null||sp==null)throw new InvalidDataException("sticker sin RectTransform/Sprite");
   // RectTransform serializado: m_GameObject PPtr(12) rot(16) pos(12) scale(12) children[int n + n*12] father PPtr(12) anchorMin anchorMax anchoredPos sizeDelta pivot (2 floats c/u)
   byte[] raw=rt.GetRawData();int nch=BitConverter.ToInt32(raw,52);int q=56+nch*12+12;float[] rv=new float[10];for(int i=0;i<10;i++)rv[i]=BitConverter.ToSingle(raw,q+i*4);
   var res=new JObject{["kind"]="sticker",["width"]=rv[6],["height"]=rv[7],["scaleX"]=rt.m_LocalScale.X,["scaleY"]=rt.m_LocalScale.Y,["posX"]=rv[4],["posY"]=rv[5],["pivotX"]=rv[8],["pivotY"]=rv[9],["spriteName"]=sp.m_Name};
   using(var img=sp.GetImage()){if(img==null)throw new InvalidDataException("Sprite decoder failed");int w=(int)Math.Ceiling(sp.m_Rect.width),h=(int)Math.Ceiling(sp.m_Rect.height);var off=sp.m_RD.textureRectOffset;int x0=(int)Math.Floor(off.X),top=h-img.Height-(int)Math.Floor(off.Y);
    using(var padded=new Image<Bgra32>(w,h)){for(int yy=0;yy<img.Height;yy++)for(int xx=0;xx<img.Width;xx++)if(xx+x0>=0&&xx+x0<w&&yy+top>=0&&yy+top<h)padded[xx+x0,yy+top]=img[xx,yy];padded.SaveAsPng(Path.Combine(output,"sticker.png"));}
    res["spriteW"]=w;res["spriteH"]=h;res["ppu"]=sp.m_PixelsToUnits;}
   res["sprite"]="sticker.png";
   if(clip!=null){byte[] wav=new AudioClipConverter(clip).ConvertToWav();if(wav!=null&&wav.Length>0){File.WriteAllBytes(Path.Combine(output,"sticker.wav"),wav);res["audio"]="sticker.wav";}}
   File.WriteAllText(Path.Combine(output,"sticker.json"),res.ToString(Formatting.None));
   File.WriteAllText(Path.Combine(output,"result.json"),new JObject{["success"]=true,["sha256"]=Hash(File.ReadAllBytes(Path.Combine(output,"sticker.png")))}.ToString());
  }
  catch(Exception e){Directory.CreateDirectory(args[1]);File.WriteAllText(Path.Combine(args[1],"result.json"),new JObject{["success"]=false,["error"]=e.GetType().Name+": "+e.Message}.ToString());Console.Error.WriteLine(e.ToString());Environment.ExitCode=2;}
 }
}
