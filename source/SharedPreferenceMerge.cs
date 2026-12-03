using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace KianaPet {
 public enum SharedDifferenceKind { Local, Remote, Conflict, FirstReview }

 public sealed class SharedPreferenceRow {
  public string Key, Label, LocalText, RemoteText;
  public SharedDifferenceKind Kind;
 }

 // Values are JSON scalar/field fragments. Missing map entries represent inheritance,
 // so reverting an explicit override travels through exactly the same merge as adding one.
 public sealed class SharedPreferenceMerge {
  static readonly FieldInfo[] fields = typeof(Config).GetFields().Where(f =>
   f.Name != "Schema" && !PreferenceReview.Local(f.Name)).ToArray();
  readonly HashSet<string> included;
  readonly Dictionary<string,string> local, remote, ancestor;
  readonly Config starting;
  public readonly List<SharedPreferenceRow> Rows = new List<SharedPreferenceRow>();

  internal static Dictionary<string,string> Flatten(Config config) {
   config=PreferenceTransfer.Copy(config);
   config.Validate();
   var values = new Dictionary<string,string>(StringComparer.Ordinal);
   foreach (var f in fields) {
    if (f.Name == "SkinSizes") {
     foreach (var pair in config.SkinSizes) values.Add("SkinSizes/"+pair.Key,Store.Json.Serialize(pair.Value));
    } else if (f.Name == "AnimationSpeeds") {
     foreach (var pair in config.AnimationSpeeds) values.Add("AnimationSpeeds/"+pair.Key,Store.Json.Serialize(pair.Value));
    } else if (f.Name == "SkinAnimationSpeeds") {
     foreach (var skin in config.SkinAnimationSpeeds)
      foreach (var pair in skin.Value)
       values.Add("SkinAnimationSpeeds/"+skin.Key+"/"+pair.Key,Store.Json.Serialize(pair.Value));
    } else values.Add(f.Name,Store.Json.Serialize(f.GetValue(config)));
   }
   return values;
  }

  static string Value(Dictionary<string,string> map,string key) {
   string value;
   return map.TryGetValue(key,out value)?value:null;
  }
  static void Put(Dictionary<string,string> map,string key,string value) {
   if (value == null) map.Remove(key); else map[key]=value;
  }
  static string ActionLabel(string key) {
   var parts=key.Split(':');
   var choice=AnimationGallery.Catalog.FirstOrDefault(a=>a.Id==parts[0]);
   string name=choice==null?parts[0]:choice.Name;
   return parts.Length==2?name+" · "+MusicSeatedFrames.StyleLabel(parts[1]):name;
  }
  static string Label(string[] key) {
   if(key.Length==1)return PreferenceReview.Label(key[0]);
   if(key[0]=="SkinSizes")return PetCatalog.Name(key[1])+" · 显示大小";
   if(key[0]=="SkinAnimationSpeeds")return PetCatalog.Name(key[1])+" · "+ActionLabel(key[2])+" · 速度";
   return "共用 · "+ActionLabel(key[1])+" · 速度";
  }
  static string Display(string[] key,string value,Config config) {
   if(key.Length==1)return PreferenceReview.Value(key[0],typeof(Config).GetField(key[0]).GetValue(config));
   if(value==null)return key[0]=="AnimationSpeeds"?"使用默认速度":"继承共用设置";
   return value+(key[0]=="SkinSizes"?" 逻辑像素":"×");
  }

  public SharedPreferenceMerge(Config current,PreferenceImportInfo incoming,Dictionary<string,string> basis) {
   starting=PreferenceTransfer.Copy(current);
   local=Flatten(starting); remote=Flatten(incoming.Preferences);
   ancestor=basis==null?new Dictionary<string,string>():new Dictionary<string,string>(basis);
   included=new HashSet<string>(incoming.PresentKeys);
   foreach(var key in local.Keys.Union(remote.Keys).Union(ancestor.Keys).OrderBy(k=>k,StringComparer.Ordinal)) {
    var parts=key.Split('/');
    if(!included.Contains(parts[0]))continue; // A field absent in an older package is not a deletion.
    string mine=Value(local,key),theirs=Value(remote,key),before=Value(ancestor,key);
    if(mine==theirs)continue;
    var kind=mine==before?SharedDifferenceKind.Remote:
             theirs==before?SharedDifferenceKind.Local:
             parts.Length==1&&!ancestor.ContainsKey(key)?SharedDifferenceKind.FirstReview:SharedDifferenceKind.Conflict;
    Rows.Add(new SharedPreferenceRow{Key=key,Label=Label(parts),Kind=kind,
     LocalText=Display(parts,mine,current),RemoteText=Display(parts,theirs,incoming.Preferences)});
   }
  }

  static void Assign(Config config,string key,string value) {
   var parts=key.Split('/');
   if(parts.Length==1) {
    var f=typeof(Config).GetField(key);
    f.SetValue(config,Store.Json.Deserialize(value,f.FieldType));return;
   }
   if(parts[0]=="SkinSizes"){
    if(value==null)config.SkinSizes.Remove(parts[1]);else config.SkinSizes[parts[1]]=Store.Json.Deserialize<int>(value);
    return;
   }
   Dictionary<string,double> speeds;
   if(parts[0]=="AnimationSpeeds")speeds=config.AnimationSpeeds;
   else if(!config.SkinAnimationSpeeds.TryGetValue(parts[1],out speeds)){
    if(value==null)return;
    speeds=new Dictionary<string,double>();config.SkinAnimationSpeeds[parts[1]]=speeds;
   }
   string action=parts[parts.Length-1];
   if(value==null)speeds.Remove(action);else speeds[action]=Store.Json.Deserialize<double>(value);
   if(parts.Length==3&&speeds.Count==0)config.SkinAnimationSpeeds.Remove(parts[1]);
  }

  // Recheck the local values actually selected; unrelated edits made while the dialog
  // is open stay in 'current' and are not silently reverted.
  public Config ApplyRemote(Config current,ISet<string> selected) {
   var result=PreferenceTransfer.Copy(current);
   var now=Flatten(current);
   foreach(var row in Rows.Where(r=>selected.Contains(r.Key))){
    if(Value(now,row.Key)!=Value(local,row.Key))throw new InvalidOperationException("本机的「"+row.Label+"」在预览期间已变化，请重新检查。");
    Assign(result,row.Key,Value(remote,row.Key));
   }
   result.Validate();return result;
  }

  // Resolve only simultaneous edits. Non-overlapping remote edits always survive a publish.
  public Config ForPublish(Config current,IDictionary<string,bool> useRemote) {
   var now=Flatten(current);
   if(now.Count!=local.Count||now.Any(p=>p.Value!=Value(local,p.Key)))
    throw new InvalidOperationException("本机偏好在预览期间已变化，请重新检查。");
   var selected=new HashSet<string>();
   foreach(var row in Rows){
    if(row.Kind==SharedDifferenceKind.Remote){selected.Add(row.Key);continue;}
    if(row.Kind==SharedDifferenceKind.Local)continue;
    bool choice;
    if(!useRemote.TryGetValue(row.Key,out choice))
     throw new InvalidOperationException("请选择「"+row.Label+"」采用本机还是共享值。");
    if(choice)selected.Add(row.Key);
   }
   return ApplyRemote(starting,selected);
  }

  // Only agreed keys advance. Ignoring an incoming change must not turn an old
  // local value into a change that would overwrite the remote on the next publish.
  public Dictionary<string,string> AfterReview(Config applied,ISet<string> resolvedLocal) {
   var next=new Dictionary<string,string>(ancestor);
   var here=Flatten(applied);
   foreach(var key in here.Keys.Union(remote.Keys).Union(ancestor.Keys)){
    if(!included.Contains(key.Split('/')[0]))continue;
    string theirs=Value(remote,key);
    if(Value(here,key)==theirs||resolvedLocal.Contains(key))Put(next,key,theirs);
   }
   return next;
  }

 }

 public static class SharedPreferenceBases {
  static string Name(string path){
   string normalized=Path.GetFullPath(path).ToUpperInvariant();
   return "shared-base-"+SharedPreferences.Hash(Encoding.UTF8.GetBytes(normalized))+".json";
  }
  public static Dictionary<string,string> Read(string path){
   string file=Path.Combine(Store.Root,Name(path));
   if(!File.Exists(file))return null;
   if(new FileInfo(file).Length>262144)throw new InvalidDataException("本机共享基线过大，请检查运行目录。");
   return Store.Json.Deserialize<Dictionary<string,string>>(File.ReadAllText(file,Encoding.UTF8));
  }
  public static void RememberPublished(string path,Config local){
   Save(path,SharedPreferenceMerge.Flatten(local));
  }
  public static void Save(string path,Dictionary<string,string> values){
   Store.Atomic(Name(path),values);
  }
 }
}
