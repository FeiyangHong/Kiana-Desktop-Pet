using System;
using System.Drawing;
using KianaPet;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

class WalkBoundaryTests {
 static int count;
 static void Check(bool condition,string label){if(!condition)throw new Exception(label);count++;}
 static void Click(WalkBoundaryWindow window,string label){
  var button=SettingsWindow.Descendants<Button>(window).Single(b=>Convert.ToString(b.Content)==label);
  button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }
 static void CheckEditor(string folder){
  Store.Root=folder;Directory.CreateDirectory(folder);Store.Save(new Config());
  var app=new Application();var pet=new PetWindow(true);var window=new WalkBoundaryWindow(pet,null);
  var list=SettingsWindow.Descendants<ComboBox>(window).First();
  Click(window,"下半屏");Click(window,"保存本屏设置");
  var saved=Store.Load().WalkBoundaries;
  Check(saved.Count==1&&saved.Values.First().Area.Top==5000,"settings editor saves lower half");
  var original=saved.Keys.First();
  if(list.Items.Count>1){
   list.SelectedIndex=(list.SelectedIndex+1)%list.Items.Count;
   SettingsWindow.Descendants<CheckBox>(window).Single().IsChecked=true;
   Click(window,"保存本屏设置");
   saved=Store.Load().WalkBoundaries;
   Check(saved.Count==2&&saved.Any(p=>p.Key!=original&&p.Value.Paused),"second monitor has own draft and geometry");
   Click(window,"清除本屏限制");
   Check(Store.Load().WalkBoundaries.Count==1&&Store.Load().WalkBoundaries.ContainsKey(original),"clearing a screen keeps the other screen");
  }
  window.Close();pet.Close();
 }
 [STAThread]static void Main(string[] args){
  var screen=new Rectangle(-1920,100,1920,1040);
  var lower=new WalkBoundary{Area=new WalkRegion{Top=5000}};
  var pet=new Rectangle(-1200,710,170,220);
  var allowed=lower.Reachable(screen,pet);
  Check(allowed==new Rectangle(-1920,620,1920,520),"negative monitor and lower half");
  Check(lower.Reachable(screen,new Rectangle(-1200,610,170,220)).IsEmpty,"manual position partly outside");
  lower.Excluded.Add(new WalkRegion{Left=6000,Right=7100,Top=5000,Bottom=10000});
  var blocked=lower.Excluded[0].Pixels(screen);
  allowed=lower.Reachable(screen,pet);
  Check(allowed.Right==blocked.Left,"no walking across obstacle from left");
  Check(lower.Reachable(screen,new Rectangle(-300,700,160,180)).Left==blocked.Right,"from right");
  Check(lower.Reachable(screen,new Rectangle(blocked.Left-30,710,90,210)).IsEmpty,"starts inside an exclusion");
  lower.Excluded.Add(new WalkRegion{Left=3000,Right=5000,Top=8500,Bottom=9500});
  Check(lower.Reachable(screen,pet).Bottom==lower.Excluded[1].Pixels(screen).Top,"gravity stops above obstacle");
  lower.Paused=true;Check(lower.Reachable(screen,pet).IsEmpty,"paused screen");
  var larger=new Rectangle(0,0,3840,2080);
  Check(lower.Area.Pixels(larger)==new Rectangle(0,1040,3840,1040),"scaled relative to new resolution");
  var c=new Config();c.WalkBoundaries["display A"]=lower;c.WalkBoundaries["display B"]=new WalkBoundary{Area=new WalkRegion{Left=9100,Right=50}};
  c.Validate();
  Check(c.WalkBoundaries.Count==1,"valid zones retained");
  var local=PreferenceReview.Parse(PreferenceTransfer.Export(c,true));var merged=PreferenceReview.Merge(new Config(),local,true,true);
  Check(merged.WalkBoundaries["display A"].Paused&&merged.WalkBoundaries["display A"].Excluded.Count==2,"full backup restores geometry");
  var common=PreferenceReview.Parse(PreferenceTransfer.Export(c,false));
  Check(Array.IndexOf(common.PresentKeys,"WalkBoundaries")<0,"other device keeps its geometry");
  Check(PreferenceReview.Merge(c,common,false,false).WalkBoundaries.Count==1,"import shared settings keeps local regions");
  lower.Excluded.AddRange(Enumerable.Repeat(new WalkRegion(),20));
  c.Validate();
  Check(lower.Excluded.Count==16,"saved configuration obeys the editor exclusion limit");
  CheckEditor(args[0]);
  Console.WriteLine("PASS walk regions: "+count+" checks");
 }
}
