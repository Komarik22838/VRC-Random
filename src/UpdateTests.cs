#if CHECKS
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
public static partial class Data{
 public static async Task TestUpdate(){
  string path=Path.GetFullPath("test-update-"+Guid.NewGuid().ToString("N")+"/test.gz");
  Action<string> log=s=>File.AppendAllText("update-test.txt",s+Environment.NewLine);
  File.WriteAllText("update-test.txt","");
  var m=ReadManifest(File.ReadAllBytes("../manifest.json"));
  Func<string,Task<byte[]>> get=name=>Task.FromResult(File.ReadAllBytes("../hi/"+name.Replace('/','_')));
  var raw=await Build(m,get,v=>{});
  using(var ms=new MemoryStream()){
   using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("worlds"))stream.CopyTo(ms);
   var old=Unzip(ms.ToArray(),26000000);
   Check(old.SequenceEqual(raw));log("identical embedded / regenerated "+m.n);
  }
  var first=Commit(path,m,raw);
  Check(first.Total==204960&&first.PC==204007&&first.Eligible==198508);
  log("saved and read "+first.Eligible);
  bool rejected=false;
  try{await Build(m,name=>name=="ids/03.bin"?Task.FromResult(new byte[4]):get(name),v=>{});}catch{rejected=true;}
  Check(rejected&&ReadBest(path).Version==BuiltIn);log("broken input rejected");
  m.version++;
  var second=Commit(path,m,raw);
  Check(second.Version==BuiltIn+1&&ReadSaved(path+".bak").Version==BuiltIn);log("replacement OK");
  File.WriteAllBytes(path,new byte[10]);
  Check(ReadBest(path).Version==BuiltIn&&UsingBackup);log("fallback OK");
  File.WriteAllBytes(path+".bak",new byte[10]);
  Check(ReadBest(path).Total==204960&&UsingBackup);log("embedded fallback OK");
 }
}
#endif
