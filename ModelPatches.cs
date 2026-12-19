using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text.RegularExpressions;

partial class Launcher {
 const int Edge=2048, Header=68;
 const string Wardrobe="mods/HNB_Fit_WardrobeXS/42.23/media/models_X/";
 // A pack may select a known Workshop root, never an arbitrary input path.
 static readonly Dictionary<uint,string> WardrobeRoots=new Dictionary<uint,string>{
  {3847096380,"More Accurate Army Gear/42"},
  {3828760645,"DetailedModelsGloves/42"},
  {3795098913,"RandomSneakers/common"},
  {3817841172,"BlackDivisionGear/common"},
  {3411888105,"Frockin Splendor! Vol.2/common"},
  {3431256608,"Frockin Splendor! Vol.3/common"},
  {3475347500,"Frockin Splendor! Vol.4/common"},
  {3635394848,"Frockin Splendor! Vol.5/common"},
  {3798149669,"Frockin Splendor! Vol.6/common"},
  {3453676250,"Frockin Shirts n Ties/common"},
  {3538760023,"Frockin Wiseguys/common"},
  {3736813592,"Frockin Stompers!/common"}
 };
 static bool WardrobeFile(string k){
  return k.StartsWith(Wardrobe,StringComparison.Ordinal)&&Safe(k)&&
    Regex.IsMatch(k.Substring(Wardrobe.Length),@"\A(?i:skinned|static)/.+\.(?i:x|fbx)\.hnb\z");
 }
 static string HnbSource(string k){
  const string mask="mods/HNB_Fit_Masks/42.23/media/models_X/Skinned/Clothes/Hat/";
  const string stocking="mods/HNB_Fit_Stockings/42.23/media/textures/TombStockings/";
  if(!Safe(k))return null;
  if(k.StartsWith(mask,StringComparison.Ordinal)&&Regex.IsMatch(k.Substring(mask.Length),@"\A[\w.-]+\.fbx\.hnb\z"))
    return "3850374332/mods/VanillaExpandedGasMasks/common/"+k.Substring(k.IndexOf("media/",StringComparison.Ordinal),k.Length-k.IndexOf("media/",StringComparison.Ordinal)-4);
  if(k.StartsWith(stocking,StringComparison.Ordinal)&&Regex.IsMatch(k.Substring(stocking.Length),@"\A[\w.-]+\.png\.hnb\z"))
    return "3838460229/mods/Tomb_Stockings_Easy_B42/common/media/textures/TombStockings/"+Path.GetFileNameWithoutExtension(k);
  return null;
 }
 static byte[] ImagePixels(byte[] data,byte[] delta){
  if(data.Length<33||BitConverter.ToInt32(data,16)!=0x00080000||BitConverter.ToInt32(data,20)!=0x00080000)throw new InvalidDataException("Ожидалась текстура 2048×2048");
  using(var input=new MemoryStream(data))
  using(var img=new Bitmap(input)){
   if(img.Width!=Edge||img.Height!=Edge)throw new InvalidDataException("Размер текстуры");
   var pixels=new byte[Edge*Edge*4];
   var bits=img.LockBits(new Rectangle(0,0,Edge,Edge),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
   try{
    if(bits.Stride!=Edge*4)throw new InvalidDataException("Формат текстуры");
    Marshal.Copy(bits.Scan0,pixels,0,pixels.Length);
    if(delta==null)return pixels;
    if((delta.Length-Header)%8!=0)throw new InvalidDataException("Повреждён патч PNG");
    int last=-1;
    for(int i=Header;i<delta.Length;i+=8){
     int index=BitConverter.ToInt32(delta,i);
     if(index<=last||index>=Edge*Edge)throw new InvalidDataException("Индекс PNG");
     last=index;
     for(int j=0;j<4;j++)pixels[4*index+j]^=delta[i+4+j];
    }
    if(!DeltaHash(delta,36,pixels))throw new InvalidDataException("Не совпадает результат патча PNG");
    Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);
   }finally{img.UnlockBits(bits);}
   using(var stream=new MemoryStream()){img.Save(stream,ImageFormat.Png);return stream.ToArray();}
  }
 }
 static bool DeltaHash(byte[] delta,int offset,byte[] data){
  return delta.Length>=Header&&Hash(data)==BitConverter.ToString(delta,offset,32).Replace("-","");
 }
 static bool ModMatches(string k,byte[] expected,string root){
  bool delta=k.EndsWith(".hnb",StringComparison.Ordinal);
  var p=Path.Combine(root,delta?k.Substring(0,k.Length-4):k);
  if(!File.Exists(p)||new FileInfo(p).Length>AssetLimit)return false;
  var bytes=File.ReadAllBytes(p);
  if(!delta)return Hash(bytes)==Hash(expected);
  try{return DeltaHash(expected,36,p.EndsWith(".png")?ImagePixels(bytes,null):bytes);}
  catch(ArgumentException){return false;}catch(InvalidDataException){return false;}
 }
 static void PrepareModels(Dictionary<string,byte[]> files,string ws,bool quiet=false){
  var keys=files.Keys.Where(k=>k.StartsWith("mods/")&&k.EndsWith(".hnb")).ToArray();
  long size=files.Values.Sum(b=>(long)b.Length);
  int done=0;
  foreach(string k in keys){
   if(!quiet){CancelPoint();if(done%20==0)Print("Подгонка HNB   "+done+" / "+keys.Length);}
   string src=HnbSource(k),dest=k.Substring(0,k.Length-4);
   var delta=files[k];
   int offset=Header;
   if(WardrobeFile(k)){
    offset+=4;
    if(delta.Length<=offset||BitConverter.ToInt32(delta,0)!=0x32424E48)throw new InvalidDataException(k);
    uint id=BitConverter.ToUInt32(delta,Header);
    string root;
    if(!WardrobeRoots.TryGetValue(id,out root))throw new InvalidDataException(k);
    src=id.ToString(System.Globalization.CultureInfo.InvariantCulture)+"/mods/"+root+"/media/models_X/"+dest.Substring(Wardrobe.Length);
   }else if(src==null||delta.Length<=Header||BitConverter.ToInt32(delta,0)!=0x31424E48)throw new InvalidDataException(k);
   if(files.ContainsKey(dest))throw new InvalidDataException(k);
   var file=new FileInfo(Path.Combine(ws,src));
   if(!file.Exists||file.Length<32||file.Length>AssetLimit)throw new IOException("Дождитесь загрузки в Steam и повторите установку. Нет оригинала "+src);
   var original=File.ReadAllBytes(file.FullName);
   if(!DeltaHash(delta,4,original))throw new InvalidDataException("Версия Steam отличается от патча HNB. Проверьте обновления сборки. "+src);
   CheckAsset(dest,original);
   byte[] result;
   if(dest.EndsWith(".png"))result=ImagePixels(original,delta);
   else{
    result=new byte[delta.Length-offset];
    for(int i=0;i<result.Length;i++)result[i]=(byte)(original[i%original.Length]^delta[i+offset]);
    if(!DeltaHash(delta,36,result))throw new InvalidDataException(dest);
   }
   if(result.Length>AssetLimit||(size+=result.Length-delta.Length)>UnpackedLimit)throw new InvalidDataException("Размер HNB");
   CheckAsset(dest,result);
   files.Remove(k);files.Add(dest,result);done++;
  }
  if(!quiet&&done>0)Print("Модели и текстуры HNB проверены   "+done+" / "+done);
 }
}
