using System;
using System.IO;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Security.Cryptography;

partial class Launcher {
 class Approval { public string jarHash{get;set;} public bool decision{get;set;} }
 class StoreData { public int formatVersion{get;set;} public Approval[] mods{get;set;} }
 static string ApprovalPath{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".zombie_buddy","mod_approvals.json");}}
 static string FileDigest(string file){
  using(var sha=SHA256.Create())using(var input=File.OpenRead(file))return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
 }
 static void JavaStatus(string folder,string ws,string[] jars,List<string> output){
  var permissions=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
  var store=ApprovalPath;
  if(File.Exists(store)){
   try{
    var data=Json().Deserialize<StoreData>(File.ReadAllText(store));
    if(data.formatVersion!=2||data.mods==null)throw new InvalidDataException();
    foreach(var item in data.mods)if(item.jarHash!=null)permissions[item.jarHash]=item.decision;
   }catch(Exception){output.Add("Формат разрешений неизвестен. Проверьте окно ZombieBuddy.");}
  }else output.Add("Нет сохранённых решений. В ZombieBuddy отметьте Save decisions to disk перед OK.");
  int present=0,allowed=0,denied=0,count=0;
  var lines=new List<string>();
  foreach(string rel in jars){
   string r=rel.Replace('\\','/');
   if(!Safe(r)||!Regex.IsMatch(r,@"^\d+/mods/.+\.jar$",RegexOptions.IgnoreCase))continue;
   var full=Path.Combine(ws,r);var name=Path.GetFileName(r);
   if(!File.Exists(full)){lines.Add("Нет файла    "+name);continue;}
   present++;
   if(!r.Contains("/media/java/")){lines.Add("Внешний загрузчик    "+name);continue;}
   count++;string hash=FileDigest(full);bool decision;
   string verdict="Нет решения";
   if(permissions.TryGetValue(hash,out decision)){
    if(decision)allowed++;else denied++;
    verdict=decision?"Разрешён":"Отклонён";
   }
   lines.Add(verdict+"    "+name+"    /    "+hash.Substring(0,12));
  }
  if(!File.Exists(Path.Combine(folder,"ZombieBuddy.jar"))||!File.Exists(Path.Combine(folder,"zbNative.dll")))
   output.Add("Проверьте установку ZombieBuddy в папке игры.");
  output.Add("Файлы "+present+"/"+jars.Length+"   •   SHA-256 разрешены "+allowed+"/"+count+"   •   отклонены "+denied);
  output.Add("Новые версии требуют проверки. Решения по автору здесь не учитываются.");
  output.AddRange(lines);
 }
 static int BuildNumber(string text){
  var m=Regex.Match(text,@"^(\d{1,3})(?:\.(\d{1,3}))?(?:\.(\d{1,3}))?");
  if(!m.Success)return -1;
  return int.Parse(m.Groups[1].Value)*1000000+(m.Groups[2].Success?int.Parse(m.Groups[2].Value)*1000:0)+(m.Groups[3].Success?int.Parse(m.Groups[3].Value):0);
 }
 static IEnumerable<string> SplitMods(string value){
  return value.Split(',',';').Select(x=>x.Trim().TrimStart('\\')).Where(x=>x.Length>0);
 }
 static int CheckOrder(string[] ids,IEnumerable<string> roots,int build,List<string> output){
  var found=new Dictionary<string,Dictionary<string,string>>();
  var warnings=new HashSet<string>();
  var pos=new Dictionary<string,int>();
  for(int i=0;i<ids.Length;i++){
   if(pos.ContainsKey(ids[i]))warnings.Add("Повтор в профиле    "+ids[i]);else pos[ids[i]]=i;
  }
  foreach(var root in roots.Distinct(StringComparer.OrdinalIgnoreCase)){
   if(!Directory.Exists(root))continue;
   foreach(var dir in Directory.GetDirectories(root)){
    var paths=Directory.GetDirectories(dir).Where(d=>Regex.IsMatch(Path.GetFileName(d),@"^42(?:\.\d+){0,2}$")&&BuildNumber(Path.GetFileName(d))<=build)
      .OrderByDescending(d=>BuildNumber(Path.GetFileName(d))).Concat(new[]{Path.Combine(dir,"common"),dir});
    var file=paths.Select(d=>Path.Combine(d,"mod.info")).FirstOrDefault(File.Exists);
    if(file==null)continue;
    var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    foreach(var line in File.ReadLines(file)){
     int eq=line.IndexOf('=');if(eq<1)continue;
     string k=line.Substring(0,eq).Trim(),v=line.Substring(eq+1).Trim();
     if(map.ContainsKey(k)&&Regex.IsMatch(k,"(?i)^(require|incompatible|loadModAfter|loadModBefore)$"))map[k]+=","+v;else map[k]=v;
    }
    string id;
    if(!map.TryGetValue("id",out id)||!pos.ContainsKey(id))continue;
    if(found.ContainsKey(id))warnings.Add("Два источника у мода    "+id);else found.Add(id,map);
   }
  }
  foreach(var id in pos.Keys){
   Dictionary<string,string> map;
   if(!found.TryGetValue(id,out map)){warnings.Add("Не найден mod.info    "+id);continue;}
   foreach(var key in new[]{"require","incompatible","loadModAfter","loadModBefore","loadAfter","loadBefore"}){
    string value;if(!map.TryGetValue(key,out value))continue;
    foreach(var dep in SplitMods(value)){
     if(!pos.ContainsKey(dep)){if(key=="require")warnings.Add("Зависимость    "+id+" требует "+dep);continue;}
     if(key=="incompatible")warnings.Add("Несовместимость    "+id+" и "+dep);
     else if(key.EndsWith("Before")?pos[id]>pos[dep]:pos[id]<pos[dep])
      warnings.Add("Порядок    "+(key.EndsWith("Before")?id+" перед "+dep:dep+" перед "+id));
    }
   }
   foreach(var key in new[]{"versionMin","versionMax"}){
    string v;if(!map.TryGetValue(key,out v))continue;
    int n=BuildNumber(v);if(n<0)continue;
    if(key=="versionMax")n+=v.Split('.').Length==1?999999:v.Split('.').Length==2?999:0;
    if(key=="versionMin"?build<n:build>n)warnings.Add("Версия    "+id+"   "+key+" "+v);
   }
  }
  output.Add("Найдено "+found.Count+"/"+ids.Length+"   •   замечаний "+warnings.Count+"   •   по данным mod.info");
  output.AddRange(warnings.OrderBy(x=>x));
  return warnings.Count;
 }
 static void DetectLog(string file,List<string> output){
  if(!File.Exists(file)){output.Add("console.txt пока отсутствует");return;}
  var rules=new Dictionary<string,string>{
   {"OutOfMemoryError: Java heap space","Переполнение кучи Java. Проверьте лимит и свободную память."},
   {"OutOfMemoryError: (Direct buffer|Metaspace|unable to create)|Native memory allocation.*failed","Недостаток памяти вне кучи Java. Повышение -Xmx может ухудшить ситуацию."},
   {"GL_OUT_OF_MEMORY|OpenGL.*out of memory","Ошибка выделения памяти OpenGL. Проверьте VRAM и сжатие текстур."},
   {"VPISO native effects shader compile failed","VPISO не скомпилировал шейдер. Для проверки отключите эффекты в разделе «Изометрия»."},
   {"(Exception|ERROR|\\bat\\s+).*BakedPoses\\.skinned","BakedPoses в стеке ошибки. Проверьте версии Viewpoint и Riverside Pose Guard."},
   {"Viewpoint crash report|Viewpoint.*(?:crashed while|disabled due to|fatal error)","Сбой Viewpoint. Сверьте последнее изменение аддонов."},
   {"NoClassDefFoundError|ClassNotFoundException|NoSuchMethodError","Ошибка загрузки класса или метода. Проверьте версии Java-модулей."},
   {"workshop item version is different|WorkshopItemVersionMismatch","Версии Workshop на клиенте и сервере отличаются."},
   {"required mod .*not found|missing required mod","В журнале отсутствует зависимость мода."},
   {"EXCEPTION_ACCESS_VIOLATION|A fatal error has been detected","Обнаружен аварийный выход JVM."}
  };
  var hits=new HashSet<string>();var exceptions=new Dictionary<string,int>();int lua=0,errors=0;
  var type=new Regex(@"\b([A-Za-z][A-Za-z0-9]{1,60}(?:Exception|Error))(?=:|$)");
  var patterns=rules.Select(k=>new{rx=new Regex(k.Key,RegexOptions.IgnoreCase),message=k.Value}).ToArray();
  using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
   if(input.Length>16*MB){input.Seek(-16*MB,SeekOrigin.End);output.Add("Обработан конец журнала (16 МБ).");}
   using(var reader=new StreamReader(input)){
    string line;
    while((line=reader.ReadLine())!=null){
     if(line.StartsWith("ERROR:")){errors++;if(line.StartsWith("ERROR: Lua"))lua++;}
     if(line.StartsWith("LOG")&&!Regex.IsMatch(line,@"(?i)exception|error|failed|crash|disabled due|mismatch|not found|workshop item|missing required|\bat\s+.*BakedPoses"))continue;
     var m=type.Match(line);if(m.Success&&!line.Contains("MISSING in SettingsTable")){int n;var k=m.Value;exceptions.TryGetValue(k,out n);exceptions[k]=n+1;}
     foreach(var rule in patterns)if(!hits.Contains(rule.message)&&rule.rx.IsMatch(line))hits.Add(rule.message);
    }
   }
  }
  output.Add(File.GetLastWriteTime(file).ToString("g")+"   •   строк ERROR "+errors+"   •   из них Lua "+lua);
  if(hits.Count==0)output.Add("Известных признаков аварии в console.txt не обнаружено.");
  output.AddRange(hits);output.AddRange(exceptions.OrderByDescending(x=>x.Value).Take(6).Select(x=>x.Key+"   × "+x.Value));
 }
 static string Report(string gameDir,Dictionary<string,byte[]> files){
  var output=new List<string>();
  string versionPath=Path.Combine(home,"version.txt");
  string version=File.Exists(versionPath)?Regex.Match(File.ReadAllText(versionPath),@"^\d+\.\d+(\.\d+)?").Value:"";
  var mem=Memory();
  output.Add("PZ Launcher "+Current.ToString(2)+"    /    Project Zomboid "+(version==""?"версия неизвестна":version));
  output.Add("ОЗУ "+GB((long)mem.total/MB)+"    •    свободно "+GB((long)mem.available/MB));
  try{
   string vm=ConfigText(Path.Combine(gameDir,"ProjectZomboid64.json"));
   output.Add("Лимит Java "+GB(ReadLimits(vm).heapMiB)+"    •    zbNative "+(vm.Contains("-agentlib:zbNative")?"подключён":"не найден"));
  }catch(Exception){output.Add("Параметры Java не удалось прочитать.");}
  output.Add(LastSession());output.Add("\r\nЖУРНАЛ ИГРЫ");
  DetectLog(Path.Combine(home,"console.txt"),output);
  if(File.Exists(ProfileFile)&&File.Exists(Path.Combine(gameDir,"ProjectZomboid64.exe"))){
   string ws=Path.GetFullPath(Path.Combine(gameDir,"../../workshop/content/108600"));
   var ids=ModIds(File.ReadAllText(ProfileFile));
   output.Add("\r\nЗАВИСИМОСТИ И ПОРЯДОК");
   IEnumerable<string> roots;
   if(files!=null){
    roots=Lines(TextOf(files["Workshop.txt"])).Select(s=>s.Split('=').Last()).Where(x=>Regex.IsMatch(x,@"^\d+$")).Select(x=>Path.Combine(ws,x,"mods"));
    output.Add("Изменённых файлов профиля и патчей    "+Changes(files,home).Length);
   }else{
    output.Add("Профиль без совпадающей сборки. Поиск по локальному Workshop.");
    roots=Directory.Exists(ws)?Directory.GetDirectories(ws).Select(x=>Path.Combine(x,"mods")):new string[0];
   }
   CheckOrder(ids,roots.Concat(new[]{Path.Combine(home,"mods")}),version==""?42023999:BuildNumber(version),output);
   if(files!=null&&files.ContainsKey("Java.txt")){
    output.Add("\r\nJAVA И ZOMBIEBUDDY");JavaStatus(gameDir,ws,Lines(TextOf(files["Java.txt"])),output);
   }
   output.Add("\r\nПОРЯДОК ПРОФИЛЯ");output.AddRange(ids.Select((id,i)=>(i+1)+". "+id));
  }else output.Add("Укажите папку игры и установите профиль для проверки зависимостей.");
  return string.Join("\r\n",output);
 }
 TextBox healthText=new TextBox(); Button scanBtn,exportBtn;
 bool scanning;
 async void RunScan(){
  if(scanning||busy||IsDisposed)return;
  scanning=true;exportBtn.Enabled=scanBtn.Enabled=false;
  healthText.Text="Сверяем файлы модов и читаем журнал игры…";
  try{
   ReadSelected();var snapshot=installed;string folder=GameFolder;
   var report=await Task.Run(()=>Report(folder,snapshot));
   if(!IsDisposed){healthText.Text=report;exportBtn.Enabled=true;}
  }catch(Exception ex){if(!IsDisposed)healthText.Text="Проверка прервана. "+ex.Message;}
  finally{scanning=false;if(!IsDisposed)scanBtn.Enabled=true;}
 }
 void BuildHealth(){
  L(health,"Диагностика",26,14,370,53,28,Color.White,true);
  scanBtn=B(health,"Проверить",418,21,143,42,RunScan);
  exportBtn=B(health,"Сохранить отчёт",573,21,191,42,()=>{
   using(var d=new SaveFileDialog{Filter="Текст (*.txt)|*.txt",FileName="PZ-report-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".txt"})
    if(d.ShowDialog(this)==DialogResult.OK){File.WriteAllText(d.FileName,healthText.Text,Encoding.UTF8);status.Text="Отчёт сохранён на компьютере";}
  },true);exportBtn.Enabled=false;
  L(health,"Сводка без чата и исходных строк лога. Проверьте имена модов перед отправкой.",26,74,738,29,14,muted);
  healthText.SetBounds(26,115,738,410);healthText.Multiline=true;healthText.ReadOnly=true;healthText.BorderStyle=BorderStyle.None;
  healthText.ScrollBars=ScrollBars.Vertical;healthText.BackColor=panel;healthText.ForeColor=Color.White;
  healthText.Font=new Font("Segoe UI",15,GraphicsUnit.Pixel);health.Controls.Add(healthText);
 }
}
