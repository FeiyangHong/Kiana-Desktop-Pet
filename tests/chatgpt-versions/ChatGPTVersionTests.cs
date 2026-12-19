using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using KianaPet;

class ChatGPTVersionTests {
 sealed class OfflineProxy:IWebProxy {
  public ICredentials Credentials{get;set;}
  public bool IsBypassed(Uri url){return false;}
  public Uri GetProxy(Uri url){throw new WebException("offline test");}
 }
 const string Family="OpenAI.Codex_2p2nqsd0c76g0";
 static string Name(string version,string arch="x64"){return "OpenAI.Codex_"+version+"_"+arch+"__2p2nqsd0c76g0";}
 static object Offer(params string[] names){
  return new{Sku=new{Properties=new{Packages=names.Select(n=>new{PackageFullName=n,PackageFamilyName=Family}).ToArray()}}};
 }
 static string Catalog(params object[] offers){
  return new JavaScriptSerializer().Serialize(new{Product=new{ProductId="9PLM9XGG6VKS",Properties=new{PackageFamilyName=Family},DisplaySkuAvailabilities=offers}});
 }
 static void Check(bool value,string label){
  if(!value)throw new Exception(label);
  Console.WriteLine("PASS "+label);
 }
 static void TestCatalog(){
  var local=ChatGPTVersions.FromRegistrations(new[]{Name("26.9.1.1"),Name("26.10.1.1"),Name("99.0.0.0").Replace("__","_res_")},"CN");
  Check(local.Current.ToString()=="26.10.1.1","numeric registration order and resource filtering");
  string data=Catalog(Offer(Name("26.9.1.1"),Name("27.0.0.0","arm64")),Offer(Name("26.10.1.2"),Name("30.0.0.0")+"x",Name("70000.0.1.2"),Name("26.10.1.1")));
  Version latest=local.ParseCatalog(data);
  Check(latest.ToString()=="26.10.1.2" && local.Compare(latest).Contains("发现新版本"),"highest valid x64 package across offers");
  Check(local.Compare(local.Current).Contains("已是最新"),"same version");
  Check(local.Compare(new Version(26,9,1,1)).Contains("高于"),"ahead of catalog");
  Check(ChatGPTVersions.FromRegistrations(new string[0],"CN").Compare(latest).Contains("未检测到"),"no registration");
  Check(ChatGPTVersions.FromRegistrations(new[]{Name("26.0.0.0","arm64")},"CN").ParseCatalog(data).Major==27,"ARM64");
  foreach(string bad in new[]{data.Replace("9PLM9XGG6VKS","wrong"),data.Replace(Family,"wrong"),"{}",Catalog(Offer(Name("27.0.0.0","arm64"))),Catalog(Offer(Name("26.0.1"),Name("27.0.0.0").Replace("Codex","Other")))}){
   bool rejected=false;
   try{local.ParseCatalog(bad);}catch(InvalidDataException){rejected=true;}
   Check(rejected,"reject incompatible catalog");
  }
 }
 static async Task WaitForCheck(Button button){
  for(int i=0;i<300 && !button.IsEnabled;i++)await Task.Delay(60);
  Check(button.IsEnabled,"button available");
 }
 [STAThread] static int Main(string[] args){
  TestCatalog();
  Store.Root=args[0];
  Store.Save(new Config{LinkChatGPT=false,MusicEnabled=false,LaunchChatGPTOnStart=false,LaunchMusicOnStart=false});
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  var pet=new PetWindow(true);
  var window=new SettingsWindow(pet){Left=-16000,Top=-16000,WindowStartupLocation=WindowStartupLocation.Manual,ShowInTaskbar=false,ShowActivated=false};
  int result=1;
  window.Loaded+=async delegate{
   try{
    window.NavigateCategory("ChatGPT 联动","");
    await Task.Delay(150);
    var buttons=SettingsWindow.Descendants<Button>(window).Where(b=>b.IsVisible).ToArray();
    var check=buttons.Single(b=>Equals(b.Content,"检查更新"));
    Check(buttons.Any(b=>Equals(b.Content,"检查并修复联动")) && buttons.Any(b=>Equals(b.Content,"打开 ChatGPT")),"original actions visible");
    var labels=SettingsWindow.Descendants<TextBlock>(window).Where(t=>t.IsVisible).ToArray();
    var current=labels.Single(t=>t.Text.StartsWith("当前版本"));
    var latest=labels.Single(t=>t.Text.StartsWith("最新版本"));
    var status=labels.Single(t=>t.Text.StartsWith("更新状态"));
    await WaitForCheck(check);
    var local=ChatGPTVersions.ReadLocal();
    Check(current.Text.Contains(local.Current==null?"未检测到":local.Current.ToString()) && latest.Text.Contains("尚未检查"),"local-only initial view");
    var proxy=WebRequest.DefaultWebProxy;
    try{
     WebRequest.DefaultWebProxy=new OfflineProxy();
     check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     await WaitForCheck(check);
     Check(latest.Text.Contains("未知") && !status.Text.Contains("已是最新") && status.Text.Contains("重试"),"offline query is retryable, never reports up to date");
    }finally{WebRequest.DefaultWebProxy=proxy;}
    if(args[1]=="live"){
     check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     Check(!check.IsEnabled,"check in progress");
     await WaitForCheck(check);
     Console.WriteLine(current.Text+" / "+latest.Text+" / "+status.Text);
     Version found;
     Check(Version.TryParse(latest.Text.Substring(4).Trim(),out found) && status.Text.Contains(local.Compare(found)),"live version and status");
     window.NavigateCategory("音乐","");
     await Task.Delay(80);
     window.NavigateCategory("ChatGPT 联动","检查更新");
     await Task.Delay(100);
     await WaitForCheck(check);
     Check(check.IsVisible && latest.Text.Contains(found.ToString()),"search and cached result");
     window.NavigateCategory("ChatGPT 联动","");
    }
    Check(!pet.Settings.LinkChatGPT && !pet.Settings.MusicEnabled,"connection preferences unchanged");
    window.Capture(Path.Combine(Store.Root,"versions.png"));
    window.Width=window.MinWidth;
    window.Capture(Path.Combine(Store.Root,"narrow.png"));
    Check(check.ActualWidth>0 && current.ActualHeight>0 && latest.ActualHeight>0 && status.ActualHeight>0,"minimum window size layout");
    result=0;
   }catch(Exception e){Console.Error.WriteLine(e);}
   finally{window.Close();app.Shutdown();}
  };
  app.Run(window);
  return result;
 }
}
