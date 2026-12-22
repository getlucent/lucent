#if LUCENT_STABLE || UPDATE_TEST
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Data;

namespace Lucent
{
    // Only the standalone stable build embeds the verification key. No executable
    // path, origin or command line is accepted from a remote release.
    internal sealed class StableUpdate
    {
        internal const string Origin="https://getlucent-updates.pages.dev/";
        internal const string Suffix=".apply.exe";
        internal readonly string Target,Pending,Stage,Backup;
        readonly string key;
        internal class Release
        {
            internal string Text,Hash;
            internal Version Version;
            internal long Bytes;
        }

        internal StableUpdate(string target,string pin)
        {
            Target=target;key=pin;
            Pending=target+".pending";Stage=target+".download";Backup=target+".previous";
        }
        internal static StableUpdate Current()
        {
            string path=typeof(StableUpdate).Assembly.Location;
            if(path.EndsWith(Suffix,StringComparison.OrdinalIgnoreCase))path=path.Substring(0,path.Length-Suffix.Length);
            using(var reader=new StreamReader(typeof(StableUpdate).Assembly.GetManifestResourceStream("Lucent.UpdateKey")))
                return new StableUpdate(path,reader.ReadToEnd());
        }
        internal Release Read(string text)
        {
            if(text.Length>2048)throw new InvalidDataException();
            var parts=text.Split('|');
            if(parts.Length!=5||parts[0]!="lucent-stable-x64")throw new InvalidDataException();
            var payload=Encoding.ASCII.GetBytes(string.Join("|",parts,0,4));
            using(var rsa=new RSACryptoServiceProvider(new CspParameters(24)))
            {
                rsa.PersistKeyInCsp=false;
                rsa.FromXmlString(key);
                if(!rsa.VerifyData(payload,"SHA256",Convert.FromBase64String(parts[4])))throw new InvalidDataException();
            }
            var item=new Release {Text=text,Version=new Version(parts[1]),Bytes=long.Parse(parts[2],System.Globalization.CultureInfo.InvariantCulture),Hash=parts[3]};
            if(item.Bytes<0||item.Bytes>25000000||item.Version.ToString(4)!=parts[1]||item.Hash.Length!=64)throw new InvalidDataException();
            return item;
        }
        static HttpWebRequest Request(string path,int timeout)
        {
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(Origin+path);
            req.AllowAutoRedirect=false;req.Timeout=req.ReadWriteTimeout=timeout;
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            return req;
        }
        internal Release Fetch()
        {
            using(var response=(HttpWebResponse)Request("stable.txt",1800).GetResponse())
            using(var stream=new StreamReader(response.GetResponseStream(),Encoding.ASCII))
            {
                if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException();
                var chars=new char[2049];
                return Read(new string(chars,0,stream.ReadBlock(chars,0,chars.Length)));
            }
        }
        internal static string Digest(string path)
        {
            using(var file=File.OpenRead(path))
            using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(file)).Replace("-","");
        }
        internal static void Verify(string path,Release release)
        {
            if(new FileInfo(path).Length!=release.Bytes||Digest(path)!=release.Hash||
                AssemblyName.GetAssemblyName(path).Version!=release.Version)throw new InvalidDataException("Build verification failed.");
        }
        internal void Save(Release release)
        {
            var temp=Pending+"."+Guid.NewGuid().ToString("N");
            File.WriteAllText(temp,release.Text);
            if(File.Exists(Pending))File.Replace(temp,Pending,null);
            else File.Move(temp,Pending);
        }
        internal Release Check(Func<Release> fetch,int timeout)
        {
            Release known=null;
            if(File.Exists(Pending))
            {
                if(new FileInfo(Pending).Length>2048)throw new InvalidDataException();
                known=Read(File.ReadAllText(Pending));
            }
            if(known!=null&&Updates.Compare(known.Version,Updates.Current)<=0)
            {
                if(known.Version==Updates.Current)Verify(Target,known);
                return null;
            }
            var task=Task.Run(fetch);
            Release latest=null;
            try{if(task.Wait(timeout))latest=task.Result;}
            catch(AggregateException){ /* Offline or unauthenticated responses cannot authorize a replacement. */ }
            if(latest!=null&&Updates.Compare(latest.Version,known==null?Updates.Current:known.Version)>0)
                return latest;
            return known;
        }
        internal void Receive(Stream input,Release release,Action<int> report)
        {
            File.Delete(Stage);
            using(var output=new FileStream(Stage,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                int count,percent=-1;long total=0;var buffer=new byte[65536];
                while((count=input.Read(buffer,0,buffer.Length))>0)
                {
                    total+=count;
                    if(total>release.Bytes)throw new InvalidDataException();
                    output.Write(buffer,0,count);
                    int next=(int)(total*100/release.Bytes);
                    if(next!=percent){percent=next;report(next);}
                }
                if(total!=release.Bytes)throw new EndOfStreamException();
                output.Flush(true);
            }
            Verify(Stage,release);
        }
        void Download(Release release,Action<int> report)
        {
            if(File.Exists(Stage))
                try{Verify(Stage,release);report(100);return;}catch(IOException){}catch(InvalidDataException){}
            using(var response=(HttpWebResponse)Request("lucent-"+release.Version+".exe",15000).GetResponse())
            using(var input=response.GetResponseStream())
            {
                if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException();
                Receive(input,release,report);
            }
        }
        internal void Swap(Release release,Func<bool> launch)
        {
            Verify(Stage,release);
            if(Updates.Compare(release.Version,AssemblyName.GetAssemblyName(Target).Version)<=0)throw new InvalidDataException();
            File.Replace(Stage,Target,Backup);
            try
            {
                Verify(Target,release);
                if(!launch())throw new IOException("Startup failed.");
            }
            catch
            {
                File.Replace(Backup,Target,Stage);
                throw;
            }
        }
        static Process Start(string exe,string args)
        {
            return Process.Start(new ProcessStartInfo(exe,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)});
        }
        bool Restart(bool tray)
        {
            using(var child=Start(Target,tray?"--tray":""))
            {
                for(int i=0;i<300;i++)
                {
                    if(!File.Exists(Pending))return true;
                    if(child.WaitForExit(100))return !File.Exists(Pending);
                }
                if(!File.Exists(Pending))return true;
                child.Kill();child.WaitForExit(5000);
                return false;
            }
        }
        internal void Ready()
        {
            if(File.Exists(Pending))
            {
                File.Delete(Pending);
                try{File.Delete(Backup);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            // The helper may still own its image until the next launch.
            try
            {
                RemoveHelper();
            }
            catch(Exception){}
        }
        void RemoveHelper()
        {
            if(File.Exists(Target+Suffix)&&AssemblyName.GetAssemblyName(Target+Suffix).Name==typeof(StableUpdate).Assembly.GetName().Name)
                File.Delete(Target+Suffix);
        }

        // A copy of the running executable owns installation after the original
        // exits. It accepts no target path and rechecks the signed bytes itself.
        void Install(bool tray,Action<int> report)
        {
            if(!Target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||Digest(Target)!=Digest(Target+Suffix))throw new InvalidDataException();
            var release=Read(File.ReadAllText(Pending));
            using(var owner=new Mutex(false,LegacyNames.SingleInstanceMutex))
            {
                try{if(!owner.WaitOne(12000))throw new IOException();}
                catch(AbandonedMutexException){}
                try{Download(release,report);}
                finally{owner.ReleaseMutex();}
            }
            for(int i=0;;i++)
            {
                try{using(File.Open(Target,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}break;}
                catch(IOException){if(i>=40)throw;Thread.Sleep(100);}
            }
            Swap(release,()=>Restart(tray));
        }
        internal sealed class DownloadBar:Grid
        {
            readonly Border fill=new Border {Background=Brushes.White,CornerRadius=new CornerRadius(2),
                HorizontalAlignment=HorizontalAlignment.Left,Width=0};
            internal DownloadBar()
            {
                Width=264;Height=4;Margin=new Thickness(0,18,0,0);
                Children.Add(new Border {Background=new SolidColorBrush(Color.FromRgb(45,45,48)),CornerRadius=new CornerRadius(2)});
                Children.Add(fill);
                System.Windows.Automation.AutomationProperties.SetName(this,"Download progress");
            }
            internal void Report(int percent)
            {
                fill.Width=Width*Math.Min(100,Math.Max(0,percent))/100.0;
            }
        }
        internal static Window UpdateWindow(out TextBlock label,out StackPanel actions,out DownloadBar bar)
        {
            var window=new Window {Title="Lucent",WindowStartupLocation=WindowStartupLocation.CenterScreen,
                WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                Width=Math.Min(1200,SystemParameters.WorkArea.Width),Height=Math.Min(780,SystemParameters.WorkArea.Height),
                Background=Brushes.Black,Foreground=Brushes.White,UseLayoutRounding=true};
#if LUCENT_STABLE
            window.FontFamily=Design.Font;
#endif
            window.SourceInitialized+=(s,e)=>{
                var source=PresentationSource.FromVisual(window) as System.Windows.Interop.HwndSource;
                if(source!=null&&source.CompositionTarget!=null)source.CompositionTarget.BackgroundColor=Colors.Black;
                WindowEdges.Round(window);
            };
            var stack=new StackPanel {VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            label=new TextBlock {Text="Downloading update",FontSize=20,FontWeight=FontWeights.SemiBold,
                MaxWidth=380,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap};
            actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,
                Margin=new Thickness(0,20,0,0),Visibility=Visibility.Collapsed};
            bar=new DownloadBar();
            var heading=new Grid {HorizontalAlignment=HorizontalAlignment.Center};
            heading.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(28)});
            heading.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            heading.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(28)});
            Grid.SetColumn(label,1);
            heading.Children.Add(label);
            var dots=new StackPanel {Orientation=Orientation.Horizontal,IsHitTestVisible=false,
                VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(4,0,0,4)};
            dots.SetBinding(UIElement.VisibilityProperty,new Binding("Visibility"){Source=bar});
            for(int index=0;index<3;index++)
            {
                var dot=new Border {Width=3,Height=3,CornerRadius=new CornerRadius(1.5),
                    Background=Brushes.White,Opacity=.35,Margin=new Thickness(0,0,3,0)};
                var pulse=new DoubleAnimationUsingKeyFrames {Duration=TimeSpan.FromMilliseconds(1100),
                    RepeatBehavior=RepeatBehavior.Forever};
                int delay=index*150;
                pulse.KeyFrames.Add(new LinearDoubleKeyFrame(.35,TimeSpan.FromMilliseconds(delay)));
                pulse.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(delay+220)));
                pulse.KeyFrames.Add(new LinearDoubleKeyFrame(.35,TimeSpan.FromMilliseconds(delay+510)));
                // Always moving, even with Windows' animation effects off: this is what shows the download has not frozen.
                dot.IsVisibleChanged+=(s,e)=>dot.BeginAnimation(UIElement.OpacityProperty,dot.IsVisible?pulse:null);
                dots.Children.Add(dot);
            }
            Grid.SetColumn(dots,2);
            heading.Children.Add(dots);
            stack.Children.Add(heading);stack.Children.Add(bar);stack.Children.Add(actions);
            window.Content=stack;
            return window;
        }

        // The helper owns one window throughout download and installation.
        void StartHelper(bool tray,Release release)
        {
            Save(release);
            if(File.Exists(Target+Suffix)&&Digest(Target+Suffix)!=Digest(Target))RemoveHelper();
            if(!File.Exists(Target+Suffix))File.Copy(Target,Target+Suffix);
            if(Digest(Target)!=Digest(Target+Suffix))throw new InvalidDataException();
            using(var helper=Start(Target+Suffix,tray?"--tray":""))
            {
                for(int i=0;i<100;i++)
                {
                    if(helper.WaitForExit(35))throw new IOException("Updater exited before showing its window.");
                    helper.Refresh();
                    if(helper.MainWindowHandle!=IntPtr.Zero)break;
                }
            }
        }
        internal bool Gate(bool helper,bool tray)
        {
            Release release=null;
            if(!helper)
            {
                try
                {
                    release=Check(Fetch,2000);
                    if(release==null)return true;
                    StartHelper(tray,release);
                    return false;
                }
                catch(Exception){ /* Keep failures behind the retry screen. */ }
            }
            TextBlock status;StackPanel actions;DownloadBar bar;
            var window=UpdateWindow(out status,out actions,out bar);
            var retry=new Button {Content="Retry",Width=85,Height=30};
            var exit=new Button {Content="Exit",Width=85,Height=30,Margin=new Thickness(8,0,0,0)};
            actions.Children.Add(retry);actions.Children.Add(exit);
            bool busy=true;
            window.Closing+=(s,e)=>e.Cancel=busy;
            exit.Click+=(s,e)=>window.Close();
            Func<Task> run=async()=>{
                busy=true;
                actions.Visibility=Visibility.Collapsed;
                status.Text="Downloading update";
                bar.Report(0);bar.Visibility=Visibility.Visible;
                try
                {
                    if(helper)
                    {
                        Action<int> progress=p=>window.Dispatcher.BeginInvoke(new Action(()=>bar.Report(p)));
                        await Task.Run(()=>Install(tray,progress));
                    }
                    else
                    {
                        if(release==null)release=await Task.Run(()=>Fetch());
                        if(Updates.Compare(release.Version,Updates.Current)<=0)throw new InvalidDataException();
                        await Task.Run(()=>StartHelper(tray,release));
                    }
                    busy=false;window.Close();
                }
                catch(Exception error)
                {
                    busy=false;
                    status.Text=error is InvalidDataException?"Couldn’t verify this update.":error is UnauthorizedAccessException?
                        "Lucent needs a writable folder.":"Update interrupted. Check your connection and close other copies of Lucent.";
                    bar.Visibility=Visibility.Collapsed;
                    actions.Visibility=Visibility.Visible;
                    retry.Focus();
                }
            };
            if(helper)window.Loaded+=async(s,e)=>{await Task.Yield();await run();};
            else
            {
                busy=false;
                status.Text="Unable to start the update.";
                bar.Visibility=Visibility.Collapsed;
                actions.Visibility=Visibility.Visible;
            }
            retry.Click+=async(s,e)=>await run();
            window.ShowDialog();
            return false;
        }
    }
}
#endif
