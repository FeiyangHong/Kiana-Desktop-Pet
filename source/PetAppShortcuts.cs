using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace KianaPet {
 public sealed partial class PetWindow {
  void AddAppShortcuts(ContextMenu menu){
   var group=Submenu(menu,"快捷启动");
   var gpt=Link.Current;
   var music=Music.Current;
   var now=DateTime.UtcNow;
   string level=Settings.LinkChatGPT && now-gpt.At<TimeSpan.FromSeconds(10)?LinkHealth.Level(gpt):"";
   bool listening=Settings.MusicEnabled && music.Connected && now-music.At<TimeSpan.FromSeconds(10);
   string chatState=UpdatingGPT?(WaitingForGPT?"等待退出":"更新中"):
    level!=""?level:CompanionLauncher.Running("ChatGPT")?"运行中":"未启动";
   string musicState=listening?(music.Playing?"播放中":"已连接"):
    CompanionLauncher.Running("cloudmusic")?"运行中":"未启动";
   var chatIcon=new Image{Source=NoticeSourceIcons.Resolve("ChatGPT",true,PetPalette.Dark),Width=16,Height=16};
   var note=new TextBlock{Text="♫",FontFamily=new FontFamily("Segoe UI Symbol"),FontSize=12,
    TextAlignment=TextAlignment.Center,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};
   var musicIcon=new Border{Width=16,Height=16,CornerRadius=new CornerRadius(8),Background=PetPalette.Brush(PetPalette.Hex("#E33742")),Child=note};
   group.Items.Add(AppShortcut(menu,"打开 ChatGPT",chatIcon,chatState,(level==LinkHealth.Full || level==LinkHealth.Hooks) && !UpdatingGPT,chat:true));
   group.Items.Add(AppShortcut(menu,"打开网易云音乐",musicIcon,musicState,listening,chat:false));
  }

  MenuItem AppShortcut(ContextMenu menu,string label,UIElement icon,string status,bool active,bool chat){
   var hint=new TextBlock{Text=status,FontSize=11,Margin=new Thickness(6,0,0,0),
    Foreground=PetPalette.Brush(active?PetPalette.Hex(PetPalette.Dark?"#90DAB8":"#247455"):PetPalette.Muted)};
   var item=new MenuItem{Header=label,Icon=icon,Tag=hint,IsEnabled=!chat || !UpdatingGPT};
   AutomationProperties.SetName(item,label+"，"+status);
   item.Click+=delegate{
    // Release menu capture before handing keyboard focus to the client.
    menu.IsOpen=false;
    Dispatcher.BeginInvoke(new Action(()=>OpenCompanion(chat)));
   };
   return item;
  }

  void OpenCompanion(bool chat){
   if(preview || quitting || (chat && UpdatingGPT))return;
   try{
    string name=chat?"ChatGPT":"cloudmusic";
    if(!CompanionLauncher.Running(name)){
     if(chat)LaunchChatGPT();else LaunchMusic();
     return;
    }
    if(!Native.ShowCompanion(name)){
     // Apps minimized to the tray may have destroyed their main window.
     if(chat)CompanionLauncher.ActivateChatGPT();
     else CompanionLauncher.StartMusicQuietly(true);
    }
    if(chat && Settings.LinkChatGPT)ReconnectChatGPT();
    if(!chat && Settings.MusicEnabled)PollMusic(null,EventArgs.Empty);
   }catch(Exception error){
    MessageBox.Show(error.Message,chat?"打开 ChatGPT":"打开网易云音乐");
   }
  }
 }

 public static partial class Native {
  [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr window,int command);

  // MainWindowHandle can point at the always-on-top Mini overlay. Prefer an
  // unowned main frame, and never show hidden helper or notification windows.
  internal static IntPtr CompanionWindow(string processName){
   var ids=new HashSet<uint>();
   foreach(var process in Process.GetProcessesByName(processName)){
    using(process)ids.Add((uint)process.Id);
   }
   IntPtr best=IntPtr.Zero;
   long score=0;
   EnumWindows(delegate(IntPtr window,IntPtr unused){
    uint pid;
    GetWindowThreadProcessId(window,out pid);
    if(!ids.Contains(pid) || GetWindow(window,4)!=IntPtr.Zero)return true;
    long style=GetStyle(window,-16).ToInt64(),ex=GetStyle(window,-20).ToInt64();
    if((style&0x40000000L)!=0 || (ex&0x08000080L)!=0)return true;
    if(processName=="ChatGPT" && (WindowClass(window)!="Chrome_WidgetWin_1" || (ex&8)!=0))return true;
    if(!IsWindowVisible(window))return true;
    Rect rect;
    if(!GetWindowRect(window,out rect))return true;
    long area=(long)rect.Width*rect.Height;
    if(IsIconic(window))area=1;
    else if(rect.Width<260 || rect.Height<160)return true;
    if(area>score){score=area;best=window;}
    return true;
   },IntPtr.Zero);
   return best;
  }

  internal static bool ShowCompanion(string processName){
   var window=CompanionWindow(processName);
   if(window==IntPtr.Zero)return false;
   if(IsIconic(window))ShowWindowAsync(window,9);
   FocusPetForMenu(window);
   return true;
  }
 }
}
