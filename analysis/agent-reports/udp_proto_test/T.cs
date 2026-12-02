using System; using System.IO; using BBPC.UnityRuntime;
class T { static string Hex(byte[] b){var s=new System.Text.StringBuilder();foreach(var x in b)s.Append(x.ToString("x2"));return s.ToString();}
 static byte[] B(string h){var r=new byte[h.Length/2];for(int i=0;i<r.Length;i++)r[i]=Convert.ToByte(h.Substring(i*2,2),16);return r;}
 static int Main(string[] a){ int ok=0,bad=0,err=0; var types=new System.Collections.Generic.Dictionary<string,int>();
  foreach(var l in File.ReadAllLines(a[0])){ var p=l.Split(' '); var raw=B(p[1]);
   try{ var pk=RoomUdpPacket.Parse(raw); var re=pk.Serialize(); string k=p[0]+" t"+pk.Type;
     if(Hex(re)==p[1]){ok++; types[k+" ok"]=(types.ContainsKey(k+" ok")?types[k+" ok"]:0)+1;} else { bad++; types[k+" BAD"]=(types.ContainsKey(k+" BAD")?types[k+" BAD"]:0)+1; if(bad<4)Console.WriteLine("BAD "+p[1]+"\n    "+Hex(re)); } }
   catch(Exception e){err++; if(err<3)Console.WriteLine("ERR "+e.Message+" "+p[1]);} }
  Console.WriteLine("ok="+ok+" bad="+bad+" err="+err); foreach(var kv in types)Console.WriteLine(kv.Key+" "+kv.Value); return bad+err==0?0:1; } }
