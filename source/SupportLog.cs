using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using ResolutionSwitcher;
using Forms=System.Windows.Forms;

namespace Lucent
{
    // A short history of what Lucent did, and the one file somebody can send when something goes wrong. Nothing is ever sent by Lucent itself.
    internal static class SupportLog
    {
        const int KeptLines=300;
        const int KeptCrashText=60000;
        static readonly object gate=new object();
        // Off until the real app starts, so tests and helper processes write nothing.
        internal static bool Enabled;
        static string History {get{return Path.Combine(StateStore.Folder,"activity.log");}}

        internal static void Note(string text)
        {
            if(!Enabled||string.IsNullOrWhiteSpace(text))return;
            string line=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture)+"  "+Clean(text).Replace("\r\n"," ").Replace('\n',' ');
            lock(gate)
                try
                {
                    Directory.CreateDirectory(StateStore.Folder);
                    File.AppendAllText(History,line+Environment.NewLine);
                }
                catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static void Start()
        {
            Enabled=true;
            lock(gate)
                try
                {
                    if(File.Exists(History))
                    {
                        var lines=File.ReadAllLines(History);
                        if(lines.Length>KeptLines)File.WriteAllLines(History,lines.Skip(lines.Length-KeptLines).ToArray());
                    }
                }
                catch(IOException){}catch(UnauthorizedAccessException){}
            Note("Lucent "+Design.Version+" started");
        }

        // Takes out what says who somebody is: their Windows and PC names, folders under their name, email addresses, webhooks and long keys.
        internal static string Clean(string text){return Clean(text,Environment.UserName,Environment.MachineName);}
        internal static string Clean(string text,string user,string machine)
        {
            if(string.IsNullOrEmpty(text))return "";
            text=Regex.Replace(text,@"(?i)([a-z]:[\\/]+Users[\\/]+)[^\\/\r\n""]+","$1[user]");
            text=Regex.Replace(text,@"(?i)https?://[^\s""]*webhooks?/[^\s""]+","[link removed]");
            text=Regex.Replace(text,@"(?i)(https?://[^\s""?]+)\?[^\s""]+","$1?[removed]");
            text=Regex.Replace(text,@"[\w.+-]+@[\w-]+(\.[\w-]+)+","[email]");
            text=Regex.Replace(text,@"\bS-1-5-21-[\d-]+","[id]");
            text=Regex.Replace(text,@"\b[A-Za-z0-9_-]{32,}\b","[key]");
            foreach(var name in new[]{user,machine})
                if(!string.IsNullOrEmpty(name)&&name.Length>=3)
                    text=Regex.Replace(text,@"(?<!\w)"+Regex.Escape(name)+@"(?!\w)","[user]",RegexOptions.IgnoreCase);
            return text;
        }

        static string Machine(string key,string value)
        {
            try{var found=Registry.GetValue(@"HKEY_LOCAL_MACHINE\"+key,value,null);return found==null?"":Convert.ToString(found,CultureInfo.InvariantCulture).Trim();}
            catch(IOException){return "";}catch(UnauthorizedAccessException){return "";}catch(System.Security.SecurityException){return "";}
        }
        static void Tail(StringBuilder report,string title,string file,int characters)
        {
            report.AppendLine().AppendLine("== "+title);
            try
            {
                string path=Path.Combine(StateStore.Folder,file);
                if(!File.Exists(path)){report.AppendLine("Nothing recorded");return;}
                string text;
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                {
                    if(stream.Length>characters)stream.Seek(-characters,SeekOrigin.End);
                    using(var reader=new StreamReader(stream,Encoding.UTF8))text=reader.ReadToEnd();
                }
                report.AppendLine(Clean(text).Trim());
            }
            catch(IOException error){report.AppendLine("Could not be read: "+Clean(error.Message));}
            catch(UnauthorizedAccessException error){report.AppendLine("Could not be read: "+Clean(error.Message));}
        }
        // The settings that matter for finding a problem, one by one. Anything not named here stays out: shortcuts to files, the game list, playtime.
        internal static string Report(Preferences settings,string activeProfile,string features)
        {
            var report=new StringBuilder();
            const string windows=@"SOFTWARE\Microsoft\Windows NT\CurrentVersion",gpu=@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\";
            report.AppendLine("Lucent logs");
            report.AppendLine("Saved "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture));
            report.AppendLine("Lucent "+Design.Version+(Design.Snapshot==null?"":" snapshot "+Design.Snapshot));
            report.AppendLine().AppendLine("== PC");
            report.AppendLine("Windows build "+Machine(windows,"CurrentBuild")+"."+Machine(windows,"UBR")+" "+Machine(windows,"DisplayVersion"));
            report.AppendLine("Processor "+Machine(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString"));
            for(int i=0;i<8;i++)
            {
                string key=gpu+i.ToString("0000",CultureInfo.InvariantCulture),name=Machine(key,"DriverDesc");
                if(name!="")report.AppendLine("Graphics "+name+", driver "+Machine(key,"DriverVersion"));
            }
            foreach(var screen in Forms.Screen.AllScreens)
            {
                var mode=DisplayService.GetCurrentMode(screen.DeviceName);
                report.AppendLine("Monitor "+(mode==null?screen.Bounds.Width+" x "+screen.Bounds.Height:mode.Width+" x "+mode.Height+" at "+mode.Frequency+" Hz")+(screen.Primary?", main":""));
            }
            report.AppendLine("Windows animation effects "+(System.Windows.SystemParameters.ClientAreaAnimation?"on":"off"));
            report.AppendLine().AppendLine("== Lucent now");
            report.AppendLine("Game settings in use: "+(activeProfile=="Desktop"?"no":"yes"));
            report.AppendLine(features);
            report.AppendLine("Games with their own settings: "+settings.Profiles.Count);
            report.AppendLine("Zoom shortcut "+(settings.ZoomShortcutEnabled&&settings.ZoomBind!=0?"on":"off")+", "+(settings.HoldMouse5Zoom?"hold":"toggle")+", only in games "+(settings.ZoomGamesOnly?"yes":"no")+", sharper "+(settings.SharperZoom?"yes":"no"));
            report.AppendLine("Automatic stretch "+(settings.StretchAuto?"on":"off")+", game session "+(settings.SessionOn?"on":"off")+", performance mode "+(settings.PerformanceMode?"on":"off"));
            report.AppendLine("Discord status "+(settings.DiscordOn?"on":"off")+", update checks "+(settings.CheckUpdates?"on":"off")+", close to tray "+(settings.CloseToTray?"on":"off"));
            report.AppendLine("Colors waiting to be restored: "+(File.Exists(Path.Combine(StateStore.Folder,"software-recovery.xml"))?"yes":"no")+
                ", display or volumes waiting: "+(File.Exists(Path.Combine(StateStore.Folder,"game-restore.xml"))?"yes":"no"));
            if(!string.IsNullOrEmpty(StateStore.LoadProblem))report.AppendLine("Settings problem: "+Clean(StateStore.LoadProblem));
            lock(gate)Tail(report,"History","activity.log",40000);
            Tail(report,"Crashes","crash.log",KeptCrashText);
            Tail(report,"Night Vision speed","vision-timing.log",20000);
            Tail(report,"Window Stretch speed","stretch-timing.log",20000);
            return report.ToString();
        }

        [DllImport("shell32.dll")]static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)]Guid folder,uint flags,IntPtr token,out IntPtr path);
        static string Downloads()
        {
            IntPtr text=IntPtr.Zero;
            try
            {
                if(SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"),0,IntPtr.Zero,out text)==0)
                {
                    string path=Marshal.PtrToStringUni(text);
                    if(Directory.Exists(path))return path;
                }
            }
            finally{if(text!=IntPtr.Zero)Marshal.FreeCoTaskMem(text);}
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }
        internal static string Save(string report){return Save(report,Downloads());}
        internal static string Save(string report,string folder)
        {
            string name="Lucent logs "+DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss",CultureInfo.InvariantCulture);
            string path=Path.Combine(folder,name+".txt");
            for(int copy=2;File.Exists(path);copy++)path=Path.Combine(folder,name+" ("+copy+").txt");
            File.WriteAllText(path,report,new UTF8Encoding(true));
            return path;
        }
    }

    internal sealed partial class Shell
    {
        string FeaturesInUse()
        {
            var look=EffectiveLook();
            return "Vibrance "+Math.Round(look.Saturation)+"%, Night Vision "+(look.DarkEnabled?"on":"off")+", zoom "+(zoomed?"on":"off")+
                ", Window Stretch "+(DesktopOverlayAccess.Shared.StretchActive?"on":"off")+", crosshair "+(crosshair!=null?"on":"off")+", Sound Radar "+(look.RadarOn?"on":"off");
        }
        System.Windows.Controls.Border LogsCard()
        {
            var icon=Design.SettingsIcon("Document",20);
            icon.HorizontalAlignment=System.Windows.HorizontalAlignment.Center;icon.VerticalAlignment=System.Windows.VerticalAlignment.Center;
            var mark=new System.Windows.Controls.Border {Width=42,Height=42,CornerRadius=new System.Windows.CornerRadius(12),Margin=new System.Windows.Thickness(0,0,13,0),
                Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(26,255,255,255)),VerticalAlignment=System.Windows.VerticalAlignment.Center,Child=icon};
            var words=new System.Windows.Controls.StackPanel {VerticalAlignment=System.Windows.VerticalAlignment.Center};
            words.Children.Add(new SmoothText {Text="Logs",FontSize=15,FontWeight=System.Windows.FontWeights.Bold});
            words.Children.Add(new SmoothText {Text="One file to send when something goes wrong",FontSize=12,Foreground=Muted,TextWrapping=System.Windows.TextWrapping.Wrap,Margin=new System.Windows.Thickness(0,2,0,0)});
            System.Windows.Controls.Button save=null;
            save=Action("Download logs",async()=>
            {
                if(TestMode)return;
                save.IsEnabled=false;
                try
                {
                    string profile=activeProfile,features=FeaturesInUse();var settings=preferences;
                    string path=await System.Threading.Tasks.Task.Run(()=>SupportLog.Save(SupportLog.Report(settings,profile,features)));
                    System.Diagnostics.Process.Start("explorer.exe","/select,\""+path+"\"");
                    ShowNotice("Logs saved",Path.GetFileName(path),4);
                }
                catch(Exception error){SetStatus("Logs could not be saved: "+error.Message);}
                finally{save.IsEnabled=true;}
            });
            save.Padding=new System.Windows.Thickness(18,10,18,10);save.Margin=new System.Windows.Thickness(16,0,0,0);save.VerticalAlignment=System.Windows.VerticalAlignment.Center;
            var row=new System.Windows.Controls.DockPanel();
            System.Windows.Controls.DockPanel.SetDock(mark,System.Windows.Controls.Dock.Left);System.Windows.Controls.DockPanel.SetDock(save,System.Windows.Controls.Dock.Right);
            row.Children.Add(mark);row.Children.Add(save);row.Children.Add(words);
            return new System.Windows.Controls.Border {Child=row,Background=settingsGroupSurface,CornerRadius=new System.Windows.CornerRadius(18),Padding=new System.Windows.Thickness(22,16,22,16),Margin=new System.Windows.Thickness(0,0,0,14)};
        }
    }
}
