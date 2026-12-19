using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using Microsoft.Win32;
[assembly:AssemblyVersion("4.2.3.0")]
class Setup{
 static string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","PZLauncher");
 static string key=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\PZLauncher";
 static string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
 static string menu=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
 static string App{get{return Path.Combine(root,"PZLauncher.exe");}}
 static string Uninstaller{get{return Path.Combine(root,"Uninstall.exe");}}
 static string Link(string dir){return Path.Combine(dir,"PZ Launcher.lnk");}
 static void Shortcut(string dir,bool remove){
  dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
  string file=Link(dir);
  dynamic sc=shell.CreateShortcut(file);
  if(File.Exists(file)&&!string.Equals((string)sc.TargetPath,App,StringComparison.OrdinalIgnoreCase))return;
  if(remove){File.Delete(file);return;}
  sc.TargetPath=App;sc.WorkingDirectory=root;sc.IconLocation=App+",0";sc.Save();
 }
 static void Install(){
  Directory.CreateDirectory(root);
  string next=App+"."+Guid.NewGuid().ToString("N")+".new";
  try{
   using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("launcher"))
   using(var dst=File.Create(next))src.CopyTo(dst);
   if(File.Exists(App))File.Replace(next,App,null);else File.Move(next,App);
  }finally{if(File.Exists(next))File.Delete(next);}
  File.Copy(Application.ExecutablePath,Uninstaller,true);
  Shortcut(menu,false);Shortcut(desktop,false);
  using(var k=Registry.CurrentUser.CreateSubKey(key)){
   k.SetValue("DisplayName","PZ Launcher");k.SetValue("DisplayVersion",Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
   k.SetValue("DisplayIcon",App);k.SetValue("InstallLocation",root);
   k.SetValue("UninstallString","\""+Uninstaller+"\" /remove");
   k.SetValue("NoModify",1);k.SetValue("NoRepair",1);
  }
 }
 static void UpdateAndLaunch(Action launch){
  string suffix="."+Guid.NewGuid().ToString("N")+".bak";
  string[] paths={App,Uninstaller};
  bool installed=File.Exists(App);
  object version=Registry.GetValue(@"HKEY_CURRENT_USER\"+key,"DisplayVersion",null);
  foreach(string path in paths)if(File.Exists(path))File.Copy(path,path+suffix);
  try{
   Install();
   if(AssemblyName.GetAssemblyName(App).Version!=Assembly.GetExecutingAssembly().GetName().Version)
    throw new InvalidDataException("Не совпадает версия установленного лаунчера.");
   launch();
  }catch{
   foreach(string path in paths){
    if(File.Exists(path+suffix)){
     if(File.Exists(path))File.Replace(path+suffix,path,null);else File.Move(path+suffix,path);
    }else if(!installed&&File.Exists(path))File.Delete(path);
   }
   if(version!=null)Registry.SetValue(@"HKEY_CURRENT_USER\"+key,"DisplayVersion",version);
   throw;
  }
  foreach(string path in paths)try{File.Delete(path+suffix);}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 static int Update(string[] args){
  int pid;
  const string prefix=@"Local\PZLauncherUpdate-";
  Guid nonce;
  if(args.Length!=3||!int.TryParse(args[1],out pid)||pid<=0||
     !args[2].StartsWith(prefix,StringComparison.Ordinal)||
     !Guid.TryParseExact(args[2].Substring(prefix.Length),"N",out nonce))return 2;
  using(var ready=EventWaitHandle.OpenExisting(args[2]))
  using(var parent=Process.GetProcessById(pid)){
   if(parent.Handle==IntPtr.Zero||parent.HasExited)return 3;
   ready.Set();
   if(!parent.WaitForExit(30000))throw new IOException("Лаунчер не завершил работу за 30 секунд.");
  }
  UpdateAndLaunch(delegate{
   using(var next=Process.Start(new ProcessStartInfo(App,"--updated"){UseShellExecute=false,WorkingDirectory=root})){
    if(next==null)throw new IOException("Не удалось открыть лаунчер.");
   }
  });
  return 0;
 }
 static void Remove(){
  File.Delete(App);File.Delete(Uninstaller);
  Shortcut(menu,true);Shortcut(desktop,true);
  Registry.CurrentUser.DeleteSubKey(key,false);
  if(Directory.GetFileSystemEntries(root).Length==0)Directory.Delete(root);
 }
 [STAThread]static int Main(string[] args){
  Application.EnableVisualStyles();
  string arg=args.Length==1?args[0]:"";
  try{
   if(arg=="/test"){
    string dir=Path.Combine(Path.GetTempPath(),"PZSetup-"+Guid.NewGuid());Directory.CreateDirectory(dir);
    root=Path.Combine(dir,"App");menu=desktop=dir;key=@"Software\PZLauncherTest-"+Guid.NewGuid();
    Install();Install();if(!File.Exists(Link(dir))||!File.Exists(App))return 2;
    File.WriteAllText(App,"old version");
    try{UpdateAndLaunch(delegate{throw new IOException("restart test");});return 4;}
    catch(IOException){if(File.ReadAllText(App)!="old version")return 5;}
    bool started=false;
    UpdateAndLaunch(delegate{started=true;});
    if(!started||Directory.GetFiles(root,"*.bak").Length!=0)return 6;
    Remove();if(Directory.Exists(root)||File.Exists(Link(dir)))return 3;Directory.Delete(dir);return 0;
   }
   if(args.Length>0&&args[0]=="/update")return Update(args);
   if(arg=="/remove"||Application.ExecutablePath.Equals(Uninstaller,StringComparison.OrdinalIgnoreCase)){
    if(!Prompt.Ask(null,"Удаление","Удалить PZ Launcher?","Удалим приложение и ярлыки. Моды, настройки, кэш и сохранения останутся на компьютере.","Удалить"))return 0;
    string tmp=Path.Combine(Path.GetTempPath(),"PZRemove-"+Guid.NewGuid()+".exe");
    File.Copy(Application.ExecutablePath,tmp);Process.Start(tmp,"/cleanup");return 0;
   }
   if(arg=="/cleanup"){
    Thread.Sleep(900);Remove();
    Prompt.Info(null,"Приложение удалено","Файлы игры и ваши настройки сохранены.");return 0;
   }
   if(arg=="/quiet"){Install();return 0;}
   using(var f=new Form{Text="Установка PZ Launcher",StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(560,372),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,BackColor=Color.FromArgb(20,24,31),ForeColor=Color.White,Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)}){
    var hero=new Panel{Dock=DockStyle.Top,Height=166,BackgroundImage=Art.Sunset(),BackgroundImageLayout=ImageLayout.Stretch};
    hero.Controls.Add(new Label{Text="PZ LAUNCHER",Font=new Font("Segoe UI",24,FontStyle.Bold,GraphicsUnit.Pixel),BackColor=Color.Transparent,AutoSize=true,Location=new Point(24,58)});
    f.Controls.Add(hero);
    f.Controls.Add(new Label{Text="Установка для текущего пользователя\r\n"+root+"\r\n\r\nЯрлыки появятся на рабочем столе и в меню «Пуск».",Location=new Point(23,183),Size=new Size(516,100),Font=new Font("Segoe UI",14,GraphicsUnit.Pixel)});
    Button b=new Button{Text="Установить и открыть",Location=new Point(24,298),Size=new Size(248,48),BackColor=Color.FromArgb(214,75,37),FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel)};
    b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>{try{Install();Process.Start(App);f.Close();}catch(Exception ex){Prompt.Info(f,"Ошибка установки",ex.Message);}};f.Controls.Add(b);
    Application.Run(f);
   }
   return 0;
  }catch(Exception ex){if(arg!="/test"&&arg!="/quiet")Prompt.Info(null,"Операция прервана","Закройте лаунчер и повторите попытку.\n"+ex.Message);return 1;}
 }
}
