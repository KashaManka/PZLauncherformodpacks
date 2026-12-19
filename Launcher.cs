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

partial class Launcher:Form {
 static bool local;
 static string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Zomboid");
 static string game;
 static TextBox log=new TextBox(), path=new TextBox();

 static string testlog;
 static void Print(string s){
  if(worker){Console.WriteLine("L"+s);return;}
  if(testlog!=null){File.AppendAllText(testlog,s+"\r\n");return;}
  string line=Audit(s);
  log.Invoke(new Action(()=>log.AppendText(line+"\r\n")));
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
  if(local){github=false;origin=Path.GetFullPath(input);web=null;cache=Path.Combine(app,Hash(System.Text.Encoding.UTF8.GetBytes(origin)));return;}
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
 const int LocalPackLimit=256*1024*1024, RemotePackLimit=96*1024*1024, UnpackedLimit=384*1024*1024, AssetLimit=32*1024*1024;
 static void CopyLimited(Stream src,Stream dst,long limit){
  var buffer=new byte[65536]; int count;
  while((count=src.Read(buffer,0,buffer.Length))>0){
   if((limit-=count)<0)throw new InvalidDataException("Превышен размер файла сборки");
   dst.Write(buffer,0,count);
  }
 }
 static byte[] Download(string address,int limit=8388608){
  var req=(HttpWebRequest)WebRequest.Create(address);
  req.UserAgent="PZLauncher/4.0";req.AllowAutoRedirect=false;req.Timeout=20000;req.ReadWriteTimeout=20000;
  using(var r=(HttpWebResponse)req.GetResponse())using(var s=r.GetResponseStream())using(var m=new MemoryStream()){
   if(r.StatusCode!=HttpStatusCode.OK)throw new Exception("Нужна прямая ссылка на файл");
   CopyLimited(s,m,limit);
   return m.ToArray();
  }
 }
 static byte[] Source(bool remote,string name){
  if(!remote){
   string file=Path.Combine(cache,Path.GetFileName(name));
   if(!File.Exists(file))throw new Exception("Сначала установите выбранную сборку");
   if(new FileInfo(file).Length>(name=="manifest.txt"?65536:LocalPackLimit))throw new InvalidDataException("Слишком большой файл в кэше");
   return File.ReadAllBytes(file);
  }
  if(web!=null){
   try{return Download(web+name,name=="manifest.txt"?65536:RemotePackLimit);}
   catch(WebException e){
    var res=e.Response as HttpWebResponse;
    if(!github||res==null||res.StatusCode!=HttpStatusCode.NotFound||name!="manifest.txt")throw;
    res.Close();
    try{Download("https://api.github.com/repos/"+origin.Substring(19));throw new Exception("В открытом репозитории нет manifest.txt");}
    catch(WebException api){if(api.Response==null||((HttpWebResponse)api.Response).StatusCode!=HttpStatusCode.NotFound)throw;api.Response.Close();}
    web=null;
    Directory.CreateDirectory(cache);
    if(!Directory.Exists(repo))Git("init --bare \""+repo+"\"",true);
    Print("Закрытая сборка. Если понадобится вход, GitHub откроется в браузере.");
    Waiting("Проверка доступа GitHub   /   При необходимости войдите в браузере");
    try{
     Git("--git-dir=\""+repo+"\" fetch --no-tags --depth 1 "+origin+".git HEAD",false,true);
    }finally{Waiting(null);}
    CancelPoint();
    Print("Доступ к сборке подтверждён.");
   }
  }
  return Git("--git-dir=\""+repo+"\" show FETCH_HEAD:"+name,true);
 }
 static byte[] currentData;
 static string[] currentMeta;
 static byte[] Git(string args,bool background=false,bool cancellable=false){
  var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Git/bin/git.exe");
  if(!File.Exists(exe))exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs/Git/bin/git.exe");
  if(!File.Exists(exe))throw new Exception("Для закрытой сборки установите Git for Windows с Git Credential Manager и повторите вход.");
  var start=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  start.EnvironmentVariables["GIT_TERMINAL_PROMPT"]="0";
  start.EnvironmentVariables["GCM_INTERACTIVE"]=background?"never":"auto";
  start.EnvironmentVariables["GCM_GITHUB_AUTHMODES"]="browser";
  if(!background)start.Arguments="-c credential.helper= -c credential.helper=manager "+args;
  using(var proc=Process.Start(start))using(var m=new MemoryStream()){
   var errors=proc.StandardError.ReadToEndAsync();
    var read=Task.Run(delegate{
     try{CopyLimited(proc.StandardOutput.BaseStream,m,RemotePackLimit);}
     catch{try{proc.Kill();}catch{}throw;}
    });
   var timer=Stopwatch.StartNew();
   while(!proc.WaitForExit(300)){
    if(cancellable&&cancelled){if(!proc.HasExited)proc.Kill();CancelPoint();}
    if(timer.Elapsed.TotalSeconds>(background?25:600)){if(!proc.HasExited)proc.Kill();throw new Exception("Истекло время ожидания GitHub");}
   }
   read.Wait();errors.Wait();
   if(proc.ExitCode!=0){
    if(Regex.IsMatch(errors.Result,@"(?i)authenticat|not found|denied|cancel|credential|terminal prompts disabled"))
     throw new UnauthorizedAccessException("Нет доступа к GitHub. Проверьте приглашение, выбранный аккаунт и адрес репозитория.");
    throw new IOException("Git не смог получить файлы. Проверьте сеть и Git for Windows.");
   }
   return m.ToArray();
  }
 }
 const int PartSize=64*1024*1024;
 static byte[] JoinParts(int length,Func<int,byte[]> read,int size){
  if(length<1||length>LocalPackLimit||size<1||size>PartSize)throw new InvalidDataException("Неверная длина ZIP");
  var result=new byte[length];
  for(int at=0;at<length;at+=size){
   byte[] part=read(at/size+1);
   if(part.Length!=Math.Min(size,length-at))throw new InvalidDataException("Неверный размер части ZIP");
   Buffer.BlockCopy(part,0,result,at,part.Length);
  }
  return result;
 }
 static Dictionary<string,byte[]> ReadPack(bool remote,bool quiet=false){
  byte[] imported=null;
  if(remote&&local){
   if(new FileInfo(origin).Length>LocalPackLimit)throw new Exception("ZIP больше 256 МиБ");
   imported=File.ReadAllBytes(origin);
  }
  var meta=imported==null?Lines(TextOf(Source(remote,"manifest.txt"))):new[]{"ZIP",Hash(imported)};
  if((meta.Length!=2&&meta.Length!=3)||!Regex.IsMatch(meta[1],"^[A-F0-9]{64}$"))throw new Exception("Ошибка manifest.txt");
  int length=0;
  if(meta.Length==3&&(!Regex.IsMatch(meta[2],@"^bytes=[1-9]\d{0,8}$")||!int.TryParse(meta[2].Substring(6),out length)||length>LocalPackLimit))
    throw new InvalidDataException("Неверная длина в manifest.txt");
  string file="updates/"+meta[1]+".zip";
  byte[] data=imported??(remote&&length>0?JoinParts(length,delegate(int part){
   CancelPoint();
   if(!quiet)Print("Скачиваю часть "+part+" из "+((length+PartSize-1)/PartSize));
   return Source(true,file+"."+part.ToString("000",System.Globalization.CultureInfo.InvariantCulture));
  },PartSize):Source(remote,file));
  if(length>0&&data.Length!=length)throw new InvalidDataException("Размер ZIP не совпадает с manifest.txt");
  if(Hash(data)!=meta[1])throw new Exception("SHA-256 не совпадает");
  var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
  using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)){
   if(zip.Entries.Count>8192)throw new InvalidDataException("Слишком много файлов");
   long total=0;
   foreach(var e in zip.Entries){
    string k=e.FullName.Replace('\\','/');
    if(k.EndsWith("/"))continue;
    if(!Safe(k)||e.Length>AssetLimit||(total+=e.Length)>UnpackedLimit)throw new Exception("Недопустимая запись "+k);
    if(k.StartsWith("mods/",StringComparison.OrdinalIgnoreCase)&&!AllowedModFile(k))throw new InvalidDataException(k);
    using(var s=e.Open())using(var m=new MemoryStream((int)e.Length)){
     CopyLimited(s,m,e.Length);
     if(m.Length!=e.Length)throw new InvalidDataException(k);
     var bytes=m.GetBuffer();
     if(k.StartsWith("mods/"))CheckAsset(k,bytes);
     files.Add(k,bytes);
    }
   }
  }
  if(!files.ContainsKey("mods/default.txt")||!TextOf(files["mods/default.txt"]).Contains("mod = "))throw new Exception("Нет профиля mods/default.txt");
  foreach(string folder in PatchNames(files))
   if(!files.Keys.Any(k=>k.StartsWith("mods/"+folder+"/")&&k.EndsWith("/mod.info")))throw new Exception("Нет mod.info для "+folder);
  // Retain explicitly selected local add-ons only if still enabled in this profile.
  var keep=Path.Combine(app,"keep-local.txt");
  if(File.Exists(keep)&&File.Exists(ProfileFile)){
   var active=ModIds(File.ReadAllText(ProfileFile));
   var profile=TextOf(files["mods/default.txt"]);
   foreach(var line in File.ReadAllLines(keep)){
    var pair=line.Split(' ');
    if(pair.Length!=2||!pair.All(x=>Regex.IsMatch(x,@"\A[A-Za-z0-9_]+\z")))continue;
    string anchor="    mod = "+pair[1]+",";
    if(active.Contains(pair[0])&&Directory.Exists(Path.Combine(home,"mods",pair[0]))&&profile.Contains(anchor)&&!ModIds(profile).Contains(pair[0]))
     profile=profile.Replace(anchor,anchor+"\n    mod = "+pair[0]+",");
   }
   if(profile!=TextOf(files["mods/default.txt"]))files["mods/default.txt"]=utf.GetBytes(profile);
  }
  currentData=data;currentMeta=meta;
  if(!quiet)Print((remote?"Источник   ":"Установлено   ")+meta[0]+(local?"   •   локальный ZIP":"   •   SHA-256 OK"));return files;
 }
 static bool Safe(string s){return s.Split('/').All(x=>Regex.IsMatch(x,@"\A[\w. -]+\z")&&!x.EndsWith(".")&&!x.EndsWith(" ")&&!Regex.IsMatch(x,@"(?i)^(?:con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\.|$)"));}
 static bool AllowedModFile(string k){
  if(k=="mods/default.txt"||HnbSource(k)!=null||WardrobeFile(k))return true;
  var p=k.Split('/');
  if(!Safe(k)||p.Length<3||p[0]!="mods"||p[1].Equals("default.txt",StringComparison.OrdinalIgnoreCase))return false;
  if(Regex.IsMatch(k,@"\.(info|txt|lua|xml|json)$"))return true;
  return Regex.IsMatch(k,@"(?i)^mods/[^/]+/(?:common|42(?:\.\d+){0,2})/media/(?:models_x/.+\.(?:fbx|x|f32|i32)|textures/.+\.png|(?:hnb[^/]*|models)/.+\.(?:f32|i32))$");
 }
 static void CheckAsset(string k,byte[] data){
  string ext=Path.GetExtension(k).ToLowerInvariant();
  if(ext==".fbx"||ext==".x"){
   var head=System.Text.Encoding.ASCII.GetString(data,0,Math.Min(data.Length,32));
   if(data.Length<32||!(ext==".fbx"?head.StartsWith("Kaydara FBX Binary  \0\x1a\0",StringComparison.Ordinal):Regex.IsMatch(head,@"^xof 030[23]txt 00(?:32|64)")))throw new InvalidDataException(k);
  }
  if(ext==".png"&&(data.Length<33||!data.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||System.Text.Encoding.ASCII.GetString(data,12,4)!="IHDR"))throw new InvalidDataException(k);
  if((ext==".f32"||ext==".i32")&&(data.Length==0||data.Length%4!=0))throw new InvalidDataException(k);
 }
 static string[] PatchNames(Dictionary<string,byte[]> files){
  return files.Keys.Where(k=>k.StartsWith("mods/")&&k!="mods/default.txt").Select(k=>k.Split('/')[1]).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
 }
 static void Install(Dictionary<string,byte[]> files,string root){
  if(files.Keys.Any(k=>k.StartsWith("mods/")&&k.EndsWith(".hnb")))throw new InvalidDataException("Патчи HNB ещё не собраны");
  string dest=Path.Combine(root,"mods"),bak=Path.Combine(root,"ElKashaBackups",DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
  Directory.CreateDirectory(dest);Directory.CreateDirectory(bak);
  string stage=Path.Combine(bak,"stage");Directory.CreateDirectory(stage);
  foreach(var kv in files.Where(a=>a.Key.StartsWith("mods/"))){
   string p=Path.Combine(stage,kv.Key.Substring(5));Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllBytes(p,kv.Value);
  }
  var saved=new Stack<string>();var added=new Stack<string>();
  string profile=Path.Combine(dest,"default.txt");
  bool moved=false,written=false;
  try{
   foreach(var p in PatchNames(files)){
    string old=Path.Combine(dest,p);
    if(Directory.Exists(old)){Directory.Move(old,Path.Combine(bak,p));saved.Push(p);}
    Directory.Move(Path.Combine(stage,p),old);added.Push(p);
   }
   if(File.Exists(profile)){File.Move(profile,Path.Combine(bak,"default.txt"));moved=true;}
   File.Move(Path.Combine(stage,"default.txt"),profile);written=true;
   if(UsesBuddy(files["mods/default.txt"]))MarkBuild42(dest);
  }catch{
   if(written)File.Move(profile,Path.Combine(stage,"default.txt"));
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
  if(!worker){SteamWorker(ids,apply);return;}
  ConnectSteam();
  try{
   var u=SteamAPI_SteamUGC_v021();if(u==IntPtr.Zero)throw new Exception("Steam UGC недоступен");
   var queued=new HashSet<ulong>();
   for(int pass=0;pass<=(apply?1800:0);pass++){
    SteamAPI_RunCallbacks();int sub=0,ready=0;
    foreach(var id in ids){
     uint state=SteamAPI_ISteamUGC_GetItemState(u,id);
     if((state&1)==0){
      if(apply&&pass==0){
       if(SteamAPI_ISteamUGC_SubscribeItem(u,id)==0)Warn("Steam отклонил запрос "+id);
       Thread.Sleep(250);SteamAPI_RunCallbacks();
      }
      continue;
     }
     sub++;
     if((state&60)==4)ready++;
     else if(apply&&(state&48)==0&&queued.Add(id))SteamAPI_ISteamUGC_DownloadItem(u,id,0);
    }
    if(pass%10==0||ready==ids.Length)Print("Steam   подписки "+sub+"/"+ids.Length+"   •   готовы "+ready+"/"+ids.Length);
    if(ready==ids.Length){if(apply)Waiting(null);return;}
    if(apply&&pass%10==0)Waiting("Загрузка Steam   "+ready+" / "+ids.Length+"   •   ждём все файлы");
    if(!apply)break;
    Thread.Sleep(1000);
   }
   Warn("Ожидают Steam (первые 10)   "+string.Join(", ",ids.Where(id=>(SteamAPI_ISteamUGC_GetItemState(u,id)&61)!=5).Take(10)));
   if(apply)throw new TimeoutException("Steam ещё загружает моды. Профиль сохранён без изменений. После загрузки повторите установку.");
  }finally{SteamAPI_Shutdown();}
 }

 static void Run(bool remote,bool install){
  if(!File.Exists(Path.Combine(game,"ProjectZomboid64.exe")))throw new Exception("Укажите папку с ProjectZomboid64.exe");
  if(install&&Process.GetProcesses().Any(p=>p.ProcessName.StartsWith("ProjectZomboid",StringComparison.OrdinalIgnoreCase)))throw new Exception("Закройте игру перед установкой");

  var files=ReadPack(remote);
  if(files.ContainsKey("launcher.json")){
   var descriptor=ParseSpec(files["launcher.json"],ModIds(TextOf(files["mods/default.txt"])));
   Print("Разделов аддонов   "+descriptor.addons.Length);
   if(descriptor.launch!=null)Print("Рекомендация по памяти Java   "+GB(Recommend((int)(Memory().total/MB),descriptor.launch.heapMiB)));
  }
  var ids=Lines(TextOf(files["Workshop.txt"])).Select(x=>ulong.Parse(x.Split('=').Last())).Distinct().ToArray();
  var jars=files.ContainsKey("Java.txt")?Lines(TextOf(files["Java.txt"])):new string[0];
  if(ids.Length==0||ids.Length>1000||jars.Any(x=>!Safe(x.Replace('\\','/'))))throw new Exception("Ошибка списка модов");
  string ws=Path.GetFullPath(Path.Combine(game,"../../workshop/content/108600"));
  int mods=Regex.Matches(TextOf(files["mods/default.txt"]),@"mod\s*=").Count;
  var changed=Changes(files,home);
  var patches=PatchNames(files);
  Print("Локальные файлы   "+changed.Length+" требуют обновления");
  if(install&&testlog==null){
   bool same=changed.Length==0;
   var rows=InstallRows(currentMeta[0],ids.Length,mods,same?new string[0]:patches);
   if(!Confirm("Сборка",same?"Проверить подписки?":"Установить сборку?",
      same?"Профиль и патчи уже совпадают. Дождёмся загрузок Steam и проверим запуск. Для установки ZombieBuddy появится отдельный запрос.":Explain,
      same?"Синхронизировать":"Установить",rows))throw new OperationCanceledException("Установка отменена");
  }
  bool buddy=UsesBuddy(files["mods/default.txt"]);
  if(install){
   Steam(ids,true);
   if(buddy){
    if(!ids.Contains(BuddyItem))throw new IOException("В профиле нет подписки на ZombieBuddy.");
    var missing=jars.FirstOrDefault(x=>!File.Exists(Path.Combine(ws,x)));
    if(missing!=null)throw new IOException("Не найден "+Path.GetFileName(missing)+". Проверьте папку игры и загрузки Steam.");
    EnsureLoader(ws);
   }
  }
  if(install && files.Keys.Any(k=>k.EndsWith(".hnb")))PrepareModels(files,ws);
  if(install){
   Print("Проверка Steam завершена. Сохраняем профиль и локальные патчи…");
   if(Process.GetProcesses().Any(p=>p.ProcessName.StartsWith("ProjectZomboid",StringComparison.OrdinalIgnoreCase)))throw new Exception("Закройте игру и повторите установку");
   if(changed.Length!=0)Install(files,home);
   else Print("Файлы уже актуальны. Повторная копия не нужна.");
   if(buddy)MarkBuild42(Path.Combine(home,"mods"));
   Directory.CreateDirectory(cache);
   File.WriteAllBytes(Path.Combine(cache,currentMeta[1]+".zip"),currentData);
   File.WriteAllLines(Path.Combine(cache,"manifest.txt"),currentMeta);
   Print("Профиль сохранён. Проверяем файлы.");
  }
  var absent=jars.Where(x=>!File.Exists(Path.Combine(ws,x))).ToList();
  Print("Java-файлы   "+(jars.Length-absent.Count)+"/"+jars.Length);
  if(absent.Count>0)warnings=true;
  foreach(var j in absent)Print("Нет   "+Path.GetFileName(j));
  if(buddy){
   if(!LoaderReady(game))Warn("Для установки ZombieBuddy нажмите «Установить / обновить» и подтвердите установку загрузчика.");
   else Print("ZombieBuddy   файлы и параметр обычного запуска Steam на месте.");
   if(!File.Exists(Path.Combine(home,"mods",Reset42)))Warn("При первом запуске игра очистит профиль. Повторите установку.");
   if(ModIds(TextOf(files["mods/default.txt"])).Contains("ChadOptimizer")&&!File.Exists(Path.Combine(game,"chadboot","ChadBoot.jar")))
    Print("В окне ZombieBuddy проверьте ChadBoot и Viewpoint. После разрешения ChadBoot перезапустите игру.");
  }
  foreach(var kv in files.Where(a=>a.Key.StartsWith("mods/"))){
   string p=Path.Combine(home,kv.Key);
   if(!ModMatches(kv.Key,kv.Value,home))Warn("Отсутствует или изменён   "+kv.Key);
  }
  Print("Профиль сборки   "+Regex.Matches(TextOf(files["mods/default.txt"]),@"mod\s*=").Count+" модов");
  var notes=new List<string>();
  var version=Path.Combine(home,"version.txt");
  var build=File.Exists(version)?BuildNumber(File.ReadAllText(version)):42023000;
  if(CheckOrder(ModIds(TextOf(files["mods/default.txt"])),ids.Select(id=>Path.Combine(ws,id.ToString(),"mods")).Concat(new[]{Path.Combine(home,"mods")}),build,notes)>0)warnings=true;
  foreach(var note in notes)Print(note);
  if(!install)Steam(ids,false);
  outcome=warnings?"Нужна проверка   /   См. журнал":"Файлы и подписки проверены";
  Print(warnings?"Проверка завершена с замечаниями.":"Проверка пройдена. Разрешения Java подтверждаются в игре.");
 }
 [STAThread]static int Main(string[] args){
  if(args.Length==1&&args[0]=="--steam-worker")return WorkerMain();
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  if(args.Length==1&&args[0]=="--check-release")return TestUpdate();
  if(args.Length==1&&args[0]=="--check-login")return TestUpdate(true);
  if(args.Length==2&&args[0]=="--remote-test"){
   home=Path.Combine(Path.GetTempPath(),"ElKasha-"+Guid.NewGuid());Directory.CreateDirectory(home);
   testlog=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test.log");
   try{game=Find();SelectSource(args[1]);var files=ReadPack(true);PrepareModels(files,Path.GetFullPath(Path.Combine(game,"../../workshop/content/108600")));Install(files,home);Install(files,home);cache=Path.Combine(home,"cache");Directory.CreateDirectory(cache);File.WriteAllBytes(Path.Combine(cache,currentMeta[1]+".zip"),currentData);File.WriteAllLines(Path.Combine(cache,"manifest.txt"),currentMeta);Run(false,false);return 0;}
   catch(Exception e){Print(e.ToString());return 1;}
  }
  Application.EnableVisualStyles();
  if(args.Length==1&&args[0]=="--preview-dialog"){PreviewDialog();return 0;}
  if(args.Length==1&&args[0]=="--audit"){
   headless=true;
   try{
    SelectSource(File.ReadLines(history).First());game=File.ReadAllText(Path.Combine(app,"game.txt"));
    Audit("PZ Launcher "+Current.ToString(3)+"   /   Проверка установленного профиля");
    using(var f=new Launcher()){
     SelectSource(File.ReadLines(history).First());
     f.CreateControl();var h=log.Handle;Run(false,false);
    }
    return warnings?2:0;
   }catch(Exception e){Audit(e.ToString());return 1;}
  }
  using(var f=new Launcher()){if(args.Length==1&&args[0]=="--preview"){f.Show();Application.DoEvents();using(var b=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(b,new Rectangle(0,0,f.Width,f.Height));b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview.png"));}return 0;}Application.Run(f);}return 0;
 }
}
