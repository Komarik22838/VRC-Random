using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Text;
using System.Net.Http;
using System.Threading.Tasks;
using System.Reflection;
using System.Linq;
public static partial class Data {
 static readonly int[] links=new int[223001];
 static readonly Random pick=new Random();
 static void ReadLinks(){
  using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("links"))
  using(var gz=new GZipStream(stream,CompressionMode.Decompress))
  using(var reader=new BinaryReader(gz)){
   for(int i=0;i<links.Length;i++){
    links[i]=reader.ReadInt32();
    if(links[i]<=0||i>0&&links[i]<=links[i-1])throw new InvalidDataException();
   }
  }
 }
 public static int SnapshotTotal,SnapshotPC,SnapshotEligible;
 static HashSet<string> excluded=new HashSet<string>();
 public static int MakeMask(string tags){
  int value=0;
  for(int i=0;i<Keys.Length;i++)if(Keys[i].Split(',').All(k=>tags.Contains(k)))value|=1<<i;
  return value;
 }
 static bool Excluded(World w){
  if(excluded.Contains(w.Id))return true;
  string tags=w.Tags??"";
  return tags.Contains("content_adult")||tags.Contains("content_sex")||tags.Contains("18+")||tags.Contains("nsfw")||tags.Contains("18plus");
 }
 static readonly HttpClient details=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(6),MaxResponseContentBufferSize=1048576};
 public static async Task Describe(World w){
  if(w.Name!=w.Id&&!String.IsNullOrWhiteSpace(w.Description))return;
  try{
   string body=Json().Serialize(new {world_id=w.Id});
   using(var resp=await details.PostAsync("https://api.vrclist.com/worlds/id-convert",new StringContent(body,Encoding.UTF8,"application/json"))){
    resp.EnsureSuccessStatusCode();
    var obj=Json().Deserialize<Dictionary<string,object>>(await resp.Content.ReadAsStringAsync());
    long id;
    if(obj.ContainsKey("id")&&long.TryParse(Convert.ToString(obj["id"]),out id)&&id>0){
     var full=await FromVrcList(id.ToString());
     if(full!=null&&full.Id==w.Id){
      w.Name=full.Name;w.Author=full.Author;w.Image=full.Image;
      if(!String.IsNullOrWhiteSpace(full.Description)){w.Description=full.Description;return;}
     }
    }
   }
  }catch{}
  if(w.Row<0)return;
  // A changed snapshot can shift the row. Accept a title only when its UUID matches.
  try{
   var raw=await details.GetByteArrayAsync("https://worldsearch.hiina.space/data/meta/"+(w.Row/32)+".bin?v="+Version);
   using(var ms=new MemoryStream(raw))
   using(var stream=raw.Length>2&&raw[0]==31&&raw[1]==139?(Stream)new GZipStream(ms,CompressionMode.Decompress):ms)
   using(var sr=new StreamReader(stream)){
    var m=Json().Deserialize<Dictionary<string,object>>(sr.ReadToEnd());
    int i=w.Row%32;
    if("wrld_"+((System.Collections.IList)m["id"])[i]==w.Id){
     if(w.Name==w.Id){
      w.Name=Convert.ToString(((System.Collections.IList)m["n"])[i]);
      w.Author=Convert.ToString(((System.Collections.IList)m["an"])[i]);
     }
     w.Description=Convert.ToString(((System.Collections.IList)m["d"])[i]).Trim();
    }
   }
  }catch{}
 }
}



