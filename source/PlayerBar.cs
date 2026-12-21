using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lucent
{
    // Hand WPF a local-space clip once. Its geometry can then move without
    // re-arranging the children or depending on the bounds of blurred artwork.
    internal class RevealBorder:Border
    {
        RectangleGeometry reveal;
        internal RectangleGeometry Reveal
        {
            get{return reveal;}
            set
            {
                if(reveal==value)return;
                reveal=value;
                // Collapsed elements skip arrange. Release the old visual clip
                // immediately so it cannot survive into the next opening.
                VisualClip=value;
                InvalidateArrange();
            }
        }
        protected override Geometry GetLayoutClip(Size slot)
        {
            return reveal??base.GetLayoutClip(slot);
        }
    }

    // The now-playing bar along the bottom of the main window: cover and track on the left, the controls and a
    // seekable progress bar in the middle, the volume, and room on the right for the player buttons, which stay where they are.
    internal sealed class PlayerBar:RevealBorder
    {
        // The bar is centered on the player buttons: 9 pixels below the page area's bottom edge, with 10 pixels between it and the page.
        // BarBottom: the bar floats this far above the window's bottom edge, so its whole rim shows (it used to sit 7 px past the edge, which cut the bottom of the glass off).
        internal const double BarHeight=68,BarBottom=0,SideRoom=172,VolumeRoom=206,PageInset=BarHeight+BarBottom+8;
        // The bar is centered in the window: as far in from the right as from the left.
        internal const double BarLeft=18,BarRight=18;
        internal readonly SolidColorBrush Surface;
        internal readonly BarBackdrop Backdrop=new BarBackdrop();
        readonly ArtistBadge artistPicture=new ArtistBadge(16);
        internal ArtistBadge ArtistPicture {get{return artistPicture;}}
        internal void RefreshArtistPicture(){var track=Core.Track;artistPicture.Show(track==null?null:track.Artist,!testing&&ArtistPictures.Enabled());}
        readonly bool testing;
        // The bar's tint. With the colored band behind it (see BarBackdrop) it is only a light dark veil over the band; without the band
        // (performance mode) it is the whole bar: strength 0 is plain dark, more of it lets the cover's color through.
        internal static Color SurfaceColor(Color accent,double strength,bool band=true,bool glassy=true)
        {
            var dark=Color.FromRgb(18,18,20);
            if(band)return Color.FromArgb(glassy?(byte)48:(byte)62,(byte)(12+accent.R*.1),(byte)(12+accent.G*.1),(byte)(12+accent.B*.1));
            bool glass=false;
            if(strength<=0)return Color.FromArgb(glass?(byte)168:(byte)236,dark.R,dark.G,dark.B);
            double lift=Math.Min(.8,.25+.35*Math.Max(0,Math.Min(1,strength)));
            Func<byte,byte,byte> mix=(from,to)=>(byte)(from+(to-from)*lift);
            // Darker than the page around it, so it reads as a card sitting on it.
            double through=.32;
            return Color.FromArgb(glass?(byte)176:(byte)238,mix(dark.R,(byte)(accent.R*through)),mix(dark.G,(byte)(accent.G*through)),mix(dark.B,(byte)(accent.B*through)));
        }
        internal readonly PlayerCore Core;
        internal readonly VolumeControl Volume;
        readonly SeekBar seek=new SeekBar {Margin=new Thickness(10,0,10,0),VerticalAlignment=VerticalAlignment.Center};
        readonly TextBlock elapsed=new TextBlock {FontSize=11,FontWeight=FontWeights.Medium,Text="0:00",Width=38,TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
        readonly TextBlock remaining=new TextBlock {FontSize=11,FontWeight=FontWeights.Medium,Text="0:00",Width=38,VerticalAlignment=VerticalAlignment.Center};
        readonly StackPanel labels=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0),RenderTransform=new TranslateTransform()};
        readonly TranslateTransform slide=new TranslateTransform();
        int shownElapsed=-1,shownLength=-1;
        bool open;

        // Opens the big player; set by the app.
        internal Action OpenBig=()=>{};
        public PlayerBar(Window owner,bool testMode)
        {
            testing=testMode;
            Design.SetStill(this,true);
            Visibility=Visibility.Collapsed;
            Opacity=0;
            Height=BarHeight;
            VerticalAlignment=VerticalAlignment.Bottom;
            Margin=new Thickness(BarLeft,0,BarRight,BarBottom);
            CornerRadius=new CornerRadius(14);

            // The bar takes a dark version of the cover's color, like a card of its own; plain dark with nothing to take it from.
            Surface=new SolidColorBrush(SurfaceColor(Color.FromRgb(46,46,48),0));
            Surface.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(Surface.Color,Surface.Color,TimeSpan.Zero));
            // The bar carries the cover's colors as a band across it.
            RenderTransform=slide;
            Core=new PlayerCore(this,testMode) {artworkPixels=128,showProgress=ShowProgress,showNote=note=>Core.title.ToolTip=note,trackChanged=TrackChanged};
            Volume=new VolumeControl(testMode,17,66);
            Volume.Source=()=>Core.Source;
            owner.StateChanged+=(s,e)=>Core.UpdateProgressFrames();
            seek.Preview=fraction=>elapsed.Text=Time((int)(fraction*Core.progressLength));
            seek.Commit=async fraction=>{shownElapsed=-1;await Core.Seek(fraction*Core.progressLength);};

            var layout=new Grid {Margin=new Thickness(14,0,0,0)};
            // The two columns on the right take SideRoom+VolumeRoom, and the layout starts 14 px in. A left column of exactly that much less 14 puts the middle column (the transport and the seek line) on the true middle of the bar. It used to be 250, which put the play button about 57 px left of center.
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(VolumeRoom+SideRoom-14)});
            layout.ColumnDefinitions.Add(new ColumnDefinition());
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(VolumeRoom)});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(SideRoom)});
            // The page runs on underneath the bar, so the bar must catch the pointer itself (a see-through background still counts): without it the cards behind the glass lit up and showed their tooltips.
            var stack=new Grid {Background=Brushes.Transparent};
            // What is behind the bar (the page, which runs on under it) is seen a little blurred: a copy of that strip of the page, blurred. It is larger than the bar
            // so the blur has no faded edge inside it (the bar clips it to its own shape), and it is off in performance mode.
            blur=new Grid {Margin=new Thickness(-BlurBleed),IsHitTestVisible=false,Effect=new System.Windows.Media.Effects.BlurEffect {Radius=20,RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance,KernelType=System.Windows.Media.Effects.KernelType.Gaussian}};
            Backdrop.Toggled=on=>ShowGlassParts();
            // The layers of the glass are cut to the bar's rounded shape with a mask, not a clip: a clip's edge is not smoothed, so the corners were stair-stepped.
            var glassLayers=new Grid {IsHitTestVisible=false};
            glassLayers.Children.Add(blur);
            glassLayers.Children.Add(Backdrop);
            glassLayers.Children.Add(new Border {Background=Surface,CornerRadius=new CornerRadius(14),IsHitTestVisible=false});
            stack.Children.Add(glassLayers);
            // The glass: a soft sheen from the top left, and a thin lit edge that is brightest along the top, like the rim of a pane of glass.
            var sheen=new LinearGradientBrush(new GradientStopCollection{new GradientStop(Color.FromArgb(18,255,255,255),0),new GradientStop(Color.FromArgb(5,255,255,255),.5),new GradientStop(Color.FromArgb(0,255,255,255),1)},new Point(0,0),new Point(0,1));
                        sheen.Freeze();
            var rimLayer=new Grid {IsHitTestVisible=false};rimLayer.Children.Add(new Border {Background=sheen,CornerRadius=new CornerRadius(14),IsHitTestVisible=false});rimLayer.Children.Add(Design.GlassEdge(14));glassRim=rimLayer;
            stack.Children.Add(glassRim);
            stack.Children.Add(layout);
            barContent=layout;layout.RenderTransform=contentShift;
            stack.SizeChanged+=(s,e)=>{if(stack.ActualWidth>0&&stack.ActualHeight>0)glassLayers.OpacityMask=RoundedMask(stack.ActualWidth,stack.ActualHeight,14);};
            barStack=stack;barGlassLayers=glassLayers;
            Child=stack;

            var track=new Grid {VerticalAlignment=VerticalAlignment.Center};
            track.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(40)});
            track.ColumnDefinitions.Add(new ColumnDefinition());
            var cover=new Grid {Width=40,Height=40,Background=new SolidColorBrush(Color.FromRgb(48,48,51)),OpacityMask=RoundedMask(40,40,10)};
            cover.Children.Add(Design.Icon("Music",20));
            cover.Children.Add(Core.artwork);
            // Clicking the cover opens the big player.
            cover.Cursor=Cursors.Hand;
            cover.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;OpenBig();};
            System.Windows.Automation.AutomationProperties.SetName(cover,"Open the player");
            track.Children.Add(cover);
            Core.title.FontSize=14;
            Core.title.FontWeight=FontWeights.Bold;
            Core.artist.FontSize=12;
            Core.artist.Foreground=new SolidColorBrush(Color.FromRgb(196,196,202));
            var artistRow=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,2,0,0)};
            Core.artist.VerticalAlignment=VerticalAlignment.Center;
            artistRow.Children.Add(artistPicture);artistRow.Children.Add(Core.artist);
            labels.Children.Add(Core.title);
            labels.Children.Add(artistRow);
            Grid.SetColumn(labels,1);
            track.Children.Add(labels);
            layout.Children.Add(track);

            Core.ConfigureTransport(34,18,36,22);
            Core.shuffle.Margin=Core.repeat.Margin=new Thickness(6,0,6,0);
            Core.previous.Margin=Core.next.Margin=new Thickness(6,0,6,0);
            var controls=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Height=36};
            controls.Children.Add(Core.previous);
            controls.Children.Add(Core.play);
            controls.Children.Add(Core.next);
            var progress=new Grid {Height=18,MaxWidth=560};
            progress.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            progress.ColumnDefinitions.Add(new ColumnDefinition());
            progress.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            remaining.Foreground=elapsed.Foreground=new SolidColorBrush(Color.FromArgb(170,255,255,255));
            // Like the bar this is modeled on there are no times, only a slim line to seek on.
            remaining.Visibility=elapsed.Visibility=Visibility.Collapsed;
            progress.Children.Add(elapsed);
            Grid.SetColumn(seek,1);
            progress.Children.Add(seek);
            Grid.SetColumn(remaining,2);
            progress.Children.Add(remaining);
            var center=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,1,0,0)};
            center.Children.Add(controls);
            center.Children.Add(progress);
            Grid.SetColumn(center,1);
            layout.Children.Add(center);
            // Shuffle and repeat sit with the volume on the right, and only show for apps that support them.
            Volume.HorizontalAlignment=HorizontalAlignment.Center;
            var right=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            right.Children.Add(Core.shuffle);right.Children.Add(Core.repeat);right.Children.Add(Volume);
            Grid.SetColumn(right,2);
            layout.Children.Add(right);
        }
        // A rounded rectangle as a mask (its edge is smoothed, unlike a clip's): what it covers is drawn, the rest is not.
        internal static Brush RoundedMask(double width,double height,double radius)
        {
            var drawing=new GeometryDrawing(Brushes.Black,null,new RectangleGeometry(new Rect(0,0,width,height),radius,radius));
            // Mapped in the element's own units (not to the size of what it draws): the blur around the bar reaches past its edges, and a mask that followed that size was stretched with it.
            var brush=new DrawingBrush(drawing){Stretch=Stretch.Fill,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,width,height),ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,width,height),TileMode=TileMode.None};
            brush.Freeze();return brush;
        }
        const double BlurBleed=36;
        Grid blur;
        FrameworkElement glassRim;
        bool glass=true;
        internal bool IsGlass {get{return glass;}}
        // Glass is the blur of the page behind the bar, the sheen and the lit rim, and the thinner band; without it the bar is the older, more solid one.
        internal void SetGlass(bool on)
        {
            glass=on;Backdrop.Glass=on;ShowGlassParts();
        }
        void ShowGlassParts()
        {
            if(blur==null||glassRim==null)return;
            if(face!=null){barGlassLayers.Visibility=Visibility.Collapsed;glassRim.Visibility=Visibility.Collapsed;return;}
            blur.Visibility=glass&&Backdrop.On?Visibility.Visible:Visibility.Collapsed;
            glassRim.Visibility=glass?Visibility.Visible:Visibility.Collapsed;
        }
        // The bar can wear the same glass as the player buttons (the shell makes it), so the pill and the bar it grows into are one material.
        Grid barStack,barGlassLayers;UIElement face;
        internal void UseFace(UIElement glassFace){face=glassFace;barStack.Children.Insert(0,glassFace);ShowGlassParts();}
        // What the blur shows is a copy of the strip behind the bar: the window's colors, the moving colors and the page (each a copy of its own, so that together they cover
        // what is really behind and the sharp page does not show through the soft one). The copies are blurred together.
        VisualBrush[] blurBrushes;Visual[] blurSources;
        internal void SetBlurSources(params Visual[] sources)
        {
            blurSources=sources;blurBrushes=new VisualBrush[sources.Length];
            blur.Children.Clear();
            for(int i=0;i<sources.Length;i++)
            {
                blurBrushes[i]=new VisualBrush(sources[i]) {ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};
                blur.Children.Add(new System.Windows.Shapes.Rectangle {Fill=blurBrushes[i],IsHitTestVisible=false});
            }
        }
        // Points each copy at the place the bar is over, in that source's own coordinates (called when the window or the bar changes size).
        internal void FitBlur()
        {
            if(blurSources==null||ActualWidth<=0||ActualHeight<=0)return;
            for(int i=0;i<blurSources.Length;i++)
            {
                try
                {
                    var area=TransformToVisual(blurSources[i]).TransformBounds(new Rect(-BlurBleed,-BlurBleed,ActualWidth+2*BlurBleed,ActualHeight+2*BlurBleed));
                    if(area.Width>0&&area.Height>0&&blurBrushes[i].Viewbox!=area)blurBrushes[i].Viewbox=area;
                }
                catch(InvalidOperationException){}
            }
        }
        internal void SetOpen(bool show)
        {
            if(show==open)return;
            open=show;
            Rect? current=Reveal==null?(Rect?)null:Reveal.Rect;
            ShrinksIntoPill=false;Shrunk=null;
            var ease=new CubicEase {EasingMode=EasingMode.EaseOut};
            if(show)
            {
                // A close may have left the bar in the pill's shape while it faded; opening starts from the whole bar (or regrows it from the pill below).
                Reveal=null;
                Visibility=Visibility.Visible;
                // Out of the player buttons' glass: the bar starts as that small pill and widens into the whole bottom.
                Rect? from=null;
                if(GrowFrom!=null&&!Design.Instant){if(!IsArrangeValid)UpdateLayout();from=GrowFrom();}
                if(from!=null&&ActualWidth>0)
                {
                    // Like Apple's morphs: the glass springs open from the pill (a soft spring that settles without a wobble), and what is on the bar
                    // follows a beat later, fading in as it eases a few pixels into place, so the shape leads and the content arrives as it settles.
                    slide.BeginAnimation(TranslateTransform.YProperty,null);slide.Y=0;
                    BeginAnimation(OpacityProperty,null);Opacity=1;
                    Grow(current??from.Value,new Rect(0,0,ActualWidth,ActualHeight),430,new SpringEase(.92,1.05),null);
                    // The content waits hidden and a little to the right from the very first frame (a delayed animation would show it as it is until it starts,
                    // which made it flash on and then vanish), then fades in and glides into place as the glass settles.
                    var appear=new DoubleAnimationUsingKeyFrames {FillBehavior=FillBehavior.HoldEnd};
                    appear.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    appear.KeyFrames.Add(new LinearDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(80))));
                    appear.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(330)),new SineEase{EasingMode=EasingMode.EaseInOut}));
                    barContent.BeginAnimation(OpacityProperty,Smooth(appear));
                    var glide=new DoubleAnimationUsingKeyFrames {FillBehavior=FillBehavior.HoldEnd};
                    glide.KeyFrames.Add(new DiscreteDoubleKeyFrame(22,KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    glide.KeyFrames.Add(new LinearDoubleKeyFrame(22,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(50))));
                    glide.KeyFrames.Add(new EasingDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(420)),new SpringEase(1,1)));
                    contentShift.BeginAnimation(TranslateTransform.XProperty,Smooth(glide));
                }
                else
                {
                    Design.Animate(this,OpacityProperty,Opacity,1,240);
                    slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(BarHeight*.5,0,TimeSpan.FromMilliseconds(280)){EasingFunction=ease});
                }
                var start=Core.Start();
                return;
            }
            Core.Stop();
            // Back into the buttons' glass: the bar narrows to the pill, then is gone.
            var into=GrowFrom==null?null:GrowFrom();
            if(into!=null&&ActualWidth>0)
            {
                // The reverse: what is on the bar fades out first, then the glass draws back into the pill with no bounce and melts into it.
                barContent.BeginAnimation(OpacityProperty,Smooth(new DoubleAnimation(barContent.Opacity,0,TimeSpan.FromMilliseconds(110)){FillBehavior=FillBehavior.HoldEnd,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}}));
                contentShift.BeginAnimation(TranslateTransform.XProperty,Smooth(new DoubleAnimation(contentShift.X,14,TimeSpan.FromMilliseconds(140)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseIn}}));
                // The bar stays solid all the way down to exactly the pill's shape, then the pill takes over in the same frame (no fade, so no moment
                // where neither shows and no box of the pill inside the bar).
                ShrinksIntoPill=true;
                Grow(current??new Rect(0,0,ActualWidth,ActualHeight),into.Value,320,new SpringEase(1,1.1),()=>
                {
                    ShrinksIntoPill=false;
                    if(open)return;
                    var shrunk=Shrunk;Shrunk=null;if(shrunk!=null)shrunk();
                    // The bar stays fully solid underneath while the pill's border and veil fade in on top of it (the pill is drawn above the bar); once the
                    // pill covers it completely the bar is taken away. Fading both at once let the background show through for a moment, which looked like a flash.
                    var handOver=Smooth(new DoubleAnimation(1,1,TimeSpan.FromMilliseconds(PillHandOver)));
                    handOver.Completed+=(s,e)=>
                    {
                        if(open)return;
                        Visibility=Visibility.Collapsed;Reveal=null;
                        barContent.BeginAnimation(OpacityProperty,null);barContent.Opacity=1;
                        contentShift.BeginAnimation(TranslateTransform.XProperty,null);contentShift.X=0;
                    };
                    BeginAnimation(OpacityProperty,handOver);
                },30,true);
                return;
            }
            Reveal=null;
            var fade=new DoubleAnimation(Opacity,0,TimeSpan.FromMilliseconds(170));
            fade.Completed+=(s,e)=>{if(!open)Visibility=Visibility.Collapsed;};
            BeginAnimation(OpacityProperty,fade);
            slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(slide.Y,BarHeight*.35,TimeSpan.FromMilliseconds(170)){EasingFunction=ease});
        }
        // The bar's grow and shrink run at the monitor's own refresh rate (WPF holds animations to 60 frames a second unless told otherwise).
        [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr window);
        [System.Runtime.InteropServices.DllImport("user32.dll")]static extern int ReleaseDC(IntPtr window,IntPtr dc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]static extern int GetDeviceCaps(IntPtr dc,int index);
        static int screenRate;
        [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
        static IntPtr rateMonitor;
        internal static void FollowDisplay(Window owner,bool force=false)
        {
            var handle=new System.Windows.Interop.WindowInteropHelper(owner).Handle;
            if(handle==IntPtr.Zero)return;
            var monitor=MonitorFromWindow(handle,2);
            if(!force&&monitor==rateMonitor)return;
            try
            {
                var device=System.Windows.Forms.Screen.FromHandle(handle).DeviceName;
                var mode=ResolutionSwitcher.DisplayService.GetCurrentMode(device);
                if(mode==null||mode.Frequency<2)return;
                rateMonitor=monitor;screenRate=Math.Max(60,Math.Min(500,mode.Frequency));
            }
            catch(Exception){rateMonitor=IntPtr.Zero;}
        }
        internal static int ScreenRate
        {
            get
            {
                if(screenRate>0)return screenRate;
                int rate=60;
                try{IntPtr dc=GetDC(IntPtr.Zero);try{rate=GetDeviceCaps(dc,116);}finally{ReleaseDC(IntPtr.Zero,dc);}}catch(Exception){}
                return screenRate=Math.Max(60,Math.Min(360,rate<=1?60:rate));
            }
        }
        internal static T Smooth<T>(T timeline) where T:Timeline{Timeline.SetDesiredFrameRate(timeline,ScreenRate);return timeline;}
        // Where the player buttons' glass is, in the bar's own space, for the bar to grow out of and shrink back into (null: just slide in and out).
        internal Func<Rect?> GrowFrom;
        // True while the bar is shrinking into the pill; Shrunk is called once it has (the pill's own face comes back then).
        internal bool ShrinksIntoPill;
        internal Action Shrunk;
        // How long the bar and the pill cross-fade where they meet, at the start of opening and the end of closing.
        internal const int PillHandOver=140;
        // Shows only the part of the bar inside a rounded rectangle that moves from one shape to another, then shows the whole bar again.
        Grid barContent;
        readonly TranslateTransform contentShift=new TranslateTransform();
        internal static DrawingBrush RevealMask(RectangleGeometry shape,Size size)
        {
            return new DrawingBrush(new GeometryDrawing(Brushes.White,null,shape)){
                ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(size),Stretch=Stretch.Fill};
        }
        void Grow(Rect from,Rect to,int milliseconds,IEasingFunction ease,Action done,int delay=0,bool keepShape=false)
        {
            var shape=new RectangleGeometry(from,10,10);
            Reveal=shape;
            var span=TimeSpan.FromMilliseconds(milliseconds);
            var move=Smooth(new RectAnimation(from,to,span){EasingFunction=ease,BeginTime=TimeSpan.FromMilliseconds(delay)});
            // Growing ends showing the whole bar again; shrinking can keep the pill shape (keepShape) while the bar fades into the pill.
            move.Completed+=(s,e)=>{if(!ReferenceEquals(Reveal,shape))return;if(!keepShape)Reveal=null;if(done!=null)done();};
            shape.BeginAnimation(RectangleGeometry.RectProperty,move);
            double r0=from.Width<to.Width?10:14,r1=from.Width<to.Width?14:10;
            shape.BeginAnimation(RectangleGeometry.RadiusXProperty,Smooth(new DoubleAnimation(r0,r1,span){BeginTime=move.BeginTime}));
            shape.BeginAnimation(RectangleGeometry.RadiusYProperty,Smooth(new DoubleAnimation(r0,r1,span){BeginTime=move.BeginTime}));
        }
        // A spring, the way Apple animates: a damped oscillation that starts fast and settles smoothly. damping 1 settles with no overshoot; below 1 it
        // passes its mark a little and comes back. It is scaled so it has settled by the end of the animation.
        internal sealed class SpringEase:EasingFunctionBase
        {
            readonly double damping,stiffness;
            internal SpringEase(double damping,double stiffness){this.damping=damping;this.stiffness=stiffness;EasingMode=EasingMode.EaseIn;}
            // The spring is scaled so it lands exactly on its end value: left as it is it stopped a fraction short (99.6%), and the full-window player
            // ended a few pixels smaller than the window, leaving a dark line along its top and right edges.
            protected override double EaseInCore(double t)
            {
                if(t>=1)return 1;
                return Spring(t)/Spring(1);
            }
            double Spring(double t)
            {
                double zeta=Math.Max(.1,Math.Min(1,damping)),omega=9.5*stiffness;
                if(zeta>=.999)return 1-(1+omega*t)*Math.Exp(-omega*t);
                double wd=omega*Math.Sqrt(1-zeta*zeta);
                return 1-Math.Exp(-zeta*omega*t)*(Math.Cos(wd*t)+zeta*omega/wd*Math.Sin(wd*t));
            }
            protected override Freezable CreateInstanceCore(){return new SpringEase(damping,stiffness);}
        }
        void ShowProgress()
        {
            seek.Seekable=Core.canSeek;
            seek.SetFraction(Core.progressValue/Core.progressLength);
            if(seek.Dragging)return;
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
    }
}
