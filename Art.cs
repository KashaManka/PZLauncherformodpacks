using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
class Art {
 public static Bitmap Sunset(){
  Bitmap b=new Bitmap(1600,600);
  using(var g=Graphics.FromImage(b)){
   g.SmoothingMode=SmoothingMode.AntiAlias;
   var r=new Random(42);
   using(var sky=new LinearGradientBrush(new Point(0,0),new Point(0,460),Color.FromArgb(104,51,55),Color.FromArgb(251,139,70)))g.FillRectangle(sky,0,0,1600,600);
   for(int i=0;i<70;i++)using(var cloud=new SolidBrush(Color.FromArgb(18,54,22,34)))g.FillEllipse(cloud,r.Next(1550)-120,r.Next(300),r.Next(120,500),r.Next(3,20));
   using(var sun=new SolidBrush(Color.FromArgb(255,213,139)))g.FillEllipse(sun,1060,87,253,253);
   for(int row=0;row<4;row++){
    using(var brush=new SolidBrush(new[]{Color.FromArgb(176,84,59),Color.FromArgb(120,59,52),Color.FromArgb(68,41,43),Color.FromArgb(29,27,32)}[row])){
     for(int x=0;x<1600;x+=5){
      int y=(int)(310+row*58+34*Math.Sin(x*.008+row)+21*Math.Cos(x*.013+row*2));
      g.FillRectangle(brush,x,y,6,600-y);
      int h=r.Next(10,25+row*32);if(row==3&&x>945&&x<1250)h/=4;
      for(int j=0;j<4;j++){
       int w=h*(j+2)/29,t=y-h+j*h/5;
       g.FillPolygon(brush,new[]{new Point(x,t),new Point(x-w,t+h/2),new Point(x+w,t+h/2)});
      }
     }
    }
   }
   using(var ink=new SolidBrush(Color.FromArgb(19,19,24)))using(var pen=new Pen(ink,3)){
    g.FillRectangle(ink,0,528,1600,72);
    g.FillRectangle(ink,1376,59,14,480);g.FillRectangle(ink,1320,85,124,9);
    foreach(int x in new[]{1331,1430}){
     g.FillRectangle(ink,x-4,69,8,17);
     g.DrawBezier(pen, x,73,1130,318,815,309,616,197);
     g.DrawBezier(pen,x,73,x+70,128,1600,137,1660,110);
    }
    g.FillRectangle(ink,940,440,34,96);g.FillEllipse(ink,942,418,25,30);
    pen.Width=12;g.DrawLine(pen,950,513,940,568);g.DrawLine(pen,963,513,978,565);
    g.DrawLine(pen,970,450,989,495);g.FillEllipse(ink,921,448,29,60);
    pen.Width=5;g.DrawLine(pen,990,490,1010,544);
    pen.Width=3;
    for(int k=0;k<9;k++){
     int x=r.Next(760,1040),y=r.Next(58,172);
     g.DrawLines(pen,new[]{new Point(x-11,y),new Point(x,y+5),new Point(x+9,y-2)});
    }
   }
   using(var shade=new LinearGradientBrush(new Point(0,0),new Point(1150,0),Color.FromArgb(246,17,20,26),Color.Transparent)){
    shade.WrapMode=WrapMode.TileFlipX;g.FillRectangle(shade,0,0,1600,600);
   }
  }
  return b;
 }
#if ICON
 static void Main(){
  using(var b=new Bitmap(64,64))using(var g=Graphics.FromImage(b)){
   g.Clear(Color.FromArgb(226,85,44));g.DrawString("Z",new Font("Arial",38,FontStyle.Bold),Brushes.White,8,3);
   using(var file=File.Create("bin/app.ico"))Icon.FromHandle(b.GetHicon()).Save(file);
  }
 }
#endif
}
