using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Threading;
using System.Diagnostics;
using Lucent;
#if OLD
[assembly:System.Reflection.AssemblyVersion("1.1226.2.7")]
[assembly:System.Reflection.AssemblyInformationalVersion("1.0.1")]
#else
[assembly:System.Reflection.AssemblyVersion("1.1226.2.8")]
[assembly:System.Reflection.AssemblyInformationalVersion("1.0.2")]
#endif
namespace Lucent { internal static class LegacyNames {internal const string SingleInstanceMutex="Local\\Lucent.Update.Fixture";} }
class StableUpdateTests
{
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS "+label);}
    static void Reject(Action action,string label)
    {
        try{action();}catch(Exception){Check(true,label);return;}
        throw new Exception("Accepted "+label);
    }
    [STAThread] static int Main(string[] args)
    {
        if(args.Length==0)
        {
            var update=StableUpdate.Current();
            if(typeof(StableUpdateTests).Assembly.Location.EndsWith(StableUpdate.Suffix))
            {
                var app=new System.Windows.Application {ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown};
                update.Gate(true,false);app.Shutdown();return 0;
            }
            if(File.Exists("fail-launch"))return 1;
            update.Ready();return 0;
        }
        try
        {
            if(args[0]=="live")
            {
                var live=new StableUpdate("unused",File.ReadAllText("update-public.xml"));
                var signed=live.Fetch();
                Check(signed!=null,"live signature "+signed.Version);return 0;
            }
            System.Windows.Controls.TextBlock label;
            System.Windows.Controls.StackPanel actions;
            StableUpdate.DownloadBar bar;
            var screen=StableUpdate.UpdateWindow(out label,out actions,out bar);
            screen.WindowStartupLocation=System.Windows.WindowStartupLocation.Manual;
            screen.Left=-20000;screen.Top=-20000;screen.ShowActivated=false;
            screen.Show();screen.UpdateLayout();
            var group=(System.Windows.Controls.StackPanel)screen.Content;
            var center=group.TranslatePoint(new System.Windows.Point(group.ActualWidth/2,group.ActualHeight/2),screen);
            Check(screen.Background==System.Windows.Media.Brushes.Black&&actions.Visibility==System.Windows.Visibility.Collapsed&&
                label.Text=="Downloading update"&&Math.Abs(center.X-screen.ActualWidth/2)<=1&&Math.Abs(center.Y-screen.ActualHeight/2)<=1,
                "Centered download label and progress on black");
            var heading=(System.Windows.Controls.Grid)group.Children[0];
            var dots=(System.Windows.Controls.StackPanel)heading.Children[1];
            var labelCenter=label.TranslatePoint(new System.Windows.Point(label.ActualWidth/2,0),screen);
            Check(dots.Children.Count==3&&dots.IsVisible&&Math.Abs(labelCenter.X-center.X)<=1,
                "Three dots beside the centered download label");
            foreach(System.Windows.UIElement dot in dots.Children)
                Check(dot.HasAnimatedProperties,"Dot moves (Windows animation effects "+(System.Windows.SystemParameters.ClientAreaAnimation?"on)":"off)"));
            var fill=(System.Windows.Controls.Border)bar.Children[1];
            bar.Report(50);screen.UpdateLayout();
            Check(Math.Abs(fill.ActualWidth-bar.ActualWidth/2)<=1&&bar.TranslatePoint(new System.Windows.Point(),screen).Y>label.TranslatePoint(new System.Windows.Point(),screen).Y+label.ActualHeight,"Half filled bar below label");
            bar.Report(100);screen.UpdateLayout();
            Check(fill.ActualWidth==bar.ActualWidth,"Full progress");
            screen.Close();
            var target=Path.GetFullPath("fixture.exe");
            var u=new StableUpdate(target,File.ReadAllText("test-public.xml"));
            var r=u.Read(File.ReadAllText("test.txt"));
            File.Copy("old.exe",target);
            var original=StableUpdate.Digest(target);
            var data=File.ReadAllBytes("new.exe");
            Reject(()=>u.Read(r.Text.Replace("1.1226.2","1.1226.7")),"tampered metadata");
            Check(u.Check(()=>{throw new IOException();},300)==null,"offline without known update");
            Check(u.Check(()=>{Thread.Sleep(400);return r;},30)==null,"startup deadline");
            Check(u.Check(()=>r,300)==r,"new release detected");
            u.Save(r);
            Check(u.Check(()=>null,300).Version==r.Version,"pending persists offline");
            Reject(()=>u.Receive(new MemoryStream(data,0,10),r,p=>{}),"truncated download");
            data[0]^=1;Reject(()=>u.Receive(new MemoryStream(data),r,p=>{}),"modified binary");data[0]^=1;
            int progress=0;u.Receive(new MemoryStream(data),r,p=>progress=p);
            Check(progress==100,"download progress");
            using(var file=File.Open(target,FileMode.Open,FileAccess.Read,FileShare.None))
                Reject(()=>u.Swap(r,()=>true),"locked target");
            Reject(()=>u.Swap(r,()=>false),"startup failure");
            Check(StableUpdate.Digest(target)==original&&File.Exists(u.Pending),"rollback and pending preserved");
            File.Copy(target,target+StableUpdate.Suffix);
            using(var proc=Process.Start(target+StableUpdate.Suffix))
            {
                if(!proc.WaitForExit(12000)){proc.Kill();throw new Exception("helper timed out");}
                Check(proc.ExitCode==0&&StableUpdate.Digest(target)==r.Hash&&!File.Exists(u.Pending)&&!File.Exists(u.Backup),"real helper swap, restart and acknowledgement");
            }
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
