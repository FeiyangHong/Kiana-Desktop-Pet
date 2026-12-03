using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace KianaPet {
 public sealed class CachedLyric {
  public string Song,Kind,Lrc;
  public DateTime SavedAt;
  [ScriptIgnore] public List<LyricLine> Lines=new List<LyricLine>();
  [ScriptIgnore] public string Status {get{return Kind=="instrumental"?"纯音乐":Kind=="uncollected"?"这首歌暂无收录歌词":"♪";}}
 }

 public sealed class LyricCache {
  public const int MaximumEntries=180,MaximumBytes=8*1024*1024,MaximumItemBytes=512000;
  readonly string folder;
  readonly object gate=new object();
  public LyricCache(string stateRoot){folder=Path.Combine(stateRoot,"lyric-cache");}

  public static CachedLyric Parse(string song,string payload,DateTime utc){
   if(payload==null||payload.Length>MaximumItemBytes)throw new InvalidDataException("歌词响应长度无效。");
   var result=new JavaScriptSerializer{MaxJsonLength=MaximumItemBytes}.DeserializeObject(payload);
   if(MusicBridge.Str(result,"code")!="200")throw new InvalidDataException("歌词服务暂未返回成功状态。");
   string lrc=MusicBridge.Str(MusicBridge.Get(result,"lrc"),"lyric");
   var lines=MusicLibrary.ParseLrc(lrc);
   var words=lines.Where(l=>!string.IsNullOrWhiteSpace(l.Text)).ToArray();
   string kind;
   if(object.Equals(MusicBridge.Get(result,"nolyric"),true)||
      (words.Length==1&&(words[0].Text=="纯音乐，请欣赏"||words[0].Text=="纯音乐，请您欣赏")))kind="instrumental";
   else if(words.Length>0)kind="lyrics";
   else if(object.Equals(MusicBridge.Get(result,"uncollected"),true))kind="uncollected";
   else throw new InvalidDataException("尚未收到可用的同步歌词。");
   var entry=new CachedLyric{Song=song,Kind=kind,Lrc=kind=="lyrics"?lrc:"",SavedAt=utc};
   if(kind=="lyrics")entry.Lines=lines;
   return entry;
  }

  public CachedLyric Read(string song,DateTime utc){
   if(!MusicReactions.SongId(song))return null;
   lock(gate){
    try{
     var file=new FileInfo(Path.Combine(folder,song+".json"));
     if(!file.Exists||file.Length>MaximumItemBytes)return null;
     var entry=new JavaScriptSerializer{MaxJsonLength=MaximumItemBytes}.Deserialize<CachedLyric>(File.ReadAllText(file.FullName,Encoding.UTF8));
     if(entry==null||entry.Song!=song||entry.SavedAt>utc||entry.Lrc==null)return null;
     double days=(utc-entry.SavedAt).TotalDays;
     if(entry.Kind=="lyrics"){
      if(days>30)return null;
      entry.Lines=MusicLibrary.ParseLrc(entry.Lrc);
      return entry.Lines.Any(l=>!string.IsNullOrWhiteSpace(l.Text))?entry:null;
     }
     if(entry.Kind=="instrumental"&&days<=7||entry.Kind=="uncollected"&&days<=.25)return entry;
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
    return null;
   }
  }

  public void Save(CachedLyric entry){
   if(!MusicReactions.SongId(entry.Song))return;
   lock(gate){
    string temp=null;
    try{
     byte[] data=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(entry));
     if(data.Length>MaximumItemBytes)return;
     Directory.CreateDirectory(folder);
     string path=Path.Combine(folder,entry.Song+".json");
     temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
     File.WriteAllBytes(temp,data);
     if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
     temp=null;
     long bytes=0;int count=0;
     foreach(var f in new DirectoryInfo(folder).EnumerateFiles("*.json").OrderByDescending(f=>f.LastWriteTimeUtc)){
      bytes+=f.Length;count++;
      if(bytes>MaximumBytes||count>MaximumEntries)f.Delete();
     }
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}
    finally{if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
   }
  }
 }
}
