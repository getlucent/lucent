using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Lucent
{
    internal sealed partial class Shell
    {
        int pageMotion;
        // The page runs up to the top of the window and scrolls under the window buttons, instead of being cut off at a bar below them. Its first line starts this far
        // down (the height of the top strip: 8 above it, the strip itself and the gap under it), so nothing sits differently when it is not scrolled.
        const double PageTop=54;
        double pageInset;
        Grid pageLayer,pageArea,pageHost;
        readonly Dictionary<string,ScrollViewer> pageSlots=new Dictionary<string,ScrollViewer>();
        readonly Dictionary<string,ContentControl> pageHolders=new Dictionary<string,ContentControl>();

        // Every page lives in a scroller of its own, attached once and kept there. Changing tabs only fades one scroller
        // out and the next one in, so nothing is laid out, re-attached or drawn for the first time during the motion.
        ScrollViewer PageSlot(string key)
        {
            ScrollViewer slot;
            if(pageSlots.TryGetValue(key,out slot))return slot;
            var holder=new ContentControl {Content=pages[key],Focusable=false,FocusVisualStyle=null,Margin=new Thickness(0,PageTop,0,pageInset)};
            slot=new LucentScroller {Content=holder,Focusable=false,FocusVisualStyle=null,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,0,-10,0),Padding=new Thickness(0,0,20,0),Visibility=Visibility.Hidden,Opacity=0,IsHitTestVisible=false,RenderTransform=new TranslateTransform()};
            slot.Template=(ControlTemplate)Resources["PageScroll"];
            if(key=="Profiles")slot.ScrollChanged+=(s,e)=>UpdateGameBack();
            pageSlots[key]=slot;
            pageHolders[key]=holder;
            pageLayer.Children.Add(slot);
            return slot;
        }
        // While the window is being resized, the pages that are not showing are left out of layout. A hidden element is still measured and arranged at every
        // change of width, so dragging the sides of the window laid out every other page again at each step (about a quarter of a second per step with six
        // pages). They come back one by one once the window has settled, so changing tabs stays quick.
        DispatcherTimer pageRestore;
        void RestPages()
        {
            if(pageRestore!=null)pageRestore.Stop();
            foreach(var slot in pageSlots.Values)
                if(!ReferenceEquals(slot,contentScroll)&&slot.Visibility==Visibility.Hidden&&slot.Opacity<.01)slot.Visibility=Visibility.Collapsed;
            // The settings, kept laid out while hidden so they open at once, are a large part of what the window lays out at every step: they too wait out the resize.
            if(settingsLayer!=null&&!settingsOpen&&settingsLayer.Visibility==Visibility.Hidden){settingsLayer.Visibility=Visibility.Collapsed;settingsRested=true;}
        }
        bool settingsRested,warmed;
        // The first time the window is dragged larger or smaller everything it does about that runs for the first time, which showed as one long stall at the start
        // of the drag. A change of 2 pixels there and back, made once while the app is idle, runs all of it beforehand.
        // The first time the lyrics or any large text is laid out in the display font, the font and its shapes are loaded, which held up the first opening of the lyrics for
        // a quarter of a second. Laying out a long line once in advance spends that while nothing is happening.
        internal static void WarmText()
        {
            foreach(var weight in new[]{FontWeights.Bold,FontWeights.Medium})
                foreach(var family in new[]{Design.DisplayFont,Design.Font})
                {
                    var probe=new TextBlock {Text="The quick brown fox jumps over the lazy dog, and then she said \"hello\" (again) \u2014 caf\u00e9, na\u00efve, 0123456789 ?!",FontFamily=family,FontWeight=weight,FontSize=30,TextWrapping=TextWrapping.Wrap,Width=360};
                    probe.Measure(new Size(360,double.PositiveInfinity));
                }
            // And a whole list of lyrics once, off screen: the first real one built (about a tenth of a second) is what made the first opening of the lyrics catch.
            var view=new LyricsView();
            view.SetLyrics(LyricsService.Parse(string.Join("\n",System.Linq.Enumerable.Range(0,24).Select(k=>"[00:"+(k*2).ToString("00")+".00] This is a line of a song that is long enough to wrap onto a second line sometimes, number "+k)),null));
            view.Measure(new Size(360,520));view.Arrange(new Rect(0,0,360,520));view.UpdateLayout();
            view.SetLyrics(null);
        }
        // The first opening of the big player did everything for the first time at once (its code, its layout, decoding the cover at full size), which showed as a
        // stall right when its opening motion should play. All of that is done once beforehand, while the app is idle and the player is not showing.
        internal void WarmBigPlayer()
        {
            if(bigPlayerView==null||bigPlayerOpen)return;
            try
            {
                if(ambientTrack!=null&&bigPlayerView.Core.Track==null)bigPlayerView.Core.SetTrack(CopyTrack(ambientTrack));
                bigPlayerView.Warm();
            }
            catch(Exception){}
        }
        internal void WarmResize()
        {
            WarmText();
            if(!IsVisible||WindowState!=WindowState.Normal||movingWindow||double.IsNaN(Width))return;
            double width=Width;
            Width=width+2;UpdateLayout();
            Width=width;UpdateLayout();
        }
        void WakePages()
        {
            if(pageRestore==null)
            {
                pageRestore=new DispatcherTimer(DispatcherPriority.ApplicationIdle){Interval=TimeSpan.FromMilliseconds(70)};
                pageRestore.Tick+=(s,e)=>
                {
                    foreach(var slot in pageSlots.Values)
                        if(!ReferenceEquals(slot,contentScroll)&&slot.Visibility==Visibility.Collapsed){slot.Visibility=Visibility.Hidden;pageRestore.Interval=TimeSpan.FromMilliseconds(70);return;}
                    if(settingsRested){settingsRested=false;if(settingsLayer!=null&&!settingsOpen&&settingsLayer.Visibility==Visibility.Collapsed)settingsLayer.Visibility=Visibility.Hidden;}
                    pageRestore.Stop();
                };
            }
            pageRestore.Interval=TimeSpan.FromMilliseconds(700);pageRestore.Start();
        }
        static void HideSlot(ScrollViewer slot)
        {
            if(slot.Visibility!=Visibility.Visible&&!slot.IsHitTestVisible&&slot.Opacity==0&&!slot.HasAnimatedProperties)return;
            slot.BeginAnimation(OpacityProperty,null);
            var hiddenMove=(TranslateTransform)slot.RenderTransform;
            hiddenMove.BeginAnimation(TranslateTransform.YProperty,null);hiddenMove.BeginAnimation(TranslateTransform.XProperty,null);hiddenMove.X=0;
            slot.Opacity=0;
            if(slot.Visibility!=Visibility.Collapsed)slot.Visibility=Visibility.Hidden;
            slot.IsHitTestVisible=false;
        }
        // Keep taskbar minimize/restore native. Tray transitions use WindowGhost.
        void MinimizeWithMotion()
        {
            if(trayReturning||trayLeaving)
            {
                trayMotion++;trayReturning=trayLeaving=false;ghost.Stop();
                WindowGhost.Cloak(this,false);
            }
            WindowState=WindowState.Minimized;
        }
        void InstallWindowMotion()
        {
            if(TestMode)return;
            SourceInitialized+=(s,e)=>PlayerBar.FollowDisplay(this);
            LocationChanged+=(s,e)=>PlayerBar.FollowDisplay(this);
            IsVisibleChanged+=(s,e)=>
            {
                if(closing||!IsVisible||warmed)return;
                warmed=true;
                var warm=new DispatcherTimer(DispatcherPriority.ApplicationIdle){Interval=TimeSpan.FromMilliseconds(650)};
                int step=0;
                warm.Tick+=(a,b)=>
                {
                    if(closing||!IsVisible){warm.Stop();if(!closing)warmed=false;return;}
                    if(movingWindow||trayLeaving||trayReturning||settingsOpen||bigPlayerOpen||WindowState==WindowState.Minimized){warm.Interval=TimeSpan.FromSeconds(3);return;}
                    // Never resize a visible HWND to prewarm it. Split font/player work across idle turns.
                    if(step==0)WarmBigPlayer();
                    else if(step==1)WarmText();
                    else{warm.Stop();ghost.Prepare();}
                    step++;warm.Interval=TimeSpan.FromMilliseconds(500);
                };
                warm.Start();
            };
        }
        void ChangePage(string key,bool animate)
        {
            int motion=++pageMotion;
            bool fresh=!pageSlots.ContainsKey(key)||pageSlots[key].Visibility==Visibility.Collapsed;
            var next=PageSlot(key);
            var old=ReferenceEquals(contentScroll,next)?null:contentScroll;
            // On a third click mid-transition the previous destination can still
            // be almost transparent. Keep the more visible layer for the handoff.
            foreach(var slot in pageSlots.Values)
                if(slot!=next&&slot.Visibility==Visibility.Visible&&slot.Opacity>.001&&(old==null||slot.Opacity>old.Opacity))old=slot;
            contentScroll=next;
            UpdateGameBack();
            content=pageHolders[key];
            content.Margin=new Thickness(0,PageTop,0,pageInset);
            foreach(var slot in pageSlots.Values)if(!ReferenceEquals(slot,next)&&!ReferenceEquals(slot,old))HideSlot(slot);
            var rise=(TranslateTransform)next.RenderTransform;
            // Like tabs on Apple's systems, the page slides in from the side of the tab you moved to (from the right going right, from the left going left),
            // and the page you left slides a little the other way as it fades.
            string oldKey=null;foreach(var pair in pageSlots)if(ReferenceEquals(pair.Value,old))oldKey=pair.Key;
            int direction=Math.Sign(PageOrder(key)-PageOrder(oldKey));if(direction==0)direction=1;
            // A tab left a moment ago may still be fading out; fading it back in continues from where it is.
            double start=fresh?0:Math.Max(0,Math.Min(1,next.Opacity)),lift=fresh||start<.02?22*direction:rise.X;
            next.BeginAnimation(OpacityProperty,null);
            rise.BeginAnimation(TranslateTransform.YProperty,null);rise.BeginAnimation(TranslateTransform.XProperty,null);rise.Y=0;
            next.Visibility=Visibility.Visible;
            next.IsHitTestVisible=true;
            if(old!=null)old.IsHitTestVisible=false;
            if(!animate||old==null||preferences.PerformanceMode)
            {
                next.Opacity=1;
                rise.Y=0;rise.X=0;
                if(old!=null)HideSlot(old);
                return;
            }
            start=Math.Max(start,1-old.Opacity);
            next.Opacity=start;
            rise.X=lift;
            // Start both sides on the same render pass. The previous version waited
            // two frames for an unvisited tab and kept a separate fallback timer.
            var duration=TimeSpan.FromMilliseconds(155);
            var ease=new QuadraticEase {EasingMode=EasingMode.EaseOut};
            var glide=PlayerBar.Smooth(new DoubleAnimation(rise.X,0,TimeSpan.FromMilliseconds(215)){EasingFunction=new CubicEase {EasingMode=EasingMode.EaseOut}});
            glide.Completed+=(s,e)=>{if(motion==pageMotion)SettlePage();};
            next.BeginAnimation(OpacityProperty,PlayerBar.Smooth(new DoubleAnimation(start,1,duration){EasingFunction=ease}));
            rise.BeginAnimation(TranslateTransform.XProperty,glide);
            var oldMove=(TranslateTransform)old.RenderTransform;
            oldMove.BeginAnimation(TranslateTransform.XProperty,PlayerBar.Smooth(new DoubleAnimation(oldMove.X,-10*direction,duration){EasingFunction=ease}));
            var fadeOut=PlayerBar.Smooth(new DoubleAnimation(1-start,0,duration){EasingFunction=ease});
            fadeOut.Completed+=(s,e)=>{if(motion==pageMotion&&contentScroll!=old)HideSlot(old);};
            old.BeginAnimation(OpacityProperty,fadeOut);
        }
        // Where a page sits along the tabs (left to right), for the direction a page slides in from.
        static int PageOrder(string key)
        {
            int index=Array.IndexOf(new[]{"Home","Profiles","Video","Resolution","Crosshair","Visual tools","Game Boost","Settings"},key);
            return index<0?0:index;
        }
        // Ends any page motion at once, with the current page fully shown and the others hidden.
        internal void SettlePage()
        {
            pageMotion++;
            foreach(var slot in pageSlots.Values)
            {
                if(ReferenceEquals(slot,contentScroll))
                {
                    slot.BeginAnimation(OpacityProperty,null);
                    ((TranslateTransform)slot.RenderTransform).BeginAnimation(TranslateTransform.YProperty,null);
                    ((TranslateTransform)slot.RenderTransform).BeginAnimation(TranslateTransform.XProperty,null);
                    slot.Opacity=1;
                    ((TranslateTransform)slot.RenderTransform).Y=0;((TranslateTransform)slot.RenderTransform).X=0;
                    slot.Visibility=Visibility.Visible;
                    slot.IsHitTestVisible=true;
                }
                else HideSlot(slot);
            }
        }
        // Prepare each page once without interrupting an active transition.
        void AttachPages()
        {
            // Realize the overview templates once before the first gear click.
            // Keep the layer transparent and out of keyboard/pointer navigation.
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                if(closing||settingsOpen||!IsVisible||movingWindow||settingsLayer.Visibility==Visibility.Visible)return;
                settingsLayer.Opacity=0;
                settingsLayer.IsHitTestVisible=false;
                try
                {
                    settingsLayer.Visibility=Visibility.Visible;
                    settingsLayer.UpdateLayout();
                }
                finally
                {
                    if(!settingsOpen)settingsLayer.Visibility=Visibility.Hidden;
                    settingsLayer.IsHitTestVisible=true;
                    settingsLayer.Opacity=1;
                }
            }));
            var waiting=new Queue<string>(pages.Keys.Where(name=>name!="Settings"&&!pageSlots.ContainsKey(name)));
            // Space first layouts apart and yield to input. ApplicationIdle can
            // starve on a busy desktop, leaving whole pages cold until a click.
            var prepare=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(55)};
            prepare.Tick+=(sender,args)=>{
                if(closing||waiting.Count==0){prepare.Stop();return;}
                if(movingWindow||settingsOpen||bigPlayerOpen||!IsVisible||WindowState==WindowState.Minimized||
                    (contentScroll!=null&&contentScroll.HasAnimatedProperties))
                {
                    prepare.Interval=TimeSpan.FromMilliseconds(350);
                    return;
                }
                prepare.Interval=TimeSpan.FromMilliseconds(55);
                var slot=PageSlot(waiting.Dequeue());
                if(waiting.Count==0)prepare.Stop();
                if(slot.Visibility!=Visibility.Hidden||ReferenceEquals(slot,contentScroll))return;
                // Zero opacity is culled before WPF prepares drawing resources.
                // Keep one frame below a single 8-bit color step, without input.
                slot.IsHitTestVisible=false;slot.Opacity=.001;
                slot.Visibility=Visibility.Visible;
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>{
                    if(slot!=contentScroll&&!slot.HasAnimatedProperties&&slot.Opacity==.001)HideSlot(slot);
                }));
            };
            prepare.Start();
        }
    }
}
