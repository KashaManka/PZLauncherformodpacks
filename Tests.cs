using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;
class Tests {
 [STAThread]static int Main(string[] args){
  Application.EnableVisualStyles();
  try{Launcher.Tests(args[0]);Console.WriteLine("PASS");return 0;}
  catch(Exception e){Console.WriteLine(e);return 1;}
 }
}
partial class Launcher {
 sealed class HeldOutput : StreamReader {
  readonly Queue<string> lines;
  public HeldOutput(params string[] input):base(Stream.Null){lines=new Queue<string>(input);}
  public override System.Threading.Tasks.Task<string> ReadLineAsync(){
   if(lines.Count==0)throw new Exception("Read past worker completion");
   return System.Threading.Tasks.Task.FromResult(lines.Dequeue());
  }
 }
 static void Assert(bool ok,string name){if(!ok)throw new Exception("FAIL "+name);Console.WriteLine("OK "+name);}
 static void Reject(Action call,string name){try{call();}catch(Exception){Assert(true,name);return;}throw new Exception("Accepted "+name);}
 public static void Tests(string zip){
  using(var held=new HeldOutput("Etest","DONE"))
   Assert(ReadWorkerOutput(held,()=>false)=="test","Steam completion without pipe EOF");
  using(var empty=new StreamReader(Stream.Null))
   Reject(()=>ReadWorkerOutput(empty,()=>true),"Steam exited before completion");
  string temp=Path.Combine(Path.GetTempPath(),"PZ-4-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(temp);
  try{
   string actualHome=home;
   home=Path.Combine(temp,"Zomboid");app=Path.Combine(temp,"state");history=Path.Combine(app,"sources.txt");
   Directory.CreateDirectory(app);Directory.CreateDirectory(Path.Combine(home,"mods"));Directory.CreateDirectory(Path.Combine(home,"Lua"));
   string g=Find();File.WriteAllText(Path.Combine(app,"game.txt"),g);File.WriteAllText(history,defaultUrl);
   var vm=ConfigText(Path.Combine(g,"ProjectZomboid64.json"));
   string updated=EditLimits(vm,new Limits{heapMiB=4096,initialMiB=1024,codeCacheMiB=384});
   Assert(ReadLimits(updated).initialMiB==1024&&ReadLimits(updated).heapMiB==4096&&ReadLimits(updated).codeCacheMiB==384,"JVM tuning");
   var minimal=EditLimits(updated,new Limits{heapMiB=6144});
   Assert(ReadLimits(minimal).initialMiB==0&&ReadLimits(minimal).codeCacheMiB==0&&minimal.Contains("-agentlib:zbNative")&&minimal.Contains("UseShenandoahGC"),"JVM remove optional and preserve agents");
   Reject(()=>EditLimits(vm,new Limits{heapMiB=4096,initialMiB=8192}),"invalid heap");
   Reject(()=>EditLimits(vm.Replace("\"vmArgs\": [","\"vmArgs\": [\"-Xmx4g\","),new Limits{heapMiB=6144}),"ambiguous heap");
   Assert(Recommend(16108,6144)==6144&&Recommend(8000,6144)<=3072,"memory recommendation");
   var data=File.ReadAllBytes(zip);
   SelectSource(defaultUrl);Directory.CreateDirectory(cache);
   File.WriteAllLines(Path.Combine(cache,"manifest.txt"),new[]{"42.23.0-r3",Hash(data)});
   File.WriteAllBytes(Path.Combine(cache,Hash(data)+".zip"),data);
   var files=ReadPack(false,true);
   foreach(var rel in new[]{"models_X/Skinned/Hat.fbx","models_X/Skinned/Pants.x","textures/Gear/Boot.png","hnb-morph/pants.delta.f32","hnb-morph/index.i32"})
    Assert(AllowedModFile("mods/Fit/42.23/media/"+rel),rel);
   foreach(var rel in new[]{"../other.fbx","models_X/../a.fbx","models_X/CON.x","models_X/a.fbx.exe","java/Boot.jar","lua/a.png","textures/a.x","models_X/a.dll"})
    Assert(!AllowedModFile("mods/Fit/42/media/"+rel),"blocked "+rel);
   foreach(var ext in new[]{"fbx","x","png","i32","f32"})
    Reject(()=>CheckAsset("test."+ext,new byte[37]),"malformed "+ext);
   Reject(()=>CopyLimited(new MemoryStream(new byte[256]),Stream.Null,255),"stream limit");
   Assert(JoinParts(5,i=>i==1?new byte[]{1,2,3}:new byte[]{4,5},3).SequenceEqual(new byte[]{1,2,3,4,5}),"split pack");
   Reject(()=>JoinParts(5,i=>new byte[3],3),"wrong final part size");
   Reject(()=>JoinParts(7,i=>new byte[2],3),"truncated first part");
   Reject(()=>JoinParts(LocalPackLimit+1,i=>new byte[1],1),"large split pack");
   var ids=ModIds(TextOf(files["mods/default.txt"]));
   var settings=ParseSpec(files["launcher.json"],ids);
   Reject(()=>ParseSpec(utf.GetBytes(TextOf(files["launcher.json"]).Replace("\"viewpoint\"","\"../file\"")),ids),"unknown destination");
   Reject(()=>ParseSpec(utf.GetBytes(TextOf(files["launcher.json"]).Replace("\"Vanilla\"","\"-javaagent:test\"")),ids),"untrusted argument");
   testlog=Path.Combine(temp,"test.log");
   var ws=Path.GetFullPath(Path.Combine(g,"../../workshop/content/108600"));
   var clean=Path.Combine(temp,"game path with spaces");
   Directory.CreateDirectory(clean);
   var config=Path.Combine(clean,"ProjectZomboid64.json");
   string vanilla="{\"vmArgs\":[\"-Xmx3072m\",\"-Dzomboid.steam=1\"],\"windows\":{\"vmArgs\":[\"-XX:+UseG1GC\"]}}";
   File.WriteAllText(config,vanilla);
   File.WriteAllBytes(Path.Combine(clean,"ProjectZomboid64.exe"),new byte[0]);
   Assert(!LoaderReady(clean),"clean game missing ZombieBuddy");
   Reject(()=>InstallLoader(clean,temp),"missing loader files");
   InstallLoader(clean,ws);
   var enabled=ConfigText(config);
   Assert(LoaderReady(clean)&&ArgsOf(enabled).SequenceEqual(new[]{NativeArg,"-Xmx3072m","-Dzomboid.steam=1"})&&enabled.Contains("UseG1GC"),"normal launch and VM options");
   Assert(Directory.GetFiles(BackupPath(config)).Any(x=>ConfigText(x)==vanilla),"launcher json backup");
   Assert(EnableNative(enabled)==enabled&&EnableNative(enabled.Replace(NativeArg,NativeArg+"=verbosity=1")).Contains("verbosity=1"),"agent idempotence");
   Reject(()=>EnableNative(enabled.Replace(NativeArg,NativeArg+"\",\""+NativeArg)),"duplicate loader");
   Assert(!File.Exists(Path.Combine(clean,"chadboot","ChadBoot.jar")),"ChadBoot approval left to player");
   var raw=new Dictionary<string,byte[]>(files);
   if(files.Keys.Any(k=>k.EndsWith(".hnb"))){
    Reject(()=>Install(files,home),"unexpanded delta");
    Reject(()=>PrepareModels(new Dictionary<string,byte[]>(raw),temp,true),"missing Steam original");
    string key=raw.Keys.First(k=>k.EndsWith(".fbx.hnb"));
    var bad=new Dictionary<string,byte[]>{{key,(byte[])raw[key].Clone()}};
    bad[key][4]^=1;
    Reject(()=>PrepareModels(bad,ws,true),"wrong Steam version");
    bad[key][4]^=1;bad[key][68]^=1;
    Reject(()=>PrepareModels(bad,ws,true),"damaged model");
    Assert(!AllowedModFile("mods/A/42/other.lua.hnb"),"only known delta targets");
    Assert(!AllowedModFile(Wardrobe+"Skinned/../a.x.hnb")&&!AllowedModFile(Wardrobe+"Static/a.dll.hnb"),"wardrobe containment");
    var wk=raw.Keys.FirstOrDefault(WardrobeFile);
    if(wk!=null){
     var invalid=new Dictionary<string,byte[]>{{wk,(byte[])raw[wk].Clone()}};
     Array.Clear(invalid[wk],68,4);
     Reject(()=>PrepareModels(invalid,ws,true),"unknown wardrobe source");
     invalid[wk]=new byte[68];
     Reject(()=>PrepareModels(invalid,ws,true),"truncated HNB2");
     invalid[wk]=(byte[])raw[wk].Clone();invalid[wk][72]^=1;
     Reject(()=>PrepareModels(invalid,ws,true),"corrupted HNB2");
    }
   }
   PrepareModels(files,ws,true);
   Install(files,home);
   const string emptyProfile="VERSION = 1,\r\n\r\nmods\r\n{\r\n}\r\n\r\nmaps\r\n{\r\n}\r\n";
   File.WriteAllText(ProfileFile,emptyProfile,utf);
   Assert(new FileInfo(ProfileFile).Length==42,"empty PZ profile fixture");
   RestoreEmptyProfile(emptyProfile,files["mods/default.txt"]);
   Assert(ModIds(ConfigText(ProfileFile)).SequenceEqual(ids),"repair empty profile, full order");
   Reject(()=>RestoreEmptyProfile(emptyProfile,files["mods/default.txt"]),"concurrent profile edit");
   Reject(()=>RestoreEmptyProfile(ConfigText(ProfileFile),files["mods/default.txt"]),"never auto-replace populated profile");
   var marker=Path.Combine(home,"mods",Reset42);
   Assert(File.Exists(marker)&&new FileInfo(marker).Length==81,"protect Build 42 first launch");
   File.WriteAllText(marker,"existing");MarkBuild42(Path.GetDirectoryName(marker));
   Assert(File.ReadAllText(marker)=="existing","keep existing marker");
   Assert(Changes(raw,home).Length==0,"installed content matches deltas");
   foreach(var rel in new[]{"viewpoint-live.properties","Lua/ModOptions.ini","version.txt","console.txt"})File.Copy(Path.Combine(actualHome,rel),Path.Combine(home,rel));
   foreach(var a in settings.addons){
    string file=a.target=="lua"?LuaFile:VPFile;
    string before=ConfigText(file),after=before;
    foreach(var f in a.fields)after=EditValue(after,FieldPattern(a,f[0]),f[2]);
    Assert(after.Length>0,a.title+" ("+a.fields.Length+")");
   }
   var old=ConfigText(VPFile);
   ReplaceConfig(VPFile,old,old+"#test");
   Assert(Directory.GetFiles(BackupPath(VPFile)).Length==1&&ConfigText(Directory.GetFiles(BackupPath(VPFile))[0])==old,"backup");
   Reject(()=>ReplaceConfig(VPFile,old,old+"discard"),"concurrent change");
   ReplaceConfig(VPFile,old+"#test",old);
   string mod=Path.Combine(temp,"fixture","one","42");Directory.CreateDirectory(mod);
   File.WriteAllText(Path.Combine(mod,"mod.info"),"id=A\nrequire=\\B,\\C\nincompatible=\\B\nversionMax=42.22");
   var issues=new List<string>();CheckOrder(new[]{"A","B","A"},new[]{Path.Combine(temp,"fixture")},42023000,issues);
   Assert(issues.Count==7,"dependencies/order/duplicates/version/incompatible");
   var fixture=Path.Combine(temp,"console.txt");File.WriteAllText(fixture,"Tom 127.0.0.1 private\njava.lang.OutOfMemoryError: Java heap space\nLOG [ZB] patching viewpoint.models.BakedPoses.skinned\n");
   issues.Clear();DetectLog(fixture,issues);string healthReport=string.Join(" ",issues);
   Assert(healthReport.Contains("Переполнение")&&!healthReport.Contains("127.")&&!healthReport.Contains("BakedPoses"),"log classification and privacy");
   using(var f=new Launcher()){
    f.Show();Application.DoEvents();
    source.Items.Add("https://github.com/example/test-pack");
    source.SelectedIndex=source.Items.Count-1;RememberSelection();
    Assert(File.ReadAllLines(history).SequenceEqual(new[]{source.Text,defaultUrl}),"retain selected pack after update");
    source.SelectedIndex=0;RememberSelection();
    Reject(()=>HandOff(zip,new string('0',64)),"reject altered installer before starting it");
    foreach(int index in new[]{3,4,6,5}){
     f.ShowPage(index);
     var watch=Stopwatch.StartNew();
     while(f.scanning&&watch.Elapsed.TotalSeconds<20){Application.DoEvents();System.Threading.Thread.Sleep(20);}
     if(index==3)Assert(f.applyLimits.Enabled&&f.target>0,"memory panel");
     if(index==4){
      Assert(f.groups.Items.Count==settings.addons.Length,"dynamic panels");
      for(int k=0;k<settings.addons.Length;k++){
       f.groups.SelectedIndex=k;Assert(f.edits.Count==settings.addons[k].fields.Length,"controls "+k);
      }
      f.groups.SelectedIndex=0;
     }
     if(index==6){
      var point=Measure(Process.GetCurrentProcess());
      using(var query=new System.Management.ManagementObjectSearcher("SELECT Name,DedicatedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory WHERE DedicatedUsage>0"))
      using(var rows=query.Get()){
       foreach(System.Management.ManagementObject r in rows)using(r){
        int pid=int.Parse(r["Name"].ToString().Split('_')[1]);
        long vram=Counter(pid,"GPUProcessMemory","DedicatedUsage",true);
        long gpu=Counter(pid,"GPUEngine","UtilizationPercentage",false);
        if(vram>0&&gpu>=0){Console.WriteLine("GPU counters OK: "+vram+" bytes, "+gpu+"%");break;}
       }
      }
      Assert(point.ram>0&&point.free>0,"process memory");
      f.started=DateTime.Now;f.peak=point;f.Persist(true);Assert(LastSession().Contains("Пики"),"session persistence");
     }
     if(index==5){
      Assert(f.healthText.Text.Contains(ids.Length+"/"+ids.Length)&&f.healthText.Text.Contains("28/28"),"integrated report");
      Console.WriteLine(f.healthText.Text.Split(new[]{"JAVA И"},StringSplitOptions.None)[0]);
     }
     Application.DoEvents();using(var b=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"screen"+index+".png"));}
    }
   }
  }finally{
   var full=Path.GetFullPath(temp);
   if(Path.GetDirectoryName(full).Equals(Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)
     &&Path.GetFileName(full).StartsWith("PZ-4-"))Directory.Delete(full,true);
  }
 }
}
