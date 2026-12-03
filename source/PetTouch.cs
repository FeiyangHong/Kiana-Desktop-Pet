using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KianaPet {
 public enum TouchPart { Empty, Hair, Face, Body }

 public static class PetTouch {
  // Landmark centres/radii are fractions of the visible artwork, measured on the
  // actual 192:208 standing, seated, walking and sleeping frames. The image's
  // WPF transform is already undone by MouseEventArgs.GetPosition(image).
  struct Face {
   internal double X,Y,RX,RY;
   internal Face(double x,double y,double rx,double ry){X=x;Y=y;RX=rx;RY=ry;}
  }
  sealed class Landmarks {
   internal Face Standing,Seated,Left,Sleep;
   internal Landmarks(Face standing,Face seated,Face left,Face sleep){
    Standing=standing;Seated=seated;Left=left;Sleep=sleep;
   }
  }
  static Face F(double x,double y,double rx,double ry){return new Face(x,y,rx,ry);}
  static readonly Dictionary<string,Landmarks> shapes=new Dictionary<string,Landmarks>{
   {"kiana-winter-wish",new Landmarks(F(.49,.42,.16,.08),F(.49,.42,.16,.08),F(.17,.42,.13,.08),F(.49,.42,.16,.08))},
   {"kiana-fiery-wishing-star",new Landmarks(F(.35,.46,.22,.10),F(.35,.46,.22,.10),F(.16,.46,.14,.09),F(.35,.46,.22,.10))},
   {"time-runner-kiana",new Landmarks(F(.49,.26,.13,.06),F(.49,.26,.13,.06),F(.19,.39,.12,.07),F(.49,.26,.13,.06))},
   {"kiana-winter-wish-round",new Landmarks(F(.43,.51,.21,.11),F(.40,.46,.20,.11),F(.31,.47,.18,.11),F(.38,.73,.17,.17))},
   {"kiana-fiery-wishing-star-round",new Landmarks(F(.47,.51,.24,.12),F(.39,.47,.23,.12),F(.33,.48,.19,.12),F(.38,.72,.19,.17))},
   {"time-runner-kiana-round",new Landmarks(F(.39,.56,.23,.12),F(.39,.50,.23,.12),F(.35,.53,.22,.12),F(.34,.75,.17,.16))},
   {"haibara-ai",new Landmarks(F(.49,.21,.21,.067),F(.46,.23,.18,.073),F(.44,.20,.13,.07),F(.24,.64,.10,.16))},
   {"haibara-ai-front-q",new Landmarks(F(.51,.36,.27,.098),F(.49,.37,.26,.10),F(.48,.34,.25,.10),F(.33,.67,.15,.17))},
   {"haibara-ai-side-q",new Landmarks(F(.46,.36,.27,.098),F(.44,.38,.26,.10),F(.48,.34,.25,.10),F(.31,.65,.16,.17))}
  };
  sealed class Silhouette {
   internal readonly BitmapSource Bitmap;
   internal readonly Int32Rect Bounds;
   internal Silhouette(BitmapSource source){
    Bitmap=source.Format==PixelFormats.Bgra32||source.Format==PixelFormats.Pbgra32?source:new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
    int width=Bitmap.PixelWidth,height=Bitmap.PixelHeight;
    var pixels=new byte[width*height*4];
    Bitmap.CopyPixels(pixels,width*4,0);
    int x0=width,y0=height,x1=-1,y1=-1;
    for(int y=0;y<height;y++)for(int x=0;x<width;x++){
     if(pixels[4*(y*width+x)+3]<24)continue;
     x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=y;
    }
    if(x1>=x0)Bounds=new Int32Rect(x0,y0,x1-x0+1,y1-y0+1);
   }
  }
  static readonly ConditionalWeakTable<BitmapSource,Silhouette> silhouettes=new ConditionalWeakTable<BitmapSource,Silhouette>();
  static Silhouette Outline(BitmapSource source){return silhouettes.GetValue(source,key=>new Silhouette(key));}
  public static double Footline(BitmapSource idle){
   var b=Outline(idle).Bounds;
   return b.IsEmpty?1:(b.Y+b.Height)/(double)idle.PixelHeight;
  }
  public static TouchPart Hit(string skin,string action,double seated,BitmapSource bitmap,double u,double v){
   if(bitmap==null||!(u>=0&&u<1&&v>=0&&v<1))return TouchPart.Empty;
   var sample=Outline(bitmap);int px=(int)(u*bitmap.PixelWidth),py=(int)(v*bitmap.PixelHeight);
   var pixel=new byte[4];sample.Bitmap.CopyPixels(new Int32Rect(px,py,1,1),pixel,4,0);
   if(pixel[3]<24)return TouchPart.Empty;
   Landmarks landmarks;if(!shapes.TryGetValue(skin,out landmarks))return TouchPart.Body;
   Face face=landmarks.Standing;
   if(action=="sleep")face=landmarks.Sleep;
   else if(action=="running-left"||action=="running-right"){face=landmarks.Left;if(action=="running-right")face.X=1-face.X;}
   else if(seated>0){
    double t=Math.Min(seated,1);Face seat=landmarks.Seated;
    face=F(face.X+(seat.X-face.X)*t,face.Y+(seat.Y-face.Y)*t,face.RX+(seat.RX-face.RX)*t,face.RY+(seat.RY-face.RY)*t);
   }
   Int32Rect ink=sample.Bounds;double x=(px+.5-ink.X)/ink.Width,y=(py+.5-ink.Y)/ink.Height;
   double dx=(x-face.X)/face.RX,dy=(y-face.Y)/face.RY;
   if(dx*dx+dy*dy<=1)return TouchPart.Face;
   if(y<face.Y+face.RY*.6&&Math.Abs(dx)<=1.85)return TouchPart.Hair;
   return TouchPart.Body;
  }
  public static bool IsHaibara(string skin){return skin!=null&&skin.StartsWith("haibara-ai",StringComparison.Ordinal);}
  public static string Reply(string skin,TouchPart part){
   if(IsHaibara(skin))return part==TouchPart.Hair?"怎么了？我的头发乱了吗？":part==TouchPart.Face?"嗯？我听着呢。":"找我有事？";
   return part==TouchPart.Hair?"嘿嘿，再摸一下！":part==TouchPart.Face?"被你戳到啦！":"我在呢～";
  }
 }
 public sealed partial class PetWindow {
  TouchPart pressedPart;
  TouchPart HitPet(Point point){
   string id=Settings.Skin,action=CurrentAction;
   double elapsed=Math.Max(0,(clock.Elapsed.TotalSeconds-stateAt)*1000);
   double seated=0;
   if(skinShowcaseRunning&&skinShowcaseSequence!=null){
    double ms=(clock.Elapsed.TotalSeconds-skinShowcaseAt)*1000;
    if(action=="music-rise"){
     id=skinShowcaseSequence.OldSource.SkinId;seated=1-ms/skinShowcaseRiseMs;
    }else if(action=="music-sit")seated=(ms-skinShowcaseRiseMs-skinShowcaseActionMs)/skinShowcaseSitMs;
    else if(action=="music-quiet")seated=1;
   }else if(action=="music-quiet"||musicRising&&action.StartsWith("music-")){
    bool sit=action=="music-quiet";
    double phase=AnimationTiming.MusicElapsed(Settings,action,elapsed,musicRising)/AnimationAssets.Duration(id,sit?"music-sit":"music-rise");
    seated=Settings.ReduceMotion?(sit?1:0):sit?Math.Min(1,phase):Math.Max(0,1-phase);
   }
   return PetTouch.Hit(id,action,seated,sprite.Source as BitmapSource,point.X/sprite.ActualWidth,point.Y/sprite.ActualHeight);
  }
 }
}
