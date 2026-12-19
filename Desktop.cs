using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Reflection;
[assembly:AssemblyVersion("4.2.3.0")]
[assembly:AssemblyProduct("PZ Launcher")]
partial class Launcher {
 readonly Color bg=Color.FromArgb(18,21,27),panel=Color.FromArgb(30,35,44),muted=Color.FromArgb(172,181,194),orange=Color.FromArgb(234,87,42);
 Panel nav=new Panel(),library=new Panel(),prefs=new Panel(),events=new Panel();
 Label title,info,status;
 ProgressBar progress=new ProgressBar();
 bool busy;
 string config=Path.Combine(app,"game.txt");
 Panel perf=new Panel(),addons=new Panel(),health=new Panel(),monitor=new Panel();
 Panel[] Pages{get{return new[]{library,events,prefs,perf,addons,health,monitor};}}
 Button[] tabs=new Button[7];
 static string defaultUrl="https://github.com/KashaManka/ElKasha-Modpack";
 Label L(Control parent,string name,int x,int y,int w,int h,float size,Color color,bool bold=false){
  var l=new Label{Text=name,ForeColor=color,BackColor=Color.Transparent,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel),AutoEllipsis=true,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft};
  l.SetBounds(x,y,w,h);parent.Controls.Add(l);return l;
 }
 Button B(Control parent,string text,int x,int y,int w,int h,Action click,bool primary=false){
  var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=primary?orange:panel,ForeColor=Color.White,Font=new Font("Segoe UI",primary?16:14,FontStyle.Bold,GraphicsUnit.Pixel),Cursor=Cursors.Hand};
  b.SetBounds(x,y,w,h);b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=primary?Color.Coral:Color.FromArgb(53,61,73);
  b.Click+=(s,e)=>{try{click();}catch(Exception ex){Prompt.Info(this,"Действие не выполнено",ex.Message);}};parent.Controls.Add(b);return b;
 }
 void ShowPage(int i){
  if(busy&&i!=1&&i!=6&&i!=0)return;
  int j=0;foreach(var p in Pages){
   p.Visible=i==j;tabs[j].BackColor=i==j?Color.FromArgb(63,42,39):nav.BackColor;
   tabs[j].ForeColor=i==j?Color.Coral:muted;j++;
  }
  if(i==3)LoadPerformance();
  if(i==4)LoadAddons();
  if(i==5)RunScan();
 }
 void Summary(){
  if(busy)return;
  try{
   SelectSource(source.Text);
   title.Text=local?Path.GetFileNameWithoutExtension(origin):github?origin.Split('/').Last().Replace("-"," "):new Uri(origin).Host;
   string f=Path.Combine(cache,"manifest.txt");
   info.Text=File.Exists(f)?"Последняя установка   /   "+File.ReadLines(f).First():"Сборка ещё не установлена через этот лаунчер";
  }catch{title.Text="Новая сборка";info.Text="Укажите адрес или выберите файл";}
 }
 async void Job(bool update,bool play=false){
  if(busy)return;
  try{
   cancelled=false;cancelWait.Visible=false;
   SelectSource(source.Text);
   game=path.Text.Trim().Trim('"');
   Directory.CreateDirectory(app);File.WriteAllText(config,game);
   busy=true;library.Enabled=prefs.Enabled=perf.Enabled=addons.Enabled=health.Enabled=false;
   if(play){
    log.Clear();ShowPage(1);progress.Visible=true;status.Text="Запускаем игру…";
    if(!File.Exists(Path.Combine(game,"ProjectZomboid64.exe")))throw new Exception("Укажите папку игры в настройках.");
    await Task.Run(()=>{ReadyToPlay();CheckBeforePlay();});
    if(GameRunning())throw new Exception("Игра уже запущена.");
    Preflight();
    Process.Start("steam://rungameid/108600");status.Text="Запуск передан Steam";ShowPage(6);return;
   }
   progress.Visible=true;status.Text=update?"Получение сборки…":"Проверка файлов…";
   log.Clear();ShowPage(1);warnings=false;outcome="";Print(update?"Обновление сборки":"Проверка профиля");Print(local?"Источник   ZIP":github?"Источник   GitHub":"Источник   HTTPS");
   await Task.Run(()=>Run(update,update));
   source.Items.Remove(origin);source.Items.Insert(0,origin);source.SelectedIndex=0;
   File.WriteAllLines(history,source.Items.Cast<string>().Take(20));
   status.Text=outcome;
   }catch(OperationCanceledException ex){status.Text=ex.Message;Print(ex.Message);ShowPage(0);}
  catch(Exception ex){status.Text="Операция прервана";ShowPage(1);Print(ex.Message);Audit(ex.GetType().Name+" "+ex.StackTrace);}
  finally{busy=false;library.Enabled=prefs.Enabled=perf.Enabled=addons.Enabled=health.Enabled=true;progress.Visible=cancelWait.Visible=false;Summary();}
 }
 Launcher(){
  AutoScaleMode=AutoScaleMode.None;Font=new Font("Segoe UI",14,GraphicsUnit.Pixel);
  Text="PZ Launcher";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  ClientSize=new Size(1000,618);StartPosition=FormStartPosition.CenterScreen;
  FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;BackColor=bg;ForeColor=Color.White;
  nav.BackColor=Color.FromArgb(24,28,35);nav.SetBounds(0,0,205,618);Controls.Add(nav);
  L(nav,"PZ",19,22,60,48,31,Color.Coral,true);L(nav,"LAUNCHER",77,30,124,36,17,Color.White,true);
  L(nav,"МЕНЮ",24,103,140,22,11,muted,true);
  string[] names={"Библиотека","Журнал","Настройки","Память и запуск","Аддоны","Диагностика","Мониторинг"};
  int row=0;
  foreach(int index in new[]{0,3,4,6,5,1,2}){int j=index;tabs[j]=B(nav,"   "+names[j],12,137+row++*50,181,44,()=>ShowPage(j));tabs[j].TextAlign=ContentAlignment.MiddleLeft;}
  L(nav,"PROJECT ZOMBOID",24,534,175,26,13,Color.White,true);
  L(nav,"Windows   /   v"+Current.ToString(3),24,560,160,25,13,muted);
  foreach(var p in Pages){p.SetBounds(205,0,795,548);Controls.Add(p);}
  var hero=new Panel{BackgroundImage=Art.Sunset(),BackgroundImageLayout=ImageLayout.Stretch};
  hero.SetBounds(24,24,747,272);library.Controls.Add(hero);
  L(hero,"PROJECT ZOMBOID    /    STEAM",25,26,330,23,12,Color.PeachPuff,true);
  title=L(hero,"",23,79,430,94,35,Color.White,true);
  info=L(hero,"",26,174,440,28,14,Color.White);
  B(hero,"▶    ИГРАТЬ",26,212,170,44,()=>Job(false,true),true);
  L(library,"Источник сборки",24,308,350,32,17,Color.White,true);
  source.SetBounds(24,351,602,30);source.BackColor=panel;source.ForeColor=Color.White;source.FlatStyle=FlatStyle.Flat;
  if(File.Exists(history))source.Items.AddRange(File.ReadAllLines(history));
  if(!source.Items.Contains(defaultUrl))source.Items.Add(defaultUrl);
  library.Controls.Add(source);source.TextChanged+=(s,e)=>Summary();source.SelectedIndex=0;Summary();
  B(library,"Выбрать ZIP",637,346,134,35,()=>{using(var d=new OpenFileDialog{Filter="Сборка ZIP|*.zip"})if(d.ShowDialog()==DialogResult.OK)source.Text=d.FileName;});
  L(library,"Вставьте ссылку GitHub, адрес manifest.txt или выберите архив. «Играть» запускает текущий профиль.",24,385,750,36,13,muted);
  B(library,"Установить / обновить",24,438,238,50,()=>Job(true),true);
  B(library,"Проверить",275,438,147,50,()=>Job(false));
  B(library,"Запросить доступ",435,438,177,50,()=>{SelectSource(source.Text);if(!github||local)throw new Exception("Выберите GitHub");Clipboard.SetText("Пригласи меня в "+origin+". Мой ник на GitHub — @");status.Text="Запрос скопирован. Допишите ник и отправьте владельцу.";});
  B(library,"Папка модов",625,438,146,50,()=>{string d=Path.Combine(home,"mods");Directory.CreateDirectory(d);Process.Start(d);});
  L(events,"Журнал",26,22,500,50,29,Color.White,true);
  log.SetBounds(26,92,742,410);log.ReadOnly=true;log.Multiline=true;log.ScrollBars=ScrollBars.Vertical;log.BackColor=panel;log.ForeColor=Color.Gainsboro;log.BorderStyle=BorderStyle.None;
  log.Text=Previous();events.Controls.Add(log);
  if(log.Text.Length==0)log.Text="Здесь появятся результаты установки и проверки.";
  B(events,"Открыть логи",590,28,176,40,()=>{Directory.CreateDirectory(LogDir);Process.Start(LogDir);});
  cancelWait=B(events,"Отменить ожидание",374,28,202,40,()=>{cancelled=true;cancelWait.Enabled=false;status.Text="Отменяем ожидание…";});
  cancelWait.Visible=false;
  Audit("PZ Launcher "+Current.ToString(3)+"   /   Запуск");
  L(prefs,"Настройки",26,22,550,50,29,Color.White,true);
  updateInfo=L(prefs,"Проверка версии при запуске",26,466,505,44,14,muted);
  updateButton=B(prefs,"Проверить версию",550,466,211,44,()=>CheckLauncher(true));
  if(Environment.GetCommandLineArgs().Contains("--updated"))updateInfo.Text="Обновлено до версии "+Current.ToString(3);
  if(Environment.GetCommandLineArgs().Length==1)Shown+=(s,e)=>CheckLauncher(false);
  L(prefs,"Папка Project Zomboid в Steam",26,98,550,32,17,Color.White,true);
  path.SetBounds(26,147,560,30);path.BackColor=panel;path.ForeColor=Color.White;path.Text=File.Exists(config)?File.ReadAllText(config):Find();prefs.Controls.Add(path);
  B(prefs,"Обзор",601,141,160,36,()=>{using(var d=new FolderBrowserDialog())if(d.ShowDialog()==DialogResult.OK)path.Text=d.SelectedPath;});
  B(prefs,"Сохранить",26,193,160,38,()=>{if(!File.Exists(Path.Combine(path.Text,"ProjectZomboid64.exe")))throw new Exception("Не найден ProjectZomboid64.exe");Directory.CreateDirectory(app);File.WriteAllText(config,path.Text);status.Text="Папка игры сохранена";});
  B(prefs,"Найти в Steam",200,193,165,38,()=>path.Text=Find());
  L(prefs,"Дополнительные компоненты",26,278,550,33,17,Color.White,true);
  L(prefs,"Git нужен для закрытых репозиториев. ZombieBuddy загружает Java-модули. Подтверждайте только знакомые модули в игре.",26,320,681,62,15,muted);
  B(prefs,"Git для Windows",26,393,178,42,()=>Process.Start("https://git-scm.com/download/win"));
  B(prefs,"ZombieBuddy",217,393,167,42,()=>Process.Start("https://steamcommunity.com/sharedfiles/filedetails/?id=3619862853"));
  B(prefs,"Резервные копии",398,393,187,42,()=>{var d=Path.Combine(home,"ElKashaBackups");if(Directory.Exists(d))Process.Start(d);else Prompt.Info(this,"Резервные копии","Копии появятся после первого изменения файлов.");});
  status=L(this,File.Exists(Path.Combine(path.Text,"ProjectZomboid64.exe"))?"●   Игра найдена в Steam":"Укажите папку игры в настройках",230,560,714,34,14,muted);
  progress.Style=ProgressBarStyle.Marquee;progress.SetBounds(230,548,742,4);progress.Visible=false;Controls.Add(progress);
  BuildPerformance();BuildAddons();BuildHealth();BuildMonitor();
  ShowPage(0);FormClosing+=(s,e)=>{if(busy){e.Cancel=true;status.Text="Дождитесь завершения операции";}};
 }
}
