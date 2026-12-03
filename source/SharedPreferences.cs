using System;using System.IO;using System.Text;using System.Linq;using System.Security.Cryptography;using System.Windows;using System.Windows.Controls;using System.Collections.Generic;
namespace KianaPet {
 public sealed class SharedPreferenceSnapshot {public int Schema=1;public string Product="KianaSharedPreferences",Device,Revision,ParentRevision,Package;public DateTime CreatedAt;}
 public sealed class SharedPreferenceRead {public string Hash;public SharedPreferenceSnapshot Snapshot;public PreferenceImportInfo Info;}
 public static class SharedPreferences {
  public static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");}
  public static SharedPreferenceRead Read(string path){var fi=new FileInfo(path);if(!fi.Exists)return null;if(fi.Length>262144)throw new Exception("共享快照超过 256 KB。");byte[] data=File.ReadAllBytes(path);if(data.Length>262144)throw new Exception("共享快照超过 256 KB。");var snapshot=Store.Json.Deserialize<SharedPreferenceSnapshot>(Encoding.UTF8.GetString(data).TrimStart('\uFEFF'));if(snapshot==null||snapshot.Schema!=1||snapshot.Product!="KianaSharedPreferences"||string.IsNullOrWhiteSpace(snapshot.Revision)||snapshot.Package==null)throw new Exception("不是支持的桌宠共享快照。");var info=PreferenceReview.Parse(snapshot.Package);info.PresentKeys=info.PresentKeys.Where(k=>!PreferenceReview.Local(k)).ToArray();return new SharedPreferenceRead{Hash=Hash(data),Snapshot=snapshot,Info=info};}
  public static SharedPreferenceRead Publish(string path,Config c,string expectedHash){path=Path.GetFullPath(path);if(!Directory.Exists(Path.GetDirectoryName(path)))throw new Exception("请先建立共享文件所在目录。");using(var gate=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
   var prior=Read(path);if((prior==null?null:prior.Hash)!=expectedHash)throw new Exception("共享快照已变化，请重新检查差异后再发布，未覆盖其他设备的修改。");
   var snapshot=new SharedPreferenceSnapshot{Device=Environment.MachineName,Revision=Guid.NewGuid().ToString("N"),ParentRevision=prior==null?null:prior.Snapshot.Revision,CreatedAt=DateTime.UtcNow,Package=PreferenceTransfer.Export(c,false)};
   byte[] data=new UTF8Encoding(false).GetBytes(Store.Json.Serialize(snapshot));if(data.Length>262144)throw new Exception("共享快照过大。");string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(data,0,data.Length);output.Flush(true);}if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);}finally{if(File.Exists(tmp))File.Delete(tmp);}return Read(path);
  }}
 }
}
