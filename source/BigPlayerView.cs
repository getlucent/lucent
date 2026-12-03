using System;
using System.Windows;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Threading.Tasks;

namespace Lucent
{
    // The big player: a full-window view with the cover, the track, a seekable progress bar, the controls and the volume,
    // over a background of slowly drifting cover colors. In the app it covers the sidebar too; the same view fills the pop-out window.
    internal sealed class BigPlayerView:Grid
    {
        internal readonly PlayerCore Core;
        // The same lively drift as the mini player (which is just right), a little further and faster since the window is bigger.
        internal readonly FlowingBackdrop Backdrop=FlowingBackdrop.ForBigPlayers();
        readonly ArtistBadge artistPicture=new ArtistBadge(22);
        internal ArtistBadge ArtistPicture {get{return artistPicture;}}
        internal void RefreshArtistPicture(){var track=Core.Track;artistPicture.Show(track==null?null:track.Artist,!offline&&ArtistPictures.Enabled());}
        internal readonly VolumeControl Volume;
        readonly Border coverFrame=new Border {CornerRadius=new CornerRadius(16),Background=Brushes.Black,Effect=new DropShadowEffect {BlurRadius=40,ShadowDepth=12,Opacity=.5,Color=Colors.Black}};
        readonly Grid cover=new Grid {Background=new SolidColorBrush(Color.FromRgb(38,38,41))};
        readonly StackPanel column=new StackPanel {HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
        readonly LyricsView lyricsView=new LyricsView {HorizontalAlignment=HorizontalAlignment.Right,Visibility=Visibility.Collapsed,Opacity=0};
        // Whether lyrics are wanted, and whether to look them up (never in tests). Set by the app so the choice is remembered.
        internal static Func<bool> LyricsEnabled=()=>false;
        internal static Action<bool> LyricsChanged=on=>{};
        // Performance mode: the drifting colors stay still.
        internal static Func<bool> PerformanceMode=()=>false;
        internal void RefreshPerformance(){Backdrop.SetActive(!PerformanceMode());}
        readonly bool offline;
        bool lyricsOn,lyricsVisible;
        Button lyricsButton;
        Grid lyricsFace;
        string lyricsSong;
        int lyricsToken;
        internal LyricsView Lyrics {get{return lyricsView;}}
        internal bool LyricsOn {get{return lyricsOn;}}
        internal bool LyricsShown {get{return lyricsVisible;}}
        readonly StackPanel labels=new StackPanel {Margin=new Thickness(0,18,0,0),RenderTransform=new TranslateTransform()};
        readonly SeekBar seek=new SeekBar {Margin=new Thickness(0,14,0,2)};
        readonly TextBlock elapsed=new TextBlock {FontSize=12,FontWeight=FontWeights.Medium,Text="0:00"};
        readonly TextBlock remaining=new TextBlock {FontSize=12,FontWeight=FontWeights.Medium,Text="0:00"};
        readonly TranslateTransform slide=new TranslateTransform();
        readonly ScaleTransform grow=new ScaleTransform(1,1);
        int shownElapsed=-1,shownLength=-1;
        bool open;

        // leading and trailing are the buttons in the top corners. inApp is true for the view that covers the main window,
        // where the top edge also drags the window.
        public BigPlayerView(Window owner,bool testMode,FrameworkElement leading,FrameworkElement trailing,bool inApp)
        {
            offline=testMode;
            Design.SetStill(this,true);
            Visibility=Visibility.Collapsed;
            Opacity=0;
            // It grows out of the lower left, where the cover of the player bar is, as it fades in.
            RenderTransform=new TransformGroup {Children=new TransformCollection {grow,slide}};
            RenderTransformOrigin=new Point(.07,.96);
            // Without a background, clicks on its empty parts would fall through to the page underneath.
            Background=new SolidColorBrush(Color.FromRgb(13,13,16));
            Core=new PlayerCore(this,testMode) {artworkPixels=800,showProgress=ShowProgress,showNote=note=>Core.title.ToolTip=note,trackChanged=TrackChanged,artworkChanged=ArtworkChanged};
            Volume=new VolumeControl(testMode,18,150);
            Volume.Source=()=>Core.Source;
            owner.StateChanged+=(s,e)=>Core.UpdateProgressFrames();
            seek.Preview=fraction=>elapsed.Text=Time((int)(fraction*Core.progressLength));
            seek.Commit=async fraction=>{shownElapsed=-1;await Core.Seek(fraction*Core.progressLength);};
            Children.Add(Backdrop);
            if(inApp)
            {
                var strip=new Border {Height=52,VerticalAlignment=VerticalAlignment.Top,Background=Brushes.Transparent};
                strip.MouseLeftButtonDown+=(s,e)=>
                {
                    if(e.ClickCount==2)return;
                    else owner.DragMove();
                };
                Children.Add(strip);
            }

            // With no cover (nothing playing, or a song without one), a record turns slowly in its place.
            cover.Children.Add(new Viewbox {Child=EmptyArt.Record(200),Margin=new Thickness(28),Stretch=Stretch.Uniform});
            cover.Children.Add(Core.artwork);
            coverFrame.Child=cover;
            column.Children.Add(coverFrame);
            Core.title.FontSize=21;
            Core.title.FontWeight=FontWeights.Bold;
            Core.title.FontFamily=Design.DisplayFont;
            Core.artist.FontSize=13;
            Core.artist.FontWeight=FontWeights.Medium;
            Core.artist.Foreground=new SolidColorBrush(Color.FromArgb(190,255,255,255));
            // The artist's picture sits before the name when pictures are switched on and one is found.
            var artistRow=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,5,0,0)};
            Core.artist.VerticalAlignment=VerticalAlignment.Center;
            artistRow.Children.Add(artistPicture);artistRow.Children.Add(Core.artist);
            labels.Children.Add(Core.title);
            labels.Children.Add(artistRow);
            column.Children.Add(labels);
            column.Children.Add(seek);
            var times=new DockPanel();
            remaining.Foreground=elapsed.Foreground=new SolidColorBrush(Color.FromArgb(170,255,255,255));
            DockPanel.SetDock(remaining,Dock.Right);
            times.Children.Add(remaining);
            times.Children.Add(elapsed);
            column.Children.Add(times);

            Core.ConfigureTransport(38,20,52,30);
            Core.previous.Height=Core.next.Height=Core.shuffle.Height=Core.repeat.Height=38;
            Core.previous.Margin=Core.next.Margin=new Thickness(12,0,12,0);
            Core.shuffle.Margin=Core.repeat.Margin=new Thickness(4,0,4,0);
            var controls=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,14,0,0)};
            controls.Children.Add(Core.shuffle);
            controls.Children.Add(Core.previous);
            controls.Children.Add(Core.play);
            controls.Children.Add(Core.next);
            controls.Children.Add(Core.repeat);
            // The five transport buttons are wider than a small cover. In a row that is too wide for its column, layout clips everything to the
            // column, which cut off the outer buttons' highlights and the play disc. The row shrinks to fit instead.
            column.Children.Add(new Viewbox {Child=controls,StretchDirection=StretchDirection.DownOnly,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center});
            // The volume, and a switch for the lyrics beside it.
            lyricsButton=new Button();
            PlayerCore.Frame(lyricsButton,30);
            lyricsButton.Margin=new Thickness(12,0,0,0);
            lyricsFace=new Grid {Opacity=PlayerCore.IdleInk};
            var lyricsIcon=Design.Icon("Lyrics",18);
            lyricsFace.Children.Add(lyricsIcon);
            lyricsButton.Content=lyricsFace;
            PlayerCore.Motion(lyricsButton,1.14,.86);
            lyricsButton.MouseLeave+=(s,e)=>{if(lyricsOn)Design.Animate(lyricsFace,OpacityProperty,lyricsFace.Opacity,1,170);};
            System.Windows.Automation.AutomationProperties.SetName(lyricsButton,"Lyrics");
            lyricsButton.Click+=(s,e)=>ToggleLyrics();
            var bottom=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,14,0,0)};
            Volume.Margin=new Thickness(0);
            bottom.Children.Add(Volume);
            bottom.Children.Add(lyricsButton);
            // Lyrics only, over the whole screen.
            var fullButton=new Button {Content=Design.Icon("Fullscreen",17),ToolTip="Lyrics in full screen"};
            PlayerCore.Frame(fullButton,30);
            ((UIElement)fullButton.Content).Opacity=PlayerCore.IdleInk;
            PlayerCore.Motion(fullButton,1.14,.86);
            System.Windows.Automation.AutomationProperties.SetName(fullButton,"Lyrics in full screen");
            fullButton.Click+=(s,e)=>{if(!testMode)FullscreenLyrics.Toggle(Window.GetWindow(this));};
            bottom.Children.Add(fullButton);
            column.Children.Add(bottom);
            Children.Add(column);
            lyricsView.Seek=seconds=>{shownElapsed=-1;var ignored=Core.Seek(seconds);};
            Children.Add(lyricsView);
            lyricsOn=LyricsEnabled();
            ShowLyricsButton();

            if(leading!=null)
            {
                leading.HorizontalAlignment=HorizontalAlignment.Left;
                leading.VerticalAlignment=VerticalAlignment.Top;
                leading.Margin=new Thickness(14,12,0,0);
                Children.Add(leading);
            }
            if(trailing!=null)
            {
                trailing.HorizontalAlignment=HorizontalAlignment.Right;
                trailing.VerticalAlignment=VerticalAlignment.Top;
                Children.Add(trailing);
            }
            SizeChanged+=(s,e)=>ApplyLayout(false);
        }
        void ShowLyricsButton()
        {
            // On, the icon is fully lit and glows; off, it is dim.
            lyricsFace.Opacity=lyricsOn?1:PlayerCore.IdleInk;
            lyricsFace.Effect=lyricsOn?new DropShadowEffect {Color=Colors.White,BlurRadius=12,ShadowDepth=0,Opacity=.8}:null;
        }
        internal void ToggleLyrics()
        {
            lyricsOn=!lyricsOn;
            LyricsChanged(lyricsOn);
            ShowLyricsButton();
            // The lyrics are kept while switched off (and those of a new song are built ahead, see Prefetch): switching them on again only shows them.
            // (Building every line on the click held the first step of the slide back for a moment, and the slide then rushed to catch up.)
            if(lyricsOn){LoadLyrics();lyricsView.Settle(Core.progressValue);}
            else lyricsToken++;
            ApplyLayout(true);
        }
        // With lyrics on, the player takes the left part of the window and the lyrics the rest. A narrow window keeps just the player.
        System.Windows.Threading.DispatcherTimer layoutSettle;
        void ApplyLayout(bool animate)
        {
            if(ActualWidth<=0||ActualHeight<=0)return;
            bool show=lyricsOn&&ActualWidth>=900;
            double area=show?ActualWidth*.44:ActualWidth;
            FitCover(new Size(area,ActualHeight));
            var margin=new Thickness(Math.Max(0,(area-column.Width)/2),0,0,0);
            // Always the width the lyrics have when shown, also while hidden: lyrics laid out ahead at the width of no room (0) had to be laid out and drawn
            // again, every line, the moment they were switched on.
            lyricsView.Width=ActualWidth>=900?Math.Max(0,ActualWidth*.56-40):Math.Max(0,ActualWidth-area-40);
            lyricsView.Margin=new Thickness(0,64,40,36);
            if(animate&&IsVisible)
            {
                // The column is moved as a picture while it slides (the cover's soft shadow is costly to draw again at every step). The lyrics only fade and
                // each line already keeps its own picture: a second picture of the whole list had to be drawn on the click, before the slide could start.
                column.CacheMode=new BitmapCache();
                if(layoutSettle==null){layoutSettle=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(420)};layoutSettle.Tick+=(s,e)=>{layoutSettle.Stop();column.CacheMode=null;};}
                layoutSettle.Stop();layoutSettle.Start();
            }
            if(animate&&IsVisible)column.BeginAnimation(MarginProperty,new ThicknessAnimation(margin,TimeSpan.FromMilliseconds(320)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
            else{column.BeginAnimation(MarginProperty,null);column.Margin=margin;}
            if(show==lyricsVisible)return;
            lyricsVisible=show;
            if(show)
            {
                lyricsView.Visibility=Visibility.Visible;
                if(animate&&IsVisible)Design.Animate(lyricsView,OpacityProperty,lyricsView.Opacity,1,320);else{lyricsView.BeginAnimation(OpacityProperty,null);lyricsView.Opacity=1;}
                return;
            }
            var fade=new DoubleAnimation(lyricsView.Opacity,0,TimeSpan.FromMilliseconds(animate&&IsVisible?160:1));
            // Hidden, not collapsed: still laid out (so showing it again has nothing to lay out), just not drawn.
            fade.Completed+=(s,e)=>{if(!lyricsVisible)lyricsView.Visibility=Visibility.Hidden;};
            lyricsView.BeginAnimation(OpacityProperty,fade);
        }
        // While the player is open with lyrics off, the playing song's lyrics are looked up in the background, so switching them on shows them at once
        // (looking them up only on the click took a moment, and the lyrics came in after the player had already slid over).
        string prefetched;
        void Prefetch()
        {
            var track=Core.Track;
            if(offline||track==null||string.IsNullOrEmpty(track.Title))return;
            string song=track.Title+"|"+track.Artist;
            if(song==prefetched)return;
            prefetched=song;
            string title=track.Title,artist=track.Artist,key=track.Source+"|"+track.Title+"|"+track.Artist;double length=track.Duration;
            Task.Run(()=>{try{return LyricsService.Find(title,artist,length);}catch(Exception){return null;}}).ContinueWith(task=>
            {
                var result=task.Result;
                // Then built into the hidden lyrics view, when the app has a moment, so the click has nothing left to build.
                try{Dispatcher.BeginInvoke(new Action(()=>PrepareLyrics(key,result)),System.Windows.Threading.DispatcherPriority.Background);}catch(Exception){}
            });
        }
        void PrepareLyrics(string key,LyricsResult result)
        {
            var track=Core.Track;
            if(lyricsOn||!open||result==null||track==null||key!=track.Source+"|"+track.Title+"|"+track.Artist||key==lyricsSong)return;
            lyricsSong=key;lyricsToken++;
            if(lyricsView.Visibility==Visibility.Collapsed){lyricsView.Opacity=0;lyricsView.Visibility=Visibility.Hidden;}
            lyricsView.SetLyrics(result);
            // Drawn once, unseen (all but see-through, for a few frames): the first drawing of the lines (their letters at this size, their pictures)
            // is the slow part, and done here it is not waiting when lyrics are switched on.
            lyricsView.Settle(Core.progressValue);
            lyricsView.IsHitTestVisible=false;lyricsView.BeginAnimation(OpacityProperty,null);lyricsView.Opacity=.004;lyricsView.Visibility=Visibility.Visible;
            int frames=0;EventHandler drawn=null;
            drawn=(s,e)=>
            {
                if(++frames<4)return;
                System.Windows.Media.CompositionTarget.Rendering-=drawn;
                lyricsView.IsHitTestVisible=true;
                if(!lyricsVisible){lyricsView.Visibility=Visibility.Hidden;lyricsView.Opacity=0;}
            };
            System.Windows.Media.CompositionTarget.Rendering+=drawn;
        }
        // Looks the playing song up once per song, and only while lyrics are switched on.
        void LoadLyrics()
        {
            if(!lyricsOn)return;
            var track=Core.Track;
            if(track==null||string.IsNullOrEmpty(track.Title))
            {
                if(lyricsSong==null)return;
                lyricsSong=null;lyricsToken++;
                lyricsView.ShowMessage("Nothing playing");
                return;
            }
            string song=track.Source+"|"+track.Title+"|"+track.Artist;
            if(song==lyricsSong)return;
            lyricsSong=song;
            int token=++lyricsToken;
            // Already looked up (while the player was open with lyrics off, see Prefetch): shown at once, with no "looking" step in between.
            LyricsResult known;
            if(!offline&&LyricsService.TryCached(track.Title,track.Artist,out known)){lyricsView.SetLyrics(known);lyricsView.Update(Core.progressValue);return;}
            lyricsView.ShowMessage("Looking for lyrics\u2026");
            if(offline)return;
            string title=track.Title,artist=track.Artist;double length=track.Duration;
            Task.Run(()=>LyricsService.Find(title,artist,length)).ContinueWith(task=>
            {
                var result=task.Status==TaskStatus.RanToCompletion?task.Result:null;
                Dispatcher.BeginInvoke(new Action(()=>
                {
                    if(token!=lyricsToken||!lyricsOn)return;
                    lyricsView.SetLyrics(result);
                    lyricsView.Update(Core.progressValue);
                }));
            });
        }
        // The cover takes the room the rest of the column leaves, up to a size that still looks sharp.
        void FitCover(Size room)
        {
            double side=Math.Max(220,Math.Min(370,Math.Min(room.Width-96,room.Height-300)));
            column.Width=coverFrame.Width=coverFrame.Height=side;
            cover.Clip=new RectangleGeometry(new Rect(0,0,side,side),16,16);
        }
        System.Windows.Threading.DispatcherTimer transitionSettle;
        // Lays the player out once without showing it (hidden things are laid out but not drawn), so its first real opening has nothing left to do for the first time.
        internal void Warm()
        {
            if(open||Visibility!=Visibility.Collapsed)return;
            Visibility=Visibility.Hidden;
            try{RefreshPerformance();ApplyLayout(false);UpdateLayout();}
            finally{if(!open)Visibility=Visibility.Collapsed;}
        }
        // Where the cover of the player bar is, in this view's own coordinates (null when there is no bar to go to). The player grows out of that cover and,
        // closing, shrinks down into it.
        internal Func<Rect?> CoverTarget;
        Rect? AimAtCover()
        {
            Rect? target=CoverTarget==null?(Rect?)null:CoverTarget();
            // Collapsed, it has no size of its own yet; it fills its parent, so that size is the same.
            var parent=VisualTreeHelper.GetParent(this) as FrameworkElement;
            double width=ActualWidth>0?ActualWidth:parent==null?0:parent.ActualWidth,height=ActualHeight>0?ActualHeight:parent==null?0:parent.ActualHeight;
            if(target==null||width<=0||height<=0){RenderTransformOrigin=new Point(.07,.96);return null;}
            var cover=target.Value;
            RenderTransformOrigin=new Point((cover.X+cover.Width/2)/width,(cover.Y+cover.Height/2)/height);
            sizeForAim=width;
            return target;
        }
        double sizeForAim;
        internal async void SetOpen(bool show)
        {
            if(show==open)return;
            open=show;
            // While it opens or closes it is moved as one picture, and its drifting colors rest: drawing everything again at every step (the cover's soft shadow,
            // the lyrics, the colors) made it lag.
            // Opening, everything but the colors is moved as cached pictures and the colors keep drifting underneath (holding them made the background stop
            // for the whole opening and start again after). Closing, it is one picture and the colors rest while it fades.
            if(show){CacheMode=null;CacheLayers(true);Backdrop.Hold(false);}else{CacheLayers(false);CacheMode=new BitmapCache();Backdrop.Hold(true);}
            if(show)
            {
                Visibility=Visibility.Visible;
                RefreshPerformance();
                ApplyLayout(false);
                var from=AimAtCover();
                if(from!=null)
                {
                    // The exact reverse of closing: the player grows out of the cover on the player bar, from that cover's size, and fades in as it leaves it.
                    double small=Math.Max(.03,Math.Min(.2,from.Value.Width/sizeForAim));
                    double start=grow.ScaleX<1&&Opacity>0?grow.ScaleX:small;
                    // The reverse of closing: out of the cover with rounded corners, the width leading and the height following, the corners squaring off
                    // as it fills the window.
                    BeginAnimation(OpacityProperty,PlayerBar.Smooth(new DoubleAnimation(Opacity,1,TimeSpan.FromMilliseconds(140))));
                    slide.BeginAnimation(TranslateTransform.YProperty,null);slide.Y=0;
                    grow.BeginAnimation(ScaleTransform.ScaleXProperty,PlayerBar.Smooth(new DoubleAnimation(start,1,TimeSpan.FromMilliseconds(460)){EasingFunction=new PlayerBar.SpringEase(1,.9)}));
                    grow.BeginAnimation(ScaleTransform.ScaleYProperty,PlayerBar.Smooth(new DoubleAnimation(start,1,TimeSpan.FromMilliseconds(540)){EasingFunction=new PlayerBar.SpringEase(1,.8)}));
                    RoundCorners(10/start,0,500);
                    SettleOpen(560);
                    await Core.Start();
                    return;
                }
                Design.Animate(this,OpacityProperty,Opacity,1,150);
                slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(22,0,TimeSpan.FromMilliseconds(320)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
                var swell=new DoubleAnimation(.16,1,TimeSpan.FromMilliseconds(520)){EasingFunction=new BackEase{EasingMode=EasingMode.EaseOut,Amplitude=.16}};
                grow.BeginAnimation(ScaleTransform.ScaleXProperty,swell);grow.BeginAnimation(ScaleTransform.ScaleYProperty,swell);
                SettleOpen(600);
                await Core.Start();
                return;
            }
            Core.Stop();
            var aim=AimAtCover();
            if(aim!=null)
            {
                // The player compresses itself into the cover on the player bar: its corners round off as it shrinks (ending as round as that cover), its
                // height gives way first so it flattens toward the bar before its width follows, all on a soft spring, and it fades only at the very end.
                double small=Math.Max(.03,Math.Min(.2,aim.Value.Width/ActualWidth));
                // It fades early and gradually, so it is mostly gone before it is as small as the cover: fading only at the end left a dark rounded blob sliding onto it.
                var fadeInto=PlayerBar.Smooth(new DoubleAnimation(Opacity,0,TimeSpan.FromMilliseconds(260)){BeginTime=TimeSpan.FromMilliseconds(90),EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
                fadeInto.Completed+=(s,e)=>{if(!open){Visibility=Visibility.Collapsed;CacheMode=null;Clip=null;}};
                BeginAnimation(OpacityProperty,fadeInto);
                slide.BeginAnimation(TranslateTransform.YProperty,null);slide.Y=0;
                grow.BeginAnimation(ScaleTransform.ScaleYProperty,PlayerBar.Smooth(new DoubleAnimation(grow.ScaleY,small,TimeSpan.FromMilliseconds(380)){EasingFunction=new PlayerBar.SpringEase(1,1.05)}));
                grow.BeginAnimation(ScaleTransform.ScaleXProperty,PlayerBar.Smooth(new DoubleAnimation(grow.ScaleX,small,TimeSpan.FromMilliseconds(480)){EasingFunction=new PlayerBar.SpringEase(1,.82)}));
                RoundCorners(0,10/small,420);
                return;
            }
            var fade=new DoubleAnimation(Opacity,0,TimeSpan.FromMilliseconds(260)){BeginTime=TimeSpan.FromMilliseconds(60)};
            fade.Completed+=(s,e)=>{if(!open){Visibility=Visibility.Collapsed;CacheMode=null;}};
            BeginAnimation(OpacityProperty,fade);
            slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,14,TimeSpan.FromMilliseconds(170)));
            var shrink=new DoubleAnimation(grow.ScaleX,.16,TimeSpan.FromMilliseconds(320)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseIn}};
            grow.BeginAnimation(ScaleTransform.ScaleXProperty,shrink);grow.BeginAnimation(ScaleTransform.ScaleYProperty,shrink);
        }
        // Rounds the player's corners from one radius to another while it moves (in its own units, so a radius of 10/scale looks 10 pixels round at that
        // scale), and squares them off completely once open.
        void RoundCorners(double from,double to,int milliseconds)
        {
            double w=ActualWidth>0?ActualWidth:sizeForAim,h=ActualHeight>0?ActualHeight:w*.6;
            if(w<=0||h<=0||Design.Instant){Clip=null;return;}
            from=Math.Min(from,Math.Min(w,h)/2);to=Math.Min(to,Math.Min(w,h)/2);
            var shape=new RectangleGeometry(new Rect(0,0,w,h),from,from);
            Clip=shape;
            var span=TimeSpan.FromMilliseconds(milliseconds);
            var round=PlayerBar.Smooth(new DoubleAnimation(from,to,span){EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
            if(to<=0)round.Completed+=(s,e)=>{if(open&&ReferenceEquals(Clip,shape))Clip=null;};
            shape.BeginAnimation(RectangleGeometry.RadiusXProperty,round);
            shape.BeginAnimation(RectangleGeometry.RadiusYProperty,round);
        }
        // Once the opening motion is over the player is drawn live again and its colors drift.
        void CacheLayers(bool on){foreach(UIElement child in Children)if(!ReferenceEquals(child,Backdrop))child.CacheMode=on?new BitmapCache():null;}
        void SettleOpen(int ms)
        {
            if(transitionSettle==null){transitionSettle=new System.Windows.Threading.DispatcherTimer();transitionSettle.Tick+=(s,e)=>{transitionSettle.Stop();if(open){CacheMode=null;CacheLayers(false);Backdrop.Hold(false);}};}
            transitionSettle.Stop();transitionSettle.Interval=TimeSpan.FromMilliseconds(ms);transitionSettle.Start();
        }
        void ShowProgress()
        {
            if(lyricsOn)
            {
                var playing=Core.Track;
                if(playing==null?lyricsSong!=null:(playing.Source+"|"+playing.Title+"|"+playing.Artist)!=lyricsSong)LoadLyrics();
                if(lyricsVisible)lyricsView.Update(Core.progressValue);
            }
            else if(open)Prefetch();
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
            RefreshArtistPicture();
            Design.Animate(labels,OpacityProperty,.15,1,200);
            Design.Animate((TranslateTransform)labels.RenderTransform,TranslateTransform.YProperty,5,0,220);
        }
        void ArtworkChanged(BitmapSource image)
        {
            Backdrop.SetCover(image);
            if(image==null)return;
            Design.Animate(cover,OpacityProperty,.3,1,240);
            PlayerCore.Pop(cover,.97,260);
        }
    }
}
