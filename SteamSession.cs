using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Linq;
using System.Text;
using Microsoft.Win32;

partial class Launcher {
 [DllImport(dll)] static extern IntPtr SteamAPI_SteamUser_v023();
 [DllImport(dll)] static extern byte SteamAPI_ISteamUser_BLoggedOn(IntPtr user);
 static volatile bool cancelled;
 static Button cancelWait;
 static bool headless;
 static string loadedSteamApi;
 static void Waiting(string message){
  if(worker){Console.WriteLine("W"+message);return;}
  if(testlog!=null||headless)return;
  log.Invoke(new Action(()=>{
   var window=(Launcher)log.FindForm();
   cancelWait.Visible=message!=null;
   cancelWait.Enabled=true;
   window.status.Text=message??"Продолжаем…";
  }));
 }
 // Steam tracks the calling PID as game 108600 until process exit, even after Shutdown.
 static bool worker;
 static int WorkerMain(){
  if(!Console.IsInputRedirected||!Console.IsOutputRedirected)return 1;
  worker=true;
  Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
  try{
   using(var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8)){
    game=input.ReadLine();
    bool apply=input.ReadLine()=="apply";
    var ids=input.ReadLine().Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Select(ulong.Parse).ToArray();
    if(ids.Length>1000||!File.Exists(Path.Combine(game,"ProjectZomboid64.exe")))return 1;
    if(ids.Length==0){ConnectSteam();SteamAPI_Shutdown();}
    else Steam(ids,apply);
    return warnings?2:0;
   }
  }catch(Exception ex){Console.WriteLine("E"+ex.Message);return 1;}
  finally{
   // A newly started Steam client can inherit stdout and keep it open for hours.
   // End the protocol explicitly after Shutdown. The exit code remains authoritative.
   Console.WriteLine("DONE");
  }
 }
 static string ReadWorkerOutput(StreamReader output,Func<bool> exited){
  string error="Не удалось подключиться к Steam";
  while(true){
   var read=output.ReadLineAsync();
   while(!read.Wait(200)){
    CancelPoint();
    if(exited()&&!read.Wait(500))throw new IOException("Проверка Steam прервалась без ответа. Повторите проверку.");
   }
   var line=read.Result;
   if(line=="DONE")return error;
   if(line==null)throw new IOException("Процесс проверки Steam завершился без подтверждения. "+error);
   if(line.StartsWith("W"))Waiting(line.Length==1?null:line.Substring(1));
   if(line.StartsWith("L"))Print(line.Substring(1));
   if(line.StartsWith("E"))error=line.Substring(1);
  }
 }
 static void SteamWorker(ulong[] ids,bool apply){
  var start=new ProcessStartInfo(Application.ExecutablePath,"--steam-worker"){
   UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
   StandardOutputEncoding=Encoding.UTF8
  };
  using(var proc=Process.Start(start)){
   try{
    byte[] request=Encoding.UTF8.GetBytes(game+"\n"+(apply?"apply":"check")+"\n"+string.Join(",",ids)+"\n");
    proc.StandardInput.BaseStream.Write(request,0,request.Length);proc.StandardInput.Close();
    var error=ReadWorkerOutput(proc.StandardOutput,()=>proc.HasExited);
    if(!proc.WaitForExit(15000))throw new TimeoutException("Процесс проверки Steam не закрылся за 15 секунд.");
    CancelPoint();
    if(proc.ExitCode==2)warnings=true;
    else if(proc.ExitCode!=0)throw new Exception(error);
   }finally{if(!proc.HasExited)proc.Kill();}
  }
 }
 static void ReadyToPlay(){
  if(!HasSession())SteamWorker(new ulong[0],false);
  for(int i=0;i<50;i++){
   if(GameRunning())throw new Exception("Игра уже запущена.");
   if(Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\Apps\108600","Running",0))==0)return;
   Thread.Sleep(200);
  }
  throw new Exception("Steam всё ещё отмечает игру запущенной. Проверьте состояние в библиотеке.");
 }
 static void CancelPoint(){
  if(cancelled)throw new OperationCanceledException("Ожидание входа отменено");
 }
 static bool RunningSteam(){
  var processes=Process.GetProcessesByName("steam");
  foreach(var p in processes)p.Dispose();
  return processes.Length>0;
 }
 static bool HasSession(){
  return RunningSteam() && Convert.ToInt64(Registry.GetValue(
    @"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess","ActiveUser",0))!=0;
 }
 static void OpenSteam(){
  var exe=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamExe",null) as string;
  if(string.IsNullOrWhiteSpace(exe)||!File.Exists(exe)){
   var root=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath",null) as string;
   exe=Path.Combine(root??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"),"steam.exe");
  }
  if(!Path.IsPathRooted(exe)||!string.Equals(Path.GetFileName(exe),"steam.exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(exe))
   throw new Exception("Steam не найден. Установите клиент Steam и повторите попытку.");
  using(var started=Process.Start(new ProcessStartInfo(Path.GetFullPath(exe)){
   UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Path.GetFullPath(exe)),WindowStyle=ProcessWindowStyle.Normal
  })){}
 }
 static void LoadSteamApi(){
  var file=Path.GetFullPath(Path.Combine(game,dll));
  if(loadedSteamApi!=null){
   if(!string.Equals(file,loadedSteamApi,StringComparison.OrdinalIgnoreCase))throw new Exception("После смены папки игры перезапустите лаунчер.");
   return;
  }
  if(!File.Exists(file)||LoadLibrary(file)==IntPtr.Zero)throw new Exception("Проверьте steam_api64.dll в папке игры");
  loadedSteamApi=file;
 }
 // Return with one live API session. The caller owns SteamAPI_Shutdown.
 static void ConnectSteam(){
  bool connected=false,initialized=false;
  var clock=Stopwatch.StartNew();
  var initClock=new Stopwatch();
  IntPtr err=Marshal.AllocHGlobal(1024);
  try{
   if(!HasSession()){
    Print(RunningSteam()?"Открываем окно входа Steam…":"Запускаем Steam…");
    OpenSteam();
    Waiting("Войдите в Steam и подтвердите Steam Guard, если потребуется");
    Print("Ждём входа в приложении Steam. После входа продолжим автоматически.");
   }
   string last=null;
   while(true){
    CancelPoint();
    if((headless||testlog!=null)&&clock.Elapsed.TotalMinutes>2)throw new TimeoutException("Steam не подключился за две минуты.");
    if(!HasSession()){
     if(initialized){SteamAPI_Shutdown();initialized=false;}
     initClock.Reset();
     if(clock.Elapsed.TotalSeconds>8&&!RunningSteam()&&last!="closed"){
      Waiting("Steam закрыт. Откройте его или отмените ожидание.");
      Print("Клиент Steam закрыт. Ждём запуска.");last="closed";
     }
     Thread.Sleep(700);continue;
    }
    if(!initialized){
     LoadSteamApi();
     Environment.SetEnvironmentVariable("SteamAppId","108600");
     if(!initClock.IsRunning)initClock.Start();
     initialized=SteamAPI_InitFlat(err)==0;
     if(!initialized&&initClock.Elapsed.TotalSeconds>45)
      throw new Exception("Не удалось подключиться к Steam. Проверьте наличие Project Zomboid в библиотеке и одинаковые права запуска Steam и лаунчера.");
    }
    if(initialized){
     SteamAPI_RunCallbacks();
     var user=SteamAPI_SteamUser_v023();
     if(user!=IntPtr.Zero&&SteamAPI_ISteamUser_BLoggedOn(user)!=0){
      CancelPoint();Waiting(null);CancelPoint();
      Print("Steam в сети. Вход подтверждён.");
      connected=true;return;
     }
    }
    if(last!="online"){
     Waiting("Ожидаем подключения Steam к сети…");
     Print("Ждём подключения Steam к сети. Проверьте, что автономный режим выключен.");last="online";
    }
    Thread.Sleep(900);
   }
  }finally{
   Marshal.FreeHGlobal(err);
   if(!connected&&initialized)SteamAPI_Shutdown();
  }
 }
}
