using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using TextBlock=Lucent.SmoothText;

namespace Lucent
{
    // The quick panel: one shortcut brings a small glass panel over the game with the things you change while playing (vibrance, the crosshair,
    // Night Vision, the song), without alt-tabbing. It closes with the same shortcut, Esc, or a click back into the game, and the game gets the focus back.
    // It is an ordinary window on top (nothing is put into the game), so games in exclusive full screen draw over it; borderless and windowed games show it.
    internal sealed partial class Shell
    {
        QuickPanel quickPanel;
        void ToggleQuickPanel()
        {
            if(TestMode)return;
            if(quickPanel!=null&&quickPanel.IsOpen){quickPanel.CloseBack();return;}
            if(quickPanel==null)quickPanel=new QuickPanel(this);
            quickPanel.Open();
        }
        // The panel is built while the app is idle after starting, so the first press of the shortcut doesn't wait for it to be made.
        void PrepareQuickPanel()
        {
            if(TestMode)return;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>
            {
                if(quickPanel!=null)return;
                try{quickPanel=new QuickPanel(this);quickPanel.Prepare();}
                catch(Exception){quickPanel=null;}
            }));
        }
        // What the panel reads and changes; all of it goes through the same paths as the app's own controls.
        internal void RememberPanel(int x,int y)
        {
            preferences.PanelPositioned=true;preferences.PanelX=x;preferences.PanelY=y;SaveSoon();
        }
        internal Preferences PanelSettings {get{return preferences;}}
        internal string PanelProfile {get{return activeProfile;}}
        internal void PanelSelect(string name)
        {
            if(name=="Desktop"){LoadLook(preferences.Desktop,name);return;}
            var profile=preferences.Profiles.FirstOrDefault(p=>p.Name==name);
            if(profile!=null)LoadLook(profile.ResolveLook(current.Saturation),name);
        }
        internal bool PanelStretchActive {get{return stretcher!=null;}}
        internal double PanelStretchValue {get{return CurrentStretch;}}
        internal StretchTarget ActiveStretch {get{return PanelStretchActive?stretchTarget:null;}}
        internal string StretchResolution(double amount,StretchTarget candidate=null)
        {
            var target=ActiveStretch??candidate;
            var screen=target!=null&&IsWindow(target.Window)?
                System.Windows.Forms.Screen.FromHandle(target.Window):System.Windows.Forms.Screen.PrimaryScreen;
            return screen==null?"—":StretchShape.AsResolution(amount,screen.Bounds.Width,screen.Bounds.Height);
        }
        internal void PanelAdjustStretch(double amount)
        {
            SetStretchAmount(amount);
            if(stretchAmountRefresh!=null)stretchAmountRefresh();
        }
        internal double PanelVibrance{get{return current.Saturation;}}
        internal void PanelSetVibrance(double value)
        {
            Slider slider;
            if(sliders.TryGetValue("Vibrance",out slider))slider.Value=value;
            else{current.Saturation=value;Changed();}
        }
        internal bool PanelCrosshairOn{get{return crosshair!=null;}}
        internal void PanelToggleCrosshair(){ToggleCrosshair();}
        internal bool PanelDarkOn{get{return current.DarkEnabled;}}
        internal string PanelToggleDark()
        {
            current.DarkEnabled=!current.DarkEnabled;
            if(darkBoostToggle!=null)darkBoostToggle.IsChecked=current.DarkEnabled;
            Changed();
            return null;
        }
        internal MediaTrack PanelTrack{get{return preferences.MediaControls?ambientTrack:null;}}
        internal string PanelGame{get{return playingNow;}}
        internal string PanelKeyText{get{return preferences.PanelKey==0?"the quick panel shortcut":BindText(preferences.PanelKey);}}
    }

    internal sealed class QuickPanel:Window
    {
        readonly Shell shell;
        IntPtr returnTo;
        readonly TranslateTransform slide=new TranslateTransform();
        readonly Slider vibrance=new Slider {Minimum=100,Maximum=300,SmallChange=5,LargeChange=25,IsMoveToPointEnabled=true,Height=34};
        readonly TextBlock vibranceValue=new TextBlock {FontSize=15,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
        readonly CheckBox crosshairToggle,darkToggle;
        readonly TextBlock gameLine=new TextBlock {FontSize=12,Foreground=new SolidColorBrush(Color.FromRgb(188,188,188)),TextTrimming=TextTrimming.CharacterEllipsis};
        readonly TextBlock songTitle=new TextBlock {FontSize=14,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
        readonly TextBlock songArtist=new TextBlock {FontSize=12,Foreground=new SolidColorBrush(Color.FromRgb(188,188,188)),TextTrimming=TextTrimming.CharacterEllipsis};
        readonly Image cover=new Image {Stretch=Stretch.UniformToFill};
        readonly TextBlock note=new TextBlock {FontSize=12,Foreground=new SolidColorBrush(Color.FromRgb(188,188,188)),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)};
        readonly FrameworkElement musicBox;
        bool syncing,closingBack,acting;
        readonly ComboBox profiles=new ComboBox {MinHeight=36,Margin=new Thickness(0,0,10,0),FontSize=14,ItemTemplate=Design.TextTemplate(null)};
        readonly StackPanel colorBox=new StackPanel(),mixer=new StackPanel();
        readonly ScrollViewer scroll=new LucentScroller {HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        readonly Slider discordLevel,systemLevel;
        readonly Button stretch;
        readonly Action UpdateResolution;
        readonly ComboBox windows=new ComboBox {Height=36,MinHeight=0,FontSize=13,ItemTemplate=Shell.StretchTemplate()};
        readonly Button stretchButton=new Button {Width=72,Height=36,MinHeight=0,Margin=new Thickness(8,0,0,0),Padding=new Thickness(4),FontSize=13};
        readonly TextBlock stretchValue=new TextBlock {FontSize=13,FontWeight=FontWeights.SemiBold};
        readonly SeekBar musicLevel;
        readonly Button speaker=new Button {Cursor=Cursors.Hand};
        readonly ScaleTransform progress=new ScaleTransform(0,1);
        readonly MediaProgressClock progressClock=new MediaProgressClock();
        bool musicMuted;
        string volumeIcon;
        string musicSource;
        readonly MediaSession musicSession=new MediaSession();
        readonly DispatcherTimer musicTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(650)};
        readonly Button playPause;
        readonly StackPanel transports;
        DateTime retryMusicLevel;
        MediaTrack liveTrack;
        byte[] shownArtwork;
        string songKey;
        bool readingMusic,readAgain,hasLiveTrack,playing;
        DateTime holdPlayUntil;
        int openRound;
        // The main window stops reading media in the tray. While the panel is open it
        // follows the selected Windows session directly, including late artwork.
        void MusicChanged()
        {
            if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(ReadMusic));
        }
        async void ReadMusic()
        {
            if(!IsOpen||shell.TestMode)return;
            var prefs=shell.PanelSettings;
            if(!prefs.MediaControls||(!prefs.PanelPlayer&&!prefs.PanelMixer))return;
            if(readingMusic){readAgain=true;return;}
            readingMusic=true;
            int round=openRound;
            try
            {
                Action<MediaTrack> display=sample=>
                {
                    if(!IsOpen||round!=openRound)return;
                    liveTrack=sample;hasLiveTrack=true;transports.IsEnabled=sample!=null;
                    ShowMusic(sample);
                };
                var track=await musicSession.ReadWithPreview(display);
                display(track);
            }
            catch(Exception){/* A closing media session may disappear during a read. Retry on the next tick. */}
            finally
            {
                readingMusic=false;
                if(readAgain){readAgain=false;ReadMusic();}
            }
        }
        void ShowPlaying(bool active)
        {
            string icon=active?"Pause":"Play";
            if(playing==active&&playPause.Content!=null)return;
            playing=active;playPause.Content=Design.Icon(icon,40);
            playPause.ToolTip=icon;
            System.Windows.Automation.AutomationProperties.SetName(playPause,icon);
        }
        async void Transport(string command)
        {
            int round=openRound;
            if(command=="toggle")
            {
                holdPlayUntil=DateTime.UtcNow.AddMilliseconds(950);
                ShowPlaying(!playing);
            }
            if(shell.TestMode)return;
            try
            {
                if(!await musicSession.Command(command)&&round==openRound)
                {
                    holdPlayUntil=DateTime.MinValue;
                    note.Text="The music app couldn’t perform that action.";
                }
            }
            catch(Exception){if(round==openRound)holdPlayUntil=DateTime.MinValue;}
            if(round!=openRound||!IsOpen)return;
            ReadMusic();
            await Task.Delay(130);
            if(round==openRound)ReadMusic();
        }
        void ShowProgress(MediaTrack track,bool changed)
        {
            // The early metadata sample has no timeline. Keep the current fill until
            // the complete sample arrives, unless this is a different song.
            if(track==null||!(track.Duration>0))
            {
                if(changed){progressClock.Reset();progress.BeginAnimation(ScaleTransform.ScaleXProperty,null);progress.ScaleX=0;}
                return;
            }
            double now=System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency;
            progressClock.Synchronize(songKey,track.Position,track.Playing,now);
            double from=Math.Min(1,progressClock.Position(now)/track.Duration);
            progress.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            progress.ScaleX=from;
            if(track.Playing&&!shell.TestMode)
            {
                double to=Math.Min(1,progressClock.Position(now+1)/track.Duration);
                progress.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(from,to,TimeSpan.FromSeconds(1)));
            }
        }
        void ShowMusic(MediaTrack track)
        {
            bool any=track!=null&&!string.IsNullOrEmpty(track.Title);
            bool show=any&&shell.PanelSettings.PanelPlayer;
            musicBox.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            var source=any?track.Source:null;
            if(musicSource!=source||(any&&shell.PanelSettings.PanelMixer&&!musicLevel.Dragging&&DateTime.UtcNow>=retryMusicLevel))
                SyncMusicLevel(source);
            if(!show){ShowProgress(null,true);songKey=null;shownArtwork=null;cover.Source=null;return;}
            string key=source+"|"+track.Title+"|"+track.Artist;
            bool changed=songKey!=key;
            if(changed)
            {
                songKey=key;holdPlayUntil=DateTime.MinValue;
                songTitle.Text=track.Title;songArtist.Text=string.IsNullOrEmpty(track.Artist)?source:track.Artist;
            }
            if(playing==track.Playing||DateTime.UtcNow>=holdPlayUntil)
            {
                ShowPlaying(track.Playing);holdPlayUntil=DateTime.MinValue;
            }
            ShowProgress(track,changed);
            if(ReferenceEquals(shownArtwork,track.Artwork))return;
            shownArtwork=track.Artwork;cover.Source=null;
            if(shownArtwork==null)return;
            try
            {
                using(var stream=new System.IO.MemoryStream(shownArtwork))
                {
                    var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;
                    b.DecodePixelWidth=112;b.StreamSource=stream;b.EndInit();b.Freeze();cover.Source=b;
                }
            }
            catch(Exception){cover.Source=null;}
        }
        int musicRead;
        async void SyncMusicLevel(string source)
        {
            int read=++musicRead;
            musicSource=source;retryMusicLevel=DateTime.UtcNow.AddSeconds(2);
            float level=0;bool muted=false;
            bool available=shell.PanelSettings.PanelMixer&&!shell.TestMode&&!string.IsNullOrEmpty(source)&&
                AppVolume.Key(source)!="discord"&&await Task.Run(()=>AppVolume.TryGet(source,out level,out muted));
            if(read!=musicRead)return;
            bool wasSyncing=syncing;syncing=true;
            try
            {
                musicLevel.Visibility=available?Visibility.Visible:Visibility.Collapsed;
                if(available&&!musicLevel.Dragging)
                {
                    musicMuted=muted;musicLevel.SetFraction(level);ShowSpeaker();
                }
            }
            finally{syncing=wasSyncing;}
        }
        void ShowSpeaker()
        {
            string glyph=musicMuted||musicLevel.Fraction==0?"Mute":musicLevel.Fraction<.5?"VolumeLow":"Volume";
            if(glyph!=volumeIcon)
            {
                var icon=Design.Icon(glyph,19);
                ((System.Windows.Shapes.Path)icon.Child).StrokeThickness=2.15;
                icon.Opacity=.85;speaker.Content=icon;volumeIcon=glyph;
            }
            string label=musicMuted?"Unmute music":"Mute music";
            speaker.ToolTip=label;
            System.Windows.Automation.AutomationProperties.SetName(speaker,label);
        }
        readonly Button stretchSummary=new Button {HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,5,0,5)};
        readonly System.Windows.Shapes.Path stretchArrow=Design.DisclosureArrow();
        bool expanded;
        CheckBox Tool(string name,string icon)
        {
            var row=new StackPanel {Orientation=Orientation.Horizontal};
            row.Height=20;
            var glyph=Design.Icon(icon,16);glyph.VerticalAlignment=VerticalAlignment.Center;glyph.Margin=new Thickness(0,0,8,0);row.Children.Add(glyph);
            row.Children.Add(new TextBlock {Text=name,FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,
                RenderTransform=new TranslateTransform(0,icon=="Crosshair"?1:-.5)});
            var check=new CheckBox {Content=row,Cursor=Cursors.Hand,Height=38,Foreground=Brushes.White,FocusVisualStyle=null};
            System.Windows.Automation.AutomationProperties.SetName(check,name);
            check.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"
                <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'>
                  <Border x:Name='Tile' CornerRadius='10' Background='#13FFFFFF'>
                    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Tile' Property='Background' Value='#22FFFFFF'/></Trigger>
                    <Trigger Property='IsChecked' Value='True'><Setter TargetName='Tile' Property='Background' Value='#40FFFFFF'/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>");
            return check;
        }
        Slider Level(Panel host,string name,double min,double max,Action<double> change)
        {
            var box=new DockPanel {Margin=new Thickness(0,4,0,0)};
            var label=new TextBlock {Text=name.Replace(" volume",""),Width=72,VerticalAlignment=VerticalAlignment.Center,FontSize=13,FontWeight=FontWeights.SemiBold};
            var value=new TextBlock {FontSize=12,Width=48,TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(value,Dock.Right);box.Children.Add(value);box.Children.Add(label);
            var slider=new Slider {Minimum=min,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Height=30};
            System.Windows.Automation.AutomationProperties.SetName(slider,name);
            value.Text=min+"%";
            slider.ValueChanged+=(s,e)=>{value.Text=Math.Round(slider.Value)+"%";if(!syncing&&!shell.TestMode)change(slider.Value);};
            box.Children.Add(slider);host.Children.Add(box);
            return slider;
        }
        static void SetLevel(Slider slider,bool available,double value)
        {
            ((FrameworkElement)slider.Parent).Visibility=available?Visibility.Visible:Visibility.Collapsed;
            if(available)slider.Value=Math.Round(value);
        }
        int mixerRead;
        async void SyncMixer(MediaTrack track)
        {
            bool enabled=shell.PanelSettings.PanelMixer;
            mixer.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
            int read=++mixerRead;
            SyncMusicLevel(track==null?null:track.Source);
            if(!enabled)return;
            float master=0,discord=0;
            bool hasMaster=false,hasDiscord=false;
            if(!shell.TestMode)await Task.Run(()=>{
                bool muted;
                hasMaster=SystemVolume.TryGet(out master,out muted);
                hasDiscord=AppVolume.TryGet("Discord.exe",out discord,out muted);
            });
            if(read!=mixerRead)return;
            bool previous=syncing;syncing=true;
            try
            {
                if(!systemLevel.IsMouseCaptureWithin)SetLevel(systemLevel,hasMaster,master*100);
                if(!discordLevel.IsMouseCaptureWithin)SetLevel(discordLevel,hasDiscord,discord*100);
            }
            finally{syncing=previous;}
        }
        int stretchScanVersion;
        internal async void SyncStretch(bool opening=false)
        {
            int version=++stretchScanVersion;
            var box=(StackPanel)stretch.Parent;
            var surface=(Border)((FrameworkElement)stretchSummary.Parent).Parent;
            surface.Visibility=shell.PanelSettings.PanelStretch?Visibility.Visible:Visibility.Collapsed;
            if(opening)expanded=shell.PanelStretchActive;
            surface.Background=new SolidColorBrush(Color.FromArgb((byte)(expanded?31:19),255,255,255));
            box.Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
            ((ScaleTransform)stretchArrow.RenderTransform).ScaleY=expanded?-1:1;
            stretchValue.Visibility=!expanded&&shell.PanelStretchActive?Visibility.Visible:Visibility.Collapsed;
            if(!shell.PanelSettings.PanelStretch){box.Visibility=Visibility.Collapsed;return;}
            if(!expanded&&shell.PanelStretchActive){UpdateResolution();}
            if(box.Visibility!=Visibility.Visible)return;
            bool running=shell.PanelStretchActive;
            windows.IsEnabled=!running&&windows.Items.Count>0;
            stretchButton.Content=running?"Stop":"Start";
            stretchButton.IsEnabled=running||windows.SelectedItem!=null;
            System.Collections.Generic.List<StretchTarget> choices;
            try
            {
                choices=shell.TestMode?new System.Collections.Generic.List<StretchTarget>{new StretchTarget {Title="VALORANT",Game=true}}:await shell.StretchChoicesAsync();
            }
            catch(Exception){choices=new System.Collections.Generic.List<StretchTarget>();}
            if(Dispatcher.CheckAccess())ApplyStretchChoices(choices,opening,version);
            else await Dispatcher.InvokeAsync(()=>ApplyStretchChoices(choices,opening,version));
        }
        void ApplyStretchChoices(System.Collections.Generic.List<StretchTarget> choices,bool opening,int version)
        {
            if(version!=stretchScanVersion||((StackPanel)stretch.Parent).Visibility!=Visibility.Visible)return;
            bool previous=syncing;syncing=true;
            try
            {
                var active=shell.ActiveStretch;
                var last=windows.SelectedItem as StretchTarget;
                if(active!=null&&!choices.Any(t=>t.Window==active.Window))choices=new[]{active}.Concat(choices).ToList();
                windows.ItemsSource=choices;
                IntPtr preferred=active!=null?active.Window:opening||last==null?returnTo:last.Window;
                windows.SelectedItem=choices.FirstOrDefault(t=>t.Window==preferred)??choices.FirstOrDefault();
                windows.IsEnabled=active==null&&choices.Count>0;
                windows.ToolTip=choices.Count>0?null:"Open a window to stretch.";
                stretchButton.Content=active!=null?"Stop":"Start";
                stretchButton.IsEnabled=choices.Count>0;
                System.Windows.Automation.AutomationProperties.SetName(stretchButton,active!=null?"Stop window stretch":"Start window stretch");
                UpdateResolution();
            }
            finally{syncing=previous;}
        }
        void ToggleStretch()
        {
            if(shell.TestMode)return;
            if(shell.PanelStretchActive){shell.StopStretch(null,true);return;}
            var selected=windows.SelectedItem as StretchTarget;
            var target=selected==null?null:StretchTargets.Describe(selected.Window);
            if(target==null||target.Program!=selected.Program||target.Path!=selected.Path)
            {
                SyncStretch();note.Text="That window closed. Choose another window.";return;
            }
            returnTo=target.Window;
            shell.StartStretch(target,false);
            CloseBack();
        }
        public QuickPanel(Shell owner)
        {
            shell=owner;
            UseLayoutRounding=true;FontWeight=FontWeights.Medium;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
            TextOptions.SetTextHintingMode(this,TextHintingMode.Auto);
            WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;
            Topmost=true;ShowInTaskbar=false;SizeToContent=SizeToContent.WidthAndHeight;FontFamily=Design.Font;Foreground=Brushes.White;Title="Lucent quick panel";
            // The app's own styles (toggles, buttons, sliders), so the panel looks like the app.
            Resources.MergedDictionaries.Add(owner.Resources);
            // The overlay has a fixed charcoal surface, independent of the desktop wallpaper.
            Resources["AdaptiveTooltipBrush"]=new SolidColorBrush(Color.FromRgb(28,28,32));
            Resources["AdaptiveControlBrush"]=new SolidColorBrush(Color.FromRgb(43,43,48));
            Resources["AdaptiveSelectionBrush"]=new SolidColorBrush(Color.FromRgb(60,60,66));
            Resources[typeof(Slider)]=owner.Resources["SlimSlider"];
            var stack=new StackPanel {Width=340};
            // The profile picker and close control share one row.
            var header=new DockPanel {Margin=new Thickness(0,0,0,14)};
            var close=Design.WindowButton((Style)owner.Resources["ChromeAction"],"Close",CloseBack);
            close.ToolTip=null;
            DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
            header.Children.Add(profiles);
            stack.Children.Add(header);
            gameLine.Margin=new Thickness(0,0,0,12);
            stack.Children.Add(gameLine);
            System.Windows.Automation.AutomationProperties.SetName(profiles,"Quick profile");
            profiles.SelectionChanged+=(s,e)=>
            {
                if(syncing||profiles.SelectedIndex<0)return;
                shell.PanelSelect((string)profiles.SelectedItem);Sync();
                note.Text="Loaded "+shell.PanelProfile+" colors. Game settings stay in place.";
            };
            Func<StackPanel,Border> group=contents=>{
                var pad=new Border {Child=new StackPanel {Children={contents}}};
                var glass=new Grid();var edge=Design.GlassEdge(14);edge.Visibility=Visibility.Collapsed;
                glass.Children.Add(pad);glass.Children.Add(edge);
                var wrap=new Border {CornerRadius=new CornerRadius(14),Background=new SolidColorBrush(Color.FromArgb(11,255,255,255)),
                    Child=glass};
                Action layout=()=>{
                    bool visible=contents.Visibility==Visibility.Visible&&contents.ActualHeight>0;
                    edge.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
                    pad.Padding=visible?new Thickness(14,10,14,9):new Thickness(0);
                    wrap.Margin=visible?new Thickness(0,0,0,10):new Thickness(0);
                };
                contents.SizeChanged+=(s,e)=>layout();contents.IsVisibleChanged+=(s,e)=>layout();return wrap;
            };
            var visual=new StackPanel();
            stack.Children.Add(group(visual));
            // Vibrance.
            var vibranceRow=new DockPanel();
            DockPanel.SetDock(vibranceValue,Dock.Right);vibranceRow.Children.Add(vibranceValue);
            vibranceRow.Children.Add(new TextBlock {Text="Vibrance",FontSize=14,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
            visual.Children.Add(colorBox);colorBox.Children.Add(vibranceRow);
            vibrance.ValueChanged+=(s,e)=>
            {
                vibranceValue.Text=Math.Round(vibrance.Value)+"%";
                if(!syncing)shell.PanelSetVibrance(Math.Round(vibrance.Value));
            };
            colorBox.Children.Add(vibrance);
            crosshairToggle=Tool("Crosshair","Crosshair");
            crosshairToggle.Click+=(s,e)=>Act(()=>{shell.PanelToggleCrosshair();Sync();});
            darkToggle=Tool("Night Vision","Visual tools");
            darkToggle.Click+=(s,e)=>Act(()=>{string problem=shell.PanelToggleDark();if(problem!=null)note.Text=problem;Sync();});
            var tools=new System.Windows.Controls.Primitives.UniformGrid {Columns=2};
            crosshairToggle.Margin=new Thickness(0,6,4,4);darkToggle.Margin=new Thickness(4,6,0,4);
            tools.Children.Add(crosshairToggle);tools.Children.Add(darkToggle);visual.Children.Add(tools);
            var stretchBox=new StackPanel {Margin=new Thickness(10,0,10,6)};
            var stretchGroup=new StackPanel();
            var stretchSurface=new Border {CornerRadius=new CornerRadius(11),Child=stretchGroup,
                Margin=new Thickness(0,5,0,5)};
            stretchSummary.Margin=new Thickness(0);
            stretchSummary.Background=Brushes.Transparent;
            Design.SetStill(stretchSummary,true);
            var slide=new TranslateTransform();
            stretchBox.RenderTransform=slide;
            var stretchHeader=new DockPanel();
            stretchArrow.Margin=new Thickness(10,0,0,0);
            DockPanel.SetDock(stretchArrow,Dock.Right);stretchHeader.Children.Add(stretchArrow);
            DockPanel.SetDock(stretchValue,Dock.Right);stretchHeader.Children.Add(stretchValue);
            stretchHeader.Children.Add(new TextBlock {Text="Window stretch",FontSize=14,FontWeight=FontWeights.SemiBold});
            stretch=shell.StretchPicker(()=>windows.SelectedItem as StretchTarget,text=>stretchValue.Text=text,out UpdateResolution);
            var windowRow=new DockPanel {Margin=new Thickness(0,8,0,2)};
            TextSearch.SetTextPath(windows,"Label");
            System.Windows.Automation.AutomationProperties.SetName(windows,"Window to stretch");
            windows.SelectionChanged+=(s,e)=>{if(!syncing)UpdateResolution();};
            windows.DropDownOpened+=(s,e)=>SyncStretch();
            stretchButton.Click+=(s,e)=>ToggleStretch();
            DockPanel.SetDock(stretchButton,Dock.Right);windowRow.Children.Add(stretchButton);windowRow.Children.Add(windows);
            stretchSummary.Content=stretchHeader;
            System.Windows.Automation.AutomationProperties.SetName(stretchSummary,"Window stretch options");
            stretchSummary.Click+=(s,e)=>{
                expanded=!expanded;
                SyncStretch();
                if(expanded&&shell.PanelSettings.Motion&&!shell.PanelSettings.PerformanceMode)
                {
                    var ease=new CubicEase {EasingMode=EasingMode.EaseOut};
                    slide.BeginAnimation(TranslateTransform.YProperty,PlayerBar.Smooth(new DoubleAnimation(-9,0,
                        TimeSpan.FromMilliseconds(230)){EasingFunction=ease,FillBehavior=FillBehavior.Stop}));
                    stretchBox.BeginAnimation(OpacityProperty,PlayerBar.Smooth(new DoubleAnimation(0,1,
                        TimeSpan.FromMilliseconds(190)){EasingFunction=ease,FillBehavior=FillBehavior.Stop}));
                }
            };
            stretchGroup.Children.Add(stretchSummary);
            stretchBox.Children.Add(windowRow);stretchBox.Children.Add(stretch);stretchGroup.Children.Add(stretchBox);
            visual.Children.Add(stretchSurface);
            systemLevel=Level(mixer,"System volume",0,100,v=>SystemVolume.TrySet((float)(v/100)));
            discordLevel=Level(mixer,"Discord volume",0,100,v=>AppVolume.TrySet("Discord.exe",(float)(v/100)));
            stack.Children.Add(group(mixer));
            // The song: cover, title and artist, and the three buttons.
            var music=new StackPanel();
            var songRow=new DockPanel();
            var coverBox=new Grid {Width=52,Height=52,Margin=new Thickness(0,0,12,0),Clip=new RectangleGeometry(new Rect(0,0,52,52),10,10)};
            coverBox.Children.Add(new Border {Background=new SolidColorBrush(Color.FromRgb(40,40,44))});
            var noteIcon=Design.Icon("Music",20);noteIcon.HorizontalAlignment=HorizontalAlignment.Center;noteIcon.VerticalAlignment=VerticalAlignment.Center;noteIcon.Opacity=.5;
            coverBox.Children.Add(noteIcon);coverBox.Children.Add(cover);
            DockPanel.SetDock(coverBox,Dock.Left);songRow.Children.Add(coverBox);
            var words=new StackPanel {VerticalAlignment=VerticalAlignment.Center};words.Children.Add(songTitle);words.Children.Add(songArtist);
            songRow.Children.Add(words);
            music.Children.Add(songRow);
            var buttons=transports=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,10,0,0)};
            Func<string,string,Button> media=(icon,command)=>
            {
                bool center=command=="toggle";
                var b=new Button {Cursor=Cursors.Hand,ToolTip=icon};
                PlayerCore.Frame(b,center?64:52);
                b.Height=44;
                PlayerCore.Motion(b,1.12,.9);
                if(!center)b.Content=Design.Icon(icon,23);
                System.Windows.Automation.AutomationProperties.SetName(b,icon);
                b.Click+=(s,e)=>Transport(command);
                return b;
            };
            buttons.Children.Add(media("Previous","previous"));
            playPause=media("Play","toggle");ShowPlaying(false);buttons.Children.Add(playPause);
            buttons.Children.Add(media("Next","next"));
            music.Children.Add(buttons);
            musicBox=music;
            var audio=new StackPanel();
            audio.Children.Add(music);
            var volumeRow=new DockPanel {Margin=new Thickness(0,0,5,0)};
            PlayerCore.Frame(speaker,26);speaker.Height=26;speaker.Margin=new Thickness(0,0,9,0);
            PlayerCore.Motion(speaker,1.08,.94);
            DockPanel.SetDock(speaker,Dock.Left);volumeRow.Children.Add(speaker);
            musicLevel=new SeekBar {Seekable=true,AlwaysShowHandle=true,UseLayoutRounding=false,Height=26,Visibility=Visibility.Collapsed,Focusable=true};
            System.Windows.Automation.AutomationProperties.SetName(musicLevel,"Music volume");
            speaker.SetBinding(VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=musicLevel});
            speaker.Click+=(s,e)=>{
                if(shell.TestMode||(!string.IsNullOrEmpty(musicSource)&&AppVolume.TryMute(musicSource,!musicMuted)))
                {musicMuted=!musicMuted;ShowSpeaker();}
            };
            ShowSpeaker();
            musicLevel.Preview=musicLevel.Commit=fraction=>{
                if(musicMuted&&(shell.TestMode||AppVolume.TryMute(musicSource,false)))musicMuted=false;
                ShowSpeaker();
                if(!shell.TestMode&&!string.IsNullOrEmpty(musicSource))AppVolume.TrySet(musicSource,(float)fraction);
            };
            musicLevel.KeyDown+=(s,e)=>{
                if(e.Key!=Key.Left&&e.Key!=Key.Right)return;
                double next=Math.Max(0,Math.Min(1,musicLevel.Fraction+(e.Key==Key.Right?.02:-.02)));
                musicLevel.SetFraction(next);musicLevel.Commit(next);e.Handled=true;
            };
            volumeRow.Children.Add(musicLevel);audio.Children.Add(volumeRow);
            var block=new Grid {Background=new SolidColorBrush(Color.FromArgb(15,255,255,255))};
            block.Children.Add(new Border {Background=new SolidColorBrush(Color.FromArgb(52,0,0,0)),RenderTransform=progress,IsHitTestVisible=false});
            block.Children.Add(audio);
            var musicGlass=Design.GlassEdge(14);musicGlass.Visibility=Visibility.Collapsed;block.Children.Add(musicGlass);
            block.SizeChanged+=(s,e)=>block.Clip=new RectangleGeometry(new Rect(e.NewSize),14,14);
            audio.SizeChanged+=(s,e)=>{
                bool visible=audio.ActualHeight>1;
                audio.Margin=visible?new Thickness(14,14,14,10):new Thickness(0);
                musicGlass.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
            };
            stack.Children.Add(block);
            musicTimer.Tick+=(s,e)=>ReadMusic();
            Closed+=(s,e)=>{musicTimer.Stop();musicSession.Changed-=MusicChanged;};
            note.HorizontalAlignment=HorizontalAlignment.Center;stack.Children.Add(note);
            // The glass card.
            var card=new Grid();
            card.Children.Add(new Border {Background=new SolidColorBrush(Color.FromArgb(168,10,10,14)),CornerRadius=new CornerRadius(18),Effect=new System.Windows.Media.Effects.DropShadowEffect {BlurRadius=22,ShadowDepth=4,Opacity=.16,Color=Colors.Black}});
            scroll.Content=stack;
            var body=new DockPanel();
            var handle=DragStrip();DockPanel.SetDock(handle,Dock.Top);body.Children.Add(handle);
            body.Children.Add(new Border {Padding=new Thickness(18,0,18,16),Child=scroll});
            card.Children.Add(Design.Glass(body,18));
            SizeChanged+=(s,e)=>PlacePanel(false);
            Content=new Border {Padding=new Thickness(20),Child=new Border {Child=card,RenderTransform=slide}};
            KeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;CloseBack();}};
            // A click anywhere else (back into the game) puts it away.
            // (Not while one of its own buttons is doing something: turning the crosshair on opens its window, which takes the focus for a moment.)
            Deactivated+=(s,e)=>{if(IsOpen&&!closingBack&&!acting)PutAway();};
        }
        // Open means shown and not on its way out.
        public bool IsOpen{get{return IsVisible&&!hiding;}}
        bool hiding;int hideRound;
        // Puts the panel away: it fades out, and is hidden only once a fully clear frame of it has been drawn.
        // A see-through window that is shown again first puts up the last picture it drew, so hiding it while it was still fully visible
        // made the old panel flash up for a moment on the next open before the fade-in started (it looked like it opened twice).
        void PutAway()
        {
            if(!IsVisible||hiding)return;
            musicSession.Changed-=MusicChanged;musicTimer.Stop();openRound++;holdPlayUntil=DateTime.MinValue;
            hiding=true;
            int round=++hideRound;
            var fade=new DoubleAnimation(0,TimeSpan.FromMilliseconds(90));
            fade.Completed+=(s,e)=>
            {
                if(!hiding||round!=hideRound)return;
                int frames=0;
                EventHandler tick=null;
                tick=(s2,e2)=>
                {
                    if(++frames<4&&hiding&&round==hideRound)return;
                    CompositionTarget.Rendering-=tick;
                    if(hiding&&round==hideRound){hiding=false;Hide();}
                };
                CompositionTarget.Rendering+=tick;
            };
            BeginAnimation(OpacityProperty,fade);
        }
        // Runs one of the panel's actions; whatever window it opens may take the focus for a moment, so the panel stays and takes it back.
        async void Act(Action action)
        {
            acting=true;
            try{action();}
            catch(Exception){}
            await System.Threading.Tasks.Task.Delay(250);
            acting=false;
            if(IsOpen){Activate();Topmost=false;Topmost=true;}
        }
        [StructLayout(LayoutKind.Sequential)]
        struct PanelRect {public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out PanelRect rect);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        bool movingPanel,positioning;
        internal static System.Drawing.Point FitPanel(System.Drawing.Rectangle area,int x,int y,int width,int height)
        {
            return new System.Drawing.Point(Math.Max(area.Left,Math.Min(x,area.Right-width)),
                Math.Max(area.Top,Math.Min(y,area.Bottom-height)));
        }
        // Persist native desktop pixels, including negative coordinates on secondary displays.
        void PlacePanel(bool save)
        {
            if(positioning||movingPanel||!IsOpen||shell.TestMode)return;
            var prefs=shell.PanelSettings;
            if(!save&&!prefs.PanelPositioned)return;
            var handle=new WindowInteropHelper(this).Handle;
            PanelRect bounds;
            if(!GetWindowRect(handle,out bounds))return;
            int x=save?bounds.Left:prefs.PanelX,y=save?bounds.Top:prefs.PanelY;
            int width=bounds.Right-bounds.Left,height=bounds.Bottom-bounds.Top;
            var area=System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(x,y,width,height)).WorkingArea;
            var p=FitPanel(area,x,y,width,height);
            positioning=true;
            try
            {
                if(bounds.Left!=p.X||bounds.Top!=p.Y)SetWindowPos(handle,IntPtr.Zero,p.X,p.Y,0,0,0x15);
                var source=PresentationSource.FromVisual(this);
                if(source!=null)scroll.MaxHeight=Math.Max(120,area.Height/source.CompositionTarget.TransformToDevice.M22-106);
                if(save)shell.RememberPanel(p.X,p.Y);
            }
            finally{positioning=false;}
        }
        FrameworkElement DragStrip()
        {
            var grip=new Border {Width=44,Height=4,CornerRadius=new CornerRadius(2),Background=Brushes.White,Opacity=.38};
            var strip=new Grid {Height=26,Cursor=Cursors.SizeAll,Background=Brushes.Transparent};
            strip.Children.Add(grip);
            System.Windows.Automation.AutomationProperties.SetName(strip,"Move Quick Panel");
            strip.MouseEnter+=(s,e)=>grip.Opacity=.85;
            strip.MouseLeave+=(s,e)=>grip.Opacity=.38;
            strip.MouseLeftButtonDown+=(s,e)=>{
                if(shell.TestMode||e.LeftButton!=MouseButtonState.Pressed)return;
                e.Handled=true;movingPanel=true;
                try{DragMove();}
                finally{movingPanel=false;}
                PlacePanel(true);
            };
            return strip;
        }
        // Builds the window once, off screen and invisible, so the first time it is opened in a game it comes up at once.
        public void Prepare()
        {
            Opacity=0;Left=-32000;Top=-32000;ShowActivated=false;
            Show();UpdateLayout();Hide();
            ShowActivated=true;
        }
        // Shows the panel at the right side of the main display and takes the keyboard and mouse; the window that had them is remembered.
        // Its size is known before it shows, so it appears in its place in one go (it used to show, then jump there, which looked like it opened twice).
        public void Open()
        {
            openRound++;hasLiveTrack=false;liveTrack=null;
            returnTo=GetForegroundWindow();
            Sync();
            transports.IsEnabled=shell.TestMode;
            note.Text=shell.PanelSettings.PanelKey==0?"Esc to close  ·  Bind a shortcut on Home":"Press "+shell.PanelKeyText+" or Esc to close.";
            var area=SystemParameters.WorkArea;
            scroll.MaxHeight=Math.Max(120,area.Height-106);scroll.ScrollToTop();
            var content=(FrameworkElement)Content;
            content.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            var size=content.DesiredSize;
            if(!shell.PanelSettings.PanelPositioned){Left=area.Right-size.Width-8;Top=area.Top+Math.Max(0,(area.Height-size.Height)/2);}
            // Pressed again while it was still fading out: it simply comes back from where it is.
            if(hiding){hiding=false;hideRound++;}
            else if(!IsVisible)
            {
                BeginAnimation(OpacityProperty,null);Opacity=0;
                slide.BeginAnimation(TranslateTransform.XProperty,null);slide.X=18;
                Show();
            }
            PlacePanel(false);
            Activate();
            if(!shell.TestMode){musicSession.Changed+=MusicChanged;musicTimer.Start();ReadMusic();}
            BeginAnimation(OpacityProperty,new DoubleAnimation(1,TimeSpan.FromMilliseconds(130)));
            slide.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(0,TimeSpan.FromMilliseconds(180)){EasingFunction=new CubicEase {EasingMode=EasingMode.EaseOut}});
        }
        // Puts the panel away and gives the game back the keyboard and mouse at once (the fade-out happens over the game).
        public void CloseBack()
        {
            if(!IsOpen)return;
            closingBack=true;
            PutAway();
            if(returnTo!=IntPtr.Zero)SetForegroundWindow(returnTo);
            closingBack=false;
        }
        void Sync()
        {
            syncing=true;
            try
            {
                var prefs=shell.PanelSettings;
                profiles.Visibility=prefs.PanelProfiles?Visibility.Visible:Visibility.Collapsed;
                var names=new[]{"Desktop"}.Concat(prefs.Profiles.Select(p=>p.Name)).ToArray();
                if(profiles.ItemsSource==null||!profiles.Items.Cast<string>().SequenceEqual(names))profiles.ItemsSource=names;
                profiles.SelectedItem=shell.PanelProfile;
                colorBox.Visibility=prefs.PanelColor?Visibility.Visible:Visibility.Collapsed;
                darkToggle.Visibility=crosshairToggle.Visibility=prefs.PanelTools?Visibility.Visible:Visibility.Collapsed;
                SyncStretch(!IsOpen);
                vibrance.Value=shell.PanelVibrance;vibranceValue.Text=Math.Round(shell.PanelVibrance)+"%";
                crosshairToggle.IsChecked=shell.PanelCrosshairOn;
                darkToggle.IsChecked=shell.PanelDarkOn;                string game=shell.PanelGame;
                gameLine.Visibility=string.IsNullOrWhiteSpace(game)?Visibility.Collapsed:Visibility.Visible;
                gameLine.Text="Playing "+StretchTarget.CleanName(game);
                var track=hasLiveTrack?liveTrack:shell.PanelTrack;
                SyncMixer(track);ShowMusic(track);
            }
            finally{syncing=false;}
        }
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr window);
    }
}
