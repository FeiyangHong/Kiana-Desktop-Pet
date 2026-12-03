using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace KianaPet {
 public sealed class SharedPreferenceReviewWindow:Window {
  readonly PetWindow pet;
  readonly string path;
  readonly SharedPreferenceRead incoming;
  readonly SharedPreferenceMerge plan;
  readonly bool publishing;
  readonly Dictionary<string,CheckBox> choices=new Dictionary<string,CheckBox>();
  readonly Dictionary<string,ComboBox> conflicts=new Dictionary<string,ComboBox>();
  readonly TextBlock summary;
  readonly Button apply;
  public SharedPreferenceRead Published {get;private set;}

  public SharedPreferenceReviewWindow(PetWindow owner,string file,SharedPreferenceRead read)
   :this(owner,file,read,false){}

  public SharedPreferenceReviewWindow(PetWindow owner,string file,SharedPreferenceRead read,bool publish){
   pet=owner;path=file;incoming=read;publishing=publish;
   plan=new SharedPreferenceMerge(pet.PersistentPreferences(),read.Info,SharedPreferenceBases.Read(path));
   Title=publish?"共享偏好 · 发布前合并":"共享偏好 · 选择要应用的修改";
   Width=760;Height=650;MinWidth=540;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterOwner;
   PetVisuals.Apply(this,true);Background=PetPalette.Brush(PetPalette.Background);Foreground=PetPalette.Brush(PetPalette.Ink);
   var dock=new DockPanel{Margin=new Thickness(22)};
   var top=new StackPanel();
   top.Children.Add(CompanionControls.Text("来自 "+read.Snapshot.Device+" · "+read.Snapshot.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),18));
   top.Children.Add(CompanionControls.Text(publish?
    "不同项目的修改将一并发布。请为有分歧的项目选择本机值或共享值。发布后可重新检查差异，将共享值应用到本机。":
    "预选共享端单独修改的项目。只在本机修改的项目默认保留，双方改动同一项目时可暂缓或选定一方。",12));
   summary=CompanionControls.Text("");top.Children.Add(summary);
   if(!publish){
    var bulk=new WrapPanel();
    foreach(bool value in new[]{true,false}){
     bool select=value;bulk.Children.Add(CompanionControls.Button(select?"勾选共享端修改":"取消勾选",delegate{
      foreach(var r in plan.Rows){
       CheckBox box;if(choices.TryGetValue(r.Key,out box))box.IsChecked=select&&r.Kind!=SharedDifferenceKind.Local;
      }
      Refresh();
     }));
    }
    top.Children.Add(bulk);
   }
   DockPanel.SetDock(top,Dock.Top);dock.Children.Add(top);
   var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
   buttons.Children.Add(CompanionControls.Button("取消",delegate{DialogResult=false;}));
   apply=CompanionControls.Button(publish?"合并并发布":plan.Rows.Count==0?"记录同步基线":"确认并应用",Apply);
   buttons.Children.Add(apply);DockPanel.SetDock(buttons,Dock.Bottom);dock.Children.Add(buttons);
   var rows=new StackPanel();
   foreach(var row in plan.Rows.OrderByDescending(r=>r.Kind==SharedDifferenceKind.Conflict)){
    bool needsChoice=NeedsResolution(row);
    if(publish&&!needsChoice)continue;
    var body=new StackPanel();
    if(needsChoice){
     body.Children.Add(CompanionControls.Text(row.Label+" · "+(row.Kind==SharedDifferenceKind.FirstReview?"首次对照":"双方有不同修改")));
     var chooser=new ComboBox{ItemsSource=new[]{publish?"请选择":"暂不处理","采用共享值","保留本机值"},SelectedIndex=0,Margin=new Thickness(0,4,0,8)};
     conflicts[row.Key]=chooser;chooser.SelectionChanged+=delegate{Refresh();};body.Children.Add(chooser);
    }else{
     string source=row.Kind==SharedDifferenceKind.Local?"仅本机修改":row.Kind==SharedDifferenceKind.Remote?"共享端修改":"首次对照";
     var box=new CheckBox{Content=row.Label+" · "+source,IsChecked=row.Kind!=SharedDifferenceKind.Local,Foreground=Foreground,Margin=new Thickness(0,4,0,8)};
     choices[row.Key]=box;box.Checked+=delegate{Refresh();};box.Unchecked+=delegate{Refresh();};body.Children.Add(box);
    }
    body.Children.Add(CompanionControls.Text("本机　"+row.LocalText+"\n共享　"+row.RemoteText,12));
    rows.Children.Add(new Border{Child=body,Padding=new Thickness(12),Margin=new Thickness(0,0,8,10),BorderThickness=new Thickness(1),BorderBrush=PetPalette.Brush(PetPalette.Line),CornerRadius=new CornerRadius(12)});
   }
   dock.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   Content=dock;Refresh();
  }
  bool NeedsResolution(SharedPreferenceRow row){
   return row.Kind==SharedDifferenceKind.Conflict||(publishing&&row.Kind==SharedDifferenceKind.FirstReview);
  }
  void Refresh(){
   int count=choices.Values.Count(b=>b.IsChecked==true)+conflicts.Values.Count(b=>b.SelectedIndex==1);
   int undecided=conflicts.Values.Count(b=>b.SelectedIndex<1);
   summary.Text=publishing?"可自动合并 "+(plan.Rows.Count-conflicts.Count)+" 项 · 待选择 "+undecided+" 项":
    "采用共享值 "+count+" 项 · 暂缓分歧 "+undecided+" 项";
   if(apply!=null)apply.IsEnabled=!publishing||undecided==0;
  }
  async void Apply(){
   try{
    IsEnabled=false;
    var latest=await Task.Run(()=>SharedPreferences.Read(path));
    if(!IsLoaded)return;
    if(latest==null||latest.Hash!=incoming.Hash)throw new Exception("共享快照已变化，请重新检查。");
    var current=pet.PersistentPreferences();
    if(publishing){
     var resolution=conflicts.ToDictionary(c=>c.Key,c=>c.Value.SelectedIndex==1);
     // A scheduled or externally applied local change must not be overwritten
     // with a plan built at the time the review window opened.
     var merged=plan.ForPublish(current,resolution);
     Published=await Task.Run(()=>SharedPreferences.Publish(path,merged,incoming.Hash));
     SharedPreferenceBases.RememberPublished(path,current);
    }else{
     var take=new HashSet<string>(choices.Where(c=>c.Value.IsChecked==true).Select(c=>c.Key));
     take.UnionWith(conflicts.Where(c=>c.Value.SelectedIndex==1).Select(c=>c.Key));
     var mine=new HashSet<string>(conflicts.Where(c=>c.Value.SelectedIndex==2).Select(c=>c.Key));
     var proposed=plan.ApplyRemote(current,take);
     if(take.Count!=0){
      pet.PauseAutoScenes();
      string warning=pet.ReplacePreferences(proposed,false);
      if(warning.Length>0)MessageBox.Show(this,warning,"偏好已应用");
     }
     SharedPreferenceBases.Save(path,plan.AfterReview(pet.PersistentPreferences(),mine));
    }
    DialogResult=true;
   }catch(Exception e){if(IsLoaded)MessageBox.Show(this,e.Message,publishing?"发布未完成":"同步未完成");}
   finally{if(IsLoaded)IsEnabled=true;}
  }
 }
}
