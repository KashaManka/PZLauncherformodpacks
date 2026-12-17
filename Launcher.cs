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
 static bool local;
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
 static string Hash(byte[] b){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","");}
 static string[] Lines(string s){return s.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);}
 static string TextOf(byte[] b){return System.Text.Encoding.UTF8.GetString(b).TrimStart('\uFEFF');}
 static ComboBox source=new ComboBox();
 static string app=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PZLauncher");
 static string history=Path.Combine(app,"sources.txt");
 static string origin,repo,cache,web;
 static bool github;
 static void SelectSource(string input){
  local=Regex.IsMatch(input,@"^[a-zA-Z]:[\\/].+\.zip$",RegexOptions.IgnoreCase);
  if(local){origin=Path.GetFullPath(input);web=null;cache=Path.Combine(app,Hash(System.Text.Encoding.UTF8.GetBytes(origin)));return;}
  Uri u;
  if(!Uri.TryCreate(input.Trim(),UriKind.Absolute,out u)||u.Scheme!="https"||u.UserInfo!=""||!u.IsDefaultPort||u.Query!=""||u.Fragment!="")throw new Exception("Нужна HTTPS-ссылка без пароля и параметров");
  github=u.Host=="github.com";
  if(github){
   string slug=Regex.Replace(u.AbsolutePath.Trim('/'),@"\.git$","");
   if(!Regex.IsMatch(slug,@"^[A-Za-z0-9_-]+/[A-Za-z0-9_-][A-Za-z0-9._-]*$"))throw new Exception("Укажите корень репозитория github.com/автор/сборка");
   origin="https://github.com/"+slug;
   web="https://raw.githubusercontent.com/"+slug+"/HEAD/";
  }else{
   if(!u.AbsolutePath.EndsWith("/manifest.txt",StringComparison.Ordinal))throw new Exception("Для другого хостинга нужна ссылка на manifest.txt");
   origin=u.AbsoluteUri;web=new Uri(u,".").AbsoluteUri;
  }
  cache=Path.Combine(app,Hash(System.Text.Encoding.UTF8.GetBytes(origin)));
  repo=Path.Combine(cache,"repo.git");
 }
 static byte[] Download(string address){
  var req=(HttpWebRequest)WebRequest.Create(address);
  req.UserAgent="PZLauncher/2";req.AllowAutoRedirect=false;req.Timeout=20000;req.ReadWriteTimeout=20000;
  using(var r=(HttpWebResponse)req.GetResponse())using(var s=r.GetResponseStream())using(var m=new MemoryStream()){
   if(r.StatusCode!=HttpStatusCode.OK)throw new Exception("Нужна прямая ссылка на файл");
   byte[] buf=new byte[16384];int n;
   while((n=s.Read(buf,0,buf.Length))>0){if(m.Length+n>8388608)throw new Exception("Превышен размер пакета");m.Write(buf,0,n);}
   return m.ToArray();
  }
 }
 static byte[] Source(bool remote,string name){
  if(!remote){
   string file=Path.Combine(cache,Path.GetFileName(name));
   if(!File.Exists(file))throw new Exception("Сначала установите выбранную сборку");
   return File.ReadAllBytes(file);
  }
  if(web!=null){
   try{return Download(web+name);}
   catch(WebException e){
    var res=e.Response as HttpWebResponse;
    if(!github||res==null||res.StatusCode!=HttpStatusCode.NotFound||name!="manifest.txt")throw;
    res.Close();
    try{Download("https://api.github.com/repos/"+origin.Substring(19));throw new Exception("В открытом репозитории нет manifest.txt");}
    catch(WebException api){if(api.Response==null||((HttpWebResponse)api.Response).StatusCode!=HttpStatusCode.NotFound)throw;api.Response.Close();}
    if(testlog==null&&MessageBox.Show("Репозиторий закрыт или адрес неверен.\n"+origin+"\nПримите приглашение владельца. Войти через GitHub с помощью Git Credential Manager? При сохранённом входе браузер не потребуется.","Доступ к сборке",MessageBoxButtons.YesNo)!=DialogResult.Yes)throw new Exception("Вход отменён");
    web=null;
    Directory.CreateDirectory(cache);
    if(!Directory.Exists(repo))Git("init --bare \""+repo+"\"");
    Git("--git-dir=\""+repo+"\" fetch --no-tags --depth 1 "+origin+".git HEAD");
   }
  }
  return Git("--git-dir=\""+repo+"\" show FETCH_HEAD:"+name);
 }
 static byte[] currentData;
 static string[] currentMeta;
 static byte[] Git(string args){
  var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Git/bin/git.exe");
  if(!File.Exists(exe))throw new Exception("Для закрытой сборки установите Git for Windows с Git Credential Manager и повторите вход.");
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
 static Dictionary<string,byte[]> ReadPack(bool remote){
  byte[] imported=null;
  if(remote&&local){
   if(new FileInfo(origin).Length>8388608)throw new Exception("ZIP больше 8 МБ");
   imported=File.ReadAllBytes(origin);
  }
  var meta=imported==null?Lines(TextOf(Source(remote,"manifest.txt"))):new[]{"ZIP",Hash(imported)};
  if(meta.Length!=2||!Regex.IsMatch(meta[1],"^[A-F0-9]{64}$"))throw new Exception("Ошибка manifest.txt");
  byte[] data=imported??Source(remote,"updates/"+meta[1]+".zip");
  if(Hash(data)!=meta[1])throw new Exception("SHA-256 не совпадает");
  var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
  using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)){
   long total=0;
   foreach(var e in zip.Entries){
    string k=e.FullName.Replace('\\','/');
    if(k.EndsWith("/"))continue;
    if(!Safe(k)||(total+=e.Length)>16777216)throw new Exception("Недопустимая запись "+k);
    if(k.StartsWith("mods/") && k!="mods/default.txt" && !(k.Split('/').Length>=3 && !k.Split('/')[1].Equals("default.txt",StringComparison.OrdinalIgnoreCase)&&Regex.IsMatch(k,@"\.(info|txt|lua|xml|json)$")))throw new Exception(k);
    using(var s=e.Open())using(var m=new MemoryStream()){s.CopyTo(m);files.Add(k,m.ToArray());}
   }
  }
  if(!files.ContainsKey("mods/default.txt")||!TextOf(files["mods/default.txt"]).Contains("mod = "))throw new Exception("Нет профиля mods/default.txt");
  foreach(string folder in PatchNames(files))
   if(!files.Keys.Any(k=>k.StartsWith("mods/"+folder+"/")&&k.EndsWith("/mod.info")))throw new Exception("Нет mod.info для "+folder);
  currentData=data;currentMeta=meta;
  Print((remote?"Источник   ":"Установлено   ")+meta[0]+(local?"   •   локальный ZIP":"   •   SHA-256 OK"));return files;
 }
 static bool Safe(string s){return s.Split('/').All(x=>Regex.IsMatch(x,@"^[\w. -]+$")&&!x.EndsWith(".")&&!x.EndsWith(" "));}
 static string[] PatchNames(Dictionary<string,byte[]> files){
  return files.Keys.Where(k=>k.StartsWith("mods/")&&k!="mods/default.txt").Select(k=>k.Split('/')[1]).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
 }
 static void Install(Dictionary<string,byte[]> files,string root){
  string dest=Path.Combine(root,"mods"),bak=Path.Combine(root,"ElKashaBackups",DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
  Directory.CreateDirectory(dest);Directory.CreateDirectory(bak);
  string stage=Path.Combine(bak,"stage");Directory.CreateDirectory(stage);
  foreach(var kv in files.Where(a=>a.Key.StartsWith("mods/"))){
   string p=Path.Combine(stage,kv.Key.Substring(5));Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllBytes(p,kv.Value);
  }
  var saved=new Stack<string>();var added=new Stack<string>();
  string profile=Path.Combine(dest,"default.txt");
  bool moved=false;
  try{
   foreach(var p in PatchNames(files)){
    string old=Path.Combine(dest,p);
    if(Directory.Exists(old)){Directory.Move(old,Path.Combine(bak,p));saved.Push(p);}
    Directory.Move(Path.Combine(stage,p),old);added.Push(p);
   }
   if(File.Exists(profile)){File.Move(profile,Path.Combine(bak,"default.txt"));moved=true;}
   File.Move(Path.Combine(stage,"default.txt"),profile);
  }catch{
   if(moved)File.Move(Path.Combine(bak,"default.txt"),profile);
   foreach(string p in added)Directory.Move(Path.Combine(dest,p),Path.Combine(stage,p));
   foreach(string p in saved)Directory.Move(Path.Combine(bak,p),Path.Combine(dest,p));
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

  var files=ReadPack(remote);
  var ids=Lines(TextOf(files["Workshop.txt"])).Select(x=>ulong.Parse(x.Split('=').Last())).Distinct().ToArray();
  var jars=files.ContainsKey("Java.txt")?Lines(TextOf(files["Java.txt"])):new string[0];
  if(ids.Length==0||ids.Length>1000||jars.Any(x=>!Safe(x.Replace('\\','/'))))throw new Exception("Ошибка списка модов");
  string ws=Path.GetFullPath(Path.Combine(game,"../../workshop/content/108600"));
  if(install&&testlog==null&&MessageBox.Show(origin+"\nВерсия "+currentMeta[0]+" • Workshop "+ids.Length+"\nПапки для замены: "+string.Join(", ",PatchNames(files))+"\nУстановить профиль и локальные патчи с резервной копией? Доверяйте только знакомым авторам. Сборка может содержать Lua и Java.","Подтверждение",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
  if(install)Steam(ids,true);
  if(install){
   if(Process.GetProcesses().Any(p=>p.ProcessName.StartsWith("ProjectZomboid",StringComparison.OrdinalIgnoreCase)))throw new Exception("Закройте игру и повторите установку");
   Install(files,home);
   Directory.CreateDirectory(cache);
   File.WriteAllBytes(Path.Combine(cache,currentMeta[1]+".zip"),currentData);
   File.WriteAllLines(Path.Combine(cache,"manifest.txt"),currentMeta);
   Print("Установка завершена.");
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
  game=path.Text.Trim().Trim('"');source.Enabled=buttons.Enabled=path.Enabled=false;log.Clear();
  try{
   SelectSource(source.Text);Print(origin);
   await Task.Run(()=>Run(remote,install));
   Directory.CreateDirectory(app);
   source.Items.Remove(origin);source.Items.Insert(0,origin);source.SelectedIndex=0;
   File.WriteAllLines(history,source.Items.Cast<string>().Take(20));
  }catch(Exception e){Print("Ошибка • "+e.Message);}
  finally{source.Enabled=buttons.Enabled=path.Enabled=true;}
 }
 Launcher(){
  Text="El Kasha   /   Project Zomboid";ClientSize=new Size(850,635);MinimumSize=new Size(855,674);StartPosition=FormStartPosition.CenterScreen;
  BackColor=Color.FromArgb(22,26,28);ForeColor=Color.White;Font=new Font("Segoe UI",10);
  Controls.Add(new Label{Text="EL KASHA    /    SURVIVAL",Font=new Font("Segoe UI",21,FontStyle.Bold),AutoSize=true,Location=new Point(22,18)});
  Controls.Add(new Label{Text="PROJECT ZOMBOID    •    42.23.0     /     Папка игры в Steam",ForeColor=Color.Silver,AutoSize=true,Location=new Point(26,74)});
  path.SetBounds(26,102,664,30);path.Text=Find();Controls.Add(path);
  var browse=new Button{Text="Выбрать папку",FlatStyle=FlatStyle.Flat};browse.SetBounds(698,100,125,31);
  browse.Click+=(s,e)=>{using(var d=new FolderBrowserDialog())if(d.ShowDialog()==DialogResult.OK)path.Text=d.SelectedPath;};Controls.Add(browse);
  Controls.Add(new Label{Text="Ссылка на сборку    /    GitHub или HTTPS manifest.txt",ForeColor=Color.Silver,AutoSize=true,Location=new Point(26,149)});
  source.SetBounds(26,177,797,31);
  if(File.Exists(history))source.Items.AddRange(File.ReadAllLines(history));
  if(source.Items.Count==0)source.Items.Add("https://github.com/KashaManka/ElKasha-Modpack");
  source.SelectedIndex=0;Controls.Add(source);
  log.SetBounds(26,228,797,258);log.ReadOnly=true;log.Multiline=true;log.ScrollBars=ScrollBars.Vertical;log.BackColor=Color.FromArgb(32,38,40);log.ForeColor=Color.Gainsboro;log.BorderStyle=BorderStyle.FixedSingle;
  log.Text="Вставьте ссылку или выберите сборку из списка.\r\n\r\nОткрытая сборка скачивается без входа. Для закрытой примите приглашение и установите Git for Windows с Git Credential Manager.\r\n\r\nЗакройте игру и запустите Steam. Разрешения Java подтверждаются в ZombieBuddy.";
  buttons.SetBounds(23,498,808,124);Controls.Add(buttons);
  ButtonFor("Установить / обновить",()=>StartJob(true,true),true);
  ButtonFor("Выбрать ZIP",()=>{using(var d=new OpenFileDialog{Filter="Сборка ZIP|*.zip"})if(d.ShowDialog()==DialogResult.OK)source.Text=d.FileName;},false);
  ButtonFor("Запросить доступ",()=>{try{SelectSource(source.Text);Clipboard.SetText("Пригласи меня в "+origin+". Мой ник на GitHub — @");Print("Запрос скопирован. Допиши свой ник и отправь владельцу сборки.");}catch(Exception ex){Print(ex.Message);}},false);
  ButtonFor("Git для Windows",()=>Process.Start("https://git-scm.com/download/win"),false);
  ButtonFor("Проверить",()=>StartJob(false,false),false);
  ButtonFor("ZombieBuddy",()=>Process.Start("https://steamcommunity.com/sharedfiles/filedetails/?id=3619862853"),false);
  ButtonFor("Играть",()=>Process.Start("steam://rungameid/108600"),false);
 }
 [STAThread]static int Main(string[] args){
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  if(args.Length==2&&args[0]=="--remote-test"){
   home=Path.Combine(Path.GetTempPath(),"ElKasha-"+Guid.NewGuid());Directory.CreateDirectory(home);
   testlog=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test.log");
   try{game=Find();SelectSource(args[1]);var files=ReadPack(true);Install(files,home);Install(files,home);cache=Path.Combine(home,"cache");Directory.CreateDirectory(cache);File.WriteAllBytes(Path.Combine(cache,currentMeta[1]+".zip"),currentData);File.WriteAllLines(Path.Combine(cache,"manifest.txt"),currentMeta);Run(false,false);return 0;}
   catch(Exception e){Print(e.ToString());return 1;}
  }
  Application.EnableVisualStyles();Application.Run(new Launcher());return 0;
 }
}
