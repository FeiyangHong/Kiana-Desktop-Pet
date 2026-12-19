using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace KianaPet {
 public sealed partial class PetWindow {
  // The pet owns the request. Closing settings must not cancel a voluntary exit wait.
  CancellationTokenSource chatGPTExitWait;
  internal bool UpdatingGPT {get;private set;}
  internal bool WaitingForGPT {get{return chatGPTExitWait!=null;}}
  internal string UpdateMessage {get;private set;}
  internal Version UpdateTarget {get;private set;}
  internal Version UpdateInstalled {get;private set;}
  internal event Action UpdateChanged;

  void UpdateProgress(string message){
   UpdateMessage=message;
   if(!quitting && UpdateChanged!=null)UpdateChanged();
  }

  internal void CancelGPTUpdate(){
   if(chatGPTExitWait!=null)chatGPTExitWait.Cancel();
  }

  internal void ClearUpdateResult(){
   if(!UpdatingGPT)UpdateMessage=null;
  }

  internal async void QueueGPTUpdate(Version installed,Version target){
   if(UpdatingGPT || quitting || installed==null || target==null || target<=installed)return;
   UpdatingGPT=true;
   UpdateInstalled=installed;
   UpdateTarget=target;
   string outcome="未能确认更新结果，请重新检查";
   try{
    string worker=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"scripts","smooth","update-chatgpt.ps1");
    string smooth=CompanionPaths.SmoothRoot();
    if(!File.Exists(worker) || !File.Exists(Path.Combine(Path.GetDirectoryName(worker),"activate-app.ps1"))){
     outcome="缺少更新组件，请重新安装桌宠";return;
    }
    string mode=Settings.GPTConnectionMode;
    if(mode=="auto" && Link.Current.Connected && !Link.Current.Stale && Link.Current.ConnectionSource=="cdp")mode="cdp";
    if(mode=="cdp" && !File.Exists(Path.Combine(smooth,"app","scripts","start-smooth.ps1"))){
     outcome="缺少平滑启动器，请先修复联动";return;
    }
    chatGPTExitWait=new CancellationTokenSource();
    DateTime deadline=DateTime.UtcNow.AddMinutes(30);
    UpdateProgress("请保存工作，从 ChatGPT 托盘选择退出。可关闭设置，等待至 "+deadline.ToLocalTime().ToString("HH:mm"));
    int idle=0;
    while(idle<3){
     await Task.Delay(1000,chatGPTExitWait.Token);
     if(quitting)return;
     if(DateTime.UtcNow>=deadline){outcome="等待退出已超时，未更新";return;}
     idle=CompanionLauncher.Running("ChatGPT")?0:idle+1;
    }
    chatGPTExitWait.Token.ThrowIfCancellationRequested();
    chatGPTExitWait.Dispose();
    chatGPTExitWait=null;
    if(preview || quitting)return;
    UpdateProgress("正在核对商店版本并等待后台任务退出…");
    var progress=new Progress<string>(message=>{if(UpdatingGPT && !quitting)UpdateProgress(message);});
    int code=await Task.Run(()=>RunGPTWorker(worker,smooth,installed,target,mode,progress));
    if(quitting)return;
    UpdateInstalled=await Task.Run(()=>ChatGPTVersions.ReadLocal().Current);
    if(quitting)return;
    if(code==12){outcome="检测到 ChatGPT 或同包任务仍在运行，已停止操作";return;}
    if(code==15){outcome="商店仍在处理更新，请稍后检查版本与联动";return;}
    if(code==18){outcome="另一个启动或更新操作正在运行，请稍后重试";return;}
    if(code!=0 && code!=14 && code!=16 && code!=17){
     outcome="无法核验安装或启动组件，已停止。请检查 Microsoft Store 和桌宠安装";return;
    }
    var since=DateTime.UtcNow;
    UpdateProgress("正在确认 ChatGPT 版本和桌宠联动…");
    bool ready=false;
    for(int i=0;i<45 && !quitting;i++){
     if(i%5==0 && !busyPoll)ReconnectChatGPT();
     await Task.Delay(1000);
     var state=Link.Current;
     if(CompanionLauncher.Running("ChatGPT") && (!Settings.LinkChatGPT ||
         (state.At>=since && state.Connected && !state.Stale))){ready=true;break;}
    }
    if(quitting)return;
    UpdateInstalled=await Task.Run(()=>ChatGPTVersions.ReadLocal().Current);
    bool applied=UpdateInstalled!=null && UpdateInstalled>=target;
    string version=applied?"已更新":code==16?"未获取到新版，请稍后检查商店":"更新未完成，请检查 Microsoft Store";
    string connection=!ready?"联动尚未确认，请检查连接状态":Settings.LinkChatGPT?"联动已恢复":"已启动，联动保持关闭";
    outcome=version+" · "+connection;
   }catch(OperationCanceledException){
    outcome="已取消等待，未执行更新";
   }catch(Exception e){
    Store.Log("ChatGPT update: "+e.Message);
   }finally{
    if(chatGPTExitWait!=null){chatGPTExitWait.Dispose();chatGPTExitWait=null;}
    UpdatingGPT=false;
    UpdateProgress(outcome);
    if(!quitting && !preview)Say(outcome,6);
   }
  }

  static int RunGPTWorker(string worker,string smooth,Version installed,Version target,string mode,IProgress<string> progress){
   if(mode!="cdp" && mode!="hooks" && mode!="auto")throw new ArgumentException("Unknown connection mode");
   var start=new ProcessStartInfo{
    FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe"),
    Arguments="-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \""+worker+"\" -Installed "+installed+
     " -Target "+target+" -Mode "+mode+" -SmoothRoot \""+smooth+"\"",
    WorkingDirectory=Path.GetDirectoryName(worker),UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
   };
   using(var process=new Process{StartInfo=start}){
    process.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){
     switch(e.Data){
      case "Kiana:store":progress.Report("正在通过 Microsoft Store 获取并更新 ChatGPT…");break;
      case "Kiana:register":progress.Report("正在注册已下载的新版，必要时会请求管理员确认…");break;
      case "Kiana:restore":progress.Report("正在按原连接方式打开 ChatGPT…");break;
     }
    };
    process.Start();
    process.BeginOutputReadLine();
    while(!process.WaitForExit(1000)){} // The launched app can outlive the worker's output pipe.
    Store.Log("ChatGPT update worker: "+process.ExitCode);
    return process.ExitCode;
   }
  }
 }
}
