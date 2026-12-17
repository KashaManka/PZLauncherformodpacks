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
 static void Assert(bool ok,string name){if(!ok)throw new Exception("FAIL "+name);Console.WriteLine("OK "+name);}
 static void Reject(Action call,string name){try{call();}catch(Exception){Assert(true,name);return;}throw new Exception("Accepted "+name);}
 public static void Tests(string zip){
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
   var ids=ModIds(TextOf(files["mods/default.txt"]));
   var settings=ParseSpec(files["launcher.json"],ids);
   Reject(()=>ParseSpec(utf.GetBytes(TextOf(files["launcher.json"]).Replace("\"viewpoint\"","\"../file\"")),ids),"unknown destination");
   Reject(()=>ParseSpec(utf.GetBytes(TextOf(files["launcher.json"]).Replace("\"Vanilla\"","\"-javaagent:test\"")),ids),"untrusted argument");
   testlog=Path.Combine(temp,"test.log");Install(files,home);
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
      Assert(f.healthText.Text.Contains("253/253")&&f.healthText.Text.Contains("28/28"),"integrated report");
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
