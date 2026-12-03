using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KianaPet;

static class MusicPriorityAndLyricsTests {
 static int checks;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
 static readonly BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
 static T Field<T>(object owner,string name){return (T)owner.GetType().GetField(name,Private).GetValue(owner);}
 static void Call(object owner,string name,params object[] args){owner.GetType().GetMethod(name,Private).Invoke(owner,args);}
 static MusicState Song(string id){return new MusicState{Id=id,Title="Preview",Connected=true,Playing=true,HasPosition=true,Position=2,Duration=120,At=DateTime.UtcNow};}
 static string Lyrics(string text){return "{\"code\":200,\"lrc\":{\"lyric\":\"[00:01.00]"+text+"\"}}";}
 static async Task Until(Func<bool> test){for(int i=0;i<200;i++){if(test())return;await Task.Delay(15);}throw new TimeoutException("Expected callback did not arrive.");}
 static void RealPet(){
  Store.Save(new Config{Skin="haibara-ai-side-q",MusicEntryDelaySeconds=0,MusicPlaybackGraceSeconds=0,MusicNormalAction="quiet",MusicChorusEnabled=false,SkinShuffleEnabled=false,Walking=false,Gravity=false,AmbientActions=false,ReduceMotion=false,SleepSchedule=false,IdleSleep=false,HideFullscreen=false,LinkChatGPT=true,MusicEnabled=true,LaunchChatGPTOnStart=false,LaunchMusicOnStart=false});
  var pet=new PetWindow(true);
  try{
   pet.Show();pet.UpdateLayout();
   pet.Settings.MusicChorusEnabled=false;pet.Settings.NoticeBatchSeconds=0;pet.Settings.NoticeSilentSuccess=false;
   pet.Music.Current=Song("31");
   var link=pet.Link.Current=new BridgeState{Connected=true,State="running",NotificationCount=1,At=DateTime.UtcNow};
   Action tick=()=>Call(pet,"Tick",null,EventArgs.Empty);
   tick();Check(pet.CurrentAction=="running","existing default preserves task priority");
   pet.Settings.MusicTaskMode="important";tick();Check(pet.CurrentAction=="music-quiet","thinking leaves the pet seated");
   double start=Field<double>(pet,"stateAt");Call(pet,"ObserveBridgeNotifications");
   link.State="review";tick();Call(pet,"ObserveBridgeNotifications");
   Check(pet.CurrentAction=="music-quiet"&&start==Field<double>(pet,"stateAt"),"a completed task preserves the loop phase");
   var batch=Field<NoticeBatcher>(pet,"noticeBatcher");
   Check(batch.Flush(DateTime.UtcNow.AddSeconds(10),false,true,false)==null&&link.NotificationCount==1,"ordinary completion only changes the badge without losing unread state");
   link.State="running";link.Notices=new[]{new BridgeNotice{Id="action",State="waiting",Title="Need input"}};
   tick();Call(pet,"ObserveBridgeNotifications");Check(pet.CurrentAction=="waiting","mixed tasks include the waiting item");
   Check(batch.Flush(DateTime.UtcNow.AddSeconds(10),false,true,false)!=null,"important notification is presented");
   link.Notices[0].State="failed";tick();Check(pet.CurrentAction=="failed","failure interrupts under the important policy");
   pet.Settings.MusicTaskMode="badge";tick();Call(pet,"ObserveBridgeNotifications");Check(pet.CurrentAction=="music-quiet"&&batch.Flush(DateTime.UtcNow.AddSeconds(10),false,true,false)==null,"badge mode preserves music even on failure");
   pet.Music.Current.Connected=false;pet.Music.Current.Playing=false;link.State="waiting";tick();Check(pet.CurrentAction=="waiting","outside music the original task pose remains available");
   var clone=PreferenceReview.Parse(PreferenceTransfer.Export(pet.Settings,false));Check(clone.Preferences.MusicTaskMode=="badge","portable setting round-trips");
   var invalid=new Config{MusicTaskMode="garbage"};invalid.Validate();Check(invalid.MusicTaskMode=="tasks","invalid options have legacy defaults");
  }finally{foreach(var w in Application.Current.Windows.Cast<Window>().Where(w=>w!=pet).ToArray())w.Close();pet.Close();}
 }
 static async Task LyricTests(string root){
  var now=DateTime.UtcNow;
  int attempts=0;var song=Song("51");string dir=Path.Combine(root,"lyric-cache");
  using(var lib=new MusicLibrary(root,(id,ct)=>{if(++attempts==1)throw new IOException("offline");return Task.FromResult(Lyrics("hello"));},()=>now)){
   lib.Update(song,true);await Until(()=>lib.Line(song).Contains("重试"));lib.Update(song,true);
   Check(attempts==1,"retry delay prevents request flood");now=now.AddSeconds(6);lib.Update(song,true);
   await Until(()=>lib.Line(song)=="hello"&&File.Exists(Path.Combine(dir,"51.json")));Check(attempts==2,"same song recovers without manual switching");
  }
  attempts=0;
  using(var lib=new MusicLibrary(root,(id,ct)=>{attempts++;return Task.FromResult("{\"code\":200,\"nolyric\":true}");},()=>now)){
   lib.Update(song,true);await Until(()=>lib.Line(song)=="hello");Check(attempts==0,"disk cache survives process lifetime without HTTP");
   var instrumental=Song("52");lib.Update(instrumental,true);await Until(()=>lib.Line(instrumental)=="纯音乐"&&File.Exists(Path.Combine(dir,"52.json")));
   for(int i=0;i<4;i++)lib.Update(instrumental,true);Check(attempts==1,"confirmed instrumental is fetched once");
   lib.Update(song,true);await Until(()=>lib.Line(song)=="hello");lib.Update(instrumental,true);await Until(()=>lib.Line(instrumental)=="纯音乐");Check(attempts==1,"negative cache survives song changes");
  }
  var delayed=new TaskCompletionSource<string>();CancellationToken captured=new CancellationToken();int pending=0;
  using(var lib=new MusicLibrary(root,(id,ct)=>{if(id=="53"){captured=ct;pending++;return delayed.Task;}return Task.FromResult(Lyrics("new"));},()=>now)){
   var old=Song("53");var next=Song("54");lib.Update(old,true);await Until(()=>pending==1);lib.Update(next,true);
   Check(captured.IsCancellationRequested,"song switch cancels old request");await Until(()=>lib.Line(next)=="new");
   delayed.SetResult(Lyrics("old"));await Task.Delay(30);Check(lib.Line(next)=="new"&&!File.Exists(Path.Combine(dir,"53.json")),"late response cannot replace current lyrics");
  }
  delayed=new TaskCompletionSource<string>();pending=0;
  using(var lib=new MusicLibrary(root,(id,ct)=>{captured=ct;pending++;return delayed.Task;},()=>now)){
   var track=Song("66");lib.Update(track,true);await Until(()=>pending==1);lib.Update(track,false);Check(captured.IsCancellationRequested,"disabling lyrics cancels transport");
   delayed.SetResult(Lyrics("ignored"));await Task.Delay(30);Check(!File.Exists(Path.Combine(dir,"66.json")),"disabled request did not cache a late response");
  }
  var cache=new LyricCache(root);
  Check(cache.Read("52",now.AddDays(8))==null,"negative cache expires");
  Check(cache.Read("51",now.AddDays(31))==null,"positive cache expires");
  cache.Save(LyricCache.Parse("67","{\"code\":200,\"uncollected\":true}",now));
  Check(cache.Read("67",now.AddHours(2)).Kind=="uncollected"&&cache.Read("67",now.AddHours(7))==null,"confirmed uncollected lyrics have a shorter expiration");
  File.WriteAllText(Path.Combine(dir,"68.json"),"not json");attempts=0;
  using(var lib=new MusicLibrary(root,(id,ct)=>{attempts++;return Task.FromResult(Lyrics("repaired"));},()=>now)){
   var track=Song("68");lib.Update(track,true);await Until(()=>{var saved=cache.Read("68",now);return saved!=null&&lib.Line(track)=="repaired";});
   Check(attempts==1,"corrupted local cache is automatically replaced");
  }
  foreach(string body in new[]{"{\"code\":503}","{\"code\":200,\"lrc\":{\"lyric\":\"\"}}"}){
   bool transient=false;try{LyricCache.Parse("77",body,now);}catch(InvalidDataException){transient=true;}Check(transient,"empty or failed responses remain retryable");
  }
  Check(LyricCache.Parse("77",Lyrics("纯音乐，请欣赏"),now).Kind=="instrumental","recognized placeholder is instrumental");
  for(int i=0;i<190;i++)cache.Save(LyricCache.Parse((1000+i).ToString(),Lyrics("line"),now));
  Check(Directory.GetFiles(dir,"*.json").Length<=LyricCache.MaximumEntries,"bounded cached song count");
  for(int i=0;i<20;i++)cache.Save(LyricCache.Parse((2000+i).ToString(),Lyrics(new string('x',490000)),now));
  Check(new DirectoryInfo(dir).GetFiles("*.json").Sum(f=>f.Length)<=LyricCache.MaximumBytes,"bounded cached bytes");
 }
 [STAThread] static int Main(string[] args){
  Store.Root=args[0];Directory.CreateDirectory(Store.Root);var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  int exit=1;app.Dispatcher.BeginInvoke(new Action(async delegate{
   try{await LyricTests(Store.Root);RealPet();Console.WriteLine("PASS music task policy and lyric cache: "+checks+" checks");exit=0;}
   catch(Exception e){Console.Error.WriteLine(e);exit=1;}finally{app.Shutdown();}
  }));app.Run();return exit;
 }
}
