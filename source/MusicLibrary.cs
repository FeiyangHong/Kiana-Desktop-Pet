using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
namespace KianaPet {
 public sealed class LyricLine{public double Time;public string Text;}
 public sealed class MusicLibrary:IDisposable {
  readonly HttpClient http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(7)};
  readonly CancellationTokenSource shutdown=new CancellationTokenSource();
  readonly LyricCache lyricCache;
  readonly Func<string,CancellationToken,Task<string>> fetchLyrics;
  readonly Func<DateTime> utcNow;
  CancellationTokenSource lyricRequest;
  int failures;
  DateTime nextAttempt;
  bool lyricSettled,disposed;
  string id="",coverUrl="",lyricId="",lyricStatus="";int generation;
  public MusicLibrary():this(Store.Root,null,()=>DateTime.UtcNow){}
  public MusicLibrary(string stateRoot,Func<string,CancellationToken,Task<string>> fetch,Func<DateTime> clock){
   lyricCache=new LyricCache(stateRoot);fetchLyrics=fetch??FetchLyrics;utcNow=clock;
  }
  List<LyricLine> lines=new List<LyricLine>();public BitmapSource Cover{get;private set;}
  public static string Identity(MusicState state){return string.IsNullOrEmpty(state.Id)?"meta:"+state.Title+"\n"+state.Artist:"id:"+state.Id;}
  public BitmapSource CoverFor(MusicState state){return state.Connected&&state.NativeCover!=null?state.NativeCover:state.Connected&&id==Identity(state)&&coverUrl==state.Cover?Cover:null;}
  public static List<LyricLine> ParseLrc(string text){var result=new List<LyricLine>();double offset=0;var off=Regex.Match(text??"",@"\[offset:([+-]?\d+)\]",RegexOptions.IgnoreCase);if(off.Success)offset=double.Parse(off.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture)/1000;
   foreach(var row in (text??"").Split('\n')){var stamps=Regex.Matches(row,@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]");if(stamps.Count==0)continue;var last=stamps[stamps.Count-1];string words=row.Substring(last.Index+last.Length).Trim();foreach(Match stamp in stamps){double seconds=int.Parse(stamp.Groups[1].Value)*60+int.Parse(stamp.Groups[2].Value);string fraction=stamp.Groups[3].Value;if(fraction.Length>0)seconds+=int.Parse(fraction)/Math.Pow(10,fraction.Length);result.Add(new LyricLine{Time=seconds-offset,Text=words});}}
   return result.OrderBy(l=>l.Time).ToList();
  }
  public void Update(MusicState state,bool lyrics){
   if(disposed)return;
   if(!state.Connected){id="";ResetLyrics("");Cover=null;generation++;return;}
   if(id!=Identity(state)||coverUrl!=state.Cover){
    id=Identity(state);coverUrl=state.Cover;Cover=null;generation++;
    if(state.NativeCover==null)LoadCover(state.Cover,generation);
   }
   string song=lyrics&&state.HasPosition&&MusicReactions.SongId(state.Id)?state.Id:"";
   if(lyricId!=song)ResetLyrics(song);
   if(song.Length==0||lyricSettled||lyricRequest!=null||utcNow()<nextAttempt)return;
   lyricRequest=CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
   LoadLyrics(song,lyricRequest);
  }

  void ResetLyrics(string song){
   if(lyricId==song && lyricRequest==null)return;
   var previous=lyricRequest;lyricRequest=null;
   if(previous!=null)previous.Cancel();
   lyricId=song;lyricSettled=false;failures=0;nextAttempt=DateTime.MinValue;
   lines=new List<LyricLine>();lyricStatus=song.Length==0?"":"正在载入歌词…";
  }

  async Task<string> FetchLyrics(string song,CancellationToken cancellation){
   using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation)){
    timeout.CancelAfter(TimeSpan.FromSeconds(7));
    using(var response=await http.GetAsync("https://music.163.com/api/song/lyric?id="+song+"&lv=-1&kv=-1&tv=-1",HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false)){
     response.EnsureSuccessStatusCode();
     if(response.Content.Headers.ContentLength>LyricCache.MaximumItemBytes)throw new InvalidDataException("歌词响应过大。");
     using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
     using(var data=new MemoryStream()){
      byte[] buffer=new byte[8192];int count;
      while((count=await stream.ReadAsync(buffer,0,buffer.Length,timeout.Token).ConfigureAwait(false))>0){
       if(data.Length+count>LyricCache.MaximumItemBytes)throw new InvalidDataException("歌词响应过大。");
       data.Write(buffer,0,count);
      }
      return Encoding.UTF8.GetString(data.ToArray());
     }
    }
   }
  }

  async void LoadLyrics(string song,CancellationTokenSource request){
   try{
    var cached=await Task.Run(()=>lyricCache.Read(song,utcNow()),request.Token);
    request.Token.ThrowIfCancellationRequested();
    bool fromDisk=cached!=null;
    if(!fromDisk){
     var payload=await fetchLyrics(song,request.Token);
     request.Token.ThrowIfCancellationRequested();
     cached=await Task.Run(()=>LyricCache.Parse(song,payload,utcNow()),request.Token);
    }
    if(disposed||request!=lyricRequest)return;
    lines=cached.Lines;
    lyricStatus=cached.Status;lyricSettled=true;
    if(!fromDisk)await Task.Run(()=>lyricCache.Save(cached));
   }catch(Exception){
    if(!disposed&&request==lyricRequest&&!request.IsCancellationRequested){
     int[] delays={5,15,30,60,120};
     int seconds=delays[Math.Min(failures,delays.Length-1)];failures=Math.Min(failures+1,delays.Length-1);
     nextAttempt=utcNow().AddSeconds(seconds);
     lyricStatus="歌词暂不可用，"+seconds+" 秒后重试";
    }
   }finally{if(request==lyricRequest)lyricRequest=null;request.Dispose();}
  }
  async void LoadCover(string url,int version){try{Uri uri;if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||!(uri.Scheme=="https"||uri.Scheme=="http")||!uri.Host.EndsWith(".music.126.net",StringComparison.OrdinalIgnoreCase))return;var secure=new UriBuilder(uri){Scheme="https",Port=-1,Query="param=128y128"};byte[] data;using(var response=await http.GetAsync(secure.Uri,HttpCompletionOption.ResponseHeadersRead,shutdown.Token)){response.EnsureSuccessStatusCode();if(response.Content.Headers.ContentLength>1024*1024)return;using(var source=await response.Content.ReadAsStreamAsync())using(var dest=new MemoryStream()){byte[] buffer=new byte[8192];int read;while((read=await source.ReadAsync(buffer,0,buffer.Length,shutdown.Token))>0){dest.Write(buffer,0,read);if(dest.Length>1024*1024)return;}data=dest.ToArray();}}
    if(version!=generation||shutdown.IsCancellationRequested)return;var image=new BitmapImage();using(var stream=new MemoryStream(data)){image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=128;image.StreamSource=stream;image.EndInit();image.Freeze();}Cover=image;
   }catch{}}
  public static LyricCue CueAt(List<LyricLine> source,MusicState state,string status){double position=state.Position+(state.Playing?Math.Min(1.2,Math.Max(0,(DateTime.UtcNow-state.At).TotalSeconds)):0);var line=source.LastOrDefault(l=>l.Time<=position);if(line==null)return new LyricCue{Text=status,SampleAt=state.At};var next=source.FirstOrDefault(l=>l.Time>line.Time);return new LyricCue{Text=line.Text,Key=Identity(state)+":"+line.Time.ToString("R",System.Globalization.CultureInfo.InvariantCulture),Start=line.Time,End=next==null?state.Duration:next.Time,Position=position,SampleAt=state.At};}
  public LyricCue Cue(MusicState state){return !state.HasPosition?new LyricCue{Text="当前连接未提供进度，无法同步歌词"}:!MusicReactions.SongId(state.Id)?new LyricCue{Text="当前歌曲 ID 尚未确认"}:lyricId!=state.Id?new LyricCue():CueAt(lines,state,lyricStatus);}
  public string Line(MusicState state){return Cue(state).Text;}
  public void Dispose(){if(disposed)return;disposed=true;ResetLyrics("");shutdown.Cancel();generation++;http.Dispose();shutdown.Dispose();}
 }
}
