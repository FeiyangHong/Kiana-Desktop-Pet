using System;
using System.Linq;

namespace KianaPet {
 public static class MusicTaskPolicy {
  public static readonly string[] Modes={"tasks","important","badge"};
  public static readonly string[] Names={"所有任务优先（原有方式）","仅需要处理时切换","始终只更新铃铛"};

  public static string InterruptingState(string mode,string aggregate,BridgeNotice[] notices){
   if(mode=="badge")return "idle";
   if(mode!="important")return aggregate;
   if(aggregate=="waiting"||aggregate=="failed")return aggregate;
   if(notices!=null){
    if(notices.Any(n=>n!=null&&n.State=="waiting"))return "waiting";
    if(notices.Any(n=>n!=null&&n.State=="failed"))return "failed";
   }
   return "idle";
  }
 }

 public sealed partial class PetWindow {
  bool musicTaskContext;
  bool MusicBadgeOnly(string status){
   return musicTaskContext && Settings.MusicEnabled && Settings.MusicTaskMode!="tasks" &&
    MusicTaskPolicy.InterruptingState(Settings.MusicTaskMode,status,null)=="idle";
  }
 }
}
