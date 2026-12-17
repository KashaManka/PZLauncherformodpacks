using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Text.RegularExpressions;

partial class Launcher {
 static string LogDir {get{return Path.Combine(app,"Logs");}}
 static string LogFile {get{return Path.Combine(LogDir,DateTime.Now.ToString("yyyy-MM-dd")+".log");}}
 static readonly object logLock=new object();
 static bool warnings;
 static string outcome;
 static string Audit(string message){
  string safe=Regex.Replace(message,@"(?i)https?://[^\s]+","[ссылка]").Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"%USERPROFILE%");
  string line=DateTime.Now.ToString("HH:mm:ss")+"   "+safe.Replace('\r',' ').Replace('\n',' ');
  lock(logLock){
   try{
    Directory.CreateDirectory(LogDir);
    File.AppendAllText(LogFile,line+Environment.NewLine);
   }catch(Exception){return line+"   [не удалось записать журнал]";}
  }
  return line;
 }
 static string Previous(){
  try{
   if(Directory.Exists(LogDir)){
    string f=Directory.GetFiles(LogDir,"????-??-??.log").OrderByDescending(x=>x).FirstOrDefault();
    if(f!=null){
     var lines=File.ReadAllLines(f);
     return Path.GetFileNameWithoutExtension(f)+Environment.NewLine+string.Join(Environment.NewLine,lines.Skip(Math.Max(0,lines.Length-100)))+Environment.NewLine;
    }
   }
  }catch(IOException){}
  return "";
 }
 static void Warn(string s){warnings=true;Print("Внимание   "+s);}
 static string[] Changes(Dictionary<string,byte[]> files,string root){
  return files.Where(a=>a.Key.StartsWith("mods/")).Where(a=>{
   var f=Path.Combine(root,a.Key);
   return !File.Exists(f)||Hash(File.ReadAllBytes(f))!=Hash(a.Value);
  }).Select(x=>x.Key).ToArray();
 }
 static bool Confirm(string section,string title,string body,string action,string[] rows){
  return (bool)log.Invoke(new Func<bool>(()=>Prompt.Ask(log.FindForm(),section,title,body,action,rows)));
 }
 static string[] InstallRows(string version,int subscriptions,int mods,string[] patches){
  var rows=new List<string>{"Источник",local?Path.GetFileName(origin):origin.Replace("https://",""),"Версия",version,"Профиль",mods+" модов  /  "+subscriptions+" подписок Steam"};
  if(patches.Length>0){rows.Add("Заменить");rows.Add(string.Join(", ",patches));}
  return rows.ToArray();
 }
 const string Explain="Steam подпишется на недостающие моды. Перед заменой профиля и папок создадим резервную копию. В сборке может быть код Lua и Java. Доверяйте только знакомым авторам.";
 static void PreviewDialog(){
  SelectSource(defaultUrl);
  using(var d=new Prompt("Сборка","Установить сборку?",Explain,"Установить",InstallRows("42.23.0-r1",227,252,new[]{"FPC_Compat_42_23"})))
  using(var img=new System.Drawing.Bitmap(d.Width,d.Height)){
   d.Show();Application.DoEvents();d.DrawToBitmap(img,d.ClientRectangle);
   img.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"dialog.png"));
  }
 }
}
