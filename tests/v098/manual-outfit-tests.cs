using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Reflection;using System.Diagnostics;using System.Threading.Tasks;using System.Windows;using System.Windows.Controls;using System.Windows.Threading;using System.Windows.Media;using System.Windows.Media.Imaging;using KianaPet;
class ManualOutfitTests {
 static int checks;static List<string> names=new List<string>();
 static object F(object o,string key){return o.GetType().GetField(key,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o);}
 static void Set(object o,string key,object value){o.GetType().GetField(key,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(o,value);}
 static object Call(object o,string key,params object[] args){return o.GetType().GetMethod(key,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(o,args);}
 static void Check(bool v,string name){if(!v)throw new Exception(name);checks++;names.Add(name);}
 static double Now(PetWindow p){return ((Stopwatch)F(p,"clock")).Elapsed.TotalSeconds;}
 static string Other(PetWindow p){return SkinShuffleRules.Defaults.First(id=>id!=p.Settings.Skin);}
 static void At(PetWindow p,double ms){if((bool)F(p,"skinShowcaseSeated")&&!(bool)F(p,"skinShowcaseSwapStarted")&&ms>=(double)F(p,"skinShowcaseRiseMs")){Set(p,"skinShowcaseAt",Now(p)-(double)F(p,"skinShowcaseRiseMs")/1000);Call(p,"DrawAnimation",0d);}Set(p,"skinShowcaseAt",Now(p)-ms/1000);Call(p,"DrawAnimation",(Now(p)-(double)F(p,"stateAt"))*1000);}
 static void Clear(PetWindow p){((Border)F(p,"bubble")).Visibility=Visibility.Hidden;Set(p,"bubbleUntil",0d);}
 static bool Running(PetWindow p){return (bool)F(p,"skinShowcaseRunning");}
 static void Capture(FrameworkElement element,string name){element.UpdateLayout();var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen()){var rect=new Rect(0,0,element.ActualWidth,element.ActualHeight);dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(248,246,252)),null,rect);dc.DrawRectangle(new VisualBrush(element){Stretch=Stretch.Fill},null,rect);}var bitmap=new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth*1.5),(int)Math.Ceiling(element.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);bitmap.Render(drawing);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(Store.Root,name)))png.Save(file);}
 [STAThread]static int Main(string[] args){Store.Root=args[0];Directory.CreateDirectory(Store.Root);Check(new Config().SkinShuffleMinutes==60&&new SkinShuffleSession().Minutes==60,"configuration and timer session default to sixty minutes");var custom=new Config{SkinShuffleMinutes=87};custom.Validate();Check(custom.SkinShuffleMinutes==87,"explicit custom intervals are preserved");
  Store.Save(new Config{LinkChatGPT=false,MusicEnabled=false,Walking=false,Gravity=false,AmbientActions=false,SleepSchedule=false,IdleSleep=false,HideFullscreen=false,LaunchChatGPTOnStart=false,LaunchMusicOnStart=false,NoticeSound=false,SkinShuffleEnabled=false,SkinShuffleOnStart=false,SkinShuffleJitter=false,SmoothTransitions=false,ReduceMotion=false,Bubbles=true});var app=new Application{ShutdownMode=ShutdownMode.OnLastWindowClose};var pet=new PetWindow(true);bool passed=false;
  pet.Loaded+=async delegate{try{
   await Task.Delay(1100);((DispatcherTimer)F(pet,"animation")).Stop();foreach(var w in app.Windows.OfType<SettingsWindow>().ToArray())w.Close();Set(pet,"hover",false);Set(pet,"interaction",null);Set(pet,"displayPending",false);Set(pet,"menuLayerYielding",false);Set(pet,"sleeping",false);Set(pet,"state","idle");Clear(pet);double phase=Now(pet)-20;Set(pet,"stateAt",phase);double width=pet.Width,height=pet.Height;var poll=((DispatcherTimer)F(pet,"poll")).Interval;var musicPoll=((DispatcherTimer)F(pet,"musicTimer")).Interval;var planner=(SkinShufflePlanner)F(pet,"skinShuffle");
   if(MotionSettings.Enabled){
    foreach(string action in SkinChangeActions.Allowed){pet.Settings.SkinShuffleActions=new[]{action};Clear(pet);string before=pet.Settings.Skin;pet.Edits.Items.Clear();Set(pet,"lastPreferences",PreferenceTransfer.Copy(pet.Settings));pet.SelectSkin(Other(pet));Check(Running(pet)&&pet.CurrentAction==action&&F(pet,"interaction")==null,"manual selection uses checked action without forcing a wave: "+action);Check((double)F(pet,"stateAt")==phase&&Equals(F(pet,"state"),"idle"),"manual selection preserves underlying state and phase: "+action);Check(planner.Session.Remaining==3600&&planner.Session.LastSkin==pet.Settings.Skin,"manual selection resets the one-hour timer: "+action);Check(pet.PendingUndo!=null&&pet.PendingUndo.Before.Skin==before,"manual outfit selection remains undoable: "+action);var source=(AnimationPreviewSource)F(pet,"skinShowcaseSource");var choice=AnimationGallery.Catalog.First(a=>a.Id==action);At(pet,choice.Duration*.6);Check(ReferenceEquals(((Image)F(pet,"sprite")).Source,source.Frame(choice,choice.Duration*.6).Source),"manual selection renders original checked action frames: "+action);At(pet,choice.Duration+20);Check(!Running(pet),"manual selected action completes normally: "+action);}
    pet.Settings.SkinShuffleActions=new[]{"pat","stretch"};Set(pet,"lastSkinAction","pat");pet.SelectSkin(Other(pet));Check(Equals(F(pet,"skinShowcaseAction"),"stretch"),"manual selection honors the shared last-action history");Call(pet,"ApplyAutomaticSkin",Other(pet),Now(pet));Check(Equals(F(pet,"skinShowcaseAction"),"pat"),"random selection continues the same action pool and repeat protection");Call(pet,"StopSkinVisual");
    pet.Settings.SkinShuffleMusicMode="stand-first";Set(pet,"state","music-quiet");Set(pet,"drawnMusicState","music-quiet");pet.Settings.MusicEnabled=true;pet.Music.Current=new MusicState{Connected=true,Playing=true,Title="Synthetic song",Id="123",HasPosition=false};Call(pet,"ChooseMusicReaction",Now(pet)-10,true);Call(pet,"ChooseMusicReaction",Now(pet),true);var reaction=F(pet,"musicReactionPlanner");var entered=F(reaction,"enteredAt");pet.Settings.SkinShuffleActions=new[]{"groom"};Clear(pet);pet.SelectSkin(Other(pet));At(pet,300);Check(pet.CurrentAction=="music-rise","manual seated change begins with the existing rise");At(pet,720+700);Check(pet.CurrentAction=="groom","manual seated change plays the checked grooming action");At(pet,720+2100+300);Check(pet.CurrentAction=="music-sit","manual seated change returns through the existing sit");At(pet,3600);Check(pet.CurrentAction=="music-quiet"&&!Running(pet)&&ReferenceEquals(reaction,F(pet,"musicReactionPlanner"))&&Equals(entered,F(reaction,"enteredAt"))&&(double)F(pet,"stateAt")==phase,"manual seated change retains music session and timeline");
    pet.Settings.SmoothTransitions=true;Clear(pet);pet.SelectSkin(Other(pet));Check(!(bool)F(pet,"skinVisualRunning")&&Running(pet)&&pet.CurrentAction=="music-rise","manual seated change raises the old skin before fading");At(pet,720);await Task.Delay(370);Check(Running(pet)&&pet.CurrentAction=="groom","manual fade follows the rise without restarting the sequence");Call(pet,"StopSkinVisual");pet.Settings.SmoothTransitions=false;
    Set(pet,"state","idle");pet.Settings.MusicEnabled=false;Call(pet,"OpenMenu");var menu=(ContextMenu)F(pet,"toolbarMenu");await Task.Delay(50);Capture(menu,"context-menu.png");var skins=menu.Items.OfType<MenuItem>().Single(m=>Convert.ToString(m.Header)=="换一套衣服");var outfit=skins.Items.OfType<MenuItem>().First(m=>!m.IsChecked&&Convert.ToString(m.Header)!="今天固定这套"&&Convert.ToString(m.Header)!="恢复随机换装并重新计时");outfit.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Check(!menu.IsOpen&&Running(pet),"actual outfit menu closes before direct shared feedback starts");Call(pet,"StopSkinVisual");
   }
   pet.Settings.SkinShuffleActions=new string[0];Clear(pet);pet.SelectSkin(Other(pet));Check(!Running(pet)&&F(pet,"interaction")==null&&SkinChangeMessages.Contains(((TextBlock)F(pet,"bubbleText")).Text),"empty manual action selection gives only a varied bubble");double start=(double)F(pet,"stateAt");var image=((Image)F(pet,"sprite")).Source;Clear(pet);pet.SelectSkin(pet.Settings.Skin);Check(((Border)F(pet,"bubble")).Visibility!=Visibility.Visible&&ReferenceEquals(image,((Image)F(pet,"sprite")).Source)&&(double)F(pet,"stateAt")==start,"same-skin selection does not replay an action or bubble");
   pet.Settings.SkinShuffleActions=new[]{"stretch"};pet.Settings.LinkChatGPT=true;pet.Link.Current.Connected=true;pet.Link.Current.State="running";pet.Link.Current.At=DateTime.UtcNow;Clear(pet);pet.SelectSkin(Other(pet));Check(!Running(pet)&&F(pet,"interaction")==null&&((Border)F(pet,"bubble")).Visibility!=Visibility.Visible,"manual outfit change respects active GPT priority");pet.Settings.LinkChatGPT=false;
   pet.Settings.ReduceMotion=true;Call(pet,"ApplyInputOptions");Clear(pet);pet.SelectSkin(Other(pet));Check(!Running(pet)&&SkinChangeMessages.Contains(((TextBlock)F(pet,"bubbleText")).Text),"reduced-motion manual change keeps static shared feedback");pet.Settings.ReduceMotion=false;Call(pet,"ApplyInputOptions");
   pet.CancelSkinShuffleRequest();var context=(ContextMenu)Call(pet,"BuildPetMenu");var request=context.Items.OfType<MenuItem>().Single(m=>Convert.ToString(m.Header)=="立即随机换装");Check(request.IsEnabled&&context.Items.IndexOf(request)==0,"pet context menu exposes a top-level randomize action");request.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Check(pet.SkinShuffleRequested&&!pet.Settings.SkinShuffleEnabled,"context menu queues a one-shot while automatic mode is off");context=(ContextMenu)Call(pet,"BuildPetMenu");Check(!context.Items.OfType<MenuItem>().Single(m=>Convert.ToString(m.Header)=="立即随机换装").IsEnabled,"queued context action cannot accumulate requests");pet.CancelSkinShuffleRequest();
   using(var tray=(System.Windows.Forms.ContextMenuStrip)Call(pet,"BuildTrayMenu")){Check(tray.Items.Count==5&&!tray.Items.Cast<System.Windows.Forms.ToolStripItem>().Any(i=>i.Text.Contains("ChatGPT")||i.Text.Contains("网易云")),"tray menu remains unchanged");var item=tray.Items.Cast<System.Windows.Forms.ToolStripItem>().Single(i=>i.Text=="立即随机换装");Check(item.Enabled,"tray context menu also exposes randomization");item.PerformClick();await Task.Delay(50);Check(pet.SkinShuffleRequested,"tray action dispatches into the same one-shot queue");}pet.CancelSkinShuffleRequest();
   var originalGPT=pet.Link.Current;var originalMusic=pet.Music.Current;
   bool originalDark=PetPalette.Dark;
   pet.Settings.LinkChatGPT=pet.Settings.MusicEnabled=true;
   pet.Link.Current=new BridgeState{Connected=true,AppOpen=true,MiniStatus="ready",CanChat=true,CanVoice=true};
   pet.Music.Current=new MusicState{Connected=true,Playing=true};
   foreach(bool dark in new[]{false,true}){
    PetPalette.Dark=dark;
    var shortcuts=(ContextMenu)Call(pet,"BuildPetMenu");
    var desktop=shortcuts.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"桌面活动与位置"));
    var group=shortcuts.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"快捷启动"));
    Check(shortcuts.Items.IndexOf(group)==shortcuts.Items.IndexOf(desktop)+1&&group.Items.Count==2,"quick launch immediately follows desktop activity and position");
    var chat=(MenuItem)group.Items[0];var music=(MenuItem)group.Items[1];
    Check(Equals(chat.Header,"打开 ChatGPT")&&Equals(music.Header,"打开网易云音乐"),"both apps in launcher submenu");
    Check(!chat.HasItems&&!music.HasItems&&chat.Icon!=null&&music.Icon!=null,"both launchers are single-click actions with icons");
    Check(((TextBlock)chat.Tag).Text=="完整联动"&&((TextBlock)music.Tag).Text=="播放中","current connection and playback labels");
    shortcuts.Measure(new Size(340,900));shortcuts.Arrange(new Rect(shortcuts.DesiredSize));shortcuts.UpdateLayout();
    Capture(shortcuts,dark?"shortcuts-dark.png":"shortcuts.png");
    Check(shortcuts.ActualHeight<=385&&group.ActualHeight>=30,"compact main menu keeps full font and usable targets");
    var popup=(System.Windows.Controls.Primitives.Popup)group.Template.FindName("PART_Popup",group);
    var apps=(FrameworkElement)popup.Child;
    apps.Measure(new Size(340,900));apps.Arrange(new Rect(apps.DesiredSize));apps.UpdateLayout();
    Capture(apps,dark?"apps-dark.png":"apps.png");
    Check(chat.ActualHeight>=30&&music.ActualHeight>=30,"launch rows render at full height");
   }
   pet.Link.Current.MiniStatus="closed";pet.Link.Current.NotificationSource="main";
   var backupMenu=(ContextMenu)Call(pet,"BuildPetMenu");
   var backup=backupMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"快捷启动"));
   Check(((TextBlock)((MenuItem)backup.Items[0]).Tag).Text=="备用联动","main-only task source is not shown as full");
   Set(pet,"<UpdatingGPT>k__BackingField",true);
   var locked=(ContextMenu)Call(pet,"BuildPetMenu");
   var lockedApps=locked.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"快捷启动"));
   Check(!((MenuItem)lockedApps.Items[0]).IsEnabled&&((MenuItem)lockedApps.Items[1]).IsEnabled,"updating GPT only disables its shortcut");
   pet.Settings.LargeTouchTargets=true;
   var touch=(ContextMenu)Call(pet,"BuildPetMenu");
   touch.Measure(new Size(340,900));touch.Arrange(new Rect(touch.DesiredSize));touch.UpdateLayout();
   Check(touch.Items.OfType<MenuItem>().All(i=>i.ActualHeight>=33),"large touch targets keep original row height");
   pet.Settings.LargeTouchTargets=false;
   Set(pet,"<UpdatingGPT>k__BackingField",false);
   PetPalette.Dark=originalDark;
   pet.Settings.LinkChatGPT=pet.Settings.MusicEnabled=false;
   pet.Link.Current=originalGPT;pet.Music.Current=originalMusic;
   pet.Settings.SkinShufflePool=new[]{pet.Settings.Skin};context=(ContextMenu)Call(pet,"BuildPetMenu");Check(!context.Items.OfType<MenuItem>().Single(m=>Convert.ToString(m.Header)=="立即随机换装").IsEnabled,"no alternative outfit disables the context action");pet.Settings.SkinShufflePool=SkinShuffleRules.Defaults.ToArray();
   Check(pet.Width==width&&pet.Height==height&&((DispatcherTimer)F(pet,"poll")).Interval==poll&&((DispatcherTimer)F(pet,"musicTimer")).Interval==musicPoll,"manual changes and menu requests preserve bounds and provider polling");pet.OpenSettings();var window=(SettingsWindow)F(pet,"settingsWindow");window.NavigateCategory("外观与互动","");((Expander)F(window,"skinShuffleSection")).IsExpanded=true;window.UpdateLayout();Capture((FrameworkElement)window.Content,"settings.png");window.Close();
   passed=true;
  }catch(Exception e){Store.Atomic("error.json",new{error=e.ToString(),checks});}finally{foreach(var w in app.Windows.Cast<Window>().Where(w=>w!=pet).ToArray())w.Close();pet.Close();}};app.Run(pet);Store.Atomic("result.json",new{passed,checks,names});return passed?0:1;
 }
}
