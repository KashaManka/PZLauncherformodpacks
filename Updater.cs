using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class Launcher {
 const string ReleaseRepo="KashaManka/PZLauncherformodpacks";
 const string RawRelease="https://raw.githubusercontent.com/"+ReleaseRepo+"/main/dist/";
 static readonly Version Current=Assembly.GetExecutingAssembly().GetName().Version;
 static readonly string UpdateDir=Path.Combine(app,"LauncherUpdates");
 bool checking;
 Button updateButton;
 Label updateInfo;

 sealed class Release {
  public Version Version;
  public string Digest,GitDir,Commit;
  public Release(byte[] bytes){
   var fields=Lines(TextOf(bytes));
   if(fields.Length!=3||!System.Version.TryParse(fields[0],out Version)||Version.Revision<0||
      !Regex.IsMatch(fields[1],"^[0-9A-F]{64}$"))throw new InvalidDataException("Некорректные данные выпуска.");
   Digest=fields[1];
   using(var rsa=new RSACryptoServiceProvider(new CspParameters(24)))
   using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("releaseKey"))){
    rsa.PersistKeyInCsp=false;
    rsa.FromXmlString(reader.ReadToEnd());
    if(!rsa.VerifyData(Encoding.ASCII.GetBytes(fields[0]+"\n"+Digest),"SHA256",Convert.FromBase64String(fields[2])))
     throw new InvalidDataException("Подпись выпуска недействительна.");
   }
  }
  public byte[] Payload(){
   var bytes=GitDir==null?Download(RawRelease+"PZLauncherSetup.exe"):Git(GitDir+"show "+Commit+":dist/PZLauncherSetup.exe",true);
   if(Hash(bytes)!=Digest)throw new InvalidDataException("Контрольная сумма установщика не совпала.");
   return bytes;
  }
 }

 static Release Latest(bool manual){
  // Always use the launcher repository, never the selected pack.
  try{return new Release(Download(RawRelease+"release.txt"));}
  catch(WebException e){
   var response=e.Response as HttpWebResponse;
   if(response==null||response.StatusCode!=HttpStatusCode.NotFound)throw;
   response.Close();
  }
  Directory.CreateDirectory(UpdateDir);
  var bare=Path.Combine(UpdateDir,"source.git");
  if(!Directory.Exists(bare))Git("init --bare \""+bare+"\"",true);
  string git="--git-dir=\""+bare+"\" ";
  Git(git+"fetch --no-tags --depth 1 https://github.com/"+ReleaseRepo+".git refs/heads/main",!manual);
  string commit=TextOf(Git(git+"rev-parse FETCH_HEAD",true)).Trim();
  if(!Regex.IsMatch(commit,"^[a-f0-9]{40}$"))throw new InvalidDataException("Не удалось определить выпуск.");
  return new Release(Git(git+"show "+commit+":dist/release.txt",true)){GitDir=git,Commit=commit};
 }

 static string Prepare(Release release){
  var bytes=release.Payload();
  string folder=Path.Combine(UpdateDir,release.Version.ToString(),Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(folder);
  string exe=Path.Combine(folder,"PZLauncherSetup.exe");
  File.WriteAllBytes(exe,bytes);
  if(Hash(File.ReadAllBytes(exe))!=release.Digest||FileVersionInfo.GetVersionInfo(exe).FileVersion!=release.Version.ToString())
   throw new InvalidDataException("Версия установщика не соответствует выпуску.");
  return folder;
 }

 async void CheckLauncher(bool manual){
  if(checking||busy)return;
  checking=true;updateButton.Enabled=false;
  updateInfo.Text="Проверяем обновления программы…";
  try{
   // Allow the first private update check to open GitHub, but do not
   // reopen a cancelled browser login on every launch.
   var marker=Path.Combine(UpdateDir,"auth-deferred");
   bool interactive=manual||!File.Exists(marker);
   Release latest;
   try{
    latest=await Task.Run(()=>Latest(interactive));
    if(File.Exists(marker))File.Delete(marker);
   }catch(UnauthorizedAccessException){
    if(Directory.Exists(UpdateDir))File.WriteAllText(marker,"");
    throw;
   }
   if(IsDisposed||Disposing)return;
   bool newer=latest.Version>Current;
   updateInfo.Text=newer?"Доступна версия "+latest.Version.ToString(3):"Установлена актуальная версия "+Current.ToString(3);
   Audit("Лаунчер   "+Current+"   GitHub   "+latest.Version+"   Подпись проверена");
   if(!newer)return;
   while(busy&&!IsDisposed)await Task.Delay(500);
   if(IsDisposed||Disposing)return;
   if(!Prompt.Ask(this,"Обновление программы","Обновить PZ Launcher?",
    "Сохраним проверенный установщик и откроем его папку. Закройте лаунчер и запустите PZLauncherSetup.exe. Моды и подписки Steam останутся без изменений.",
    "Скачать",new[]{"Установлено",Current.ToString(3),"Новая версия",latest.Version.ToString(3)}))return;
   updateInfo.Text="Проверяем установщик…";
   var folder=await Task.Run(()=>Prepare(latest));
   if(IsDisposed||Disposing)return;
   Audit("Получен проверенный установщик "+latest.Version);
   updateInfo.Text="Закройте лаунчер и запустите PZLauncherSetup.exe";
   if(!busy)status.Text=updateInfo.Text;
   Process.Start("explorer.exe","\""+folder+"\"");
  }catch(Exception ex){
   if(IsDisposed||Disposing)return;
   string message=ex is InvalidDataException?ex.Message:
    "Проверьте сеть, Git for Windows и доступ к "+ReleaseRepo+". Для входа нажмите «Проверить версию» в настройках.";
   updateInfo.Text="Нет доступа к обновлениям. Проверьте вход в GitHub.";
   Audit("Обновления программы   "+ex.GetType().Name+"   "+ex.Message);
   if(manual||ex is InvalidDataException)Prompt.Info(this,"Обновление недоступно",message);
  }finally{checking=false;if(!IsDisposed)updateButton.Enabled=true;}
 }

 static int TestUpdate(bool allowBrowser=false){
  try{
   var latest=Latest(allowBrowser);
   var verified=latest.Payload();
   if(latest.Version!=Current||latest.Version<=new Version(3,1,0,0))return 2;
   if(Hash(verified)!=Hash(File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PZLauncherSetup.exe"))))return 3;
   Audit("Тест обновления   "+latest.Version+"   Установщик из GitHub совпадает с локальным");
   return 0;
  }catch(Exception e){Audit("Тест обновления   "+e.Message);return 1;}
 }
}
