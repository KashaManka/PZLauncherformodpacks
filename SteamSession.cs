using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

partial class Launcher {
 [DllImport(dll)] static extern IntPtr SteamAPI_SteamUser_v023();
 [DllImport(dll)] static extern byte SteamAPI_ISteamUser_BLoggedOn(IntPtr user);
 static volatile bool cancelled;
 static Button cancelWait;
 static bool headless;
 static string loadedSteamApi;
 static void Waiting(string message){
  if(testlog!=null||headless)return;
  log.Invoke(new Action(()=>{
   var window=(Launcher)log.FindForm();
   cancelWait.Visible=message!=null;
   cancelWait.Enabled=true;
   window.status.Text=message??"Продолжаем…";
  }));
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
