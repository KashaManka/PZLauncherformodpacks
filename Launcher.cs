using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

class Launcher:Form {
 const string patch="FPC_Compat_42_23";
 static string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Zomboid");
 static string game;
 static TextBox log=new TextBox(), path=new TextBox();
 static FlowLayoutPanel buttons=new FlowLayoutPanel();
 static string testlog;
 static void Print(string s){
  if(testlog!=null){File.AppendAllText(testlog,s+"\r\n");return;}
  log.Invoke(new Action(()=>log.AppendText(s+"\r\n")));
 }
 static string Find(){
  string steam=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath","") as string;
  if(string.IsNullOrEmpty(steam))return "";
  var dirs=new List<string>{steam};
  string v=Path.Combine(steam,"steamapps/libraryfolders.vdf");
  if(File.Exists(v))foreach(Match m in Regex.Matches(File.ReadAllText(v),"\"path\"\\s+\"([^\"]+)\""))
   dirs.Add(m.Groups[1].Value.Replace(@"\\",@"\"));
  return dirs.Select(d=>Path.GetFullPath(Path.Combine(d,"steamapps/common/ProjectZomboid"))).FirstOrDefault(d=>File.Exists(Path.Combine(d,"ProjectZomboid64.exe")))??"";
 }
 static byte[] Embedded(string name){
  using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
  using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}
 }
 static string Hash(byte[] b){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","");}
 static string[] Lines(string s){return s.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);}
 static string TextOf(byte[] b){return System.Text.Encoding.UTF8.GetString(b).TrimStart('\uFEFF');}
 static string repo;
 static string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ElKasha","installed");
 static bool checking;
 static byte[] Source(bool remote,string name,string resource){
  if(remote)return Fetch(name);
  if(checking && File.Exists(Path.Combine(cache,"manifest.txt")))return File.ReadAllBytes(Path.Combine(cache,Path.GetFileName(name)));
  return Embedded(resource);
 }
 static byte[] currentData;
 static string[] currentMeta;
 static byte[] Git(string args){
  var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Git/bin/git.exe");
  if(!File.Exists(exe))throw new Exception("Для обновлений нужен Git for Windows. Можно установить встроенную сборку.");
  var start=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  using(var proc=Process.Start(start))using(var m=new MemoryStream()){
   var errors=proc.StandardError.ReadToEndAsync();
   var read=proc.StandardOutput.BaseStream.CopyToAsync(m);
   if(!proc.WaitForExit(120000)){proc.Kill();throw new Exception("Истекло время ожидания Git");}
   read.Wait();errors.Wait();
   if(proc.ExitCode!=0)throw new Exception("Не удалось получить сборку. Проверьте сеть и доступ к закрытому репозиторию.");
   return m.ToArray();
  }
 }
 static byte[] Fetch(string file){
  return Git("--git-dir=\""+repo+"\" show HEAD:"+file);
 }
 static Dictionary<string,byte[]> ReadPack(bool remote){
  if(remote){
   repo=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ElKasha","cache.git");
   Directory.CreateDirectory(Path.GetDirectoryName(repo));
   if(!Directory.Exists(repo))Git("clone --bare --depth 1 --branch main https://github.com/KashaManka/PZLauncherformodpacks.git \""+repo+"\"");
   else Git("--git-dir=\""+repo+"\" fetch --depth 1 https://github.com/KashaManka/PZLauncherformodpacks.git +refs/heads/main:refs/heads/main");
  }
  var meta=Lines(TextOf(Source(remote,"manifest.txt","manifest")));
  if(meta.Length!=2||!Regex.IsMatch(meta[1],"^[A-F0-9]{64}$"))throw new Exception("Ошибка manifest.txt");
  byte[] data=Source(remote,"updates/"+meta[1]+".zip","pack");
  if(Hash(data)!=meta[1])throw new Exception("SHA-256 не совпадает");
  var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
  using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)){
   long total=0;
   foreach(var e in zip.Entries){
    string k=e.FullName.Replace('\\','/');
    if(k.EndsWith("/"))continue;
    if(!Safe(k)||(total+=e.Length)>16777216)throw new Exception("Недопустимая запись "+k);
    if(k.StartsWith("mods/") && k!="mods/default.txt" && !(k.StartsWith("mods/"+patch+"/42.23/")&&Regex.IsMatch(k,@"\.(info|txt|lua|xml|json)$")))throw new Exception(k);
    using(var s=e.Open())using(var m=new MemoryStream()){s.CopyTo(m);files.Add(k,m.ToArray());}
   }
  }
  if(!files.ContainsKey("mods/"+patch+"/42.23/mod.info")||!TextOf(files["mods/default.txt"]).Contains("mod = "+patch+","))throw new Exception("Нет профиля FPC");
  currentData=data;currentMeta=meta;
  Print((remote?"GitHub  ":checking&&File.Exists(Path.Combine(cache,"manifest.txt"))?"Установленная сборка  ":"Встроенная сборка  ")+meta[0]+"   •   SHA-256 OK");return files;
 }
 static bool Safe(string s){return s.Split('/').All(x=>Regex.IsMatch(x,@"^[\w. -]+$")&&!x.EndsWith(".")&&!x.EndsWith(" "));}
 static void Install(Dictionary<string,byte[]> files,string root){
  string dest=Path.Combine(root,"mods"),bak=Path.Combine(root,"ElKashaBackups",DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
  Directory.CreateDirectory(dest);Directory.CreateDirectory(bak);
  string stage=Path.Combine(bak,"stage");Directory.CreateDirectory(stage);
  foreach(var kv in files.Where(a=>a.Key.StartsWith("mods/"))){
   string p=Path.Combine(stage,kv.Key.Substring(5));Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllBytes(p,kv.Value);
  }
  string old=Path.Combine(dest,patch),profile=Path.Combine(dest,"default.txt");
  bool moved=false,added=false,saved=false;
  try{
   if(Directory.Exists(old)){Directory.Move(old,Path.Combine(bak,patch));moved=true;}
   if(File.Exists(profile)){File.Move(profile,Path.Combine(bak,"default.txt"));saved=true;}
   Directory.Move(Path.Combine(stage,patch),old);added=true;
   File.Move(Path.Combine(stage,"default.txt"),profile);
  }catch{
   if(added)Directory.Move(old,Path.Combine(stage,patch));
   if(moved)Directory.Move(Path.Combine(bak,patch),old);
   if(saved)File.Move(Path.Combine(bak,"default.txt"),profile);
   throw;
  }
  Print("Профиль и патч установлены. Резервная копия "+bak);
 }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr LoadLibrary(string file);
 const string dll="steam_api64.dll";
 [DllImport(dll)]static extern int SteamAPI_InitFlat(IntPtr err);
 [DllImport(dll)]static extern void SteamAPI_Shutdown();
 [DllImport(dll)]static extern void SteamAPI_RunCallbacks();
 [DllImport(dll)]static extern IntPtr SteamAPI_SteamUGC_v021();
 [DllImport(dll)]static extern uint SteamAPI_ISteamUGC_GetItemState(IntPtr u,ulong id);
 [DllImport(dll)]static extern ulong SteamAPI_ISteamUGC_SubscribeItem(IntPtr u,ulong id);
 [DllImport(dll)]static extern byte SteamAPI_ISteamUGC_DownloadItem(IntPtr u,ulong id,byte priority);
 static void Steam(ulong[] ids,bool apply){
  if(Process.GetProcessesByName("steam").Length==0)throw new Exception("Запустите Steam и войдите в аккаунт");
  Environment.SetEnvironmentVariable("SteamAppId","108600");
  if(LoadLibrary(Path.Combine(game,dll))==IntPtr.Zero)throw new Exception("Проверьте steam_api64.dll в папке игры");
  IntPtr err=Marshal.AllocHGlobal(1024);
  try{if(SteamAPI_InitFlat(err)!=0)throw new Exception(Marshal.PtrToStringAnsi(err));}finally{Marshal.FreeHGlobal(err);}
  try{
   var u=SteamAPI_SteamUGC_v021();if(u==IntPtr.Zero)throw new Exception("Steam UGC недоступен");
   var queued=new HashSet<ulong>();
   for(int pass=0;pass<=(apply?60:0);pass++){
    SteamAPI_RunCallbacks();int sub=0,ready=0;
    foreach(var id in ids){
     uint state=SteamAPI_ISteamUGC_GetItemState(u,id);
     if((state&1)==0){
      if(apply&&pass==0){
       if(SteamAPI_ISteamUGC_SubscribeItem(u,id)==0)Print("Steam отклонил запрос "+id);
       Thread.Sleep(250);SteamAPI_RunCallbacks();
      }
      continue;
     }
     sub++;
     if((state&60)==4)ready++;
     else if(apply&&(state&48)==0&&queued.Add(id))SteamAPI_ISteamUGC_DownloadItem(u,id,0);
    }
    if(pass%10==0||ready==ids.Length)Print("Steam   подписки "+sub+"/"+ids.Length+"   •   готовы "+ready+"/"+ids.Length);
    if(ready==ids.Length)return;
    if(!apply)break;
    Thread.Sleep(1000);
   }
   Print("Ожидают Steam   "+string.Join(", ",ids.Where(id=>(SteamAPI_ISteamUGC_GetItemState(u,id)&61)!=5)));
   if(apply)Print("Дождитесь окончания загрузок в Steam и нажмите «Проверить».");
  }finally{SteamAPI_Shutdown();}
 }

 static void Run(bool remote,bool install){
  if(!File.Exists(Path.Combine(game,"ProjectZomboid64.exe")))throw new Exception("Укажите папку с ProjectZomboid64.exe");
  if(install&&Process.GetProcesses().Any(p=>p.ProcessName.StartsWith("ProjectZomboid",StringComparison.OrdinalIgnoreCase)))throw new Exception("Закройте игру перед установкой");
  checking=!install&&testlog==null;
  var files=ReadPack(remote);
  var ids=Lines(TextOf(files["Workshop.txt"])).Select(x=>ulong.Parse(x.Split('=').Last())).Distinct().ToArray();
  var jars=Lines(TextOf(files["Java.txt"]));
  if(ids.Length==0||ids.Length>1000||jars.Any(x=>!Safe(x.Replace('\\','/'))))throw new Exception("Ошибка списка модов");
  string ws=Path.GetFullPath(Path.Combine(game,"../../workshop/content/108600"));
  if(install)Steam(ids,true);
  if(install){
   if(Process.GetProcesses().Any(p=>p.ProcessName.StartsWith("ProjectZomboid",StringComparison.OrdinalIgnoreCase)))throw new Exception("Закройте игру и повторите установку");
   Install(files,home);
   Directory.CreateDirectory(cache);
   File.WriteAllBytes(Path.Combine(cache,currentMeta[1]+".zip"),currentData);
   File.WriteAllLines(Path.Combine(cache,"manifest.txt"),currentMeta);
  }
  var absent=jars.Where(x=>!File.Exists(Path.Combine(ws,x))).ToList();
  Print("Java-файлы   "+(jars.Length-absent.Count)+"/"+jars.Length);
  foreach(var j in absent)Print("Нет   "+Path.GetFileName(j));
  bool zb=new[]{"ZombieBuddy.jar","zbNative.dll"}.All(x=>File.Exists(Path.Combine(game,x)));
  Print(zb?"ZombieBuddy   файлы найдены, проверьте запуск в игре":"Установите ZombieBuddy по инструкции автора");
  foreach(var kv in files.Where(a=>a.Key.StartsWith("mods/"))){
   string p=Path.Combine(home,kv.Key);
   if(!File.Exists(p)||Hash(File.ReadAllBytes(p))!=Hash(kv.Value))Print("Отсутствует или изменён   "+kv.Key);
  }
  Print("Профиль сборки   "+Regex.Matches(TextOf(files["mods/default.txt"]),@"mod\s*=").Count+" модов");
  if(!install)Steam(ids,false);
  Print("Проверка завершена. Разрешения Java подтверждаются в игре.");
 }
 void ButtonFor(string label,Action action,bool accent){
  var b=new Button{Text=label,AutoSize=true,Height=44,Padding=new Padding(9,7,9,7),FlatStyle=FlatStyle.Flat,BackColor=accent?Color.FromArgb(166,58,38):Color.FromArgb(48,55,59),ForeColor=Color.White};
  b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>action();buttons.Controls.Add(b);
 }
 async void StartJob(bool remote,bool install){
  if(install&&MessageBox.Show("Подписаться на недостающие моды в Steam и заменить профиль и патч FPC с резервной копией? Источник — "+(remote?"GitHub main":"встроенный пакет"),"Установка",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
  game=path.Text.Trim().Trim('"');buttons.Enabled=path.Enabled=false;log.Clear();
  try{await Task.Run(()=>Run(remote,install));}catch(Exception e){Print("Ошибка • "+e.Message);}
  finally{buttons.Enabled=path.Enabled=true;}
 }
 Launcher(){
  Text="El Kasha   /   Project Zomboid";ClientSize=new Size(850,525);MinimumSize=new Size(855,550);StartPosition=FormStartPosition.CenterScreen;
  BackColor=Color.FromArgb(22,26,28);ForeColor=Color.White;Font=new Font("Segoe UI",10);
  Controls.Add(new Label{Text="EL KASHA    /    SURVIVAL",Font=new Font("Segoe UI",21,FontStyle.Bold),AutoSize=true,Location=new Point(22,18)});
  Controls.Add(new Label{Text="PROJECT ZOMBOID    •    42.23.0     /     Папка игры в Steam",ForeColor=Color.Silver,AutoSize=true,Location=new Point(26,74)});
  path.SetBounds(26,102,664,30);path.Text=Find();Controls.Add(path);
  var browse=new Button{Text="Выбрать папку",FlatStyle=FlatStyle.Flat};browse.SetBounds(698,100,125,31);
  browse.Click+=(s,e)=>{using(var d=new FolderBrowserDialog())if(d.ShowDialog()==DialogResult.OK)path.Text=d.SelectedPath;};Controls.Add(browse);
  log.SetBounds(26,152,797,258);log.ReadOnly=true;log.Multiline=true;log.ScrollBars=ScrollBars.Vertical;log.BackColor=Color.FromArgb(32,38,40);log.ForeColor=Color.Gainsboro;log.BorderStyle=BorderStyle.FixedSingle;
  log.Text="Встроенная сборка работает без GitHub. Для обновлений нужен доступ к приватному репозиторию.\r\n\r\nЗакройте игру и запустите Steam. Установите ZombieBuddy по инструкции автора.\r\nЛаунчер не удаляет посторонние подписки и не выдаёт разрешения Java.";Controls.Add(log);
  buttons.SetBounds(23,425,808,90);Controls.Add(buttons);
  ButtonFor("Установить сборку",()=>StartJob(false,true),true);
  ButtonFor("Обновить из GitHub",()=>StartJob(true,true),false);
  ButtonFor("Проверить",()=>StartJob(false,false),false);
  ButtonFor("ZombieBuddy",()=>Process.Start("https://steamcommunity.com/sharedfiles/filedetails/?id=3619862853"),false);
  ButtonFor("Играть",()=>Process.Start("steam://rungameid/108600"),false);
 }
 [STAThread]static int Main(string[] args){
  if(args.Length==1&&(args[0]=="--test"||args[0]=="--remote-test")){
   home=Path.Combine(Path.GetTempPath(),"ElKasha-"+Guid.NewGuid());Directory.CreateDirectory(home);
   testlog=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test.log");
   try{game=Find();var files=ReadPack(args[0]=="--remote-test");Install(files,home);Install(files,home);Run(false,false);return 0;}
   catch(Exception e){Print(e.ToString());return 1;}
  }
  Application.EnableVisualStyles();Application.Run(new Launcher());return 0;
 }
}
