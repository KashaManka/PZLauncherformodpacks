using System;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Drawing;

partial class Launcher {
 [StructLayout(LayoutKind.Sequential)]
 struct Mem {public uint length,load;public ulong total,available,page,freePage,virt,freeVirt,extra;}
 [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref Mem m);
 static Mem Memory(){
  var m=new Mem();m.length=(uint)Marshal.SizeOf(m);
  if(!GlobalMemoryStatusEx(ref m))throw new IOException("Windows не вернула размер ОЗУ");
  return m;
 }
 const long MB=1048576;
 static string GB(long mb){return mb<0?"—":(mb/1024.0).ToString("0.0")+" ГБ";}
 static int Recommend(int total,int desired){
  // Leave headroom for the native game, driver and OS. The profile is an upper target.
  int cap=Math.Max(2048,(int)(total*0.40/512)*512);
  return Math.Min(cap,desired>0?desired:4096);
 }
 static void CheckLimits(Limits l){
  if(l.heapMiB<2048||l.heapMiB>32768||l.heapMiB%512!=0||l.initialMiB<0||l.initialMiB>l.heapMiB||
     l.initialMiB%128!=0||l.codeCacheMiB<0||l.codeCacheMiB>1024||l.codeCacheMiB%64!=0)
    throw new Exception("Проверьте лимиты JVM. Начальный объём не должен превышать максимум.");
 }
 static readonly string[] flags={"-Xmx","-Xms","-XX:ReservedCodeCacheSize="};
 static int FlagSize(string value,string flag){
  var m=Regex.Match(value,"^"+Regex.Escape(flag)+@"(\d+)([mMgG])$");
  if(!m.Success)throw new Exception("Нестандартное значение "+flag+". Файл сохранён без изменений.");
  return checked(int.Parse(m.Groups[1].Value)*(m.Groups[2].Value.ToLower()=="g"?1024:1));
 }
 static string[] ArgsOf(string text){
  var root=Json().Deserialize<Dictionary<string,object>>(text.TrimStart('\uFEFF'));
  var args=((System.Collections.IEnumerable)root["vmArgs"]).Cast<string>().ToArray();
  if(args.Length==0||args.Any(x=>string.IsNullOrEmpty(x)||x.StartsWith("-XX:MaxHeapSize=")||x.StartsWith("-XX:InitialHeapSize=")))
   throw new Exception("Не удалось однозначно прочитать настройки JVM");
  return args;
 }
 static Limits ReadLimits(string text){
  var args=ArgsOf(text);var sizes=new int[3];
  for(int i=0;i<3;i++){
   var hits=args.Where(x=>x.StartsWith(flags[i],StringComparison.Ordinal)).ToArray();
   if(hits.Length>1||hits.Length==0&&i==0)throw new Exception("Проверьте "+flags[i]+" в ProjectZomboid64.json");
   if(hits.Length==1)sizes[i]=FlagSize(hits[0],flags[i]);
  }
  return new Limits{heapMiB=sizes[0],initialMiB=sizes[1],codeCacheMiB=sizes[2]};
 }
 static string EditLimits(string text,Limits desired){
  CheckLimits(desired);ReadLimits(text);
  var args=ArgsOf(text).ToList();
  var section=Regex.Match(text,"\"vmArgs\"\\s*:\\s*\\[(?<body>[^\\[\\]]*)\\]");
  if(!section.Success)throw new Exception("Не удалось найти vmArgs");
  var g=section.Groups["body"];string body=g.Value;
  int[] sizes={desired.heapMiB,desired.initialMiB,desired.codeCacheMiB};
  for(int i=0;i<3;i++){
   int pos=args.FindIndex(x=>x.StartsWith(flags[i],StringComparison.Ordinal));
   string next=flags[i]+sizes[i]+"m";
   if(pos>=0){
    if(FlagSize(args[pos],flags[i])==sizes[i])continue;
    string token="\""+args[pos]+"\"";
    if(!body.Contains(token))throw new Exception("Нестандартный синтаксис vmArgs");
    if(sizes[i]==0){
     var rx=new Regex(Regex.Escape(token)+@"\s*,\s*|,\s*"+Regex.Escape(token));
     body=rx.Replace(body,"",1);args.RemoveAt(pos);
    }else{body=body.Replace(token,"\""+next+"\"");args[pos]=next;}
   }else if(sizes[i]>0){
    body=body.TrimEnd()+","+(text.Contains("\r\n")?"\r\n":"\n")+"    \""+next+"\""+body.Substring(body.TrimEnd().Length);
    args.Add(next);
   }
  }
  string result=text.Remove(g.Index,g.Length).Insert(g.Index,body);
  if(!ArgsOf(result).SequenceEqual(args))throw new Exception("Проверка параметров JVM не пройдена");
  return result;
 }
 TrackBar heap=new TrackBar();
 ComboBox initial,code;
 Label memTotal,memFree,memTarget,chosen,details;
 Button applyLimits;
 string rawVm,openedVm;
 int target;
 Label Tile(Panel owner,string caption,int x,int y){
  var p=new Panel{BackColor=panel};p.SetBounds(x,y,236,83);owner.Controls.Add(p);
  L(p,caption,15,7,214,26,13,muted,true);return L(p,"—",14,31,217,43,24,Color.White,true);
 }
 void FillSizes(ComboBox box,int value,int[] sizes){
  box.Items.Clear();box.Items.Add("По умолчанию");
  foreach(int s in sizes.Concat(new[]{value}).Where(n=>n>0).Distinct().OrderBy(n=>n))box.Items.Add(s+" МБ");
  box.SelectedIndex=value==0?0:box.Items.IndexOf(value+" МБ");
 }
 int SizeOfChoice(ComboBox box){return box.SelectedIndex==0?0:int.Parse(box.Text.Split(' ')[0]);}
 void LoadPerformance(){
  ReadSelected();applyLimits.Enabled=false;
  try{
   var mem=Memory();int total=(int)(mem.total/MB);
   memTotal.Text=GB(total);memFree.Text=GB((long)mem.available/MB);
   openedVm=VMFile;rawVm=ConfigText(openedVm);
   var limits=ReadLimits(rawVm);
   var defaults=spec==null?null:spec.launch;
   target=Recommend(total,defaults==null?0:defaults.heapMiB);
   memTarget.Text=GB(target);
   heap.Maximum=Math.Min(64,Math.Max(4,Math.Max(limits.heapMiB/512,total/1024)));
   heap.Value=Math.Max(heap.Minimum,Math.Min(heap.Maximum,limits.heapMiB/512));
   FillSizes(initial,limits.initialMiB,new[]{512,1024,2048,4096,defaults==null?0:defaults.initialMiB});
   FillSizes(code,limits.codeCacheMiB,new[]{256,384,512,768,defaults==null?0:defaults.codeCacheMiB});
   chosen.Text=GB(heap.Value*512);
   details.Text="Сейчас "+GB(limits.heapMiB)+"   •   "+(defaults==null?"Базовая рекомендация":profileInfo+"   •   Сборка рекомендует "+GB(defaults.heapMiB))+
    "\r\nЛимит Java не включает графику и всю память процесса. Рекомендация учитывает объём ОЗУ.";
   applyLimits.Enabled=true;
  }catch(Exception ex){details.Text=ex.Message;}
 }
 void Preflight(){
  var m=Memory();int available=(int)(m.available/MB);
  int limit;
  try{limit=ReadLimits(ConfigText(VMFile)).heapMiB;}
  catch(Exception ex){Print("Лимит Java неизвестен. "+ex.Message);return;}
  long previous=-1;
  try{
   var record=File.ReadAllLines(SessionFile);
   long value;
   if(record.Length==7&&long.TryParse(record[2],out value)&&value>0&&value<=(long)m.total/MB)previous=value;
  }catch(IOException){}catch(UnauthorizedAccessException){}
  Print("До старта   свободно "+GB(available)+"   /   лимит Java "+GB(limit)+"   /   прошлый пик процесса "+GB(previous));
  if(available<Math.Max(limit,previous)+1024&&!Prompt.Ask(this,"Оперативная память","Мало свободной памяти","Игра может запуститься, но возможны подтормаживания. Закройте ненужные приложения или продолжите запуск.","Играть",new[]{"Доступно",GB(available),"Лимит Java",GB(limit),"Прошлый пик",GB(previous)}))
   throw new OperationCanceledException("Запуск отменён");
 }
 void BuildPerformance(){
  L(perf,"Память и запуск",26,15,600,49,28,Color.White,true);
  memTotal=Tile(perf,"ОЗУ СИСТЕМЫ",26,78);memFree=Tile(perf,"ДОСТУПНО",276,78);memTarget=Tile(perf,"РЕКОМЕНДАЦИЯ",526,78);
  L(perf,"Максимум памяти Java    /    -Xmx",26,180,530,34,17,Color.White,true);
  chosen=L(perf,"",638,179,122,36,21,Color.Coral,true);
  heap.SetBounds(24,222,738,47);heap.Minimum=4;heap.TickFrequency=2;heap.SmallChange=1;heap.LargeChange=2;
  heap.ValueChanged+=(s,e)=>chosen.Text=GB(heap.Value*512);perf.Controls.Add(heap);
  details=L(perf,"",27,270,732,67,14,muted);
  L(perf,"Начальный объём    /    -Xms",27,353,350,31,15,Color.White,true);
  L(perf,"Кэш кода    /    ReservedCodeCacheSize",402,353,358,31,15,Color.White,true);
  initial=Choice(perf,27,393,345);code=Choice(perf,402,393,355);
  applyLimits=B(perf,"Применить",26,479,165,47,()=>{
   if(openedVm!=VMFile)throw new Exception("Путь игры изменился. Откройте раздел заново.");
   var l=new Limits{heapMiB=heap.Value*512,initialMiB=SizeOfChoice(initial),codeCacheMiB=SizeOfChoice(code)};
   if(l.heapMiB>(int)(Memory().total/MB/2))throw new Exception("Для игры и Windows оставьте минимум половину ОЗУ вне кучи Java.");
   var text=EditLimits(rawVm,l);
   ReplaceConfig(VMFile,rawVm,text);status.Text=rawVm==text?"Нет изменений":"Сохранено. Параметры вступят в силу при следующем запуске.";LoadPerformance();
  },true);
  B(perf,"Подобрать автоматически",204,479,277,47,()=>{
   if(!applyLimits.Enabled)return;
   heap.Value=target/512;
   var d=spec==null?null:spec.launch;
   FillSizes(initial,d==null?0:Math.Min(d.initialMiB,target),new[]{512,1024,2048,4096});
   if(d!=null)FillSizes(code,d.codeCacheMiB,new[]{256,384,512,768});
   status.Text="Предложенные значения выбраны. Нажмите «Применить» для записи.";
  });
  B(perf,"Вернуть файл",552,479,206,47,()=>Restore(VMFile,LoadPerformance));
 }
}
