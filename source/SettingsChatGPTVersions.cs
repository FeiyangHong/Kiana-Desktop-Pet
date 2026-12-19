using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KianaPet {
 public sealed partial class SettingsWindow {
  readonly TextBlock installedGPT=new TextBlock(),latestGPT=new TextBlock(),updateGPT=new TextBlock();
  Button checkGPT,installGPT,cancelGPT;
  Version offeredFrom;
  CancellationTokenSource versionRequest;
  bool versionsClosed;

  // A short-lived result is shared across settings windows, only on the UI thread.
  static Version lastStoreVersion;
  static string lastCatalog;
  static DateTime checkedAt;

  void BuildChatGPTVersions(Panel page){
   var body=new StackPanel();
   var header=new DockPanel();
   checkGPT=Button("检查更新",()=>RefreshChatGPTVersions(true),false);
   checkGPT.Margin=new Thickness(8,0,0,0);
   checkGPT.ToolTip="仅查询 Microsoft Store 版本，不会下载、安装或重启应用。";
   System.Windows.Automation.AutomationProperties.SetName(checkGPT,"检查更新（ChatGPT）");
   var actions=new WrapPanel();
   installGPT=Button("立即更新",StartGPTUpdate,true);
   installGPT.ToolTip="等待你从 ChatGPT 托盘退出后更新，再按原连接方式打开。等待期间可取消。";
   cancelGPT=Button("取消等待",pet.CancelGPTUpdate,false);
   installGPT.Visibility=cancelGPT.Visibility=Visibility.Collapsed;
   installGPT.Margin=cancelGPT.Margin=new Thickness(8,0,0,0);
   actions.Children.Add(checkGPT);
   actions.Children.Add(installGPT);
   actions.Children.Add(cancelGPT);
   DockPanel.SetDock(actions,Dock.Right);
   header.Children.Add(actions);
   header.Children.Add(new TextBlock{Text="ChatGPT 版本",FontSize=15,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
   body.Children.Add(header);
   var versions=new WrapPanel();
   installedGPT.Text="当前版本　读取中…";
   latestGPT.Text="最新版本　尚未检查";
   foreach(var label in new[]{installedGPT,latestGPT}){
    label.Margin=new Thickness(0,6,24,2);
    label.MinWidth=196;
    versions.Children.Add(label);
   }
   body.Children.Add(versions);
   updateGPT.Text="更新状态　尚未检查";
   updateGPT.Foreground=muted;
   updateGPT.Margin=new Thickness(0,7,0,2);
   updateGPT.TextWrapping=TextWrapping.Wrap;
   body.Children.Add(updateGPT);
   var card=new Border{Child=body,Padding=new Thickness(14,10,14,12),Margin=new Thickness(0,0,0,6),
    CornerRadius=new CornerRadius(PetVisuals.SurfaceRadius),BorderThickness=new Thickness(1),
    BorderBrush=new SolidColorBrush(Color.FromArgb(90,145,122,178))};
   page.Children.Add(card);
   card.IsVisibleChanged+=delegate{if(card.IsVisible)RefreshChatGPTVersions(false);};
   pet.UpdateChanged+=ShowGPTUpdate;
   Closed+=delegate{versionsClosed=true;pet.UpdateChanged-=ShowGPTUpdate;if(versionRequest!=null)versionRequest.Cancel();};
  }

  void StartGPTUpdate(){
   if(pet.UpdatingGPT || versionRequest!=null || offeredFrom==null || lastStoreVersion==null)return;
   if(DateTime.UtcNow-checkedAt>=TimeSpan.FromMinutes(30)){
    RefreshChatGPTVersions(true);return;
   }
   pet.QueueGPTUpdate(offeredFrom,lastStoreVersion);
  }

  void ShowGPTUpdate(){
   if(versionsClosed || string.IsNullOrEmpty(pet.UpdateMessage))return;
   offeredFrom=pet.UpdateInstalled;
   installedGPT.Text="当前版本　"+(offeredFrom==null?"未知":offeredFrom.ToString());
   latestGPT.Text="最新版本　"+pet.UpdateTarget;
   updateGPT.Text="更新状态　"+pet.UpdateMessage;
   checkGPT.IsEnabled=!pet.UpdatingGPT;
   cancelGPT.Visibility=pet.WaitingForGPT?Visibility.Visible:Visibility.Collapsed;
   installGPT.Visibility=!pet.UpdatingGPT && offeredFrom!=null && offeredFrom<pet.UpdateTarget &&
    DateTime.UtcNow-checkedAt<TimeSpan.FromMinutes(30)?Visibility.Visible:Visibility.Collapsed;
  }

  async void RefreshChatGPTVersions(bool online){
   if(versionsClosed || versionRequest!=null)return;
   if(pet.UpdatingGPT){ShowGPTUpdate();return;}
   if(online)pet.ClearUpdateResult();
   offeredFrom=null;
   installGPT.Visibility=cancelGPT.Visibility=Visibility.Collapsed;
   versionRequest=new CancellationTokenSource();
   var token=versionRequest.Token;
   ChatGPTVersions local=null;
   latestGPT.ToolTip=null;
   checkGPT.IsEnabled=false;
   installedGPT.Text="当前版本　读取中…";
   latestGPT.Text="最新版本　"+(online?"查询中…":"尚未检查");
   updateGPT.Text="更新状态　"+(online?"正在查询 Microsoft Store…":"正在读取本机版本…");
   try{
    local=await Task.Run(()=>ChatGPTVersions.ReadLocal(),token);
    if(versionsClosed)return;
    installedGPT.Text="当前版本　"+(local.Current==null?"未检测到商店版":local.Current.ToString());
    string catalog=local.Market+"/"+local.Architecture;
    if(online){
     lastStoreVersion=null;
     var result=await Task.Run(()=>local.CheckAsync(token),token);
     if(versionsClosed)return;
     lastStoreVersion=result;
     lastCatalog=catalog;
     checkedAt=DateTime.UtcNow;
    }
    if(lastStoreVersion!=null && lastCatalog==catalog && DateTime.UtcNow-checkedAt<TimeSpan.FromMinutes(30)){
     if(!online && !string.IsNullOrEmpty(pet.UpdateMessage) && pet.UpdateInstalled==local.Current && pet.UpdateTarget==lastStoreVersion){
      ShowGPTUpdate();return;
     }
     latestGPT.Text="最新版本　"+lastStoreVersion;
     updateGPT.Text="更新状态　"+local.Compare(lastStoreVersion)+"  ·  "+checkedAt.ToLocalTime().ToString("HH:mm")+" 检查";
     latestGPT.ToolTip="Microsoft Store · "+local.Market+" · "+local.Architecture+"\n实际推送时间以商店为准。";
     if(local.Current!=null && local.Current<lastStoreVersion){
      offeredFrom=local.Current;
      installGPT.Visibility=Visibility.Visible;
      updateGPT.Text+="\n点击后请从 ChatGPT 托盘退出。更新后将按原方式打开。";
     }
    }else{
     updateGPT.Text="更新状态　尚未检查 · 仅查询 Microsoft Store，不会安装或重启应用";
    }
   }catch(OperationCanceledException){
    if(!versionsClosed)VersionError("查询超时，请重试");
   }catch(HttpRequestException){
    VersionError("无法连接 Microsoft Store，请检查网络后重试");
   }catch(Exception){
    if(versionsClosed)return;
    if(local==null){
     installedGPT.Text="当前版本　读取失败";
     VersionError("无法读取本机版本，请重试");
    }else VersionError("无法确认商店版本，请稍后重试");
   }finally{
    versionRequest.Dispose();
    versionRequest=null;
    if(!versionsClosed)checkGPT.IsEnabled=true;
   }
  }

  void VersionError(string reason){
   if(versionsClosed)return;
   latestGPT.Text="最新版本　未知";
   latestGPT.ToolTip=null;
   updateGPT.Text="更新状态　"+reason;
  }
 }
}
