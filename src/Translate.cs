using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;

static class WorldTranslation {
 static readonly HttpClient http=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=524288};
 public class Segment { public string trans{get;set;} }
 public class Result { public Segment[] sentences{get;set;} }
 static readonly object gate=new object();
 static Dictionary<string,string> cache;
 static string cacheFile;
 public static async Task<string> Get(string text,string language,string folder,CancellationToken cancel){
  if(language!="ru"&&language!="en")throw new ArgumentException();
  var file=Path.Combine(folder,"translations.json");
  var key=language+"|"+text;
  lock(gate){
   if(cache==null||cacheFile!=file){
    cacheFile=file;
    try{cache=Data.Json().Deserialize<Dictionary<string,string>>(File.ReadAllText(file));}catch{cache=null;}
    if(cache==null)cache=new Dictionary<string,string>();
   }
   string hit;
   if(cache.TryGetValue(key,out hit)&&!String.IsNullOrWhiteSpace(hit))return hit;
  }
  var output=new StringBuilder();
  for(int start=0;start<text.Length;){
   cancel.ThrowIfCancellationRequested();
   int end=Math.Min(start+1100,text.Length);
   while(Encoding.UTF8.GetByteCount(text.Substring(start,end-start))>1700)end-=100;
   if(end<text.Length){
    int split=end;
    while(split>start+(end-start)/2&&!char.IsWhiteSpace(text[split-1])&&"。！？".IndexOf(text[split-1])<0)split--;
    if(split>start+(end-start)/2)end=split;
    if(char.IsHighSurrogate(text[end-1]))end--;
   }
   string part=text.Substring(start,end-start);
   start=end;
   if(String.IsNullOrWhiteSpace(part)){output.Append(part);continue;}
   string url="https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl="+language+"&dt=t&dj=1&q="+Uri.EscapeDataString(part.Trim());
   using(var response=await http.GetAsync(url,cancel).ConfigureAwait(false)){
    response.EnsureSuccessStatusCode();
    var parsed=Data.Json().Deserialize<Result>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    var value=String.Concat(parsed.sentences.Where(x=>x!=null).Select(x=>x.trans)).Trim();
    if(value.Length==0)throw new InvalidDataException();
    output.Append(part.Substring(0,part.Length-part.TrimStart().Length)).Append(value).Append(part.Substring(part.TrimEnd().Length));
   }
  }
  cancel.ThrowIfCancellationRequested();
  string result=output.ToString();
  lock(gate){
   if(file==cacheFile){
    if(cache.Count>=300)cache.Remove(cache.Keys.First());
    cache[key]=result;
    try{
     Directory.CreateDirectory(folder);
     File.WriteAllText(file+".tmp",Data.Json().Serialize(cache),Encoding.UTF8);
     if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);
    }catch(IOException){}catch(UnauthorizedAccessException){}
   }
  }
  return result;
 }
}
partial class VrcApp {
 CancellationTokenSource translation;
 void InitLanguages(){
  if(p.Language!="ru"&&p.Language!="en"&&p.Language!="original")p.Language="ru";
  foreach(var lang in new[]{"original","ru","en"}){
   string selected=lang;
   B(selected).Click+=(s,e)=>{
    if(current==null)return;
    p.Language=selected;Save();TranslateCard(current);
   };
  }
  win.Closed+=(s,e)=>{if(translation!=null)translation.Cancel();};
 }
 async void TranslateCard(World world){
  if(translation!=null){translation.Cancel();translation=null;}
  string source=world.Description;
  string lang=p.Language;
  foreach(var id in new[]{"original","ru","en"})StyleButton(B(id),lang==id);
  ShowDescription(source);
  Txt("translateStatus").Text="";
  if(string.IsNullOrWhiteSpace(source)||lang=="original"||testing)return;
  var request=new CancellationTokenSource();
  translation=request;
  Txt("translateStatus").Text="Переводим…";
  try{
   var result=await WorldTranslation.Get(source,lang,Path.GetDirectoryName(file),request.Token);
   if(translation!=request||world!=current)return;
   ShowDescription(result);
   Txt("translateStatus").Text="";
  }catch{
   if(translation==request&&world==current)Txt("translateStatus").Text="Нет перевода. Нажми язык ещё раз.";
  }finally{
   if(translation==request)translation=null;
   request.Dispose();
  }
 }
}

