using System;using System.Linq;using System.Drawing;using System.Collections.Generic;using System.Reflection;
namespace KianaPet {
 public static class MotionSettings {public static bool Reduced;public static bool Enabled{get{return !Reduced&&System.Windows.SystemParameters.ClientAreaAnimation;}}}
 public static class CursorAvoidance {
  public static bool Near(Rectangle pet,Point cursor,double margin){return cursor.X>=pet.Left-margin&&cursor.X<=pet.Right+margin&&cursor.Y>=pet.Top-margin&&cursor.Y<=pet.Bottom+margin;}
  public static bool Crosses(Rectangle pet,Point cursor,double target,double margin){return cursor.Y>=pet.Top-margin&&cursor.Y<=pet.Bottom+margin&&cursor.X>=Math.Min(pet.Left,target)-margin&&cursor.X<=Math.Max(pet.Left,target)+pet.Width+margin;}
 }
 public sealed class PreferenceEdit {public Config Before;public string Label,Category,Key;public DateTime At;public Action Restore;}
 public sealed class RecentEdit {public string Label,Category;public DateTime At;}
 public sealed class EditHistory {
  public readonly List<PreferenceEdit> Items=new List<PreferenceEdit>();public readonly List<RecentEdit> Recent=new List<RecentEdit>();public int Revision;
  static readonly string[] Ignored={"X","Y","HasPosition","MusicX","MusicY","MusicHasPosition","Schema"};
  public static string[] Changed(Config a,Config b){return typeof(Config).GetFields().Where(f=>!Ignored.Contains(f.Name)&&Store.Json.Serialize(f.GetValue(a))!=Store.Json.Serialize(f.GetValue(b))).Select(f=>f.Name).ToArray();}
  public static string Category(string key){return key.StartsWith("SkinShuffle")?"外观与互动":key.StartsWith("Focus")||key=="BreakMinutes"?"专注与休息":key=="ExternalNoticesEnabled"?"通知中心":key.StartsWith("Toolbar")&&key!="ToolbarPinned"&&key!="ToolbarPercent"?"工具栏样式":(key=="AnimationSpeeds"||key=="SkinAnimationSpeeds")?"效果预览":key=="SettingsCategoryOrder"?"常用":key.StartsWith("Launch")?"启动与联动":key.StartsWith("Notice")||key=="NotificationGraceSeconds"||key=="CompletionNoticeSeconds"?"通知中心":key.StartsWith("Music")?"音乐":key.StartsWith("Quiet")?"免打扰":key.StartsWith("Recover")?"快捷键":key=="MutedNoticeSources"||key=="TaskNoticesEnabled"?"通知中心":key=="Skin"||key=="Size"||key=="SkinSizes"||key=="Theme"||key=="ToolbarPercent"||key=="ToolbarPinned"||key=="YieldToMenus"||key=="HoverToolbar"||key=="AmbientActions"?"外观与互动":key=="ReduceMotion"||key=="LargeTouchTargets"||key=="AvoidCursor"?"无障碍":key.StartsWith("Walk")||key=="Gravity"||key=="SleepSchedule"?"活动与作息":"场景与维护";}
  public static string Label(string key){var names=new Dictionary<string,string>{{"SkinShuffleEnabled","按陪伴时间随机换装"},{"SkinShuffleOnStart","启动时随机换装"},{"SkinShuffleJitter","随机间隔浮动"},{"SkinShuffleMinutes","随机换装间隔"},{"SkinShufflePool","参与随机的皮肤"},{"SharedPreferenceFile","共享偏好文件"},{"AutoScenesEnabled","启用自动场景"},{"AutoScenesPaused","暂停自动场景"},{"AutoSceneRules","自动场景规则"},{"ExternalNoticesEnabled","外部脚本任务接收"},{"PerformanceProfile","性能预设"},{"BatterySaving","电池省电策略"},{"FocusMinutes","专注时长"},{"BreakMinutes","休息时长"},{"FocusQuiet","专注时安静陪伴"},{"FocusReminder","专注提醒方式"},{"GPTConnectionMode","ChatGPT 连接方式"},{"MusicConnectionMode","网易云连接方式"},{"ToolbarStyle","工具栏材质"},{"ToolbarColorSource","工具栏颜色来源"},{"ToolbarPreset","工具栏渐变预设"},{"ToolbarTint","工具栏色彩强度"},{"ToolbarOpacity","工具栏底板不透明度"},{"ToolbarDirection","工具栏渐变方向"},{"ToolbarFlow","工具栏渐变流动"},{"ToolbarFlowSeconds","工具栏流动周期"},{"ToolbarAutoContrast","工具栏图标自动深浅"},{"ToolbarGlassFog","工具栏玻璃雾度"},{"ToolbarColor1","工具栏第一色"},{"ToolbarColor2","工具栏第二色"},{"ToolbarColor3","工具栏第三色"},{"ToolbarIconColor","工具栏手动图标色"},{"ToolbarLineColor","工具栏描边色"},{"MusicEntryDelaySeconds","开始听歌前等待"},{"MusicPlaybackGraceSeconds","切歌或短暂停顿保留动作"},{"MusicChorusImmediate","副歌立即响应"},{"MusicContinueAcrossTracks","连续切歌保持听歌状态"},{"MusicSeatedStyle","坐着听歌的动作方案"},{"MusicTaskMode","听歌时的 ChatGPT 提醒"},{"AnimationSpeeds","动作通用速度"},{"SkinAnimationSpeeds","各皮肤的动作速度"},{"MusicLyricScroll","长歌词滚动方式"},{"MusicLyricSpeed","歌词滚动速度"},{"MusicLyricStartHold","歌词句首停留"},{"MusicLyricEndHold","歌词末尾停留"},{"MusicNormalAction","平时播放时的动作"},{"MusicChorusAction","进入副歌时的动作"},{"MusicReactionMode","旧版听歌互动方式"},{"MusicChorusEnabled","自动查询副歌"},{"MusicSongPreferences","歌曲互动偏好与手动副歌"},{"SettingsCategoryOrder","设置分类顺序"},{"NoticeSourceStyle","通知应用标识样式"},{"NoticePreviewFollowMusic","通知横幅跟随音乐配色"},{"MusicDefaultPosition","音乐栏默认停靠位置"},{"NoticePreviewWidth","通知浮窗宽度"},{"NoticePreviewCount","通知速览条数"},{"NoticePreviewHover","悬停通知预览"},{"LaunchChatGPTOnStart","随桌宠启动 ChatGPT"},{"LaunchMusicOnStart","随桌宠启动网易云音乐"},{"NoticeQuiet","静默提醒"},{"NoticeSound","提示音"},{"NoticeSilentSuccess","普通完成静默"},{"CompletionNoticeSeconds","提醒停留时间"},{"NotificationGraceSeconds","断线保留时长"},{"Skin","换装"},{"WalkBoundaries","各显示器活动范围"},{"Size","宠物共用大小"},{"SkinSizes","各皮肤的专属大小"},{"Theme","界面主题"},{"ToolbarPercent","工具栏大小"},{"ToolbarFollowMusic","音乐栏显示时跟随配色"},{"YieldToMenus","菜单优先显示"},{"MusicScalePercent","音乐栏整体大小"},{"MusicWidth","音乐栏宽度"},{"MusicTintStrength","音乐配色程度"},{"MusicCoverTint","音乐封面配色"},{"MusicTintMode","音乐渐变样式"},{"MusicPosition","音乐栏位置"},{"Walking","自由走动"},{"Scenes","场景方案"},{"ReduceMotion","减少动态效果"},{"LargeTouchTargets","大触控区域"},{"AvoidCursor","避让鼠标"},{"MusicHoverOnly","音乐栏常驻"},{"ToolbarPinned","工具栏常驻"}};string label;return names.TryGetValue(key,out label)?label:Category(key)+"设置";}
  static string ChangedSkinSize(Config before,Config after){
   var previous=before.SkinSizes;
   var current=after.SkinSizes;
   if(previous==null||current==null)return null;
   var edits=previous.Keys.Union(current.Keys,StringComparer.Ordinal).Where(skin=>{
    int oldSize,newSize;
    return !previous.TryGetValue(skin,out oldSize)||!current.TryGetValue(skin,out newSize)||oldSize!=newSize;
   }).Take(2).ToArray();
   return edits.Length==1?edits[0]:null;
  }
  public void Record(Config before,Config after,DateTime now){var changed=Changed(before,after);if(changed.Length==0)return;string key=string.Join("|",changed),label=changed.Length==1?Label(changed[0]):"一组偏好设置",category=changed.Length==1?Category(changed[0]):"场景与维护";
   if(key=="SkinSizes"){
    string skin=ChangedSkinSize(before,after);
    if(skin!=null){key+=":"+skin;label=PetCatalog.Name(skin)+"的大小";}
   }
   if(Items.Count>0&&Items[0].Key==key&&Items[0].Restore==null&&now-Items[0].At<TimeSpan.FromSeconds(1.2)){Items[0].At=now;Recent.RemoveAll(x=>x.Label==label&&x.Category==category);}else Items.Insert(0,new PreferenceEdit{Before=PreferenceTransfer.Copy(before),Label=label,Category=category,Key=key,At=now});if(Items.Count>20)Items.RemoveRange(20,Items.Count-20);AddRecent(label,category,now);}
  public void AddAction(string label,string category,Action restore,DateTime now){Items.Insert(0,new PreferenceEdit{Label=label,Category=category,Restore=restore,At=now});if(Items.Count>20)Items.RemoveRange(20,Items.Count-20);AddRecent(label,category,now);}
  void AddRecent(string label,string category,DateTime now){Recent.RemoveAll(r=>r.Label==label&&r.Category==category);Recent.Insert(0,new RecentEdit{Label=label,Category=category,At=now});if(Recent.Count>12)Recent.RemoveRange(12,Recent.Count-12);Revision++;}
  public PreferenceEdit Peek(DateTime now){while(Items.Count>0&&now-Items[0].At>TimeSpan.FromSeconds(90))Items.RemoveAt(0);return Items.FirstOrDefault();}
  public PreferenceEdit Pop(DateTime now){var e=Peek(now);if(e!=null){Items.RemoveAt(0);Revision++;}return e;}
 }
 public static class TransitionSequence {
  // 0/1 = new inbetweens; 2/3 = existing action keyframes; -1 = relaxed original pose.
  public static int Frame(double milliseconds){int[] values={-1,0,1,2,3,2,1,0,-1};int[] times={100,160,170,250,620,240,190,190,180};double t=Math.Max(0,milliseconds);for(int i=0;i<times.Length;i++){if(t<times[i])return values[i];t-=times[i];}return -1;}
 }
}
