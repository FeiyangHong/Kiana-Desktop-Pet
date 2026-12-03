using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace KianaPet {
 // Timeline slots include held drawings. A seam always crosses the real wrap, even
 // when the last and first slots contain the same cel.
 public sealed class ComparisonTimeline {
  public readonly double Duration;
  public readonly double[] Starts;
  public ComparisonTimeline(AnimationPreviewSource source,AnimationChoice choice,string style){
   Duration=source.Duration(choice);
   var track=AnimationAssets.Track(source.SkinId,choice.Id,style);
   if(track!=null){Starts=Array.ConvertAll(track.Start,t=>(double)t);return;}
   // Legacy sheets use a mix of hold times and ping-pong lists. Get boundaries
   // from their actual renderer so fallback poses are compared as displayed.
   var starts=new List<double>{0};
   string key=source.Frame(choice,0).Key;
   for(int ms=8;ms<Duration+8;ms+=8){
    double sample=Math.Min(ms,Duration-.001);
    string next=source.Frame(choice,sample).Key;
    if(next==key)continue;
    double lo=ms-8,hi=sample;
    for(int i=0;i<16;i++){double mid=(lo+hi)*.5;if(source.Frame(choice,mid).Key==key)lo=mid;else hi=mid;}
    starts.Add(hi);key=next;
   }
   Starts=starts.ToArray();
  }
  public int Slot(double time){
   int i=Array.BinarySearch(Starts,time);
   return i>=0?i:Math.Max(0,~i-1);
  }
  public int SeamLength{get{return 2*Math.Min(3,Starts.Length);}}
  public double Time(double phase,bool seam){
   phase=Math.Max(0,Math.Min(.999999999,phase));
   if(!seam)return Duration*phase;
   int n=SeamLength/2,i=(int)(phase*SeamLength);
   return Starts[i<n?Starts.Length-n+i:i-n];
  }
  public double Next(double phase,bool seam){
   if(seam)return ((int)(Math.Min(.999999999,phase)*SeamLength)+1)%SeamLength/(double)SeamLength;
   int slot=Slot(Time(phase,false));
   int next=(slot+1)%Starts.Length;
   // Converting milliseconds to a fraction and back can round below the next
   // cel's first instant. Stay just inside it so repeated stepping advances.
   return next==0?0:(Starts[next]+.0001)/Duration;
  }
 }

 sealed class ComparisonSide {
  internal readonly StackPanel Controls=new StackPanel{Margin=new Thickness(7,0,7,3)};
  internal readonly Image Image=new Image{Stretch=Stretch.Fill,IsHitTestVisible=false};
  internal readonly TextBlock Counter=CompanionControls.Text("",12);
  internal readonly Grid Stage=new Grid();
  internal readonly ComboBox Skin=new ComboBox(),Action=new ComboBox(),Style=new ComboBox();
  internal AnimationPreviewSource Source;internal ComparisonTimeline Timeline;
  internal AnimationChoice Choice;
  internal double Foot;
  bool updating;
  internal string SkinId{get{return ((PetInfo)Skin.SelectedItem).Id;}}
  internal string StyleId{get{return Style.SelectedIndex==1?"sway":Style.SelectedIndex==2?"nod":"classic";}}
  internal ComparisonSide(List<PetInfo> pets,string skin,string action,string style,string heading,Action changed){
   Controls.Children.Add(CompanionControls.Text(heading,15));
   Skin.ItemsSource=pets;Skin.DisplayMemberPath="Name";Skin.SelectedValuePath="Id";Skin.SelectedValue=skin;
   Action.DisplayMemberPath="DisplayName";Action.SelectedValuePath="ActionId";
   Style.ItemsSource=new[]{"原版坐姿","头部轻晃","侧向点头"};
   Style.SelectedIndex=style=="nod"?2:style=="sway"?1:0;
   foreach(var item in new[]{Skin,Action,Style}){
    item.Padding=new Thickness(5);item.Margin=new Thickness(0,3,0,1);Controls.Children.Add(item);
   }
   AutomationProperties.SetName(Skin,heading+"皮肤");AutomationProperties.SetName(Action,heading+"动作");AutomationProperties.SetName(Style,heading+"坐姿");
   Image.VerticalAlignment=VerticalAlignment.Top;Image.HorizontalAlignment=HorizontalAlignment.Center;
   RenderOptions.SetBitmapScalingMode(Image,BitmapScalingMode.HighQuality);
   Stage.Children.Add(Image);Counter.HorizontalAlignment=HorizontalAlignment.Center;
   SelectSkin(action);
   Skin.SelectionChanged+=delegate{SelectSkin(Choice.Id);changed();};
   Action.SelectionChanged+=delegate{if(!updating&&Action.SelectedItem!=null){Load();changed();}};
   Style.SelectionChanged+=delegate{if(!updating){Load();changed();}};
  }
  void SelectSkin(string action){
   updating=true;
   try{
    var supported=AnimationGallery.Catalog.Where(c=>AnimationAssets.Supports(SkinId,c.Id)).ToArray();
    Action.ItemsSource=supported;Action.SelectedItem=supported.FirstOrDefault(c=>c.Id==action)??supported.First();
   }finally{updating=false;}
   Load();
  }
  void Load(){
   Choice=(AnimationChoice)Action.SelectedItem;Style.Visibility=Choice.Id=="music-quiet"?Visibility.Visible:Visibility.Collapsed;
   Source=new AnimationPreviewSource(SkinId,StyleId);
   var idle=AnimationGallery.Catalog.First(c=>c.Id=="idle");
   Foot=PetTouch.Footline(Source.Frame(idle,0).Source);
   Timeline=new ComparisonTimeline(Source,Choice,StyleId);
  }
  internal double Resize(Config config,int zoom){
   Image.Width=PetSizeSettings.Effective(config,SkinId)*zoom;
   Image.Height=Image.Width*208/192;Stage.MinWidth=Image.Width+12;
   return Image.Height*Foot;
  }
  internal void Draw(double phase,bool seam,bool frozen,double frozenTime){
   double time=frozen?frozenTime:Timeline.Time(phase,seam);
   var pose=Source.Frame(Choice,time);Image.Source=pose.Source;
   var t=new TransformGroup();t.Children.Add(new MatrixTransform(SpriteGeometry.Matrix(pose.Alignment,Image.Width)));
   if(pose.Angle!=0)t.Children.Add(new RotateTransform(pose.Angle,Image.Width*.46,Image.Width*1.03));
   Image.RenderTransform=t;
   Counter.Text="第 "+(Timeline.Slot(time)+1)+" / "+Timeline.Starts.Length+" 帧";
  }
 }

 public sealed class AnimationComparison:Window {
  readonly Config config;
  readonly ComparisonSide left,right;
  readonly CheckBox pin=new CheckBox{Content="固定左侧当前帧",IsChecked=true},sync=new CheckBox{Content="按动作进度同步",IsChecked=true};
  readonly ComboBox mode=new ComboBox(),zoom=new ComboBox();
  readonly Grid stage=new Grid{Background=Brushes.White,Margin=new Thickness(0,5,0,5)};
  readonly Border baseline=new Border{Height=1,VerticalAlignment=VerticalAlignment.Top,Background=Brushes.LightGray};
  readonly Slider scrub=new Slider{Minimum=0,Maximum=1};
  readonly Button play;
  readonly Stopwatch clock=new Stopwatch();
  readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(33)};
  double phase,leftPhase,pinTime;bool paused,updating,ready;
  bool Seam{get{return mode.SelectedIndex==1;}}
  bool Pinned{get{return pin.IsChecked==true;}}
  public AnimationComparison(List<PetInfo> pets,Config config,string skin,string action,string style){
   this.config=config;paused=!MotionSettings.Enabled;
   Title="动作图鉴 · 双栏对照";Width=Math.Min(850,SystemParameters.WorkArea.Width);
   Height=Math.Min(760,SystemParameters.WorkArea.Height);MinWidth=Math.Min(410,Width);MinHeight=Math.Min(320,Height);
   WindowStartupLocation=WindowStartupLocation.CenterOwner;PetVisuals.Apply(this,true);
   Background=PetPalette.Brush(PetPalette.Background);Foreground=PetPalette.Brush(PetPalette.Ink);
   var root=new StackPanel{Margin=new Thickness(15)};
   Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
   left=new ComparisonSide(pets,skin,"idle",style,"左侧参考",delegate{SelectionChanged(true);});
   right=new ComparisonSide(pets,skin,action,style,"右侧对照",delegate{SelectionChanged(false);});
   var filters=new Grid();ForTwo(filters);filters.Children.Add(left.Controls);Grid.SetColumn(right.Controls,1);filters.Children.Add(right.Controls);root.Children.Add(filters);
   var options=new WrapPanel();root.Children.Add(options);
   pin.Margin=sync.Margin=new Thickness(6,5,9,5);options.Children.Add(pin);options.Children.Add(sync);
   mode.ItemsSource=new[]{"完整动作","循环接缝 · 末三帧 → 首三帧"};mode.SelectedIndex=0;
   zoom.ItemsSource=new[]{"桌宠实际大小","放大 2×"};zoom.SelectedIndex=0;
   AutomationProperties.SetName(mode,"对照播放范围");AutomationProperties.SetName(zoom,"对照显示大小");
   foreach(var combo in new[]{mode,zoom}){combo.Padding=new Thickness(5);combo.Margin=new Thickness(4);options.Children.Add(combo);}
   ForTwo(stage);Grid.SetColumnSpan(baseline,2);stage.Children.Add(baseline);
   stage.Children.Add(left.Stage);Grid.SetColumn(right.Stage,1);stage.Children.Add(right.Stage);
   root.Children.Add(new ScrollViewer{Content=stage,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled});
   var counts=new Grid();ForTwo(counts);counts.Children.Add(left.Counter);Grid.SetColumn(right.Counter,1);counts.Children.Add(right.Counter);root.Children.Add(counts);
   var row=new WrapPanel();root.Children.Add(row);
   play=CompanionControls.Button(paused?"播放":"暂停",delegate{paused=!paused;play.Content=paused?"播放":"暂停";RefreshTimer();});row.Children.Add(play);
   row.Children.Add(CompanionControls.Button("下一帧",delegate{SetPaused();double next=right.Timeline.Next(phase,Seam);leftPhase=sync.IsChecked==true?next:left.Timeline.Next(leftPhase,Seam);phase=next;Draw();}));
   row.Children.Add(CompanionControls.Button("从头播放",delegate{phase=leftPhase=0;paused=false;play.Content="暂停";RefreshTimer();Draw();}));
   row.Children.Add(CompanionControls.Button("切换深浅背景",delegate{stage.Background=stage.Background==Brushes.White?PetPalette.Brush(PetPalette.Hex("#242631")):Brushes.White;}));
   AutomationProperties.SetName(scrub,"双栏动作进度");root.Children.Add(scrub);
   pin.Checked+=delegate{pinTime=left.Timeline.Time(leftPhase,Seam);Draw();};
   pin.Unchecked+=delegate{if(sync.IsChecked==true)leftPhase=phase;Draw();};
   sync.Checked+=delegate{leftPhase=phase;Draw();};
   mode.SelectionChanged+=delegate{phase=leftPhase=0;Draw();};
   zoom.SelectionChanged+=delegate{Draw();};
   scrub.ValueChanged+=delegate{if(updating)return;SetPaused();phase=leftPhase=scrub.Value;Draw();};
   timer.Tick+=delegate{
    double dt=clock.Elapsed.TotalMilliseconds;clock.Restart();
    phase=Advance(right,phase,dt);
    if(sync.IsChecked==true)leftPhase=phase;else if(!Pinned)leftPhase=Advance(left,leftPhase,dt);
    Draw();
   };
   IsVisibleChanged+=delegate{RefreshTimer();};
   Closed+=delegate{ready=false;timer.Stop();clock.Stop();left.Image.Source=right.Image.Source=null;};
   ready=true;Draw();
  }
  static void ForTwo(Grid g){g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition());}
  void SelectionChanged(bool changedLeft){if(!ready)return;phase=leftPhase=0;if(changedLeft)pinTime=0;if(clock.IsRunning)clock.Restart();Draw();}
  void SetPaused(){paused=true;play.Content="播放";RefreshTimer();}
  void RefreshTimer(){if(ready&&IsVisible&&!paused){clock.Restart();timer.Start();}else{timer.Stop();clock.Stop();}}
  double Advance(ComparisonSide side,double p,double dt){
   double duration=Seam?side.Timeline.SeamLength*180:side.Timeline.Duration;
   double rate=AnimationTiming.Speed(config,side.SkinId,side.Choice.Id,side.StyleId);
   return (p+dt*rate/duration)%1;
  }
  void Draw(){
   if(!ready)return;
   int scale=zoom.SelectedIndex==1?2:1;
   double a=left.Resize(config,scale),b=right.Resize(config,scale),floor=Math.Max(a,b)+8;
   double height=floor+Math.Max(left.Image.Height-a,right.Image.Height-b)+8;
   baseline.Margin=new Thickness(0,floor,0,0);stage.Height=height;stage.MinWidth=left.Stage.MinWidth+right.Stage.MinWidth;stage.ColumnDefinitions[0].MinWidth=left.Stage.MinWidth;stage.ColumnDefinitions[1].MinWidth=right.Stage.MinWidth;
   left.Image.Margin=new Thickness(0,floor-a,0,0);right.Image.Margin=new Thickness(0,floor-b,0,0);
   left.Draw(leftPhase,Seam,Pinned,pinTime);right.Draw(phase,Seam,false,0);
   updating=true;try{scrub.Value=phase;}finally{updating=false;}
  }
 }
}
