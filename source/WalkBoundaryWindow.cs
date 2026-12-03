using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Screen=System.Windows.Forms.Screen;

namespace KianaPet {
 public sealed class WalkBoundaryWindow:Window {
  readonly PetWindow pet;
  readonly ComboBox screens=new ComboBox(),tool=new ComboBox();
  readonly CheckBox pause=new CheckBox{Content="这块屏幕暂停自动移动",Margin=new Thickness(0,8,0,8)};
  readonly Canvas map=new Canvas{Background=Brushes.Transparent,ClipToBounds=true,Cursor=Cursors.Cross};
  readonly TextBlock summary=CompanionControls.Text("",12);
  Screen[] devices;
  WalkBoundary draft;
  Point? start;
  WalkRegion pending;
  bool binding;

  public WalkBoundaryWindow(PetWindow pet,Window owner){
   this.pet=pet;Owner=owner;Title="每块显示器的活动范围";Width=580;Height=595;MinWidth=450;MinHeight=470;
   WindowStartupLocation=WindowStartupLocation.CenterOwner;PetVisuals.Apply(this,true);
   Background=PetPalette.Brush(PetPalette.Background);Foreground=PetPalette.Brush(PetPalette.Ink);
   var page=new StackPanel{Margin=new Thickness(18)};Content=new ScrollViewer{Content=page,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   page.Children.Add(CompanionControls.Text("选择显示器",14));page.Children.Add(screens);page.Children.Add(pause);
   tool.ItemsSource=new[]{"框选可活动区域","添加避让区域"};tool.SelectedIndex=0;page.Children.Add(tool);
   page.Children.Add(CompanionControls.Text("在下方工作区示意图上拖出矩形。蓝色是活动范围，橙色是避让范围。",12));
   var frame=new Border{BorderThickness=new Thickness(1),BorderBrush=PetPalette.Brush(PetPalette.Line),Background=PetPalette.Brush(PetPalette.Background),Child=map,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,8,0,6)};
   page.Children.Add(frame);page.Children.Add(summary);
   var presets=new WrapPanel();page.Children.Add(presets);
   presets.Children.Add(CompanionControls.Button("整个工作区",delegate{draft.Area=new WalkRegion();Draw();}));
   presets.Children.Add(CompanionControls.Button("下半屏",delegate{draft.Area=new WalkRegion{Top=5000};Draw();}));
   presets.Children.Add(CompanionControls.Button("撤掉最后一个避让区",delegate{if(draft.Excluded.Count>0)draft.Excluded.RemoveAt(draft.Excluded.Count-1);Draw();}));
   page.Children.Add(CompanionControls.Text("范围按本机屏幕工作区的比例保存。手动拖出后会停在原地，拖回允许区即可继续自动活动。切换显示器前请先保存已画的范围。",12));
   var buttons=new WrapPanel();page.Children.Add(buttons);
   buttons.Children.Add(CompanionControls.Button("保存本屏设置",delegate{
    if(draft.Paused||draft.Excluded.Count>0||draft.Area.Left!=0||draft.Area.Top!=0||draft.Area.Right!=10000||draft.Area.Bottom!=10000)
     pet.Settings.WalkBoundaries[Device.DeviceName]=Copy(draft);
    else pet.Settings.WalkBoundaries.Remove(Device.DeviceName);
    pet.ApplyWalkBoundaryChange();Draw();summary.Text+="　已保存";
   }));
   buttons.Children.Add(CompanionControls.Button("清除本屏限制",delegate{
    pet.Settings.WalkBoundaries.Remove(Device.DeviceName);pet.ApplyWalkBoundaryChange();SelectMonitor();
   }));
   buttons.Children.Add(CompanionControls.Button("关闭",Close));
   devices=Screen.AllScreens;
   screens.ItemsSource=devices.Select(s=>s.DeviceName+"  ·  "+s.Bounds.Width+" × "+s.Bounds.Height+(s.Primary?"  主屏":"")).ToArray();
   screens.SelectionChanged+=delegate{SelectMonitor();};
   screens.SelectedIndex=Math.Max(0,Array.FindIndex(devices,s=>s.DeviceName==Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(pet).Handle).DeviceName));
   pause.Checked+=delegate{if(!binding){draft.Paused=true;Draw();}};pause.Unchecked+=delegate{if(!binding){draft.Paused=false;Draw();}};
   map.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){start=e.GetPosition(map);map.CaptureMouse();e.Handled=true;};
   map.MouseMove+=delegate(object sender,MouseEventArgs e){if(start.HasValue){pending=Region(start.Value,e.GetPosition(map));Draw();}};
   map.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
    if(!start.HasValue)return;
    var selected=Region(start.Value,e.GetPosition(map));
    start=null;pending=null;map.ReleaseMouseCapture();
    if(selected.Right-selected.Left>=100&&selected.Bottom-selected.Top>=100){
     if(tool.SelectedIndex==0)draft.Area=selected;else if(draft.Excluded.Count<16)draft.Excluded.Add(selected);
     else{Draw();summary.Text+="　每块屏幕最多 16 个避让区。";return;}
    }
    Draw();
   };
   map.LostMouseCapture+=delegate{start=null;pending=null;Draw();};
  }
  Screen Device{get{return devices[screens.SelectedIndex];}}
  static WalkBoundary Copy(WalkBoundary value){return Store.Json.Deserialize<WalkBoundary>(Store.Json.Serialize(value));}
  void SelectMonitor(){
   if(screens.SelectedIndex<0)return;
   WalkBoundary saved;draft=pet.Settings.WalkBoundaries.TryGetValue(Device.DeviceName,out saved)?Copy(saved):new WalkBoundary();
   binding=true;pause.IsChecked=draft.Paused;binding=false;
   var bounds=Device.WorkingArea;double scale=Math.Min(380d/bounds.Width,220d/bounds.Height);
   map.Width=bounds.Width*scale;map.Height=bounds.Height*scale;start=null;pending=null;Draw();
  }
  static int Unit(double n,double width){return (int)Math.Round(Math.Max(0,Math.Min(1,n/width))*10000);}
  WalkRegion Region(Point a,Point b){return new WalkRegion{Left=Unit(Math.Min(a.X,b.X),map.Width),Right=Unit(Math.Max(a.X,b.X),map.Width),Top=Unit(Math.Min(a.Y,b.Y),map.Height),Bottom=Unit(Math.Max(a.Y,b.Y),map.Height)};}
  void Box(WalkRegion r,Color color){
   var shape=new Rectangle{Width=(r.Right-r.Left)*map.Width/10000d,Height=(r.Bottom-r.Top)*map.Height/10000d,
    Stroke=new SolidColorBrush(color),Fill=new SolidColorBrush(Color.FromArgb(52,color.R,color.G,color.B)),StrokeThickness=1.5,IsHitTestVisible=false};
   Canvas.SetLeft(shape,r.Left*map.Width/10000d);Canvas.SetTop(shape,r.Top*map.Height/10000d);map.Children.Add(shape);
  }
  void Draw(){
   if(draft==null)return;
   map.Children.Clear();Box(draft.Area,Colors.DodgerBlue);
   foreach(var region in draft.Excluded)Box(region,Colors.DarkOrange);
   var work=Device.WorkingArea;
   var live=pet.BoundsForWalkMap();
   bool onScreen=Device.Bounds.Contains(live.Left+live.Width/2,live.Top+live.Height/2);
   if(onScreen){
    var footprint=new Rectangle{Width=live.Width*map.Width/work.Width,Height=live.Height*map.Height/work.Height,
     Stroke=PetPalette.Brush(PetPalette.Ink),StrokeDashArray=new DoubleCollection{3,2},IsHitTestVisible=false};
    Canvas.SetLeft(footprint,(live.Left-work.Left)*map.Width/work.Width);
    Canvas.SetTop(footprint,(live.Top-work.Top)*map.Height/work.Height);
    map.Children.Add(footprint);
   }
   if(pending!=null)Box(pending,tool.SelectedIndex==0?Colors.DodgerBlue:Colors.DarkOrange);
   summary.Text=(draft.Paused?"自动移动已暂停":"活动范围　"+draft.Area)+"　避让区 "+draft.Excluded.Count+" 个";
   if(onScreen)summary.Text+=draft.Reachable(work,live).IsEmpty?"　宠物在此处会停留":"　虚线是宠物当前位置";
  }
 }
 public sealed partial class PetWindow {
  internal System.Drawing.Rectangle BoundsForWalkMap(){
   var r=Bounds();return new System.Drawing.Rectangle(r.Left,r.Top,r.Width,r.Height);
  }
  public void ApplyWalkBoundaryChange(){walkUntil=0;velocity=0;walkPlanner.Reset();nextWalk=clock.Elapsed.TotalSeconds+1;Save();}
 }
}
