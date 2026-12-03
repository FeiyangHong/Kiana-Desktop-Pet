using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KianaPet;

class ArtTests {
 static int count;
 static void Check(bool yes,string title){if(!yes)throw new Exception(title);count++;}
 static AnimationChoice Choice(string id){return AnimationGallery.Catalog.Single(c=>c.Id==id);}
 static T Field<T>(object o,string n){return (T)o.GetType().GetField(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o);}
 static TouchPart Hit(string skin,string action,BitmapSource b,int x,int y){
  return PetTouch.Hit(skin,action,action=="music-quiet"?1:0,b,x/192d,y/208d);
 }
 static void ArtChecks(){
  var samples=new[]{
   new{skin="kiana-winter-wish",x=96,y=102,sx=0,sy=0},
   new{skin="kiana-fiery-wishing-star",x=77,y=109,sx=0,sy=0},
   new{skin="time-runner-kiana",x=95,y=55,sx=0,sy=0},
   new{skin="kiana-winter-wish-round",x=85,y=112,sx=80,sy=102},
   new{skin="kiana-fiery-wishing-star-round",x=91,y=109,sx=78,sy=102},
   new{skin="time-runner-kiana-round",x=81,y=125,sx=78,sy=104},
   new{skin="haibara-ai",x=95,y=48,sx=93,sy=61},
   new{skin="haibara-ai-front-q",x=96,y=77,sx=96,sy=82},
   new{skin="haibara-ai-side-q",x=95,y=78,sx=115,sy=85}
  };
  foreach(var s in samples){
   var source=new AnimationPreviewSource(s.skin);
   var idle=source.Frame(Choice("idle"),0).Source;
   Check(Hit(s.skin,"idle",idle,s.x,s.y)==TouchPart.Face,s.skin+" painted standing face");
   int hairY=s.y-(s.skin=="time-runner-kiana"||s.skin=="haibara-ai"?17:s.skin.Contains("round")?30:24);
   Check(Hit(s.skin,"idle",idle,s.x,hairY)==TouchPart.Hair,s.skin+" painted hair");
   Check(Hit(s.skin,"idle",idle,5,s.y)==TouchPart.Empty,s.skin+" transparent side");
   if(s.sx!=0){
    var seat=source.Frame(Choice("music-quiet"),0).Source;
    Check(Hit(s.skin,"music-quiet",seat,s.sx,s.sy)==TouchPart.Face,s.skin+" painted seated face");
    Check(Hit(s.skin,"music-quiet",seat,3,s.sy)==TouchPart.Empty,s.skin+" seated transparent side");
   }
  }
  Check(PetTouch.Reply("haibara-ai",TouchPart.Hair)!=PetTouch.Reply("time-runner-kiana-round",TouchPart.Hair),"character reply");
  var kiana=new SkinChangeMessages(new Random(2));
  var haibara=new SkinChangeMessages(new Random(2),true);
  var first=new HashSet<string>();var second=new HashSet<string>();
  for(int i=0;i<8;i++){first.Add(kiana.Next());second.Add(haibara.Next());}
  Check(first.Count==8&&second.Count==8&&!first.Overlaps(second),"distinct character outfit messages");
 }
 static void GalleryChecks(){
  var c=new Config{Size=112};c.SkinSizes["haibara-ai-side-q"]=139;
  string snapshot=Store.Json.Serialize(c);
  var pets=PetCatalog.Load();
  var window=new AnimationComparison(pets,c,"haibara-ai-side-q","waving","classic");
  try{
   var left=Field<object>(window,"left");var right=Field<object>(window,"right");
   var a=Field<Image>(left,"Image");var b=Field<Image>(right,"Image");
   var pin=Field<CheckBox>(window,"pin");var seek=Field<Slider>(window,"scrub");var mode=Field<ComboBox>(window,"mode");
   Field<ComboBox>(left,"Skin").SelectedValue="kiana-fiery-wishing-star-round";
   Check(a.Width==112&&b.Width==139,"two true desktop sizes");
   double af=a.Margin.Top+a.Height*Field<double>(left,"Foot");
   double bf=b.Margin.Top+b.Height*Field<double>(right,"Foot");
   Check(Math.Abs(af-bf)<.01,"idle baseline aligned");
   pin.IsChecked=false;Field<ComboBox>(left,"Action").SelectedValue="groom";
   seek.Value=.46;pin.IsChecked=true;var fixedFrame=a.Source;
   Field<ComboBox>(right,"Action").SelectedValue="running-left";
   mode.SelectedIndex=1;
   var track=AnimationAssets.Track("haibara-ai-side-q","running-left");
   var timeline=Field<ComparisonTimeline>(right,"Timeline");
   Check(timeline.SeamLength==6,"six seam slots");
   double phase=0;bool stepped=true;
   for(int i=1;i<=track.Start.Length;i++){
    phase=timeline.Next(phase,false);
    stepped&=timeline.Slot(timeline.Time(phase,false))==i%track.Start.Length;
   }
   Check(stepped,"next frame moves through one complete cycle");
   for(int i=0;i<6;i++){
    seek.Value=(i+.2)/6;
    double t=timeline.Time((i+.2)/6,true);
    int slot=i<3?track.Start.Length-3+i:i-3;
    Check(t==track.Start[slot],"ordered last three then first three: "+i+" actual "+t+" wanted "+track.Start[slot]+" "+Field<AnimationChoice>(right,"Choice").Id);
    Check(object.ReferenceEquals(a.Source,fixedFrame),"left pinned across scrub and action change");
    Check(object.ReferenceEquals(b.Source,AnimationAssets.Frame("haibara-ai-side-q","running-left",t).Source),"displayed seam cel matches runtime");
   }
   Field<ComboBox>(window,"zoom").SelectedIndex=1;
   Check(a.Width==224&&b.Width==278,"inspect twofold zoom");
   var old=Field<Grid>(window,"stage").Background;
   var change=SettingsWindow.Descendants<Button>(window).Single(x=>(string)x.Content=="切换深浅背景");
   change.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(Field<Grid>(window,"stage").Background!=old,"actual background control");
   var scroll=(ScrollViewer)window.Content;
   scroll.Measure(new Size(405,265));scroll.Arrange(new Rect(0,0,405,265));scroll.UpdateLayout();
   var stageScroll=SettingsWindow.Descendants<ScrollViewer>(window).Single(x=>x.Content==Field<Grid>(window,"stage"));
   Check(stageScroll.ScrollableWidth>0&&scroll.ScrollableHeight>0,"small viewport can pan magnified art and reach controls");
   Check(Store.Json.Serialize(c)==snapshot,"comparison leaves preferences untouched");
  }finally{window.Close();}
  var gallery=new AnimationGallery(pets,"haibara-ai-front-q",c);
  var holder=new Window{Content=gallery,Width=450,Height=330,ShowInTaskbar=false,ShowActivated=false,Opacity=0,WindowStartupLocation=WindowStartupLocation.Manual,Left=-24000,Top=-24000};
  try{
   holder.Show();gallery.SelectAction("drink");
   var launch=SettingsWindow.Descendants<Button>(gallery).Single(x=>(string)x.Content=="双栏对照");
   launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   var comparison=Field<AnimationComparison>(gallery,"comparison");
   Check(comparison!=null&&comparison.Owner==holder&&Field<AnimationChoice>(Field<object>(comparison,"right"),"Choice").Id=="drink","gallery entry opens selected action");
   gallery.Dispose();
   Check(Field<AnimationComparison>(gallery,"comparison")==null&&!comparison.IsVisible,"gallery closes its comparison");
  }finally{holder.Close();}
 }
 [STAThread]static int Main(string[] args){
  try{Store.Root=args[0];Directory.CreateDirectory(Store.Root);ArtChecks();GalleryChecks();Console.WriteLine("PASS art interaction and comparison: "+count+" checks");return 0;}
  catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
