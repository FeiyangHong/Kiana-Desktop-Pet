using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace KianaPet {
 // Coordinates are ten-thousandths of the monitor's working area, independent of DPI.
 public sealed class WalkRegion {
  public int Left, Top, Right=10000, Bottom=10000;
  public bool IsValid(){return Left>=0 && Top>=0 && Right<=10000 && Bottom<=10000 && Left<Right && Top<Bottom;}
  public Rectangle Pixels(Rectangle monitor){
   return Rectangle.FromLTRB(monitor.Left+(int)Math.Round(Left*monitor.Width/10000d),
    monitor.Top+(int)Math.Round(Top*monitor.Height/10000d),
    monitor.Left+(int)Math.Round(Right*monitor.Width/10000d),monitor.Top+(int)Math.Round(Bottom*monitor.Height/10000d));
  }
  public override string ToString(){return string.Format("{0:0.#}%–{1:0.#}% 横向，{2:0.#}%–{3:0.#}% 纵向",Left/100d,Right/100d,Top/100d,Bottom/100d);}
 }

 public sealed class WalkBoundary {
  public WalkRegion Area=new WalkRegion();
  public bool Paused;
  public List<WalkRegion> Excluded=new List<WalkRegion>();

  public static void Validate(Config c){
   if(c.WalkBoundaries==null)c.WalkBoundaries=new Dictionary<string,WalkBoundary>();
   foreach(var name in c.WalkBoundaries.Keys.ToArray()){
    var zone=c.WalkBoundaries[name];
    if(string.IsNullOrWhiteSpace(name)||name.Length>128||zone==null||zone.Area==null||!zone.Area.IsValid()){
     c.WalkBoundaries.Remove(name);continue;
    }
    zone.Excluded=(zone.Excluded??new List<WalkRegion>()).Where(r=>r!=null&&r.IsValid()).Take(16).ToList();
   }
  }

  // Find the contiguous horizontal and downward stretches reachable from this position.
  // None means manual placement outside the zone, or no automatic movement on this screen.
  public Rectangle Reachable(Rectangle monitor,Rectangle pet){
   Rectangle area=Area.Pixels(monitor);
   if(Paused || !area.Contains(pet))return Rectangle.Empty;
   int left=area.Left,right=area.Right,bottom=area.Bottom;
   foreach(var region in Excluded){
    var block=region.Pixels(monitor);
    if(pet.IntersectsWith(block))return Rectangle.Empty;
    if(pet.Top<block.Bottom && pet.Bottom>block.Top){
     if(block.Right<=pet.Left)left=Math.Max(left,block.Right);
     if(block.Left>=pet.Right)right=Math.Min(right,block.Left);
    }
    if(pet.Left<block.Right && pet.Right>block.Left && block.Top>=pet.Bottom)bottom=Math.Min(bottom,block.Top);
   }
   return Rectangle.FromLTRB(left,area.Top,right,bottom);
  }
 }
}
