using System;
using System.IO;
using System.Reflection;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Threading;
[assembly:AssemblyVersion("1.10.8.0")]
[assembly:AssemblyFileVersion("1.10.8.0")]
[assembly:AssemblyProduct("VRC Random")]
static class ProgramUpdate{
 const string Origin="https://raw.githubusercontent.com/Komarik22838/VRC-Random/main/";
 static readonly HttpClient client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(35),MaxResponseContentBufferSize=67108864};
 public static Version Current=Assembly.GetExecutingAssembly().GetName().Version;
 public class Info{public string version{get;set;} public string sha256{get;set;} public string signature{get;set;}}
 static Version Verify(Info m){
  if(m==null||!Regex.IsMatch(m.version,@"^\d+\.\d+\.\d+\.\d+$")||!Regex.IsMatch(m.sha256,"^[0-9A-F]{64}$"))throw new InvalidDataException();
  using(var rsa=new RSACryptoServiceProvider())
  using(var key=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("pub"))){
   rsa.PersistKeyInCsp=false;
   rsa.FromXmlString(key.ReadToEnd());
   if(!rsa.VerifyData(Encoding.ASCII.GetBytes("VRC-Random|"+m.version+"|"+m.sha256),"SHA256",Convert.FromBase64String(m.signature)))throw new InvalidDataException();
  }
  return new Version(m.version);
 }
 static string Hash(byte[] bytes){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","");}
 static void Install(Info m,byte[] bytes,string path){
  Version version=Verify(m);
  if(version<=AssemblyName.GetAssemblyName(path).Version||Hash(bytes)!=m.sha256)throw new InvalidDataException();
  var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   File.WriteAllBytes(temp,bytes);
   if(AssemblyName.GetAssemblyName(temp).Version!=version||Hash(File.ReadAllBytes(temp))!=m.sha256)throw new InvalidDataException();
   var retired=path+".retired-"+Hash(File.ReadAllBytes(path))+".tmp";
   if(File.Exists(retired))throw new IOException();
   File.Replace(temp,path,retired);
   try{File.Delete(retired);}catch(IOException){}catch(UnauthorizedAccessException){}
  }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 public static async Task Cleanup(){
  var path=Assembly.GetExecutingAssembly().Location;
  try{
   foreach(var f in Directory.GetFiles(Path.GetDirectoryName(path),Path.GetFileName(path)+".retired-*.tmp")){
    if(!Regex.IsMatch(f,Regex.Escape(path)+@"\.retired-[A-F0-9]{64}\.tmp$"))continue;
    if(!f.Equals(path+".retired-"+Hash(File.ReadAllBytes(f))+".tmp",StringComparison.OrdinalIgnoreCase))continue;
    if(AssemblyName.GetAssemblyName(f).Version>=Current)continue;
    for(int i=0;i<30 && File.Exists(f);i++){
     try{File.Delete(f);break;}catch(IOException){}catch(UnauthorizedAccessException){}
     await Task.Delay(200);
    }
   }
  }catch{}
 }
 public static Info Pending;
 public static void Restart(){
  var path=Assembly.GetExecutingAssembly().Location;
  if(Verify(Pending)<=Current||Hash(File.ReadAllBytes(path))!=Pending.sha256)throw new InvalidDataException();
  using(var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path,"--after-update"){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)})){
   if(child==null)throw new IOException();
  }
 }
 const string Api="https://api.github.com/repos/Komarik22838/VRC-Random/contents/latest.json?ref=main";
 public class ContentResult{public string content{get;set;}}
 static async Task<Info> Fetch(bool api){
  var url=(api?Api+"&":Origin+"latest.json?")+"check="+DateTime.UtcNow.Ticks;
  using(var request=new HttpRequestMessage(HttpMethod.Get,url))
  using(var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(10))){
   request.Headers.UserAgent.ParseAdd("VRC-Random/"+Current.ToString(3));
   request.Headers.CacheControl=new System.Net.Http.Headers.CacheControlHeaderValue{NoCache=true};
   using(var response=await client.SendAsync(request,timeout.Token)){
    response.EnsureSuccessStatusCode();
    var json=await response.Content.ReadAsStringAsync();
    if(json.Length>16000)throw new InvalidDataException();
    if(api)json=Encoding.UTF8.GetString(Convert.FromBase64String(Data.Json().Deserialize<ContentResult>(json).content));
    var info=Data.Json().Deserialize<Info>(json);
    Verify(info);
    return info;
   }
  }
 }
 static Info Newest(Info info){
  if(Pending!=null && Verify(Pending)>Verify(info))return Pending;
  return info;
 }
 public static async Task<string> Check(Action<Version> latest=null){
  try{
   Info info;
   try{info=await Fetch(true);}
   catch{info=null;}
   if(info==null)info=await Fetch(false);
   info=Newest(info);
   var version=Verify(info);
   if(version<Current){
    info=Newest(await Fetch(false));
    version=Verify(info);
    if(version<Current)return "GitHub вернул устаревшие данные. Повтори проверку позже.";
   }
   var target=Assembly.GetExecutingAssembly().Location;
   string v=version.ToString(3);
   if(latest!=null)latest(version);
   if(version==Current)return "";

   if(AssemblyName.GetAssemblyName(target).Version<version){
    var bytes=await client.GetByteArrayAsync(Origin+"VRC-Random.exe?sha256="+info.sha256);
    await Task.Run(()=>Install(info,bytes,target));
   }
   if(Hash(File.ReadAllBytes(target))!=info.sha256)throw new InvalidDataException();
   Pending=info;
   return "Версия "+v+" готова к перезапуску";
  }catch(HttpRequestException){return "Не удалось получить версию с GitHub";}
   catch(TaskCanceledException){return "GitHub не ответил вовремя";}
   catch(UnauthorizedAccessException){return "Нет доступа для обновления файла";}
   catch(InvalidDataException){return "Обновление не прошло проверку";}
   catch(IOException){return "Не удалось заменить файл приложения";}
   catch{return "Не удалось проверить обновление";}
 }
#if CHECKS
 public static void Test(){
  var m=Data.Json().Deserialize<Info>(File.ReadAllText("feed/latest.json"));
  var b=File.ReadAllBytes("feed/VRC-Random.exe");
  string dest=Path.GetFullPath("install-"+Guid.NewGuid().ToString("N")+".exe");
  File.Copy("../../outputs/VRC Random.exe",dest,true);
  var old=Hash(File.ReadAllBytes(dest));
  if(Verify(m)!=Current)throw new Exception("version");
  b[50]^=1;bool rejected=false;
  try{Install(m,b,dest);}catch(InvalidDataException){rejected=true;}
  if(!rejected||Hash(File.ReadAllBytes(dest))!=old)throw new Exception("bad hash");
  b[50]^=1;Install(m,b,dest);
  if(Hash(File.ReadAllBytes(dest))!=m.sha256||File.Exists(dest+".previous"))throw new Exception("replacement");
  File.Delete(dest);
  Pending=m;
  if(Newest(Data.Json().Deserialize<Info>(File.ReadAllText("feed/latest.json.bak")))!=m)throw new Exception("stale manifest");
  Pending=null;
  m.version="2.0.0.0";rejected=false;
  try{Verify(m);}catch(InvalidDataException){rejected=true;}
  if(!rejected)throw new Exception("unsigned");
 }
#endif
}
partial class VrcApp {
 void ShowVersion(Version version){
  Txt("latest").Text=version.ToString(3);
  var button=B("updateApp");
  if(version>ProgramUpdate.Current){
   button.Background=System.Windows.Media.Brushes.White;
   button.Foreground=System.Windows.Media.Brushes.Black;
  }else{
   button.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
   button.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
  }
 }
 void ReleaseStatus(string text){
  Txt("release").Text=text;
  Txt("release").Visibility=String.IsNullOrEmpty(text)?System.Windows.Visibility.Collapsed:System.Windows.Visibility.Visible;
 }
 void RestartUpdated(){
  try{ReleaseStatus("Перезапускаем VRC Random…");ProgramUpdate.Restart();win.Close();}
  catch{ReleaseStatus("Не удалось перезапустить. Открой VRC Random вручную.");}
 }
 bool checkingVersion, restartRequested;
 DispatcherTimer versionTimer=new DispatcherTimer();
 async void CheckProgram(bool manual=false){

  if(manual){
   if(restartRequested)return;
   restartRequested=true;
   B("updateApp").IsEnabled=false;
   ReleaseStatus("Проверяем обновление…");
  }
  if(checkingVersion)return;
  if(ProgramUpdate.Pending!=null && manual){
   try{RestartUpdated();}
   finally{restartRequested=false;B("updateApp").IsEnabled=true;}
   return;
  }
  checkingVersion=true;
  Txt("latest").Text="…";
  if(!manual)ReleaseStatus("");
  try{
   var status=await ProgramUpdate.Check(v=>{
    ShowVersion(v);
    if(v>ProgramUpdate.Current)ReleaseStatus("Скачиваем и проверяем обновление…");
   });
   ReleaseStatus(status);
   if(restartRequested && ProgramUpdate.Pending!=null && win.IsVisible)RestartUpdated();
  }finally{
   if(Txt("latest").Text=="…"){
    if(ProgramUpdate.Pending!=null)ShowVersion(new Version(ProgramUpdate.Pending.version));
    else {ShowVersion(ProgramUpdate.Current);Txt("latest").Text="Неизвестна";}
   }
   checkingVersion=false;restartRequested=false;B("updateApp").IsEnabled=true;
  }
 }
}















