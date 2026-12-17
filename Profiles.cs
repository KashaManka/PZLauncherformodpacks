using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;
using System.IO.Compression;

partial class Launcher {
 public class Limits {public int heapMiB{get;set;} public int initialMiB{get;set;} public int codeCacheMiB{get;set;}}
 public class Addon {
  public string mod{get;set;} public string title{get;set;} public string target{get;set;} public string[][] fields{get;set;}
  public override string ToString(){return title;}
 }
 public class Spec {public int schema{get;set;} public Limits launch{get;set;} public Addon[] addons{get;set;}}
 static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=1048576,RecursionLimit=12};}
 static Spec ParseSpec(byte[] data,string[] ids){
  if(data.Length>65536)throw new InvalidDataException("Слишком большой launcher.json");
  var s=Json().Deserialize<Spec>(TextOf(data));
  if(s==null||s.schema!=1||s.addons==null||s.addons.Length>32)throw new InvalidDataException("Неподдерживаемый launcher.json");
  if(s.launch!=null)CheckLimits(s.launch);
  foreach(var a in s.addons){
   if(!ids.Contains(a.mod)||string.IsNullOrWhiteSpace(a.title)||a.title.Length>46||a.title.Any(char.IsControl)||
      (a.target!="viewpoint"&&a.target!="lua")||a.fields==null||a.fields.Length<1||a.fields.Length>6)
    throw new InvalidDataException("Некорректный раздел аддонов");
   var seen=new HashSet<string>();
   foreach(var f in a.fields){
    if(f==null||f.Length<4||f.Length>25||f.Any(x=>string.IsNullOrWhiteSpace(x)||x.Length>64||x.Any(char.IsControl))||!seen.Add(f[0])
      ||!Regex.IsMatch(f[0],a.target=="viewpoint"?@"^(view|graphics|camera|vpiso|grass|corpses|lod|vpo|rain|pack\.vivid)\.[a-zA-Z0-9]+$":@"^[\w.-]+\|[\w.-]+$")
      ||f.Skip(2).Any(x=>!Regex.IsMatch(x,@"^(true|false|[0-9]{1,4}(\.[0-9]{1,5})?|Vanilla|Modern|Low|Medium|High|Ultra|default|vivid)$")))
     throw new InvalidDataException("Недопустимое поле в launcher.json");
   }
  }
  return s;
 }
 static string[] ModIds(string text){
  return Regex.Matches(text,@"(?m)^\s*mod\s*=\s*([^,\r\n]+)").Cast<Match>().Select(m=>m.Groups[1].Value.Trim().TrimStart('\\')).ToArray();
 }
 static string ProfileFile{get{return Path.Combine(home,"mods","default.txt");}}
 static string VPFile{get{return Path.Combine(home,"viewpoint-live.properties");}}
 static string LuaFile{get{return Path.Combine(home,"Lua","ModOptions.ini");}}
 string GameFolder{get{return path.Text.Trim().Trim('"');}}
 string VMFile{get{return Path.Combine(GameFolder,"ProjectZomboid64.json");}}
 string profileInfo;
 Spec spec;
 Dictionary<string,byte[]> installed;
 void ReadSelected(){
  spec=null;installed=null;profileInfo="Нет установленной сборки";
  try{
   SelectSource(source.Text);
   if(!File.Exists(Path.Combine(cache,"manifest.txt")))return;
   var files=ReadPack(false,true);
   if(!File.Exists(ProfileFile)||Hash(files["mods/default.txt"])!=Hash(File.ReadAllBytes(ProfileFile))){
    profileInfo="Профиль отличается от выбранной сборки. Сверьте его в библиотеке.";return;
   }
   installed=files;
   profileInfo=currentMeta[0]+"   /   "+ModIds(TextOf(files["mods/default.txt"])).Length+" модов";
   if(files.ContainsKey("launcher.json"))spec=ParseSpec(files["launcher.json"],ModIds(TextOf(files["mods/default.txt"])));
  }catch(Exception e){profileInfo="Не удалось прочитать профиль. "+e.Message;}
 }
 static readonly UTF8Encoding utf=new UTF8Encoding(false,true);
 static string ConfigText(string file){
  if(!File.Exists(file)||new FileInfo(file).Length>4194304)throw new IOException("Не найден или слишком велик "+Path.GetFileName(file)+". Запустите игру и закройте её.");
  return utf.GetString(File.ReadAllBytes(file));
 }
 static string BackupDir{get{return Path.Combine(home,"ElKashaBackups","Launcher");}}
 static string BackupPath(string file){
  return Path.Combine(BackupDir,Hash(utf.GetBytes(Path.GetFullPath(file).ToUpperInvariant())).Substring(0,12));
 }
 static void ReplaceConfig(string file,string original,string changed){
  if(GameRunning())throw new IOException("Закройте игру перед изменением настроек.");
  if(original==changed)return;
  if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException("Ссылка вместо файла настроек.");
  string dir=BackupPath(file);Directory.CreateDirectory(dir);
  string backup=Path.Combine(dir,DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+"-"+Path.GetFileName(file));
  string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   File.WriteAllBytes(tmp,utf.GetBytes(changed));
   if(ConfigText(file)!=original||GameRunning())throw new IOException("Файл изменился или игра запущена. Обновите настройки.");
   File.Copy(file,backup);
   File.Replace(tmp,file,null);
   Audit("Сохранён "+Path.GetFileName(file)+" с резервной копией");
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 void Restore(string file,Action refresh){
  var dir=BackupPath(file);
  var prev=Directory.Exists(dir)?Directory.GetFiles(dir,"*-"+Path.GetFileName(file)).OrderByDescending(f=>f).FirstOrDefault():null;
  if(prev==null)throw new Exception("Нет предыдущей копии этого файла.");
  string current=ConfigText(file);
  if(Prompt.Ask(this,"Резервная копия","Вернуть предыдущий файл?","Восстановится весь "+Path.GetFileName(file)+" от "+File.GetCreationTime(prev).ToString("g")+". Текущий файл будет сохранён.","Вернуть")){
   ReplaceConfig(file,current,ConfigText(prev));refresh();status.Text="Восстановлен "+Path.GetFileName(file);
  }
 }
 ComboBox Choice(Control owner,int x,int y,int w){
  var c=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=panel,ForeColor=Color.White};
  c.DrawMode=DrawMode.OwnerDrawFixed;c.ItemHeight=24;
  c.DrawItem+=(sender,e)=>{
   if(e.Index<0||e.Index>=c.Items.Count)return;
   bool active=(e.State&DrawItemState.Selected)!=0&&(e.State&DrawItemState.ComboBoxEdit)==0;
   using(var brush=new SolidBrush(active?Color.FromArgb(82,51,42):panel))e.Graphics.FillRectangle(brush,e.Bounds);
   TextRenderer.DrawText(e.Graphics,c.Items[e.Index].ToString(),c.Font,new Rectangle(e.Bounds.X+6,e.Bounds.Y,e.Bounds.Width-6,e.Bounds.Height),
     active?Color.Coral:Color.White,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
  };
  c.SetBounds(x,y,w,30);owner.Controls.Add(c);return c;
 }
 ComboBox groups;
 Label addonHint;
 Panel fields=new Panel();
 Button saveAddon,undoAddon;
 string openedFile,openedText;
 readonly List<Func<string,string>> edits=new List<Func<string,string>>();
 static Regex FieldPattern(Addon a,string key){
  return new Regex(@"(?m)^(?:\uFEFF)?"+(a.target=="lua"?@"(?:tickbox|slider|combobox)\|"+Regex.Escape(key)+@"\|":Regex.Escape(key)+"=")+@"(?<value>[^\r\n]*)\r?$");
 }
 static string EditValue(string text,Regex re,string value){
  var matches=re.Matches(text);
  if(matches.Count!=1)throw new InvalidDataException("Настройка отсутствует или повторяется");
  var g=matches[0].Groups["value"];return text.Remove(g.Index,g.Length).Insert(g.Index,value);
 }
 static string DisplayValue(string s){
  double value;
  if(double.TryParse(s,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out value))return value.ToString("0.###");
  return s=="true"?"Вкл.":s=="false"?"Выкл.":s;
 }
 void LoadAddons(){
  ReadSelected();groups.Items.Clear();RenderFields();
  if(spec!=null&&spec.addons.Length>0){groups.Items.AddRange(spec.addons);groups.SelectedIndex=0;}
  else addonHint.Text=profileInfo+(installed==null?"":"   •   В этой версии нет аддонов. Обновите сборку.");
 }
 void RenderFields(){
  while(fields.Controls.Count>0)fields.Controls[0].Dispose();
  edits.Clear();saveAddon.Enabled=undoAddon.Enabled=false;
  var a=groups.SelectedItem as Addon;if(a==null)return;
  openedFile=a.target=="lua"?LuaFile:VPFile;
  try{
   openedText=ConfigText(openedFile);int i=0;
   foreach(var f in a.fields){
    var re=FieldPattern(a,f[0]);var matches=re.Matches(openedText);
    int y=4+44*i++;L(fields,f[1],0,y,462,33,15,Color.White);
    if(matches.Count!=1){L(fields,"Недоступно в этой версии",472,y,260,34,14,muted);continue;}
    string old=matches[0].Groups["value"].Value;
    var values=new[]{old}.Concat(f.Skip(2)).Distinct().ToArray();
    var combo=Choice(fields,478,y+4,254);
    combo.Items.AddRange(values.Select(DisplayValue).ToArray());combo.SelectedIndex=0;
    edits.Add(t=>combo.SelectedIndex<=0?t:EditValue(t,re,values[combo.SelectedIndex]));
   }
   saveAddon.Enabled=edits.Count>0;undoAddon.Enabled=true;
   addonHint.Text=profileInfo+"   /   "+Path.GetFileName(openedFile);
   if(a.mod=="ZombieBuddy")addonHint.Text="Для запоминания Java выберите Save decisions to disk в окне ZombieBuddy. Проверка в «Диагностике».";
  }catch(Exception e){addonHint.Text=e.Message;}
 }
 void BuildAddons(){
  L(addons,"Аддоны",26,16,430,45,28,Color.White,true);
  L(addons,"Параметры из установленной сборки. Сохраняйте каждый раздел отдельно при закрытой игре.",26,61,736,30,14,muted);
  groups=Choice(addons,27,104,492);groups.SelectedIndexChanged+=(s,e)=>RenderFields();
  B(addons,"Перечитать",545,98,216,38,LoadAddons);
  fields.SetBounds(27,146,740,274);addons.Controls.Add(fields);
  addonHint=L(addons,"",26,419,738,51,14,muted);
  saveAddon=B(addons,"Сохранить раздел",26,482,208,46,()=>{
   if(installed==null||Hash(installed["mods/default.txt"])!=FileDigest(ProfileFile))throw new Exception("Сборка изменилась. Перечитайте настройки.");
   var text=edits.Aggregate(openedText,(t,edit)=>edit(t));ReplaceConfig(openedFile,openedText,text);
   status.Text=text==openedText?"Нет изменений":"Сохранено в "+Path.GetFileName(openedFile);RenderFields();
  },true);
  undoAddon=B(addons,"Вернуть файл",248,482,175,46,()=>Restore(openedFile,RenderFields));
  B(addons,"Разрешения Java",550,482,211,46,()=>{
   Prompt.Info(this,"Как запомнить выбор","В окне ZombieBuddy проверьте модули и отметьте Save decisions to disk перед OK. Для повторной проверки удерживайте Shift при загрузке игры. Новый JAR потребует проверки.");
   ShowPage(5);
  });
 }
}
