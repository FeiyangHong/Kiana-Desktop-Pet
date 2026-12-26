using System;
namespace KianaPet {
 public sealed class LinkHealthSnapshot {
  public bool Chat,Voice,Notifications,Degraded;public string ChatText,VoiceText,NotificationText,Summary;
 }
 public static class LinkHealth {
  public const string Full="完整联动",Backup="备用联动",Partial="部分联动",Hooks="Hooks 联动";
  // A usable notification fallback is still connected for task tracking.
  // It must never be counted as a full Mini connection.
  public static string Level(BridgeState s){
   if(!s.Connected || s.Stale || !s.AppOpen)return "";
   if(s.ConnectionSource=="hooks")return Hooks;
   if(s.MiniStatus!="ready")return Backup;
   if(!s.CanChat || !s.CanVoice)return Partial;
   return s.NotificationSource=="mini"?Full:Backup;
  }
  public static void Describe(BridgeState s,bool background){
   string level=Level(s);
   if(level=="" || s.ConnectionSource=="hooks")return;
   string detail=s.MiniStatus!="ready"?"仅主窗口":s.NotificationSource=="main"?"Mini 已就绪，主窗口补充通知":background?"Mini 后台":"Mini";
   s.Label=level+" · "+detail+" · "+Bridge.Name(s.State);
   if(s.MiniStatus!="ready"){
    s.Hint="主窗口可同步已加载的任务，Mini 尚未就绪。"+(background?"桌宠会自动重试。如持续未恢复，请在 ChatGPT 中显示一次 Mini。":"请手动显示 Mini，或开启 Mini 后台模式。");
   }else if(!s.CanChat || !s.CanVoice){
    s.Hint="Mini 状态已同步，"+(!s.CanChat&&!s.CanVoice?"聊天和语音":!s.CanChat?"聊天":"语音")+"入口暂不可用。桌宠会继续检测。";
   }else if(s.NotificationSource=="main"){
    s.Hint="Mini 的聊天和语音入口可用。当前任务未出现在 Mini 通知中，暂由主窗口补充。";
   }
  }
  public static LinkHealthSnapshot Read(BridgeState s,bool enabled,DateTime now){
   bool fresh=enabled&&s.AppOpen&&s.Connected&&!s.Stale&&now-s.At<TimeSpan.FromSeconds(10);
   bool notifications=fresh&&(s.MainReady||s.MiniStatus=="ready"||s.ConnectionSource=="hooks");
   string unavailable=!enabled?"联动已关闭":!s.AppOpen?"应用未启动":s.Stale?"重连中":!fresh?"状态待确认":"入口暂不可用";
   var h=new LinkHealthSnapshot{Chat=fresh&&s.CanChat,Voice=fresh&&s.CanVoice,Notifications=notifications};
   h.ChatText=h.Chat?"入口可用":unavailable;h.VoiceText=h.Voice?"入口可用（实际通话仍需麦克风权限）":unavailable;
   h.NotificationText=notifications?(s.NotificationSource=="main"?"备用来源可用 · 主窗口已加载任务":"原生来源可用"):(s.Stale?"仅保留上次状态，尚未同步":unavailable);
   h.Degraded=enabled&&s.AppOpen&&s.Code!="connecting"&&(!fresh||Level(s)!=Full);
   if(s.ConnectionSource=="hooks"){h.ChatText=h.VoiceText="Hooks 不提供此入口";h.NotificationText=notifications?"本地 Hooks 状态可用（只表示回合结束）":unavailable;h.Degraded=enabled&&s.AppOpen&&!fresh&&s.Code!="hooks-waiting";}
   h.Summary="聊天："+h.ChatText+"\n语音："+h.VoiceText+"\n通知："+h.NotificationText+"\n最近有效同步："+Time(s.LastSuccessAt)+"\n聊天入口最后确认："+Time(s.LastChatAt)+"\n语音入口最后确认："+Time(s.LastVoiceAt)+"\n通知最后同步："+Time(s.LastNotificationsAt);
   return h;
  }
  public static string Time(DateTime? at){return at.HasValue?at.Value.ToLocalTime().ToString("MM-dd HH:mm:ss"):"尚无有效记录";}
 }
 public sealed class LinkIncidentTracker {
  DateTime? badSince,goodSince;bool notified;
  public bool Update(BridgeState state,bool enabled,DateTime now,bool canNotify){
   if(!enabled||!state.AppOpen){badSince=goodSince=null;notified=false;return false;}
   bool bad=LinkHealth.Read(state,enabled,now).Degraded;
   if(!bad){if(!goodSince.HasValue)goodSince=now;if(now-goodSince.Value>=TimeSpan.FromSeconds(20)){badSince=null;notified=false;}return false;}
   goodSince=null;if(!badSince.HasValue)badSince=now;
   if(notified||now-badSince.Value<TimeSpan.FromSeconds(30))return false;
   notified=true;return canNotify;
  }
 }
 public sealed partial class Bridge {
  DateTime? lastChatAt,lastVoiceAt,lastNotificationsAt;
  void TrackCapabilities(BridgeState next){if(next.Connected&&!next.Stale){if(next.CanChat)lastChatAt=next.At;if(next.CanVoice)lastVoiceAt=next.At;if(next.MainReady||next.MiniStatus=="ready"||next.ConnectionSource=="hooks")lastNotificationsAt=next.At;}
   next.LastChatAt=lastChatAt;next.LastVoiceAt=lastVoiceAt;next.LastNotificationsAt=lastNotificationsAt;
  }
 }
 public sealed partial class PetWindow {
  readonly LinkIncidentTracker linkIncidents=new LinkIncidentTracker();
  void CheckLinkHealth(){bool allow=!Settings.NoticeQuiet&&!quietActive&&!manualHidden&&!fullscreenHidden&&!sessionLocked&&!menuLayerYielding&&Settings.Bubbles;
   if(linkIncidents.Update(Link.Current,Settings.LinkChatGPT,DateTime.UtcNow,allow))Say(Link.Current.NotificationSource=="main"&&Link.Current.Connected?"通知正在使用备用来源，可在设置中查看联动详情。":"联动持续异常，可在设置中检查并修复。",6);
  }
 }
}
