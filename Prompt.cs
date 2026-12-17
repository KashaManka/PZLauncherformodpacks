using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Linq;

internal sealed class Prompt : Form {
 readonly Color ink=Color.FromArgb(26,30,38), card=Color.FromArgb(36,41,51),
  dim=Color.FromArgb(180,189,205), accent=Color.FromArgb(255,140,93);
 readonly ToolTip tips=new ToolTip();
 readonly Font regular=new Font("Segoe UI",15,GraphicsUnit.Pixel),
  strong=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel),
  small=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel),
  heading=new Font("Segoe UI",25,FontStyle.Bold,GraphicsUnit.Pixel);
 const int W=576;
 Label TextAt(Control owner,string txt,int x,int y,int w,int h,Font f,Color fg){
  var l=new Label{Text=txt,UseMnemonic=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Font=f,ForeColor=fg,BackColor=Color.Transparent};
  l.SetBounds(x,y,w,h);owner.Controls.Add(l);return l;
 }
 Button ActionButton(string txt,int left,int top,int width,DialogResult value){
  bool primary=value==DialogResult.OK;
  var b=new Button{Text=txt,DialogResult=value,Cursor=Cursors.Hand,Font=strong,
   FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=primary?Color.FromArgb(202,69,30):card};
  b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(230,82,38):Color.FromArgb(57,66,79);
  b.SetBounds(left,top,width,44);Controls.Add(b);return b;
 }
 public Prompt(string section,string title,string body,string action,string[] rows=null,bool cancel=true){
  Text=title;BackColor=ink;FormBorderStyle=FormBorderStyle.None;
  StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
  TextAt(this,"PZ    /    "+section.ToUpperInvariant(),27,20,470,24,small,accent);
  var x=ActionButton("×",W-53,11,40,DialogResult.Cancel);
  x.BackColor=ink;x.Font=heading;x.ForeColor=dim;x.TabStop=false;x.AccessibleName="Закрыть";
  TextAt(this,title,26,49,W-52,44,heading,Color.White);
  int y=110;
  if(rows!=null){
   var p=new Panel{BackColor=card};Controls.Add(p);
   int offset=10;
   for(int i=0;i<rows.Length;i+=2){
    string value=rows[i+1];
    int height=Math.Max(36,TextRenderer.MeasureText(value,strong,new Size(334,0),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+12);
    height=Math.Min(80,height);
    TextAt(p,rows[i],15,offset,130,height,regular,dim);
    var label=TextAt(p,value,150,offset,338,height,strong,Color.White);
    tips.SetToolTip(label,value);offset+=height;
   }
   p.SetBounds(28,y,W-56,offset+10);y+=p.Height+14;
  }
  int lines=TextRenderer.MeasureText(body,regular,new Size(W-64,0),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+12;
  int bh=Math.Min(136,Math.Max(lines,44));
  var note=TextAt(this,body,27,y,W-54,bh,regular,dim);tips.SetToolTip(note,body);
  y+=bh+20;
  if(cancel)CancelButton=ActionButton("Отмена",W-342,y,116,DialogResult.Cancel);
  else CancelButton=x;
  var ok=ActionButton(action,W-214,y,186,DialogResult.OK);
  ClientSize=new Size(W,y+70);
  ActiveControl=cancel?(Control)CancelButton:ok;
 }
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);
  using(var border=new Pen(Color.FromArgb(73,80,93)))e.Graphics.DrawRectangle(border,0,0,Width-1,Height-1);
  using(var line=new LinearGradientBrush(new Rectangle(1,1,Width-2,3),Color.Coral,ink,0f))
   e.Graphics.FillRectangle(line,1,1,Width-2,3);
 }
 protected override void Dispose(bool disposing){
  if(disposing){tips.Dispose();regular.Dispose();strong.Dispose();small.Dispose();heading.Dispose();}
  base.Dispose(disposing);
 }
 public static bool Ask(Form owner,string section,string title,string body,string action,string[] rows=null,bool cancel=true){
  using(var dlg=new Prompt(section,title,body,action,rows,cancel)){
   if(owner==null){dlg.StartPosition=FormStartPosition.CenterScreen;dlg.ShowInTaskbar=true;}
   return dlg.ShowDialog(owner)==DialogResult.OK;
  }
 }
 public static void Info(Form owner,string title,string message){
  Ask(owner,"PZ Launcher",title,message,"Понятно",null,false);
 }
}
