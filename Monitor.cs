using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;

partial class Launcher {
 static Process GameProcess(){
  foreach(var name in new[]{"ProjectZomboid64","ProjectZomboid","ProjectZomboid32"}){
   var list=Process.GetProcessesByName(name);
   if(list.Length>0){foreach(var p in list.Skip(1))p.Dispose();return list[0];}
  }
  return null;
 }
 static bool GameRunning(){using(var p=GameProcess())return p!=null;}
 class Sample{public int pid;public long ram,vram=-1,gpu=-1,free;}
 static long Counter(int pid,string category,string property,bool sum){
  long value=-1;
  using(var q=new ManagementObjectSearcher("SELECT Name,"+property+" FROM Win32_PerfFormattedData_GPUPerformanceCounters_"+category+" WHERE Name LIKE 'pid_"+pid+"_%'"))
  using(var results=q.Get()){
   foreach(ManagementObject item in results)using(item){
    if(!Convert.ToString(item["Name"]).StartsWith("pid_"+pid+"_")||item[property]==null)continue;
    long v=Convert.ToInt64(item[property]);
    value=sum?Math.Max(0,value)+v:Math.Max(value,v);
   }
  }
  return value;
 }
 static Sample Measure(Process p){
  var s=new Sample{pid=p.Id,ram=p.WorkingSet64/MB,free=(long)Memory().available/MB};
  try{
   var bytes=Counter(s.pid,"GPUProcessMemory","DedicatedUsage",true);
   if(bytes>=0)s.vram=bytes/MB;
   s.gpu=Math.Min(100,Counter(s.pid,"GPUEngine","UtilizationPercentage",false));
  }catch(ManagementException){}catch(UnauthorizedAccessException){}catch(COMException){}
  return s;
 }
 static string Percent(long n){return n<0?"—":n+" %";}
 static string SessionFile{get{return Path.Combine(app,"session.txt");}}
 static string LastSession(){
  try{
   if(File.Exists(SessionFile)){
    var v=File.ReadAllLines(SessionFile);
    if(v.Length==7&&v.All(x=>System.Text.RegularExpressions.Regex.IsMatch(x,@"^-?\d{1,18}$")))
     return new DateTime(long.Parse(v[0])).ToString("g")+"   •   "+TimeSpan.FromSeconds(long.Parse(v[1])).ToString(@"hh\:mm\:ss")+
      "   •   "+(v[6]=="1"?"Завершено":"Неполный замер")+"\r\nПики    ОЗУ "+GB(long.Parse(v[2]))+"    /    VRAM "+GB(long.Parse(v[3]))+"    /    GPU "+Percent(long.Parse(v[4]))+"    •    Мин. свободно "+GB(long.Parse(v[5]));
   }
  }catch(Exception){}
  return "Замеров ещё нет. Оставьте лаунчер открытым во время игры.";
 }
 readonly Timer sampleTimer=new Timer{Interval=5000};
 readonly List<Sample> samples=new List<Sample>();
 DateTime started;
 Sample peak;
 bool sampling;
 Label ramNow,vramNow,gpuNow,lastStats,monitorLine;
 Panel chart;
 void Persist(bool end){
  if(peak==null)return;
  try{
   Directory.CreateDirectory(app);
   File.WriteAllLines(SessionFile,new[]{started.Ticks,(long)(DateTime.Now-started).TotalSeconds,peak.ram,peak.vram,peak.gpu,peak.free,end?1L:0L}.Select(n=>n.ToString()).ToArray());
   lastStats.Text=LastSession();
  }catch(IOException){monitorLine.Text="Не удалось сохранить статистику";}
 }
 void EndSession(){
  if(peak==null)return;
  Persist(true);Audit("Игра закрыта. "+LastSession());
  peak=null;ramNow.Text=vramNow.Text=gpuNow.Text="—";
  monitorLine.Text="Игра закрыта. Показаны последние замеры.";
  if(!busy){status.Text="Игра закрыта. Результаты сеанса доступны в диагностике.";RunScan();}
 }
 async void TickMonitor(){
  if(sampling||IsDisposed)return;
  sampling=true;
  try{
   using(var p=GameProcess()){
    if(p==null){EndSession();return;}
    if(peak!=null&&peak.pid!=p.Id)EndSession();
    var s=await Task.Run(()=>Measure(p));
    if(IsDisposed||!sampleTimer.Enabled)return;
    if(peak==null){
     started=DateTime.Now;peak=new Sample{pid=s.pid,free=s.free};samples.Clear();
     Audit("Начато наблюдение за Project Zomboid. Свободно "+GB(s.free));
    }
    peak.ram=Math.Max(peak.ram,s.ram);peak.vram=Math.Max(peak.vram,s.vram);
    peak.gpu=Math.Max(peak.gpu,s.gpu);peak.free=Math.Min(peak.free,s.free);
    samples.Add(s);if(samples.Count>60)samples.RemoveAt(0);
    ramNow.Text=GB(s.ram);vramNow.Text=GB(s.vram);gpuNow.Text=Percent(s.gpu);
    monitorLine.Text="Игра запущена   •   "+DateTime.Now.ToString("HH:mm:ss")+"   •   Свободно в системе "+GB(s.free);
    chart.Invalidate();Persist(false);
   }
  }catch(Exception){if(!IsDisposed)monitorLine.Text="Замер недоступен. Повторим через 5 секунд.";}
  finally{sampling=false;}
 }
 void Plot(object sender,PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
  float max=(float)(samples.Count==0?4096:Math.Max(1024,Math.Ceiling(samples.Max(s=>Math.Max(s.ram,s.vram))/1024f)*1024f));
  for(int i=0;i<=3;i++){
   int y=20+i*36;
   g.DrawString(GB((long)(max*(3-i)/3)),Font,Brushes.Silver,4,y-10);
   using(var pen=new Pen(Color.FromArgb(48,54,65)))g.DrawLine(pen,77,y,715,y);
  }
  if(samples.Count==0){g.DrawString("Ожидание запуска Project Zomboid",Font,Brushes.LightGray,270,68);return;}
  foreach(bool video in new[]{false,true})using(var pen=new Pen(video?Color.Turquoise:Color.Coral,2.5f)){
   PointF? prior=null;
   for(int i=0;i<samples.Count;i++){
    var v=video?samples[i].vram:samples[i].ram;
    if(v<0){prior=null;continue;}
    var pt=new PointF(715-(samples.Count-1-i)*10.8f,128-108*v/max);
    if(prior.HasValue)g.DrawLine(pen,prior.Value,pt);else g.DrawEllipse(pen,pt.X-1,pt.Y-1,2,2);
    prior=pt;
   }
  }
 }
 void BuildMonitor(){
  L(monitor,"Мониторинг",26,15,445,48,28,Color.White,true);
  monitorLine=L(monitor,"Автоматический замер каждые 5 секунд, пока открыт лаунчер",26,59,736,31,14,muted);
  ramNow=Tile(monitor,"ОЗУ ИГРЫ",26,103);ramNow.ForeColor=Color.Coral;
  vramNow=Tile(monitor,"ВИДЕОПАМЯТЬ ИГРЫ",276,103);vramNow.ForeColor=Color.Turquoise;
  gpuNow=Tile(monitor,"GPU  /  МАКС. ЗАГРУЗКА",526,103);
  chart=new Panel{BackColor=panel};chart.SetBounds(26,202,736,150);monitor.Controls.Add(chart);chart.Paint+=Plot;
  L(monitor,"60 последних замеров   •   ОЗУ процесса включает Java   •   «—» означает отсутствие данных",26,358,740,30,14,muted);
  L(monitor,"Последний сеанс",26,399,360,34,18,Color.White,true);
  lastStats=L(monitor,LastSession(),26,438,738,69,15,muted);
  sampleTimer.Tick+=(s,e)=>TickMonitor();
  if(Environment.GetCommandLineArgs().Length==1)Shown+=(s,e)=>{sampleTimer.Start();TickMonitor();};
  FormClosed+=(s,e)=>sampleTimer.Dispose();
 }
}
