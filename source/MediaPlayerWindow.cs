using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Lucent
{
    // The mini player: a small floating card over the colors of the cover. It has two views, the player alone and the player with lyrics, and each
    // view remembers the size it was given. Everything inside scales with the width of the window, so it can be as small or as large as wanted.
    // No Owner: an owned window would disappear whenever the main window is minimized or sent to the tray.
    internal sealed class MediaPlayerWindow:Window
    {
        // Sizes are given for a window 400 wide; a wider or narrower window scales everything by the same factor.
        internal const double BaseWidth=400,CompactHeight=176,LyricsHeight=580,MinScale=.75,MaxScale=3;
        internal readonly PlayerCore Core;
        internal readonly FlowingBackdrop Backdrop=FlowingBackdrop.ForPlayers();
        internal readonly VolumeControl Volume;
        // Closed, the lyrics are hidden in a row of no height but stay laid out at the window's width, so opening them only has to draw them.
        internal readonly LyricsView Lyrics=new LyricsView {Visibility=Visibility.Hidden};
        readonly Preferences preferences;
        readonly bool testMode;
        readonly FloatingPlayerClose closing;
        readonly TranslateTransform rise=new TranslateTransform();
        readonly ScaleTransform zoom=new ScaleTransform();
        readonly ScaleTransform scale=new ScaleTransform(1,1);
        readonly Grid face=new Grid();
        readonly Grid page=new Grid();
        readonly RowDefinition lyricsRow=new RowDefinition {Height=new GridLength(0)};
        readonly Grid art=new Grid {Width=64,Height=64,Background=new SolidColorBrush(Color.FromRgb(38,38,41)),RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform(1,1)};
        readonly StackPanel labels=new StackPanel {VerticalAlignment=VerticalAlignment.Center,RenderTransform=new TranslateTransform()};
        readonly SeekBar seek=new SeekBar();
        readonly TextBlock elapsed=new TextBlock {FontSize=12,FontWeight=FontWeights.Medium,Text="0:00",VerticalAlignment=VerticalAlignment.Center};
        readonly TextBlock remaining=new TextBlock {FontSize=12,FontWeight=FontWeights.Medium,Text="0:00",TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
        readonly Grid seekRow=new Grid();
        readonly Grid controls=new Grid();
        readonly StackPanel windowButtons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,8,10,0)};
        readonly DispatcherTimer idleTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(400)};
        Button lyricsButton;
        Grid lyricsFace;
        string lyricsSong;
        bool lyricsPending;Action lyricsArrived;
        int lyricsToken,shownElapsed=-1,shownLength=-1;
        bool lyricsOn,animating,faded;
        bool sizingByHand,tuckMoving;
        DateTime lastActive=DateTime.UtcNow;
        // Set by the app so a change is saved.
        internal Action Changed=()=>{};
        // Tests put the window somewhere else than where the user's setting would.
        internal Point? StartAt;
        // Opens the mini player settings in Lucent. Set by the app.
        internal Action ShowAppSettings=()=>{};
        // 0 is everything showing, 1 is only the cover and the title: the progress bar and the buttons have left and the window has shrunk by their height.
        const double TuckRows=88;
        public static readonly DependencyProperty TuckProperty=DependencyProperty.Register("Tuck",typeof(double),typeof(MediaPlayerWindow),new PropertyMetadata(0d,(d,e)=>((MediaPlayerWindow)d).ApplyTuck()));
        double Tuck {get{return (double)GetValue(TuckProperty);}set{SetValue(TuckProperty,value);}}
        double tuckBaseHeight;
        bool tucking;
        internal double TuckAmount {get{return Tuck;}}
        void ApplyTuck()
        {
            double f=Math.Max(0,Math.Min(1,Tuck));
            page.RowDefinitions[2].Height=new GridLength(30*(1-f));
            page.RowDefinitions[3].Height=new GridLength(58*(1-f));
            // The controls arrive a little after the window has made room for them, and leave a little before it closes.
            double fade=Math.Max(0,Math.Min(1,(1-f-.15)/.85));
            seekRow.Opacity=controls.Opacity=windowButtons.Opacity=fade;
            seekRow.IsHitTestVisible=controls.IsHitTestVisible=windowButtons.IsHitTestVisible=f<.5;
            if(animating||!IsInitialized||ActualWidth<=0)return;
            double s=Scale;
            double height=Math.Round(lyricsOn?(tuckBaseHeight>0?tuckBaseHeight:ActualHeight)-TuckRows*f*s:(CompactHeight-TuckRows*f)*s);
            if(Math.Abs(Height-height)<.5)return;
            tucking=true;Height=height;tucking=false;
        }

        internal double Scale {get{return scale.ScaleX;}}
        internal bool LyricsMode {get{return lyricsOn;}}
        internal bool ControlsFaded {get{return faded;}}
        internal bool Resizing {get{return animating;}}
        internal SeekBar Seek {get{return seek;}}

        public MediaPlayerWindow(Window owner,Preferences preferences,bool testMode)
        {
            this.preferences=preferences??new Preferences();
            this.testMode=testMode;
            Core=new PlayerCore(this,testMode) {artworkPixels=256,showProgress=ShowProgress,showNote=note=>labels.ToolTip=note,trackChanged=TrackChanged,artworkChanged=ArtworkChanged};
            Volume=new VolumeControl(testMode,18,64);
            Volume.Source=()=>Core.Source;
            closing=new FloatingPlayerClose(this);
            Title="Lucent · Mini player";
            if(testMode){WindowStartupLocation=WindowStartupLocation.Manual;Left=-20000;Top=-20000;ShowActivated=false;}
            // The mini player always opens without lyrics (they are switched on from its own button).
            lyricsOn=false;
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.CanResize;
            ShowInTaskbar=false;
            Topmost=preferences==null||preferences.PlayerAlwaysOnTop;
            Foreground=Brushes.White;
            FontFamily=Design.Font;
            Resources=owner.Resources;
            UseLayoutRounding=true;
            Design.SetStill(this,true);
            SmoothText.SetCrisp(this,true);
            Background=new SolidColorBrush(Color.FromRgb(13,13,16));
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
            TextOptions.SetTextHintingMode(this,TextHintingMode.Auto);
            WindowChrome.SetWindowChrome(this,new WindowChrome {CaptionHeight=0,ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0)});
            SourceInitialized+=(s,e)=>
            {
                if(!testMode)PlaceAtPreferredPosition();
                WindowEdges.Round(this);
                var source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
                if(source!=null)source.AddHook(KeepShape);
            };
            Build();
            ApplyStyle();
            if(lyricsOn){lyricsRow.Height=new GridLength(1,GridUnitType.Star);Lyrics.Visibility=Visibility.Visible;}
            SetSize(DefaultSize(lyricsOn));
            ApplyLimits();
            SizeChanged+=(s,e)=>OnSized();
            // Buttons consume their own presses, so the empty parts of the player drag it. The lyrics are left alone so a line can be clicked.
            MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed&&!IsInside(e.OriginalSource as DependencyObject,Lyrics))DragMove();};
            MouseRightButtonUp+=(s,e)=>{e.Handled=true;ShowNativeMenu(e.GetPosition(this));};
            PreviewMouseMove+=(s,e)=>Wake();
            PreviewMouseDown+=(s,e)=>Wake();
            PreviewKeyDown+=(s,e)=>
            {
                Wake();
                if(e.Key!=Key.Escape)return;
                e.Handled=true;
                Close();
            };
            idleTimer.Tick+=(s,e)=>TickIdle(DateTime.UtcNow);
            Loaded+=async(s,e)=>
            {
                if(testMode)return;
                AnimateEntry();
                idleTimer.Start();
                await Core.Start();
            };
            StateChanged+=(s,e)=>Core.UpdateProgressFrames();
            Closed+=(s,e)=>{idleTimer.Stop();Core.Stop();};
        }

        internal void AnimateEntry()
        {
            if(!preferences.Motion||preferences.PerformanceMode)return;
            var motion=new TransformGroup();
            motion.Children.Add(zoom);motion.Children.Add(rise);
            face.RenderTransformOrigin=new Point(.5,.65);
            face.RenderTransform=motion;
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            Func<double,double,int,DoubleAnimation> tween=(from,to,ms)=>PlayerBar.Smooth(
                new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
            var size=tween(.955,1,280);
            var slide=tween(10,0,280);
            var fade=tween(0,1,190);
            face.Opacity=1;
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty,size);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty,size);
            face.BeginAnimation(OpacityProperty,fade);
            rise.BeginAnimation(TranslateTransform.YProperty,slide);
        }

        // ---- Building the window
        void Build()
        {
            var root=new Grid {Background=Background,ClipToBounds=true};
            root.Children.Add(Backdrop);
            face.LayoutTransform=scale;
            face.Opacity=testMode||preferences.PerformanceMode||!preferences.Motion?1:0;
            root.Children.Add(face);
            Content=root;
            Backdrop.Lively=true;Backdrop.Speed=preferences.MiniBackdropSpeed*2;   // the small player drifts livelier than the big one

            page.RowDefinitions.Add(new RowDefinition {Height=new GridLength(88)});
            page.RowDefinitions.Add(lyricsRow);
            page.RowDefinitions.Add(new RowDefinition {Height=new GridLength(30)});
            page.RowDefinitions.Add(new RowDefinition {Height=new GridLength(58)});
            face.Children.Add(page);

            // The cover, with the title and the artist centered beside it.
            // The same room on the left, top and bottom of the cover, so it sits in the middle of its row, also when everything below has hidden.
            var header=new Grid {Margin=new Thickness(12,12,12,12),Background=Brushes.Transparent};
            header.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            header.ColumnDefinitions.Add(new ColumnDefinition());
            art.Children.Add(Design.Icon("Music",26));
            art.Children.Add(Core.artwork);
            art.Clip=new RectangleGeometry(new Rect(0,0,64,64),12,12);
            header.Children.Add(art);
            Core.title.FontSize=16;Core.title.FontWeight=FontWeights.Bold;Core.title.FontFamily=Design.DisplayFont;Core.title.TextAlignment=TextAlignment.Center;
            Core.artist.FontSize=13;Core.artist.FontWeight=FontWeights.Medium;Core.artist.TextAlignment=TextAlignment.Center;
            Core.artist.Foreground=new SolidColorBrush(Color.FromArgb(190,255,255,255));Core.artist.Margin=new Thickness(0,3,0,0);
            labels.Children.Add(Core.title);labels.Children.Add(Core.artist);
            // Equal room on both sides, so the text is centered in the window and clear of the buttons in the corner.
            labels.Margin=new Thickness(8,0,72,0);
            Grid.SetColumn(labels,1);header.Children.Add(labels);
            Grid.SetRow(header,0);page.Children.Add(header);

            Lyrics.Margin=new Thickness(14,2,14,0);
            Lyrics.RenderTransform=lyricsRise;
            Lyrics.Seek=seconds=>{shownElapsed=-1;var ignored=Core.Seek(seconds);};
            Grid.SetRow(Lyrics,1);page.Children.Add(Lyrics);

            seek.Margin=new Thickness(8,0,8,0);
            seek.Preview=fraction=>elapsed.Text=Time((int)(fraction*Core.progressLength));
            seek.Commit=async fraction=>{shownElapsed=-1;await Core.Seek(fraction*Core.progressLength);};
            elapsed.Foreground=remaining.Foreground=new SolidColorBrush(Color.FromArgb(180,255,255,255));
            seekRow.Margin=new Thickness(20,0,20,0);
            seekRow.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(40)});
            seekRow.ColumnDefinitions.Add(new ColumnDefinition());
            seekRow.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(48)});
            seekRow.Children.Add(elapsed);
            Grid.SetColumn(seek,1);seekRow.Children.Add(seek);
            Grid.SetColumn(remaining,2);seekRow.Children.Add(remaining);
            Grid.SetRow(seekRow,2);page.Children.Add(seekRow);

            // Volume on the left, the transport in the middle, the lyrics and settings on the right.
            Core.ConfigureTransport(40,20,42,24);
            var transport=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            Core.previous.Margin=Core.next.Margin=new Thickness(10,0,10,0);
            transport.Children.Add(Core.previous);transport.Children.Add(Core.play);transport.Children.Add(Core.next);
            controls.Margin=new Thickness(14,0,14,6);
            controls.ColumnDefinitions.Add(new ColumnDefinition());
            controls.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            controls.ColumnDefinitions.Add(new ColumnDefinition());
            Volume.HorizontalAlignment=HorizontalAlignment.Left;
            controls.Children.Add(Volume);
            Grid.SetColumn(transport,1);controls.Children.Add(transport);
            var right=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            lyricsButton=new Button();
            PlayerCore.Frame(lyricsButton,32);
            lyricsFace=new Grid {Opacity=PlayerCore.IdleInk};
            var lyricsIcon=Design.Icon("Lyrics",18);
            lyricsFace.Children.Add(lyricsIcon);
            lyricsButton.Content=lyricsFace;
            PlayerCore.Motion(lyricsButton,1.14,.86);
            lyricsButton.MouseLeave+=(s,e)=>{if(lyricsOn)Design.Animate(lyricsFace,OpacityProperty,lyricsFace.Opacity,1,170);};
            System.Windows.Automation.AutomationProperties.SetName(lyricsButton,"Lyrics");
            lyricsButton.Click+=(s,e)=>ToggleLyrics();
            var more=IconButton("Settings","Settings",17,32);
            more.Click+=(s,e)=>ShowAppSettings();
            // Lyrics only, over the whole screen.
            var fullButton=IconButton("Fullscreen","Lyrics in full screen",16,32);
            fullButton.ToolTip="Lyrics in full screen";
            fullButton.Click+=(s,e)=>FullscreenLyrics.Toggle(this);
            right.Children.Add(lyricsButton);right.Children.Add(fullButton);right.Children.Add(more);
            Grid.SetColumn(right,2);controls.Children.Add(right);
            Grid.SetRow(controls,3);page.Children.Add(controls);
            ShowLyricsButton();

            // Close. Keeping the player on top is a setting of Lucent (Settings, General), on by default.
            // The same close button as the Lucent window, with the same hover.
            var close=Design.WindowButton((Style)Resources["ChromeAction"],"Close",Close);
            close.ToolTip=null;
            windowButtons.Children.Add(close);
            face.Children.Add(windowButtons);
            ApplyTuck();
        }        static Button IconButton(string symbol,string name,double size,double width)
        {
            var button=new Button {Content=Design.Icon(symbol,size)};
            PlayerCore.Frame(button,width);
            ((UIElement)button.Content).Opacity=PlayerCore.IdleInk;
            PlayerCore.Motion(button,1.14,.86);
            System.Windows.Automation.AutomationProperties.SetName(button,name);
            return button;
        }
        static bool IsInside(DependencyObject element,DependencyObject ancestor)
        {
            while(element!=null)
            {
                if(ReferenceEquals(element,ancestor))return true;
                element=element is Visual||element is System.Windows.Media.Media3D.Visual3D?VisualTreeHelper.GetParent(element):LogicalTreeHelper.GetParent(element);
            }
            return false;
        }

        // ---- Keeping the shape: the player alone keeps its proportions while it is dragged larger or smaller.
        [StructLayout(LayoutKind.Sequential)]struct Box{public int Left,Top,Right,Bottom;}
        IntPtr KeepShape(IntPtr window,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
        {
            if(message==0x0231){sizingByHand=true;UpdateBackdropHold();}
            else if(message==0x0232){sizingByHand=false;UpdateBackdropHold();OnSized();}
            if(message!=0x0214||lyricsOn||animating||Tuck>.001)return IntPtr.Zero;
            var box=(Box)Marshal.PtrToStructure(lParam,typeof(Box));
            double ratio=BaseWidth/CompactHeight;
            int edge=wParam.ToInt32(),width=box.Right-box.Left,height=box.Bottom-box.Top;
            if(edge==3||edge==6)box.Right=box.Left+(int)Math.Round(height*ratio);
            else
            {
                int fitted=(int)Math.Round(width/ratio);
                if(edge==4||edge==5)box.Top=box.Bottom-fitted;else box.Bottom=box.Top+fitted;
            }
            Marshal.StructureToPtr(box,lParam,false);
            handled=true;
            return new IntPtr(1);
        }
        static double ScaleFor(double width){return Math.Max(MinScale,Math.Min(MaxScale,width/BaseWidth));}
        internal Size DefaultSize(bool lyrics)
        {
            if(lyrics)
            {
                double width=preferences.MiniLyricsWidth>0?preferences.MiniLyricsWidth:BaseWidth;
                return new Size(width,preferences.MiniLyricsHeight>0?preferences.MiniLyricsHeight:Math.Round(width*LyricsHeight/BaseWidth));
            }
            double compact=preferences.MiniCompactWidth>0?preferences.MiniCompactWidth:BaseWidth;
            return new Size(compact,Math.Round(CompactHeight*ScaleFor(compact)));
        }
        void SetSize(Size size){Width=size.Width;Height=size.Height;}
        // The lyrics open (and close) at the width the window has now, and only the height changes, so a window that was made big just grows downward instead of
        // turning into a different, narrower window (that change of width and height together was what lagged so much at big sizes).
        Size LyricsSizeFor(double width)
        {
            double ratio=preferences.MiniLyricsWidth>0&&preferences.MiniLyricsHeight>0?preferences.MiniLyricsHeight/preferences.MiniLyricsWidth:LyricsHeight/BaseWidth;
            double scale=ScaleFor(width),height=Math.Round(width*ratio);
            var area=SystemParameters.WorkArea;
            height=Math.Max(Math.Round(420*scale),Math.Min(height,area.Height-60));
            return new Size(Math.Round(width),height);
        }
        // The limits of the view that is showing. While the window is moving between views they are opened wide.
        void ApplyLimits()
        {
            MinWidth=BaseWidth*MinScale;MaxWidth=BaseWidth*MaxScale;
            if(lyricsOn){MinHeight=420*MinScale-TuckRows;MaxHeight=2400;}
            else{MinHeight=(CompactHeight-TuckRows)*MinScale;MaxHeight=CompactHeight*MaxScale;}
        }
        void OnSized()
        {
            double factor=ScaleFor(ActualWidth);
            if(scale.ScaleX!=factor)scale.ScaleX=scale.ScaleY=factor;
            if(animating||tuckMoving||tucking)return;
            double wanted=lyricsOn?Math.Max(ActualHeight,(420-TuckRows*Tuck)*factor):(CompactHeight-TuckRows*Tuck)*factor;
            // While it is dragged by hand, Windows is told the shape (above); it is settled when the drag ends.
            if(!sizingByHand&&Math.Abs(ActualHeight-wanted)>1){animating=true;Height=Math.Round(wanted);animating=false;}
            if(!IsLoaded||Tuck>.001||sizingByHand)return;
            // Each view remembers the size it was given. A size that is already the default is not a choice, so it is not stored.
            var normal=DefaultSize(lyricsOn);
            if(Math.Abs(ActualWidth-normal.Width)<1.5&&Math.Abs(ActualHeight-normal.Height)<1.5)return;
            if(lyricsOn){preferences.MiniLyricsWidth=Math.Round(ActualWidth);preferences.MiniLyricsHeight=Math.Round(ActualHeight);}
            else preferences.MiniCompactWidth=Math.Round(ActualWidth);
            Changed();
        }
        // Moves to a new size, keeping the top left corner where it is unless the bottom would leave the screen.
        int resizeMotion;
        void ResizeTo(Size target,bool animate)
        {
            int motion=++resizeMotion;
            bool glide=animate&&IsVisible&&!testMode&&!preferences.PerformanceMode;
            var area=SystemParameters.WorkArea;
            double top=testMode?Top:Math.Max(area.Top,Math.Min(Top,area.Bottom-target.Height));
            double fromTop=Top,fromHeight=ActualHeight;
            animating=true;
            // A drawer and an idle tuck both control the window height. Start the drawer with the window where it is.
            tuckMotion++;
            tuckMoving=faded=false;
            Tuck=0;
            BeginAnimation(TuckProperty,null);
            MinWidth=100;MaxWidth=4000;MinHeight=60;MaxHeight=4000;
            Action finish=()=>
            {
                if(motion!=resizeMotion)return;
                Width=target.Width;Height=target.Height;if(!testMode)Top=top;
                BeginAnimation(HeightProperty,null);BeginAnimation(TopProperty,null);
                if(lyricsOn)lyricsRow.Height=new GridLength(1,GridUnitType.Star);
                ApplyLimits();
                animating=false;
                UpdateBackdropHold();
                Lyrics.Thaw();
                // Lyrics that arrived while the window was moving are put in now, so laying them out did not hold up a step of the glide.
                var arrived=lyricsArrived;lyricsArrived=null;if(arrived!=null)arrived();
                if(lyricsOn&&Lyrics.Visibility!=Visibility.Visible)RevealLyrics(glide);
            };
            if(!glide){finish();return;}
            // Keep the lyrics at their final layout so the growing window only uncovers the row.
            if(lyricsOn)lyricsRow.Height=new GridLength(Math.Max(100,target.Height/ScaleFor(target.Width)-CompactHeight));
            Lyrics.Frozen=true;UpdateBackdropHold();
            var ease=new CubicEase {EasingMode=EasingMode.EaseOut};
            var grow=new DoubleAnimation(fromHeight,target.Height,TimeSpan.FromMilliseconds(220)){EasingFunction=ease};
            grow.Completed+=(s,e)=>finish();
            // The width changes at once and only the height glides, like a drawer: resizing in both directions at every step lagged, most of all when the window
            // had been made bigger first and had to change its width to open the lyrics.
            Width=target.Width;
            // The glide starts at once, on the click: nothing heavy happens first (the lyrics themselves only come in when the window has arrived).
            BeginAnimation(TopProperty,new DoubleAnimation(fromTop,top,TimeSpan.FromMilliseconds(220)){EasingFunction=ease});
            BeginAnimation(HeightProperty,grow);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if(!e.Cancel&&!testMode&&preferences.Motion&&!preferences.PerformanceMode)
                e.Cancel=BeginDismissal();
        }
        internal bool BeginDismissal(){return closing.Begin(PauseForClose,true);}
        internal void CloseImmediately(){closing.CloseImmediately();}
        void PauseForClose()
        {
            // Hold the current entry frame. The compositor fades the whole window,
            // including the artwork and background, without rescaling its layout.
            foreach(var axis in new[]{ScaleTransform.ScaleXProperty,ScaleTransform.ScaleYProperty})
            {
                zoom.SetValue(axis,zoom.GetValue(axis));
                zoom.BeginAnimation(axis,null);
            }
            rise.Y=rise.Y;
            rise.BeginAnimation(TranslateTransform.YProperty,null);
            face.Opacity=face.Opacity;
            face.BeginAnimation(OpacityProperty,null);
            idleTimer.Stop();
            Core.Stop();
            Backdrop.Hold(true);
            resizeMotion++;
            tuckMotion++;
            lyricsToken++;
            if(animating)
            {
                Height=ActualHeight;
                SetValue(TopProperty,GetValue(TopProperty));
                BeginAnimation(HeightProperty,null);
                BeginAnimation(TopProperty,null);
            }
            if(tuckMoving)
            {
                SetValue(TuckProperty,GetValue(TuckProperty));
                BeginAnimation(TuckProperty,null);
            }
        }

        // ---- Lyrics
        void ShowLyricsButton()
        {
            // On, the icon is fully lit and glows; off, it is dim.
            lyricsFace.Opacity=lyricsOn?1:PlayerCore.IdleInk;
            lyricsFace.Effect=lyricsOn?new System.Windows.Media.Effects.DropShadowEffect {Color=Colors.White,BlurRadius=12,ShadowDepth=0,Opacity=.8}:null;
        }
        internal void ToggleLyrics()
        {
            lyricsOn=!lyricsOn;preferences.ShowLyrics=lyricsOn;Changed();
            ShowLyricsButton();
            // The lyrics of the song are kept while they are closed, so opening them again for the same song builds nothing. Only a search still on its way is dropped.
            double width=ActualWidth>0?ActualWidth:Width;
            if(lyricsOn)
            {
                ResizeTo(LyricsSizeFor(width),true);
                LoadLyrics();
                Lyrics.Update(Core.progressValue,Core.Track!=null&&Core.Track.Playing);
            }
            else
            {
                if(lyricsPending){lyricsToken++;lyricsSong=null;lyricsPending=false;lyricsArrived=null;}
                Lyrics.Visibility=Visibility.Hidden;
                Lyrics.BeginAnimation(OpacityProperty,null);
                lyricsRise.BeginAnimation(TranslateTransform.YProperty,null);
                lyricsRow.Height=new GridLength(0);
                ResizeTo(new Size(Math.Round(width),Math.Round(CompactHeight*ScaleFor(width))),true);
            }
        }
        readonly TranslateTransform lyricsRise=new TranslateTransform();
        void RevealLyrics(bool animate)
        {
            Lyrics.Visibility=Visibility.Visible;
            if(!animate)return;
            var ease=new CubicEase {EasingMode=EasingMode.EaseOut};
            Lyrics.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(170)){EasingFunction=ease});
            lyricsRise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(10,0,TimeSpan.FromMilliseconds(200)){EasingFunction=ease});
        }
        // Looks the playing song up once per song, and only while lyrics are switched on. Tests never go online.
        void LoadLyrics()
        {
            if(!lyricsOn)return;
            var track=Core.Track;
            if(track==null||string.IsNullOrEmpty(track.Title))
            {
                if(lyricsSong==null){Lyrics.ShowMessage("Nothing playing");return;}
                lyricsSong=null;lyricsToken++;
                Lyrics.ShowMessage("Nothing playing");
                return;
            }
            string song=track.Source+"|"+track.Title+"|"+track.Artist;
            if(song==lyricsSong)return;
            lyricsSong=song;
            int token=++lyricsToken;lyricsPending=true;lyricsArrived=null;
            Lyrics.ShowMessage("Looking for lyrics…");
            if(testMode)return;
            string title=track.Title,artist=track.Artist;double length=track.Duration;
            Task.Run(()=>LyricsService.Find(title,artist,length)).ContinueWith(task=>
            {
                var result=task.Status==TaskStatus.RanToCompletion?task.Result:null;
                Dispatcher.BeginInvoke(new Action(()=>
                {
                    if(token!=lyricsToken||!lyricsOn)return;
                    lyricsPending=false;
                    Action put=()=>{if(token!=lyricsToken)return;Lyrics.SetLyrics(result);Lyrics.Update(Core.progressValue,Core.Track!=null&&Core.Track.Playing);};
                    if(animating)lyricsArrived=put;else put();
                }));
            });
        }
        void ApplyStyle(){Lyrics.SetStyle(preferences.MiniLyricsSize,preferences.MiniCenterLyrics);}

        // ---- Settings are in Lucent (Settings, Mini Player); these two are what they call.
        internal void ResetSizes()
        {
            preferences.MiniCompactWidth=preferences.MiniLyricsWidth=preferences.MiniLyricsHeight=0;
            Changed();
            ResizeTo(DefaultSize(lyricsOn),true);
        }
        // The settings changed while the player is open.
        internal void RefreshFromPreferences()
        {
            Backdrop.Speed=preferences.MiniBackdropSpeed*2;
            Backdrop.SetActive(Core.Track!=null&&!preferences.PerformanceMode);
            ApplyStyle();
            Wake();
        }
        // ---- Hiding the controls while idle
        internal void Wake(){lastActive=DateTime.UtcNow;if(faded&&!animating)ApplyChromeFade(false);}
        bool HideWanted{get{return lyricsOn?preferences.MiniHideLyrics:preferences.MiniHideCompact;}}
        // The timer calls this with the time now; tests call it with a later time.
        internal void TickIdle(DateTime now)
        {
            if(animating||sizingByHand)return;
            bool idle=HideWanted&&!seek.Dragging&&now-lastActive>TimeSpan.FromSeconds(3);
            if(idle!=faded)ApplyChromeFade(idle);
        }
        int tuckMotion;
        void UpdateBackdropHold(){Backdrop.Hold(animating||tuckMoving||sizingByHand);}
        void ApplyChromeFade(bool hide)
        {
            faded=hide;
            if(hide&&Tuck<.001)tuckBaseHeight=ActualHeight;
            int turn=++tuckMotion;
            double from=Tuck,target=hide?1:0;
            Action finish=()=>
            {
                if(turn!=tuckMotion)return;
                Tuck=target;
                BeginAnimation(TuckProperty,null);
                tuckMoving=false;
                UpdateBackdropHold();
            };
            if(testMode||!IsVisible||preferences.PerformanceMode){finish();return;}
            // Growing back is gentler than leaving, and the drifting colors rest while the window changes size, so every frame goes to the resize.
            var motion=new DoubleAnimation(from,target,TimeSpan.FromMilliseconds(hide?420:380)){EasingFunction=new QuinticEase {EasingMode=hide?EasingMode.EaseInOut:EasingMode.EaseOut}};
            tuckMoving=true;
            UpdateBackdropHold();
            motion.Completed+=(s,e)=>finish();
            BeginAnimation(TuckProperty,motion);
        }        internal void SetOnTop(bool on){Topmost=on;}

        internal void SetTrack(MediaTrack track){Core.SetTrack(track);}
        internal void PlaceAtPreferredPosition()
        {
            if(StartAt.HasValue){Left=StartAt.Value.X;Top=StartAt.Value.Y;return;}
            var area=SystemParameters.WorkArea;
            string position=preferences.PlayerPosition;
            Left=position=="Left"?area.Left+20:position=="Right"?area.Right-Width-20:area.Left+(area.Width-Width)/2;
            Top=area.Top+20;
        }
        void ShowProgress()
        {
            if(lyricsOn)
            {
                var playing=Core.Track;
                if(playing==null?lyricsSong!=null:(playing.Source+"|"+playing.Title+"|"+playing.Artist)!=lyricsSong)LoadLyrics();
                Lyrics.Update(Core.progressValue,playing!=null&&playing.Playing);
            }
            // The colors drift only while something is playing.
            Backdrop.SetActive(Core.Track!=null&&!preferences.PerformanceMode);
            seek.Seekable=Core.canSeek;
            seek.SetFraction(Core.progressValue/Core.progressLength);
            if(seek.Dragging)return;
            // This runs every frame while playing, so only redraw text when a second actually changes.
            int now=(int)Core.progressValue,length=(int)Core.progressLength;
            if(now!=shownElapsed){shownElapsed=now;elapsed.Text=Time(now);}
            if(length!=shownLength){shownLength=length;remaining.Text=Time(length);}
        }
        static string Time(int seconds)
        {
            var span=TimeSpan.FromSeconds(seconds);
            return (int)span.TotalMinutes+":"+span.Seconds.ToString("00");
        }
        void TrackChanged()
        {
            Design.Animate(labels,OpacityProperty,.15,1,200);
            Design.Animate((TranslateTransform)labels.RenderTransform,TranslateTransform.YProperty,5,0,220);
        }
        void ArtworkChanged(BitmapSource image)
        {
            Backdrop.SetCover(image);
            if(image==null)return;
            Design.Animate(art,OpacityProperty,.3,1,240);
            PlayerCore.Pop(art,.94,260);
        }
        void ShowNativeMenu(Point location)
        {
            var source=PresentationSource.FromVisual(this);
            var point=PointToScreen(location);
            if(source!=null)point=source.CompositionTarget.TransformFromDevice.Transform(point);
            SystemCommands.ShowSystemMenu(this,point);
        }
    }
}
