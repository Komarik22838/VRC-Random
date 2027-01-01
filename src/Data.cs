using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Net.Http;
using System.Threading.Tasks;

public class World {
 public string Id,Name,Author,Image,Tags,Published;
 [ScriptIgnore] public string Description;
 public long? Faves;
 public int Row=-1,Mask=-1;
 public double? Size;
 public string Url {get{return "https://vrchat.com/home/world/"+Id;}}
 public string Launch(string region,int num){
  if(!Data.Regions.Contains(region)||Data.IdOf(Id)!=Id||String.IsNullOrEmpty(Id)||num<0||num>99999)throw new ArgumentException();
  return "vrchat://launch?ref=vrclist_web&id="+Id+":"+num.ToString("D5")+"~region("+region+")&attach=1";
 }
}
public class Prefs {
 public int Region=0, MaxSizeMb=0;
 // Versions up to 1.4 stored the selected button index.
 public int Limit { set { int[] legacy={0,50,100,200,300,500}; MaxSizeMb=value>=0&&value<legacy.Length?legacy[value]:0; } }
 public long Min=0;
 public string Language="ru";
 public bool Unique=true;
 public List<int> Categories=new List<int>(),ExcludedCategories=new List<int>();
 public List<World> History=new List<World>(), Blocked=new List<World>();
 public bool Matches(World w){
  if(Blocked.Any(x=>x.Id==w.Id)||Unique&&History.Any(x=>x.Id==w.Id))return false;
  return Filter(w);
 }
 public bool Filter(World w){
  if(MaxSizeMb>0&&w.Size.HasValue&&w.Size.Value>MaxSizeMb||Min>0&&(!w.Faves.HasValue||w.Faves.Value<Min))return false;
  if(Categories.Count==0&&ExcludedCategories.Count==0)return true;
  if(w.Mask<0)w.Mask=Data.MakeMask(w.Tags);
  foreach(var i in ExcludedCategories)if((w.Mask&(1<<i))!=0)return false;
  foreach(var i in Categories)if((w.Mask&(1<<i))==0)return false;
  return true;
 }
}
public static partial class Data {
 public static readonly string[] Regions={"eu","us","use","jp"};

 public static readonly string[] Keys={"game","horror","hangout","chill","exploration","avatar","music,dance","scenic","puzzle"};
 public static readonly string[] Names={"Игры","Хорроры","Общение","Отдых","Исследование","Аватары","Музыка и танцы","Пейзажи","Головоломки"};
 static readonly HttpClient http=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(22),MaxResponseContentBufferSize=8388608};
 static Data(){http.DefaultRequestHeaders.UserAgent.ParseAdd("VRC-Random/1.10");}
 public static string IdOf(string input){
  var m=Regex.Match((input??"").Trim(),@"^(?:https://(?:www\.)?vrchat\.com/(?:home/world/|home/launch\?worldId=))?(wrld_[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12})(?:[/?&#].*)?$",RegexOptions.IgnoreCase);
  return m.Success?m.Groups[1].Value.ToLowerInvariant():null;
 }
 public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=16777216};}
 public static List<World> Parse(string s){
  var result=new List<World>();
  foreach(var row in Json().Deserialize<List<Dictionary<string,object>>>(s)){
   Func<string,string> get=k=>row.ContainsKey(k)?Convert.ToString(row[k],CultureInfo.InvariantCulture):"";
   string id=IdOf(get("world_id"));
   if(id==null||get("deleted")=="1"||!get("unityPackages").Contains("standalonewindows"))continue;
   World w=new World{Description=get("description").Trim(),Published=get("publicationDate"),Id=id,Name=get("name"),Author=get("authorName"),Image=get("thumbnailImageUrl"),Tags=get("tags").ToLowerInvariant().Replace("author_tag_","")};
   long n;double mb;
   if(long.TryParse(get("vrchat_faves"),out n)&&n>=0)w.Faves=n;
   if(double.TryParse(get("filesize_mb"),NumberStyles.Float,CultureInfo.InvariantCulture,out mb)&&mb>0)w.Size=mb;
   else if(long.TryParse(get("filesize"),out n)&&n>0)w.Size=n/1048576d;
   result.Add(w);
  }
  return result.GroupBy(x=>x.Id).Select(x=>x.First()).ToList();
 }
 static readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VRC Random");
 static readonly string folder=Path.Combine(root,"Catalog"), database=Path.Combine(root,"worlds.jsonl");
 static readonly System.Threading.SemaphoreSlim gate=new System.Threading.SemaphoreSlim(1);
 static DateTime next=DateTime.MinValue;
 public static bool Paused,DiskError;
 static Dictionary<string,World> index=new Dictionary<string,World>();
 static HashSet<string> refreshed=new HashSet<string>();
 public static int Count{get{return index.Count;}}
 static string Tags(List<int> cats){return String.Join(",",cats.OrderBy(i=>i).Select(i=>Keys[i]));}
 static bool Merge(Dictionary<string,World> table,World w,bool overwrite){
  if(Excluded(w))return false;
  World old;
  if(table.TryGetValue(w.Id,out old)){
   if(old.Row>=0){
    if(String.IsNullOrEmpty(old.Name)||old.Name==old.Id){old.Name=w.Name;old.Author=w.Author;old.Image=w.Image;}
    if(!String.IsNullOrWhiteSpace(w.Description))old.Description=w.Description;
    return false;
   }
   if(!overwrite)return false;
   w.Faves=w.Faves??old.Faves;w.Size=w.Size??old.Size;
   if(old.Faves==w.Faves&&old.Size==w.Size&&old.Name==w.Name&&old.Author==w.Author&&old.Image==w.Image&&old.Tags==w.Tags)return false;
  }
  table[w.Id]=w;return true;
 }
 static void Append(IEnumerable<World> rows){
  try{
   var json=Json();
   Directory.CreateDirectory(root);
   using(var output=new StreamWriter(database,true,new UTF8Encoding(false))){
    foreach(var w in rows)output.WriteLine(json.Serialize(w));
   }
  }catch{DiskError=true;}
 }
 public static async Task Open(){
  var extras=await Task.Run(()=>{
   var table=new Dictionary<string,World>();var json=Json();
   if(File.Exists(database)){
    try{
     foreach(var line in File.ReadLines(database)){
      try{var w=json.Deserialize<World>(line);if(w!=null&&w.Id!=null&&IdOf(w.Id)==w.Id&&w.Tags!=null)table[w.Id]=w;}catch{DiskError=true;}
     }
    }catch{DiskError=true;}
   }
   if(Directory.Exists(folder)){
    var imported=new List<World>();
    foreach(string path in Directory.GetFiles(folder,"*.json")){
     try{foreach(var w in Parse(File.ReadAllText(path)))if(Merge(table,w,false))imported.Add(w);}catch{}
    }
    if(imported.Count>0)Append(imported);
   }
   ReadLinks();
   return table;
  });
  var baseline=await Task.Run(()=>ReadBest(ActiveFile));
  Activate(baseline,extras);
 }
 // Page zero of the normal public search plus fresh batches from World Picker.
 public static async Task<int> Batch(string tags,string sort,int votes){
  bool single=sort=="map";
  bool random=sort=="random"||single;
  string key=sort+"_"+tags;
  await gate.WaitAsync();
  try{
   if(!random&&refreshed.Contains(key))return 0;
   string path=Path.Combine(folder,key+".json");
   if(!random&&File.Exists(path)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(path)<TimeSpan.FromHours(24)){
    refreshed.Add(key);return 0;
   }
   if(Paused&&DateTime.UtcNow<next)throw new HttpRequestException("429");
   Paused=false;
   var delay=next-DateTime.UtcNow;
   if(delay.TotalMilliseconds>0)await Task.Delay(delay);
   next=DateTime.UtcNow.AddSeconds(2);
   var json=Json();
   string body=single?json.Serialize(new {id=links[pick.Next(links.Length)].ToString()}):random?json.Serialize(new {votes=votes,faves=0,size=0,capacity=0,from="",to="",tags=tags,exclude_tags="",visited=false,quest=false}):json.Serialize(new {name_author_id="",tags=tags,sort=sort,page=0});
   using(var response=await http.PostAsync("https://api.vrclist.com/worlds/"+(single?"single":random?"random":"search"),new StringContent(body,Encoding.UTF8,"application/json"))){
    if((int)response.StatusCode==429){
     Paused=true;next=DateTime.UtcNow.AddMinutes(10);
     if(response.Headers.RetryAfter!=null&&response.Headers.RetryAfter.Delta.HasValue&&DateTime.UtcNow+response.Headers.RetryAfter.Delta.Value>next)next=DateTime.UtcNow+response.Headers.RetryAfter.Delta.Value;
    }
    response.EnsureSuccessStatusCode();
    var raw=await response.Content.ReadAsStringAsync();
    var list=Parse(single?"["+raw+"]":raw);
    int before=Count;
    var changed=list.Where(w=>Merge(index,w,true)).ToList();
    if(changed.Count>0)Append(changed);
    if(!random){
     refreshed.Add(key);
     try{Directory.CreateDirectory(folder);File.WriteAllText(path,raw);}catch{DiskError=true;}
    }
    return Count-before;
   }
  }finally{gate.Release();}
 }
 public class Result{
  public List<World> Worlds=new List<World>();
  public int Examined,Errors;
 }
 public static Result Pool(Prefs p,World current){
  var skip=new HashSet<string>(p.Blocked.Select(w=>w.Id));
  if(p.Unique)skip.UnionWith(p.History.Select(w=>w.Id));
  if(current!=null)skip.Add(current.Id);
  return new Result{Examined=Count,Worlds=index.Values.Where(w=>!skip.Contains(w.Id)&&p.Filter(w)).ToList()};
 }
 public static async Task Expand(Prefs p,int rounds,Action<int> refresh,Func<bool> active){
  int errors=0;
  for(int n=0;n<rounds&&active();n++){
   string tag=Tags(p.Categories);
   bool broad=n%4==0;
   try{
    if(n%8==4)await Batch("","map",0);
    else await Batch(broad?"":tag,"random",n%4==2&&p.Min>0?1:0);
    errors=0;
   }catch{if(Paused||++errors>=2)throw;}
   refresh(n+1);
  }
 }
 public static async Task<Result> Search(Prefs p,World current,Action<int> progress){
  var result=Pool(p,current);
  if(result.Worlds.Count>0)return result;
  string tags=Tags(p.Categories);
  int errors=0;
  for(int i=0;i<6;i++){
   progress(i+1);
   try{await Batch(tags,i==0?"favorites":i==1?"votes-all":"random",p.Min>0&&i%2==1?1:0);}
   catch{if(Paused||++errors>=2)break;continue;}
   result=Pool(p,current);
   if(result.Worlds.Count>0&&i>=1)break;
  }
  result.Errors=errors;
  return result;
 }
 public static async Task<World> FromVrcList(string id){
  if(!Regex.IsMatch(id,@"^[0-9]{1,12}$"))return null;
  using(var r=await http.PostAsync("https://api.vrclist.com/worlds/single",new StringContent(Json().Serialize(new{id=id}),Encoding.UTF8,"application/json"))){
   r.EnsureSuccessStatusCode();
   return Parse("["+(await r.Content.ReadAsStringAsync())+"]").FirstOrDefault();
  }
 }
 public static async Task<byte[]> Cover(string url){
  Uri uri;
  if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||uri.Scheme!="https"||uri.Host!="thumbnails.vrclist.com"||!uri.IsDefaultPort)throw new ArgumentException();
  return await http.GetByteArrayAsync(uri);
 }
 public static void Write(string file,Prefs p){
  Directory.CreateDirectory(Path.GetDirectoryName(file));
  File.WriteAllText(file+".tmp",Json().Serialize(p),Encoding.UTF8);
  if(File.Exists(file)) File.Replace(file+".tmp",file,file+".bak");else File.Move(file+".tmp",file);
 }
}















