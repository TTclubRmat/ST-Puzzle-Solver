// SPDX-License-Identifier: MPL-2.0
#if QA
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace STPuzzle;

public partial class MainWindow
{
    async Task Exercise(){
        string root=AppContext.BaseDirectory;
        string log=Path.Combine(root,"qa.log");
        async Task Snapshot(string name){
            await Task.Delay(280);
            Frame.UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)Frame.ActualWidth,(int)Frame.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(Frame);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file=File.Create(Path.Combine(root,name+".png"));
            encoder.Save(file);
        }
        void Check(bool ok,string step){
            if(!ok)throw new Exception(step+" "+Hint.Text+" "+Error.Text+" "+ToastText.Text);
            File.AppendAllText(log,step+" OK\n");
        }
        var e=new RoutedEventArgs();
        try{
            await Snapshot("preview");
            Check(path.Length>0&&selected!.Name.EndsWith("5.5"),"initial solve");
            Jump(path.Length);
            Check(shown.SequenceEqual(Enumerable.Range(1,n*n-1).Append(0)),"replay");
            Jump(0);Rate.Text="7.5";CommitRate(Rate,null!);
            Check(cfg.Tps==7.5,"custom TPS");
            TogglePlay(this,e);await Task.Delay(1100);
            double expected=playback.Elapsed.TotalSeconds*7.5;
            File.AppendAllText(log,$"TPS {at} moves in {playback.Elapsed.TotalSeconds:F3}s\n");
            Stop();Check(at>0&&Math.Abs(expected-at)<2,"play");
            Moves.Show("RULLLURD",0,0);Check(Moves.CopyText=="RUL3URD"&&Routes.Expand(Moves.CopyText)=="RULLLURD","format");
            PathMode.SelectedIndex=1;
            Check(Moves.CopyText==path,"raw");
            PathMode.SelectedIndex=0;
            foreach(System.Windows.Controls.Button b in Presets.Children){
                b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Check(cfg.Ms==(int)b.Tag,"limit "+b.Tag);
            }
            Limit.Text="-1";Check(!Solve.IsEnabled,"invalid time");
            Limit.Text="2500";Check(cfg.Ms==2500&&Solve.IsEnabled,"custom time");
            Preferences(this,e);Record.IsChecked=true;await Snapshot("settings");SavePreferences(this,e);
            string old=path;
            Check(await Connect(engines.First(t=>t.Name.EndsWith("5.4"))),"switch engine");
            Check(seed==old&&cfg.Model=="v5_4_001","preserve");
            OnGPU(this,e);
            Check(!HasGpu||UsingGpu,"switch device");
            await Search();Check(path.Length<=old.Length&&result?.reason!="searching","inherit");
            await RandomBoard(10,10);
            Limit.Text="0";
            var task=Search();
            while(seed==null&&!task.IsCompleted)await Task.Delay(5);
            await client!.Stop();await task;
            Check(result?.reason=="stopped"&&path.Length>0,"stop");
            OnCPU(this,e);
            Edit(this,e);Input.Text="1 2 3 4 5 6 8 7 0";Apply(this,e);
            while(!EditTools.IsEnabled)await Task.Delay(15);
            Check(Error.Text.Contains("无解"),"reject");
            Input.Text="1 2 3 4 0 8 7 6 5";Apply(this,e);
            while(!EditTools.IsEnabled)await Task.Delay(15);
            Seed(this,e);Input.Text="UDRDLURD";Apply(this,e);
            while(!EditTools.IsEnabled)await Task.Delay(15);
            Check(seed=="UDRDLURD","paste seed");
            await Search();Check(n==3&&path.Length==6&&result!.paths.Length==2&&!Gpu.IsEnabled,"two shortest");
            Solutions.SelectedIndex=1;Jump(6);Check(shown[^1]==0,"choose alternative");
            Theme(this,e);Jump(0);await Snapshot("multi");
            Models(this,e);await LoadFile(Path.Combine(root,"Engines","5.4","Models","v5_4_001"));
            Check(cfg.Model.StartsWith("local_"),"custom import");
            ShowLog(this,e);Check(LogText.Text.Contains("progress")&&LogText.Text.Contains("incumbent"),"log");
            ClearLog(this,e);LogToggle.IsChecked=false;ToggleLog(this,e);Dismiss(this,e);
            string sample=Path.Combine(root,"Bfs","USPI.Bfs.exe");
            Check(await Connect(new Tool(sample,"example")),"external");
            Check(!Caps.timeLimit&&NoLimit.IsVisible&&!Limit.IsVisible&&models.Length==0&&!Manage.IsEnabled&&logs.Count==0,"no time, no model, no log");
            Edit(this,e);Input.Text="1 2 3\n4 0 5";Apply(this,e);
            while(!EditTools.IsEnabled)await Task.Delay(15);
            await Search();
            Check(path=="R"&&n==3&&shown.Length==6,"rectangle");
            Width=MinWidth;Height=MinHeight;Theme(this,e);await Snapshot("rectangle");
            File.AppendAllText(log,"PASS");
        }catch(Exception ex){File.AppendAllText(log,ex.ToString());}
        Close();
    }
}
#endif
