using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

partial class Launcher {
 const string Reset42="reset-mods-42_00.txt";
 const string NativeArg="-agentlib:zbNative";
 const ulong BuddyItem=3619862853UL;
 // Pinned Workshop release 2.3.4. A pack cannot specify a binary, a path or a JVM argument.
 static readonly string[] LoaderNames={"ZombieBuddy.jar","zbNative.dll"};
 static readonly string[] LoaderHashes={
  "EB79B9876332010733A8E0D7CE4FE0377846059A9E28859029E2A0FB449F6CF2",
  "C2AE9335E717EE24B2F4A40D1A3BF77F1519762A72A0459E766A2BBAFC077F6C"};
 static bool UsesBuddy(byte[] profile){return ModIds(TextOf(profile)).Contains("ZombieBuddy");}
 static bool HasAgent(string arg){
  return arg.Equals(NativeArg,StringComparison.OrdinalIgnoreCase)||arg.StartsWith(NativeArg+"=",StringComparison.OrdinalIgnoreCase);
 }
 static string EnableNative(string json){
  var args=ArgsOf(json);
  if(args.Count(HasAgent)>1||args.Any(x=>Regex.IsMatch(x,@"(?i)^-(javaagent|agentpath):.*(zombiebuddy|zbnative)")))
    throw new InvalidDataException("Проверьте повторные параметры ZombieBuddy в ProjectZomboid64.json.");
  if(args.Any(HasAgent))return json;
  var m=Regex.Match(json,"\"vmArgs\"\\s*:\\s*\\[");
  if(!m.Success)throw new InvalidDataException("Не найден vmArgs");
  var next=json.Insert(m.Index+m.Length,"\""+NativeArg+"\",");
  if(!ArgsOf(next).SequenceEqual(new[]{NativeArg}.Concat(args)))throw new InvalidDataException("Не удалось сохранить параметры игры");
  return next;
 }
 static bool LoaderReady(string dir){
  string file=Path.Combine(dir,"ProjectZomboid64.json");
  return LoaderNames.All(n=>File.Exists(Path.Combine(dir,n))&&new FileInfo(Path.Combine(dir,n)).Length>0)
    &&File.Exists(file)&&ArgsOf(ConfigText(file)).Count(HasAgent)==1;
 }
 static byte[][] LoaderFiles(string ws){
  var files=new byte[2][];
  for(int i=0;i<2;i++){
   string path=Path.Combine(ws,"3619862853","mods","ZombieBuddy","libs",LoaderNames[i]);
   if(!File.Exists(path)||new FileInfo(path).Length>32*1024*1024)throw new IOException("Нет файла ZombieBuddy в Workshop. Проверьте подписку 3619862853 и папку игры.");
   files[i]=File.ReadAllBytes(path);
   if(Hash(files[i])!=LoaderHashes[i])throw new InvalidDataException("Изменилась версия ZombieBuddy. Используйте установщик автора для обычного запуска через JSON или обновите лаунчер.");
  }
  return files;
 }
 static void InstallLoader(string dir,string ws){
  if(!File.Exists(Path.Combine(dir,"ProjectZomboid64.exe"))||GameRunning())throw new IOException("Закройте игру и проверьте её папку.");
  string vm=Path.Combine(dir,"ProjectZomboid64.json"),old=ConfigText(vm),next=EnableNative(old);
  var data=LoaderFiles(ws);
  string backup=Path.Combine(BackupDir,"ZombieBuddy-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(backup);
  var undo=new Stack<Action>();
  try{
   for(int i=0;i<2;i++){
    string dest=Path.Combine(dir,LoaderNames[i]),saved=Path.Combine(backup,LoaderNames[i]);
    bool exists=File.Exists(dest);
    if(exists){
     if((File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0)throw new IOException("Ссылка вместо файла ZombieBuddy");
     if(FileDigest(dest)==LoaderHashes[i])continue;
     File.Copy(dest,saved);
    }
    string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{
     File.WriteAllBytes(tmp,data[i]);
     if(GameRunning())throw new IOException("Игра запущена");
     if(exists)File.Replace(tmp,dest,null);else File.Move(tmp,dest);
     undo.Push(()=>{if(exists)File.Copy(saved,dest,true);else File.Delete(dest);});
    }finally{if(File.Exists(tmp))File.Delete(tmp);}
   }
   ReplaceConfig(vm,old,next);
  }catch{while(undo.Count!=0)undo.Pop()();throw;}
 }
 static void EnsureLoader(string ws){
  if(LoaderReady(game))return;
  if(testlog!=null||headless)throw new IOException("Требуется установка ZombieBuddy через приложение.");
  if(!Confirm("Java для Project Zomboid","Установить ZombieBuddy?",
    "Для обычного запуска через Steam. Java-моды получают доступ к файлам компьютера. Продолжайте, если доверяете ZombieBuddy. Если в Steam уже задан -agentlib:zbNative, уберите дубликат перед игрой.",
    "Установить",new[]{"Источник","Workshop 3619862853 · ZombieBuddy 2.3.4","Папка",game,"Файлы","ZombieBuddy.jar и zbNative.dll","Параметр","ProjectZomboid64.json   "+NativeArg}))
   throw new OperationCanceledException("Установка ZombieBuddy отменена. Профиль не изменён.");
  InstallLoader(game,ws);
  Print("ZombieBuddy установлен. Выберите обычный запуск Steam. Подтвердите доверенные Java-моды в окне ZombieBuddy.");
 }
 static void MarkBuild42(string dir){
  // PZ's resetDefaultModsForNewRelease("42_00") clears the first manually installed mod list.
  var marker=Path.Combine(dir,Reset42);
  if(File.Exists(marker))return;
  using(var f=new FileStream(marker,FileMode.CreateNew,FileAccess.Write))
  using(var w=new StreamWriter(f,utf))w.Write("If this file does not exist, default.txt will be reset to empty (no mods active).");
 }
 static void RestoreEmptyProfile(string current,byte[] profile){
  if(ModIds(current).Length!=0||ModIds(TextOf(profile)).Length==0||GameRunning())
    throw new IOException("Нельзя перезаписать активный профиль.");
  Directory.CreateDirectory(Path.GetDirectoryName(ProfileFile));
  if(File.Exists(ProfileFile))ReplaceConfig(ProfileFile,current,TextOf(profile));
  else using(var f=new FileStream(ProfileFile,FileMode.CreateNew,FileAccess.Write))f.Write(profile,0,profile.Length);
  if(!ModIds(ConfigText(ProfileFile)).SequenceEqual(ModIds(TextOf(profile))))throw new IOException("Игра изменила профиль. Повторите установку.");
 }
 static void CheckBeforePlay(){
  if(!File.Exists(Path.Combine(cache,"manifest.txt")))return;
  var pack=ReadPack(false,true);
  var profile=pack["mods/default.txt"];
  if(!UsesBuddy(profile))return;
  var expected=ModIds(TextOf(profile));
  string current=File.Exists(ProfileFile)?ConfigText(ProfileFile):"";
  var active=ModIds(current);
  if(active.Length>0&&!active.SequenceEqual(expected,StringComparer.OrdinalIgnoreCase))
   throw new IOException("В игре выбран другой набор модов. Для этой сборки нажмите «Установить / обновить».");
  string ws=Path.GetFullPath(Path.Combine(game,"../../workshop/content/108600"));
  if(pack.ContainsKey("Java.txt")&&Lines(TextOf(pack["Java.txt"])).Any(k=>!Safe(k.Replace('\\','/'))||!File.Exists(Path.Combine(ws,k))))
    throw new IOException("Не все Java-моды загружены в Steam. Нажмите «Установить / обновить».");
  if(active.Length==0){
   if(!Confirm("Профиль","Восстановить моды?","Список активных модов пуст. Восстановить порядок из установленной сборки перед запуском?","Восстановить",new[]{"Количество",expected.Length.ToString(),"Профиль",ProfileFile}))
     throw new OperationCanceledException("Запуск отменён.");
  }
  EnsureLoader(ws);
  if(GameRunning())throw new IOException("Игра уже запущена.");
  Directory.CreateDirectory(Path.GetDirectoryName(ProfileFile));
  if(active.Length==0){
   RestoreEmptyProfile(current,profile);
   Print("Профиль восстановлен из кэша. Модов "+expected.Length);
  }
  MarkBuild42(Path.GetDirectoryName(ProfileFile));
  Print("Профиль проверен. Модов "+expected.Length+". ZombieBuddy подключён для обычного запуска Steam.");
 }
}
