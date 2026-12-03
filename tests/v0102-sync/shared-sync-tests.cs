using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KianaPet;

class SharedSyncTests {
 const string Q="haibara-ai-front-q",Other="kiana-winter-wish-round";
 const string SizeKey="SkinSizes/"+Q,WaveKey="SkinAnimationSpeeds/"+Q+"/waving";
 static readonly Dictionary<string,bool> noChoices=new Dictionary<string,bool>();
 static int count;
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);count++;}
 static void Reject(Action action,string message){try{action();}catch{count++;return;}throw new Exception(message);}
 static HashSet<string> Keys(params string[] keys){return new HashSet<string>(keys);}
 static SharedDifferenceKind Kind(SharedPreferenceMerge p,string key){return p.Rows.Single(r=>r.Key==key).Kind;}
 static SharedPreferenceMerge Plan(string file,Config c,SharedPreferenceRead r){
  return new SharedPreferenceMerge(c,r.Info,SharedPreferenceBases.Read(file));
 }
 static void Device(string folder){Store.Root=folder;Directory.CreateDirectory(folder);}
 [STAThread] static int Main(string[] args){try{Run(args);return 0;}catch(Exception ex){for(var e=ex;e!=null;e=e.InnerException){Console.Error.WriteLine(e.GetType().Name+": "+e.Message+" after "+count+" checks");}return 1;}}
 static void Run(string[] args){
  string a=Path.Combine(args[0],"device-A"),b=Path.Combine(args[0],"device-B"),file=Path.Combine(args[0],"shared.json");
  Device(a);
  var origin=new Config{Size=112,Theme="light"};
  origin.SkinSizes[Q]=127;
  origin.SkinAnimationSpeeds[Q]=new Dictionary<string,double>{{"waving",1.3},{"music-quiet:sway",.4}};
  var first=SharedPreferences.Publish(file,origin,null);
  SharedPreferenceBases.RememberPublished(file,origin);
  Device(b);
  var mine=PreferenceTransfer.Copy(origin);mine.X=432;mine.HasPosition=true;mine.GPTConnectionMode="hooks";
  var firstJoin=Plan(file,mine,first);
  Check(firstJoin.Rows.Count==0,"Unrelated machine settings must not count as shared changes.");
  SharedPreferenceBases.Save(file,firstJoin.AfterReview(mine,Keys()));

  Device(a);
  var theirs=PreferenceTransfer.Copy(origin);theirs.SkinSizes[Q]=141;
  theirs.SkinAnimationSpeeds[Q]["waving"]=.8;theirs.SkinAnimationSpeeds[Q].Remove("music-quiet:sway");
  theirs.Theme="dark";var second=SharedPreferences.Publish(file,theirs,first.Hash);
  SharedPreferenceBases.RememberPublished(file,theirs);

  Device(b);
  mine.SkinSizes[Other]=110;mine.SkinAnimationSpeeds[Q]["music-quiet:nod"]=.5;
  mine.AnimationSpeeds["stretch"]=.7;
  var plan=Plan(file,mine,second);
  Check(Kind(plan,SizeKey)==SharedDifferenceKind.Remote&&Kind(plan,"SkinSizes/"+Other)==SharedDifferenceKind.Local,"Distinct size keys");
  Check(Kind(plan,WaveKey)==SharedDifferenceKind.Remote&&Kind(plan,"SkinAnimationSpeeds/"+Q+"/music-quiet:nod")==SharedDifferenceKind.Local,"Distinct motion keys on same skin");
  var merged=plan.ForPublish(mine,noChoices);
  Check(merged.SkinSizes[Q]==141&&merged.SkinSizes[Other]==110,"Both devices' size edits retained");
  Check(merged.SkinAnimationSpeeds[Q]["waving"]==.8&&merged.SkinAnimationSpeeds[Q]["music-quiet:nod"]==.5&&!merged.SkinAnimationSpeeds[Q].ContainsKey("music-quiet:sway"),"Independent addition, modification and reset");
  Check(merged.Theme=="dark"&&merged.AnimationSpeeds["stretch"]==.7,"Triangular scalar and common motion merge");
  Check(merged.GPTConnectionMode=="hooks"&&merged.X==432,"Keep local-only settings");
  var combined=SharedPreferences.Publish(file,merged,second.Hash);
  SharedPreferenceBases.RememberPublished(file,mine);
  Check(Kind(Plan(file,mine,combined),SizeKey)==SharedDifferenceKind.Remote,"Remote winner remains pending on publishing device");
  Reject(()=>SharedPreferences.Publish(file,origin,second.Hash),"Hash compare prevents stale writes");
  var lateEdit=PreferenceTransfer.Copy(mine);lateEdit.SkinSizes[Q]=159;
  Reject(()=>plan.ForPublish(lateEdit,noChoices),"Publishing a stale local preview fails");
  Reject(()=>plan.ApplyRemote(lateEdit,Keys(SizeKey)),"Applying a stale item fails");

  var pull=Plan(file,mine,combined);
  var partially=pull.ApplyRemote(mine,Keys(SizeKey));SharedPreferenceBases.Save(file,pull.AfterReview(partially,Keys()));
  var round=Plan(file,partially,combined);
  Check(round.Rows.All(r=>r.Key!=SizeKey)&&Kind(round,WaveKey)==SharedDifferenceKind.Remote,"Ignored rows remain pending on next review");
  Check(round.ForPublish(partially,noChoices).SkinAnimationSpeeds[Q]["waving"]==.8,"Ignored remote edits survive a subsequent publish");
  partially.SkinAnimationSpeeds[Q]["waving"]=2;
  var conflict=Plan(file,partially,combined);
  Check(Kind(conflict,WaveKey)==SharedDifferenceKind.Conflict,"Same nested key modified on both devices");
  Reject(()=>conflict.ForPublish(partially,noChoices),"Explicit conflict decision required");
  Check(conflict.ForPublish(partially,new Dictionary<string,bool>{{WaveKey,false}}).SkinAnimationSpeeds[Q]["waving"]==2,"Local winner");
  Check(conflict.ForPublish(partially,new Dictionary<string,bool>{{WaveKey,true}}).SkinAnimationSpeeds[Q]["waving"]==.8,"Remote winner");
  SharedPreferenceBases.Save(file,conflict.AfterReview(partially,Keys(WaveKey)));
  Check(Kind(Plan(file,partially,combined),WaveKey)==SharedDifferenceKind.Local,"Explicit local decision on pull resolves future publish");

  partially.SkinAnimationSpeeds[Q].Remove("waving");theirs.SkinAnimationSpeeds[Q]["waving"]=.6;
  var next=SharedPreferences.Publish(file,theirs,combined.Hash);
  var removeVsEdit=Plan(file,partially,next);
  Check(Kind(removeVsEdit,WaveKey)==SharedDifferenceKind.Conflict,"Delete versus edit is a conflict");
  Check(removeVsEdit.ApplyRemote(partially,Keys(WaveKey)).SkinAnimationSpeeds[Q]["waving"]==.6,"Restore deleted key when remote wins");

  var old=PreferenceReview.Parse("{\"Schema\":1,\"Size\":112,\"Skin\":\""+Q+"\"}");
  var legacy=new SharedPreferenceMerge(partially,old,SharedPreferenceBases.Read(file));
  Check(legacy.Rows.All(r=>!r.Key.StartsWith("SkinSizes/")&&!r.Key.StartsWith("SkinAnimationSpeeds/")),"Missing legacy fields are untouched");
  Check(legacy.ApplyRemote(partially,Keys()).SkinSizes[Other]==110,"Unknown-to-legacy items kept");
  string unrelated=Path.Combine(args[0],"new-shared.json");
  Check(SharedPreferenceBases.Read(unrelated)==null,"Different shared path has independent baseline");

  var incoming=PreferenceTransfer.Copy(partially);incoming.SkinSizes[Q]=220;
  var noBase=new SharedPreferenceMerge(partially,PreferenceReview.Parse(PreferenceTransfer.Export(incoming,false)),null);
  Check(Kind(noBase,SizeKey)==SharedDifferenceKind.Conflict,"First pairing with two explicit overrides must ask");
  using(var locked=new FileStream(file+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
   Reject(()=>SharedPreferences.Publish(file,origin,next.Hash),"Concurrent publishers cannot bypass lock");
  Console.WriteLine("PASS shared sync: "+count+" checks");
 }
}
