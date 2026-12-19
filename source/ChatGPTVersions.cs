using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace KianaPet {
 public sealed class ChatGPTVersions {
  const string ProductId="9PLM9XGG6VKS", Family="OpenAI.Codex_2p2nqsd0c76g0";
  const int MaxResponse=1024*1024;
  static readonly Regex PackageName=new Regex(@"\AOpenAI\.Codex_([0-9]{1,5}(?:\.[0-9]{1,5}){3})_(x64|arm64)__2p2nqsd0c76g0\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  public readonly Version Current;
  public readonly string Architecture;
  public readonly string Market;

  ChatGPTVersions(Version current,string architecture,string market){
   Current=current;Architecture=architecture;Market=market;
  }

  // Query only the current user's registrations. Staged updates in WindowsApps are not installed versions.
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
  static extern int GetPackagesByPackageFamily(string family,ref uint count,[Out] IntPtr[] names,ref uint length,IntPtr buffer);

  static string[] RegisteredNames(){
   const int InsufficientBuffer=122;
   for(int attempt=0;attempt<2;attempt++){
    uint count=0,length=0;
    int error=GetPackagesByPackageFamily(Family,ref count,null,ref length,IntPtr.Zero);
    if(error==0 && count==0)return new string[0];
    if(error!=InsufficientBuffer)throw new Win32Exception(error);
    var pointers=new IntPtr[count];
    IntPtr buffer=Marshal.AllocHGlobal(checked((int)length*2));
    try{
     error=GetPackagesByPackageFamily(Family,ref count,pointers,ref length,buffer);
     if(error==InsufficientBuffer)continue; // Package changed between calls.
     if(error!=0)throw new Win32Exception(error);
     var names=new string[count];
     for(int i=0;i<count;i++)names[i]=Marshal.PtrToStringUni(pointers[i]);
     return names;
    }finally{Marshal.FreeHGlobal(buffer);}
   }
   throw new Win32Exception(InsufficientBuffer);
  }

  public static ChatGPTVersions ReadLocal(){
   return FromRegistrations(RegisteredNames(),RegionInfo.CurrentRegion.TwoLetterISORegionName);
  }

  public static ChatGPTVersions FromRegistrations(IEnumerable<string> names,string market){
   Version current=null;
   string architecture="x64";
   foreach(string name in names){
    var match=PackageName.Match(name??"");
    if(!match.Success)continue;
    var version=ParseVersion(match.Groups[1].Value);
    if(version!=null && (current==null || version>current)){
     current=version;
     architecture=match.Groups[2].Value.ToLowerInvariant();
    }
   }
   return new ChatGPTVersions(current,architecture,market);
  }

  static Version ParseVersion(string value){
   Version v;
   return Version.TryParse(value,out v) && v.Major<=65535 && v.Minor<=65535 && v.Build<=65535 && v.Revision<=65535 ? v : null;
  }

  static object Field(object value,string name){
   var fields=value as Dictionary<string,object>;
   object result;
   return fields!=null && fields.TryGetValue(name,out result) ? result : null;
  }

  public Version ParseCatalog(string json){
   object root=new JavaScriptSerializer{MaxJsonLength=MaxResponse,RecursionLimit=48}.DeserializeObject(json);
   object product=Field(root,"Product");
   if(Field(product,"ProductId") as string!=ProductId || Field(Field(product,"Properties"),"PackageFamilyName") as string!=Family)
    throw new InvalidDataException("商店产品不匹配");
   Version latest=null;
   foreach(object offer in Field(product,"DisplaySkuAvailabilities") as object[] ?? new object[0]){
    object properties=Field(Field(offer,"Sku"),"Properties");
    foreach(object package in Field(properties,"Packages") as object[] ?? new object[0]){
     if(Field(package,"PackageFamilyName") as string!=Family)continue;
     var match=PackageName.Match(Field(package,"PackageFullName") as string ?? "");
     if(!match.Success || !Architecture.Equals(match.Groups[2].Value,StringComparison.OrdinalIgnoreCase))continue;
     var version=ParseVersion(match.Groups[1].Value);
     if(version!=null && (latest==null || version>latest))latest=version;
    }
   }
   if(latest==null)throw new InvalidDataException("未找到对应架构的商店版本");
   return latest;
  }

  public async Task<Version> CheckAsync(CancellationToken cancel){
   string url="https://displaycatalog.mp.microsoft.com/v7.0/products/"+ProductId+"?market="+Uri.EscapeDataString(Market)+"&languages=en-US";
   // The legacy compiler defaults to TLS 1.0. Keep this choice local to the Store request.
   using(var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,SslProtocols=SslProtocols.Tls12})){
    client.Timeout=TimeSpan.FromSeconds(10);
    client.MaxResponseContentBufferSize=MaxResponse;
    using(var response=await client.GetAsync(url,cancel).ConfigureAwait(false)){
     response.EnsureSuccessStatusCode();
     return ParseCatalog(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }
   }
  }

  public string Compare(Version latest){
   if(latest==null)return "无法确认商店版本";
   if(Current==null)return "未检测到 ChatGPT 商店版";
   if(Current<latest)return "发现新版本，可前往 Microsoft Store 更新";
   if(Current>latest)return "本机版本高于商店目录版本";
   return "已是最新版本";
  }
 }
}
