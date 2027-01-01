using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using System.Text;
using System.Reflection;

public static partial class Data {
 public const long BuiltIn=1798368871;
 public static long Version=BuiltIn;
 public static string Date="27.12.2026";
 public static bool UsingBackup;
 static string ActiveFile {get{return Path.Combine(root,"worlds-v2.gz");}}
 static HttpClient feed=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(28),MaxResponseContentBufferSize=32*1024*1024};
 const string origin="https://worldsearch.hiina.space/data/";
 public class Column {public string name,dtype; public int len,off,bytes;}
 public class Core { public string file; public Column[] columns; }
 public class Manifest { public long version;public int n,flagTags,sizeUnit,metaChunk;public string snapshot;public Core core;public Dictionary<string,string[]> tagGroups; }
 static void Check(bool ok){if(!ok)throw new InvalidDataException("Неверный формат каталога");}
 static byte[] Unzip(byte[] input,int max){
  if(input.Length<2||input[0]!=31||input[1]!=139){Check(input.Length<=max);return input;}
  using(var gz=new GZipStream(new MemoryStream(input),CompressionMode.Decompress))
  using(var output=new MemoryStream()){
   var buf=new byte[65536];int n;
   while((n=gz.Read(buf,0,buf.Length))>0){Check(output.Length+n<=max);output.Write(buf,0,n);}
   var plain=output.ToArray();Check(BitConverter.ToUInt32(input,input.Length-4)==plain.Length);return plain;
  }
 }
 static Manifest ReadManifest(byte[] bytes){
  var m=Json().Deserialize<Manifest>(Encoding.UTF8.GetString(bytes));
  Check(m.n>=150000&&m.n<=800000&&m.flagTags==8&&m.sizeUnit==1024&&m.metaChunk==32&&m.core.file=="core.bin"&&m.version>=BuiltIn);
  DateTime.ParseExact(m.snapshot,"yyyy-MM-dd",CultureInfo.InvariantCulture);
  return m;
 }
 static async Task<Manifest> Live(){
  return ReadManifest(await feed.GetByteArrayAsync(origin+"manifest.json").ConfigureAwait(false));
 }
 static uint[] Values(byte[] bytes,int off,int n,int size){
  Check(n>=0&&n<=5000000&&off>=0&&(long)off+n*size<=bytes.Length);
  uint[] v=new uint[n];
  for(int j=0;j<size;j++)for(int i=0;i<n;i++)v[i]|=(uint)bytes[off+j*n+i]<<(8*j);
  return v;
 }
 static uint[] Field(Manifest m,byte[] bytes,string key,int width){
  var col=m.core.columns.Single(x=>x.name==key);
  Check(col.dtype=="uint"+(width*8)&&col.bytes==col.len*width&&(key=="tagids"||col.len==m.n));
  return Values(bytes,col.off,col.len,width);
 }
 static async Task<byte[]> Build(Manifest m,Func<string,Task<byte[]>> get,Action<int> progress){
  var core=Unzip(await get("core.bin"),32000000);
  var pc=Field(m,core,"pc",4);var fav=Field(m,core,"fav",4);var plat=Field(m,core,"plat",1);
  var cnt=Field(m,core,"tagcnt",1);var codes=Field(m,core,"tagids",2);var flags=Field(m,core,"flags",1);
  var rare=Unzip(await get("tags_rare.bin"),12000000);
  int n=m.n;var rc=Values(rare,0,n,1);
  var ri=Values(rare,n,(rare.Length-n)/2,2);
  var all=Json().Deserialize<object[][]>(Encoding.UTF8.GetString(Unzip(await get("tags_all.bin"),12000000)));
  var keys=new[]{"game","horror","hangout","chill","exploration","avatar","music","scenic","puzzle","dance"};
  var lookup=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  for(int k=0;k<keys.Length;k++){
   string[] group;
   if(!m.tagGroups.TryGetValue(keys[k],out group))group=new[]{keys[k]};
   foreach(var tag in group)lookup[tag]=1<<k;
  }
  foreach(var tag in new[]{"content_adult","content_adult_","content_sex","18+","nsfw","adultonly","18plus"})lookup[tag]=2048;
  var bits=new int[all.Length];
  for(int i=0;i<all.Length;i++)lookup.TryGetValue((string)all[i][0],out bits[i]);
  var ids=new Guid[n];var seen=new HashSet<Guid>();
  for(int part=0;part<256;part++){
   string prefix=part.ToString("x2");
   var content=Unzip(await get("ids/"+prefix+".bin"),4000000);
   var section=Json().Deserialize<Dictionary<string,int>>(Encoding.UTF8.GetString(content));
   foreach(var pair in section){
    Guid id=Guid.ParseExact(pair.Key,"D");
    Check(pair.Key.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&pair.Value>=0&&pair.Value<n&&ids[pair.Value]==Guid.Empty&&id!=Guid.Empty&&seen.Add(id));
    ids[pair.Value]=id;
   }
   progress(part+1);
  }
  Check(seen.Count==n);
  using(var ms=new MemoryStream()){
   using(var writer=new BinaryWriter(ms,Encoding.UTF8,true)){
    writer.Write(n);int c=0,r=0,eligible=0;
    for(int i=0;i<n;i++){
     int mask=(plat[i]&1)!=0?1024:0;
     for(int k=0;k<8;k++)if((flags[i]&(1<<k))!=0)mask|=bits[k];
     for(int k=0;k<cnt[i];k++)mask|=bits[codes[c++]];
     for(int k=0;k<rc[i];k++)mask|=bits[ri[r++]];
     if((mask&3072)==1024)eligible++;
     writer.Write(ids[i].ToByteArray());writer.Write(fav[i]);writer.Write(pc[i]);writer.Write((ushort)mask);
    }
    Check(c==codes.Length&&r==ri.Length&&eligible>n*0.7);
   }
   return ms.ToArray();
  }
 }
 class Snapshot {
  public string Date;public long Version;public int Total,PC,Eligible;
  public Dictionary<string,World> Worlds=new Dictionary<string,World>();
  public HashSet<string> Exclude=new HashSet<string>();
 }
 static Snapshot DecodeSnapshot(byte[] data,long version,string date){
  Check(version>=BuiltIn);
  var result=new Snapshot{Date=DateTime.ParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture).ToString("dd.MM.yyyy"),Version=version};
  var labels=new string[512];
  for(int m=0;m<512;m++)labels[m]=String.Join(",",Keys.Where((k,i)=>(m&(1<<i))!=0));
  using(var reader=new BinaryReader(new MemoryStream(data))){
   int n=reader.ReadInt32();Check(n>=150000&&n<=800000&&data.Length==4+26*n);result.Total=n;
   for(int i=0;i<n;i++){
    string id="wrld_"+new Guid(reader.ReadBytes(16)).ToString();
    uint fav=reader.ReadUInt32(),size=reader.ReadUInt32();int flags=reader.ReadUInt16();
    if((flags&1024)!=0)result.PC++;
    if((flags&3072)!=1024){result.Exclude.Add(id);continue;}
    int mask=flags&511;if((flags&512)==0)mask&=~64;
    var w=new World{Id=id,Name=id,Row=i,Mask=mask,Tags=labels[mask],Faves=fav};
    if(size!=uint.MaxValue&&size!=0)w.Size=size/1024.0;
    result.Worlds.Add(id,w);
   }
   result.Eligible=result.Worlds.Count;Check(result.Eligible+result.Exclude.Count==n&&result.Eligible>n*0.7);
  }
  return result;
 }
 static void Activate(Snapshot data,Dictionary<string,World> extras){
  excluded=data.Exclude;
  foreach(var w in extras.Values){
   if(w.Row>=0||Excluded(w))continue;
   World match;
   if(data.Worlds.TryGetValue(w.Id,out match)){match.Name=w.Name;match.Image=w.Image;match.Author=w.Author;}
   else data.Worlds.Add(w.Id,w);
  }
  SnapshotTotal=data.Total; SnapshotPC=data.PC;SnapshotEligible=data.Eligible;
  Version=data.Version;Date=data.Date;index=data.Worlds;
 }
 static Snapshot ReadSaved(string path){
  Check(new FileInfo(path).Length<32000000);
  using(var reader=new BinaryReader(new MemoryStream(Unzip(File.ReadAllBytes(path),26000000)))){
   Check(reader.ReadInt32()==142385);
   long version=reader.ReadInt64();string date=reader.ReadString();
   return DecodeSnapshot(reader.ReadBytes((int)(reader.BaseStream.Length-reader.BaseStream.Position)),version,date);
  }
 }
 static Snapshot Commit(string path,Manifest m,byte[] data){
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  var tmp=path+".part";
  using(var gz=new GZipStream(File.Create(tmp),CompressionMode.Compress))
  using(var wr=new BinaryWriter(gz)){wr.Write(142385);wr.Write(m.version);wr.Write(m.snapshot);wr.Write(data);}
  var checkedData=ReadSaved(tmp);
  if(File.Exists(path))File.Replace(tmp,path,UsingBackup?null:path+".bak");else File.Move(tmp,path);
  return checkedData;
 }
 static Snapshot ReadBest(string path){
  UsingBackup=false;
  foreach(var candidate in new[]{path,path+".bak"}){
   if(!File.Exists(candidate))continue;
   try{return ReadSaved(candidate);}catch{UsingBackup=true;}
  }
  using(var ms=new MemoryStream()){
   using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("worlds"))stream.CopyTo(ms);
   return DecodeSnapshot(Unzip(ms.ToArray(),26000000),BuiltIn,"2026-12-27");
  }
 }
 public static async Task<bool> Update(IProgress<int> progress){
  var m=await Live();
  if(m.version<=Version)return false;
  var snap=await Task.Run(async()=>{
   var bytes=await Build(m,async name=>{
    await Task.Delay(350);
    return await feed.GetByteArrayAsync(origin+name+"?v="+m.version);
   },v=>progress.Report(v));
   Check((await Live()).version==m.version);
   return Commit(ActiveFile,m,bytes);
  });
  Activate(snap,index);UsingBackup=false;
  return true;
 }
}
