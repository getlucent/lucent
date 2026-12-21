using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Lucent
{
    internal sealed partial class Shell
    {
        readonly Grid windowSurface=new Grid();
        readonly AmbientBackdrop ambientBackdrop=new AmbientBackdrop();
        Border gifShade;
        readonly DispatcherTimer paletteTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(250)};
        readonly MediaSession paletteSession=new MediaSession();
        bool readingPalette;
        string paletteTrack;
        byte[] paletteArtwork;
        BitmapSource paletteBitmap;
        Color mediaAccent=Color.FromRgb(46,46,48);
        Button settingsRailButton;
        Grid settingsLayer;
        Border settingsCard;
        Border settingsShade;
        Button playerDockButton,bigPlayerButton;
        TextBox settingsSearch;
        Border settingsPill;
        ScrollViewer contentScroll,settingsScroll;
        // A blurred copy of the page at exactly its own size, over black so the blur's soft edges never show the sharp page.
        readonly System.Windows.Shapes.Rectangle settingsBackdrop=new System.Windows.Shapes.Rectangle{IsHitTestVisible=false,Margin=new Thickness(-24),Effect=new BlurEffect{Radius=9,RenderingBias=RenderingBias.Performance}};
        VisualBrush settingsBackdropBrush;
        // Cache the blurred result below the animated opacity. The soft image needs fewer pixels than the foreground.
        readonly Grid settingsBackdropLayer=new Grid{IsHitTestVisible=false,Visibility=Visibility.Collapsed,Opacity=0,Background=Brushes.Black,ClipToBounds=true,CacheMode=new BitmapCache(.5)};
        internal static double SpringOut(double t)
        {
            double u=t-1;
            return 1+2.9*u*u*u+1.9*u*u;
        }
        readonly Dictionary<string,SectionPanel> settingsSections=new Dictionary<string,SectionPanel>();
        readonly Dictionary<string,Button> settingsCategoryButtons=new Dictionary<string,Button>();
        ContentControl settingsContent;
        TextBlock settingsHeading,settingsDescription;
        string settingsCategory="Appearance";
        bool settingsOpen;
        int settingsTransition;
        EventHandler settingsMotionRendering;
        DispatcherTimer settingsMotionFallback;
        public bool SettingsOpen {get{return settingsOpen;}}
        // The names people see. The keys stay stable, since saved state, shortcuts and the tray refer to them.
        internal static string TabTitle(string key)
        {
            switch(key)
            {
                case "Video":return "Color";
                case "Resolution":return "Display";
                case "Profiles":return "Games";
                case "Game Boost":return "Boost";
                case "Visual tools":return "Vision";
                default:return key;
            }
        }
        void BuildModernNav()
        {
            // The pages are a slim strip of tabs along the top: the logo, one tab per page, and the settings gear at the end.
            var items=new StackPanel {Orientation=Orientation.Horizontal};
            var logo=new Border {Width=34,Height=28,Margin=new Thickness(2,0,4,0),Background=Brushes.Transparent,Cursor=Cursors.Hand,Child=Art.Logo(22),HorizontalAlignment=HorizontalAlignment.Left};
            logo.MouseLeftButtonUp+=(s,e)=>ShowPage("Home");
            navContent.Children.Add(logo);
            foreach(string name in new[]{"Home","Profiles","Video","Resolution","Crosshair","Visual tools","Game Boost"})items.Children.Add(ModernNavButton(name));
            settingsRailButton=ModernNavButton("Settings");
            // The lit tab is one pill behind the tabs that slides to the tab you pick (like Apple's segmented controls), instead of each tab lighting up on its own.
            tabItems=items;
            // The pill is a drop of lighter glass: a soft fill, lit from above, with its own bright rim.
            var drop=new LinearGradientBrush(new GradientStopCollection{new GradientStop(Color.FromArgb(62,255,255,255),0),new GradientStop(Color.FromArgb(30,255,255,255),1)},new Point(0,0),new Point(0,1));drop.Freeze();
            var dropRim=new LinearGradientBrush(new GradientStopCollection{new GradientStop(Color.FromArgb(96,255,255,255),0),new GradientStop(Color.FromArgb(18,255,255,255),.6),new GradientStop(Color.FromArgb(40,255,255,255),1)},new Point(0,0),new Point(0,1));dropRim.Freeze();
            var pillGroup=new TransformGroup();pillGroup.Children.Add(tabPillStretch);pillGroup.Children.Add(tabPillMove);
            tabPill=new Border {CornerRadius=new CornerRadius(9),Background=drop,BorderBrush=dropRim,BorderThickness=new Thickness(1),
                HorizontalAlignment=HorizontalAlignment.Left,IsHitTestVisible=false,Width=0,Opacity=0,RenderTransform=pillGroup,RenderTransformOrigin=new Point(.5,.5)};
            var layers=navLayers;layers.Children.Add(tabPill);layers.Children.Add(items);
            items.SizeChanged+=(s,e)=>MoveTabPill(false);
            navContent.Children.Add(layers);
            tabGlass=new LiquidGlass(12,topBar:true) {Content=new Border {Padding=new Thickness(3,2,4,2),Child=navContent}};
            tabStrip=new RevealBorder {Height=32,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Left,Child=tabGlass};
        }
        RevealBorder tabStrip;Border tabPill;StackPanel tabItems;LiquidGlass tabGlass,settingsGlass,buttonsGlass,dockGlass,barGlass;readonly TranslateTransform tabPillMove=new TranslateTransform();readonly ScaleTransform tabPillStretch=new ScaleTransform(1,1);
        // Slides the pill under the tab of the page in view (or puts it there at once).
        void MoveTabPill(bool animate)
        {
            if(tabPill==null||tabItems==null)return;
            Button target=null;
            foreach(var button in navigationButtons)if((string)button.Tag==page&&(string)button.Tag!="Settings")target=button;
            if(target==null||target.ActualWidth<=0){Design.Animate(tabPill,OpacityProperty,tabPill.Opacity,0,140);return;}
            double x=target.TranslatePoint(new Point(),tabItems).X,width=target.ActualWidth;
            bool first=tabPill.Opacity<.01;
            if(!animate||first||preferences.PerformanceMode)
            {
                tabPillMove.BeginAnimation(TranslateTransform.XProperty,null);tabPill.BeginAnimation(WidthProperty,null);
                tabPillMove.X=x;tabPill.Width=width;
                if(first)Design.Animate(tabPill,OpacityProperty,0,1,160);
                return;
            }
            // A soft spring: quick off the mark, a hair past the tab, then settling on it. Like a drop of liquid it stretches along the way it moves and
            // thins a little while it travels, the more the further it goes, and comes back to its shape as it lands.
            var ease=new BackEase{EasingMode=EasingMode.EaseOut,Amplitude=.22};
            var span=TimeSpan.FromMilliseconds(380);
            double travel=Math.Min(1,Math.Abs(x-tabPillMove.X)/240);
            tabPillMove.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(tabPillMove.X,x,span){EasingFunction=ease});
            tabPill.BeginAnimation(WidthProperty,new DoubleAnimation(tabPill.ActualWidth>0?tabPill.ActualWidth:width,width,span){EasingFunction=ease});
            var stretch=new DoubleAnimationUsingKeyFrames();
            stretch.KeyFrames.Add(new SplineDoubleKeyFrame(1+.28*travel,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)),new KeySpline(.3,0,.4,1)));
            stretch.KeyFrames.Add(new SplineDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400)),new KeySpline(.2,.8,.3,1)));
            var thin=new DoubleAnimationUsingKeyFrames();
            thin.KeyFrames.Add(new SplineDoubleKeyFrame(1-.14*travel,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)),new KeySpline(.3,0,.4,1)));
            thin.KeyFrames.Add(new SplineDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400)),new KeySpline(.2,.8,.3,1)));
            tabPillStretch.BeginAnimation(ScaleTransform.ScaleXProperty,stretch);tabPillStretch.BeginAnimation(ScaleTransform.ScaleYProperty,thin);
        }
        readonly List<TextBlock> tabLabels=new List<TextBlock>();
        // A tab: the page's icon and name (the settings gear is just the icon). The page in view is lit.
        Button ModernNavButton(string title)
        {
            bool gear=title=="Settings";
            var icon=Design.RailIcon(title,18);
            UIElement content=icon;
            if(!gear)
            {
                icon.Margin=new Thickness(0,0,title=="Resolution"?7:4,0);
                if(title=="Profiles")icon.RenderTransform=new TranslateTransform(0,-1);
                var label=new TextBlock {Text=TabTitle(title),FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
                tabLabels.Add(label);
                var row=new StackPanel {Orientation=Orientation.Horizontal};
                row.Children.Add(icon);row.Children.Add(label);
                content=row;
            }
            content.Opacity=.62;
            var button=new Button {Content=content,Tag=title,Style=(Style)Resources["TabAction"],Margin=new Thickness(1,0,1,0),ToolTip=null};
            if(!gear)button.Padding=new Thickness(8,0,9,0);
            if(gear){Design.SetStill(button,true);button.Padding=new Thickness(8,0,8,0);button.ToolTip=RailTooltip(TabTitle(title),button,false,null,0,false);}
            System.Windows.Automation.AutomationProperties.SetName(button,TabTitle(title));
            var hover=new SolidColorBrush(Color.FromArgb(0,255,255,255));
            button.Background=hover;
            Action<bool> highlight=over=>{
                bool active=!gear&&title==page;
                Design.Animate(content,OpacityProperty,content.Opacity,over||active?1:.62,over?90:150);
                hover.BeginAnimation(SolidColorBrush.ColorProperty,PlayerBar.Smooth(new ColorAnimation(
                    Color.FromArgb((byte)(over?(active?14:26):0),255,255,255),
                    TimeSpan.FromMilliseconds(Design.Instant?0:over?100:160))));
            };
            button.MouseEnter+=(s,e)=>highlight(true);
            button.MouseLeave+=(s,e)=>highlight(false);
            button.Click+=(s,e)=>{if(title=="Music")MediaPopup();else ShowPage(title);};
            navigationButtons.Add(button);return button;
        }
        // Narrow windows show only the icons, so the tabs never run into the window buttons.
        void FitTabs(double available)
        {
            if(tabStrip==null||tabLabels.Count==0)return;
            foreach(var label in tabLabels)label.Visibility=Visibility.Visible;
            foreach(var label in tabLabels)
            {
                var icon=(FrameworkElement)((StackPanel)label.Parent).Children[0];
                icon.Margin=new Thickness(0,0,label.Text=="Display"?7:4,0);
            }
            tabStrip.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            bool compact=tabStrip.DesiredSize.Width>available;
            foreach(var label in tabLabels)
            {
                label.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
                if(compact)((StackPanel)label.Parent).Children[0].SetValue(MarginProperty,new Thickness(0));
            }
        }
        ToolTip RailTooltip(string title,Button target,bool mirrored=false,Brush surface=null,double clearance=0,bool above=false)
        {
            // Coming back with alt+tab puts the keyboard focus on a button again, and Windows would show its tip as if the pointer were there.
            ToolTipService.SetShowsToolTipOnKeyboardFocus(target,false);
            var slide=new TranslateTransform();
            var tip=new ToolTip{Content=title,PlacementTarget=target,Placement=System.Windows.Controls.Primitives.PlacementMode.Custom,FontFamily=Design.Font,FontSize=13,FontWeight=FontWeights.SemiBold,RenderTransform=slide,Background=surface??tooltipSurface};
            // A control at the window's right edge mirrors the rail placement: beside it, centered, same gap.
            tip.CustomPopupPlacementCallback=(size,anchor,offset)=>above
                ?new[]{new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point((anchor.Width-size.Width)/2,-size.Height-8),System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)}
                :new[]{new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(mirrored?-size.Width-8-clearance:anchor.Width+8,(anchor.Height-size.Height)/2),System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)};
            tip.Opened+=(s,e)=>
            {
                Design.Animate(tip,OpacityProperty,0,1,160);
                if(above)Design.Animate(slide,TranslateTransform.YProperty,4,0,180);
                else Design.Animate(slide,TranslateTransform.XProperty,mirrored?4:-4,0,180);
            };
            return tip;
        }
        void UpdateRailSelection()
        {
            if(!Equals(currentTabIcon.Tag,page))
            {
                currentTabIcon.Tag=page;
                var icon=Design.RailIcon(page,18);
                if(page=="Profiles")icon.RenderTransform=new TranslateTransform(0,-1);
                currentTabIcon.Content=icon;
                System.Windows.Automation.AutomationProperties.SetName(currentTabIcon,TabTitle(page)+", show navigation");
            }
            foreach(var button in navigationButtons)
            {
                bool active=(string)button.Tag==page||((string)button.Tag=="Settings"&&settingsOpen);
                var icon=button.Content as UIElement;if(icon!=null){icon.BeginAnimation(OpacityProperty,null);icon.Opacity=button.IsMouseOver||active&&(string)button.Tag!="Settings"?1:.62;}
            }
            MoveTabPill(IsLoaded);
        }
        Button currentTabIcon;
        Grid navArea;
        Border topTrigger;
        bool navOpen,keyboardNav;
        readonly DispatcherTimer navDelay=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(540)};
        readonly Grid navContent=new Grid();
        readonly Grid navLayers=new Grid {Margin=new Thickness(40,0,0,0),Opacity=0,IsEnabled=false};
        const double RestWidth=84;
        readonly RectangleGeometry navClip=new RectangleGeometry(new Rect(0,0,RestWidth,32),12,12);

        bool InTabZone(double x)
        {
            // Allow some room past Boost, keeping a gap before the Settings island.
            return x<=navArea.ActualWidth+150 && x<settingsGlass.TranslatePoint(new Point(),navArea).X-16;
        }

        void TrackTabPointer(object sender,MouseEventArgs e)
        {
            if(!InTabZone(e.GetPosition(navArea).X))
            {
                if(navOpen&&!keyboardNav&&!navDelay.IsEnabled)navDelay.Start();
                return;
            }
            navDelay.Stop();
            if(!navOpen&&IsActive&&!SettingsShowing&&e.LeftButton==MouseButtonState.Released)
                RevealNavigation(true);
        }

        Grid BuildAutoNavigation()
        {
            // Reserve the strip's hit area so neither the page nor the window controls move.
            navArea=new Grid {Background=Brushes.Transparent,VerticalAlignment=VerticalAlignment.Top,Height=38};
            currentTabIcon=new Button {
                Width=38,Height=28,Margin=new Thickness(40,0,0,0),HorizontalAlignment=HorizontalAlignment.Left,
                Style=(Style)Resources["PlainAction"],Padding=new Thickness(0),Cursor=Cursors.Hand
            };
            Design.SetStill(currentTabIcon,true);
            navContent.Children.Add(currentTabIcon);
            tabStrip.Reveal=navClip;
            // Keep the glass rim on the moving edge while the tabs retain their full layout.
            // Draw the moving rim from the same geometry as the clip. Binding
            // Width to the animation forced a measure pass on every frame.
            var rim=(Grid)tabGlass.Edge;
            rim.Children.Clear();
            var light=new LinearGradientBrush(Color.FromArgb(155,255,255,255),Color.FromArgb(24,255,255,255),90);
            var border=new DrawingBrush(new GeometryDrawing(null,new Pen(light,2),navClip)){
                ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};
            rim.SizeChanged+=(s,e)=>{if(e.NewSize.Width>0&&e.NewSize.Height>0)border.Viewbox=new Rect(e.NewSize);};
            rim.Background=border;
            tabStrip.Background=Brushes.Transparent;
            tabStrip.SizeChanged+=(s,e)=>SetNavWidth(false);
            navArea.Children.Add(tabStrip);
            // The unused part of the title bar remains draggable even with the tabs hidden.
            navArea.MouseLeftButtonDown+=(s,e)=>{
                if(e.OriginalSource==navArea&&e.ClickCount==1)DragMove();
            };
            Deactivated+=(s,e)=>{
                navDelay.Stop();
                keyboardNav=false;
                RevealNavigation(false);
            };
            navDelay.Tick+=(s,e)=>{
                navDelay.Stop();
                if(!keyboardNav&&(!topTrigger.IsMouseOver||!InTabZone(Mouse.GetPosition(navArea).X)))RevealNavigation(false);
            };
            topTrigger.MouseEnter+=TrackTabPointer;
            topTrigger.PreviewMouseMove+=TrackTabPointer;
            topTrigger.MouseLeave+=(s,e)=>{if(!keyboardNav)navDelay.Start();};
            navArea.PreviewMouseDown+=(s,e)=>keyboardNav=false;
            navArea.GotKeyboardFocus+=(s,e)=>{
                // Focus restoration after Alt+Tab must not pin the strip open.
                if(!Keyboard.IsKeyDown(Key.Tab)||Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))return;
                keyboardNav=true;
                RevealNavigation(true);
            };
            navArea.IsKeyboardFocusWithinChanged+=(s,e)=>{
                if(navArea.IsKeyboardFocusWithin)return;
                keyboardNav=false;
                if(!topTrigger.IsMouseOver||!InTabZone(Mouse.GetPosition(navArea).X))navDelay.Start();
            };
            currentTabIcon.Click+=(s,e)=>{
                keyboardNav=InputManager.Current.MostRecentInputDevice is KeyboardDevice;
                RevealNavigation(true);
                var active=navigationButtons.FirstOrDefault(b=>Equals(b.Tag,page));
                if(active!=null)active.Focus();
            };
            navArea.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape&&navOpen)
                {
                    keyboardNav=false;
                    Keyboard.ClearFocus();
                    RevealNavigation(false);
                    e.Handled=true;
                }
                else if(e.Key==Key.Tab||e.Key==Key.Left||e.Key==Key.Right)
                {
                    keyboardNav=true;
                    RevealNavigation(true);
                    if(e.Key!=Key.Tab)
                    {
                        navArea.MoveFocus(new TraversalRequest(e.Key==Key.Right?FocusNavigationDirection.Right:FocusNavigationDirection.Left));
                        e.Handled=true;
                    }
                }
            };
            return navArea;
        }

        void RevealNavigation(bool open)
        {
            if(open==navOpen)return;
            navOpen=open;
            navLayers.IsEnabled=open;
            currentTabIcon.IsHitTestVisible=!open;
            currentTabIcon.IsTabStop=!open;
            bool animate=preferences.Motion&&!preferences.PerformanceMode;
            SetNavWidth(animate);
            FadeNav(navLayers,open,animate?260:0);
            FadeNav(currentTabIcon,!open,animate?155:0);
        }

        // Reveal a single pane from a stationary logo. Clipping keeps label metrics and
        // the cached glass backdrop stable, including when reversing partway through.
        void SetNavWidth(bool animate)
        {
            var end=new Rect(0,0,navOpen?Math.Max(RestWidth,tabStrip.ActualWidth):RestWidth,32);
            var start=navClip.Rect;
            navClip.BeginAnimation(RectangleGeometry.RectProperty,null);
            navClip.Rect=end;
            if(!animate||start==end)return;
            var reveal=PlayerBar.Smooth(new RectAnimation(start,end,TimeSpan.FromMilliseconds(navOpen?420:340)){
                EasingFunction=new CubicEase {EasingMode=navOpen?EasingMode.EaseOut:EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop});
            navClip.BeginAnimation(RectangleGeometry.RectProperty,reveal);
        }

        static void FadeNav(UIElement element,bool visible,int ms)
        {
            double from=element.Opacity;
            element.BeginAnimation(OpacityProperty,null);
            element.Opacity=visible?1:0;
            if(ms>0)element.BeginAnimation(OpacityProperty,PlayerBar.Smooth(new DoubleAnimation(from,element.Opacity,
                TimeSpan.FromMilliseconds(ms)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop}));
        }
        void BuildModernBody()
        {
            var body=new DockPanel {Margin=new Thickness(16,8,16,14)};Grid.SetColumn(body,1);workspace.Children.Add(body);modernBody=body;
            var top=new DockPanel {Height=42,LastChildFill=true,Margin=new Thickness(0,0,0,4)};
            topTrigger=new Border {Background=Brushes.Transparent,Margin=new Thickness(-16,-8,-16,0),Padding=new Thickness(16,8,16,0),Child=top};
            DockPanel.SetDock(topTrigger,Dock.Top);
            body.Children.Add(topTrigger);
            // The tab strip sits on the left of the top row; the window buttons sit on the right.
            var navigation=BuildAutoNavigation();
            DockPanel.SetDock(navigation,Dock.Left);top.Children.Add(navigation);
            top.SizeChanged+=(s,e)=>FitTabs(Math.Max(120,e.NewSize.Width-190));
            var group=new StackPanel {Orientation=Orientation.Horizontal};
            buttonsGlass=new LiquidGlass(11,topBar:true);
            var chrome=new Border {Padding=new Thickness(4,1,4,1),Child=group,Height=32,VerticalAlignment=VerticalAlignment.Top};
            // The window buttons sit on the same glass as the tabs.
            chrome.Child=null;buttonsGlass.Content=new Border {Padding=chrome.Padding,Child=group};chrome.Padding=new Thickness(0);chrome.Child=buttonsGlass;
            DockPanel.SetDock(chrome,Dock.Right);top.Children.Add(chrome);
            windowButtons=chrome;chrome.Loaded+=(s,e)=>UpdatePageClip();chrome.SizeChanged+=(s,e)=>UpdatePageClip();
            AddWindowButtons(group);
            settingsGlass=new LiquidGlass(11,topBar:true) {Width=36,Height=32,VerticalAlignment=VerticalAlignment.Top,
                Margin=new Thickness(8,0,8,0),Content=settingsRailButton};
            DockPanel.SetDock(settingsGlass,Dock.Right);
            top.Children.Add(settingsGlass);
            var drag=new Border {Background=Brushes.Transparent};
            drag.MouseLeftButtonDown+=(s,e)=>
            {
                // A double click on the top does nothing (it used to maximize the window); the maximize button is still there.
                if(e.ClickCount==2)return;
                else DragMove();
            };
            top.Children.Add(drag);
            // The page is under this strip now; the wheel over it still scrolls the page.
            drag.MouseWheel+=(s,e)=>{if(contentScroll!=null&&!settingsOpen&&!bigPlayerOpen){contentScroll.ScrollToVerticalOffset(contentScroll.VerticalOffset-e.Delta);e.Handled=true;}};
            status.Foreground=Muted;status.FontSize=11;status.TextWrapping=TextWrapping.Wrap;
            // The player buttons are one pill that never moves. Its background fades once the bar is up, because the bar is behind them then.
            playerDock=new Border {Height=34,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,16+PlayerBar.BarRight,24+PlayerBar.BarBottom+7),Visibility=Visibility.Collapsed,RenderTransform=new TranslateTransform()};
            Panel.SetZIndex(playerDock,9);
            Design.SetStill(playerDock,true);
            root.Children.Add(playerDock);
            PlaceDock();
            playerArrow=PlayerDockAction("PlayerBar","Show player bar","Toggle player bar",TogglePlayerBar,()=>playerBarShown,0);
            // The toggle shows a window with an empty strip along its bottom, which fills in while the bar is up.
            barOff=(Viewbox)playerArrow.Content;
            barOn=Design.Icon("PlayerBarOn",18);
            barOn.Opacity=0;
            playerArrow.Content=null;
            var barIcons=new Grid();
            barIcons.Children.Add(barOff);
            barIcons.Children.Add(barOn);
            playerArrow.Content=barIcons;
            playerDockButton=PlayerDockAction("OpenPlayer","Open mini player","Toggle mini player",MediaPopup,()=>mediaPlayer!=null,32);
            bigPlayerButton=PlayerDockAction("BigPlayer","Open player","Toggle player",ToggleBigPlayer,()=>bigPlayerOpen||bigPlayerWindow!=null,64);
            var dockButtons=new StackPanel {Orientation=Orientation.Horizontal};
            dockButtons.Children.Add(playerArrow);
            dockButtons.Children.Add(playerDockButton);
            dockButtons.Children.Add(bigPlayerButton);
            // A divider, then the list of what played recently, as the last of the icons.
            dockButtons.Children.Add(new Border {Width=1,Height=18,Background=new SolidColorBrush(Color.FromArgb(70,255,255,255)),Margin=new Thickness(5,0,5,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false});
            historyPanel=new HistoryPanel {Margin=new Thickness(0,58,16,PlayerBar.BarHeight+PlayerBar.BarBottom+37)};
            Panel.SetZIndex(historyPanel,9);
            root.Children.Add(historyPanel);
            historyButton=PlayerDockAction("Queue","Recently played","Toggle recently played",()=>historyPanel.Set(!historyPanel.IsOpen),()=>historyPanel.IsOpen,96);
            historyPanel.OpenChanged+=open=>ShowPlayerOpen(historyButton,open);
            dockButtons.Children.Add(historyButton);
            // The buttons sit on the same liquid glass as the top bar; it fades once the bar is up (the bar grows out of it and is behind them then).
            dockGlass=new LiquidGlass(10);
            var dockFace=new Grid();
            dockFace.Children.Add(dockGlass);
            dockFace.Children.Add(new Border {Background=dockPillBrush,CornerRadius=new CornerRadius(10),Padding=new Thickness(5,3,5,3),Child=dockButtons});
            playerDock.Child=dockFace;
            // The big player covers the whole window, the sidebar included, with its own window buttons.
            var overlayButtons=new StackPanel {Orientation=Orientation.Horizontal};
            var popOut=WindowAction("PopOut",PopOutBigPlayer);
            System.Windows.Automation.AutomationProperties.SetName(popOut,"Pop out player");
            popOut.ToolTip="Pop out player";
            overlayButtons.Children.Add(popOut);
            AddWindowButtons(overlayButtons);
            var overlayChrome=new Border {Background=new SolidColorBrush(Veil(12)),CornerRadius=new CornerRadius(11),Padding=new Thickness(4,2,4,2),Child=overlayButtons,Height=34,Margin=new Thickness(0,8,16,0)};
            var closePlayer=WindowAction("Collapse",()=>SetBigPlayerOpen(false));
            System.Windows.Automation.AutomationProperties.SetName(closePlayer,"Close player");
            closePlayer.ToolTip="Close player";
            // Looking up lyrics sends the song to a public lyrics service, so it stays off until switched on, and the choice is remembered.
            BigPlayerView.LyricsEnabled=()=>preferences.ShowLyrics;
            LyricsView.WordByWord=()=>preferences.WordLyrics;
            ArtistPictures.Enabled=()=>preferences.ArtistPictures;
            BigPlayerView.PerformanceMode=()=>preferences.PerformanceMode;
            BigPlayerView.LyricsChanged=on=>{preferences.ShowLyrics=on;saveTimer.Stop();saveTimer.Start();};
            bigPlayerView=new BigPlayerView(this,TestMode,closePlayer,overlayChrome,true);
            // The cover of the player bar, for the player to grow out of and shrink into. Where the bar will be once it is up: it is hidden while the player is open.
            bigPlayerView.CoverTarget=()=>
            {
                if(!playerBarOpen||!playerDockShown||root.ActualHeight<=0)return (Rect?)null;
                return new Rect(16+PlayerBar.BarLeft+14,root.ActualHeight-14-PlayerBar.BarBottom-PlayerBar.BarHeight+14,40,40);
            };
            Panel.SetZIndex(bigPlayerView,8);
            root.Children.Add(bigPlayerView);
            // The page and its fade-out copy share one frame that gives way to the player bar.
            pageHost=new Grid();
            pageLayer=new Grid();
            pageHost.Children.Add(pageLayer);
            playerBar=new PlayerBar(this,TestMode){OpenBig=()=>SetBigPlayerOpen(true)};
            playerBar.Core.hold=HoldForColors;
            Design.Instant=preferences.PerformanceMode;
            playerBar.Backdrop.On=!preferences.PerformanceMode;
            playerBar.SetGlass(GlassOn);
            playerBar.SetBlurSources(ambientBackdrop,flowHost,pageHost);
            // The buttons' glass sees what the bar sees (and the full-window player when it is open), tinted with the bar's own color, so pill and bar are one material.
            if(dockGlass!=null)dockGlass.Tint=playerBar.Surface;
            // The bar wears exactly the buttons' glass: the same blur of what is behind, the bar's color over it and the same light white veil, sheen and rim.
            barGlass=new LiquidGlass(14);
            barGlass.Tint=playerBar.Surface;
            var barFace=new Grid {IsHitTestVisible=false};
            barFace.Children.Add(barGlass);
            barFace.Children.Add(new Border {Background=MakeFrozen(Color.FromArgb(22,255,255,255)),Opacity=.3,CornerRadius=new CornerRadius(14),IsHitTestVisible=false});
            ApplyGlassBlur();
            playerBar.UseFace(barFace);
            // The bar grows out of the buttons' glass when it opens, and shrinks back into it.
            playerBar.GrowFrom=()=>
            {
                if(playerDock==null||playerDock.Visibility!=Visibility.Visible||playerDock.ActualWidth<=0||Design.Instant)return null;
                try{return playerDock.TransformToVisual(playerBar).TransformBounds(new Rect(0,0,playerDock.ActualWidth,playerDock.ActualHeight));}
                catch(InvalidOperationException){return null;}
            };
            pageHost.SizeChanged+=(s,e)=>{UpdatePageClip();playerBar.FitBlur();};
            playerBar.LayoutUpdated+=(s,e)=>playerBar.FitBlur();
            pageArea=new Grid();
            pageArea.Children.Add(pageHost);
            AddFloatingGameBack();
            pageArea.Children.Add(playerBar);
            // The page is laid out from the top of the window, behind the strip with the window buttons (which is drawn above it and still drags the window).
            pageArea.Margin=new Thickness(0,-PageTop,0,0);
            body.Children.Add(pageArea);
            // The page extends under the header. Only siblings in body share a stacking order.
            Panel.SetZIndex(topTrigger,10);
            if(preferences.PlayerBarOpen)playerBarOpen=true;
        }
        // Minimize, maximize and close, for the title area and for the full-window player.
        void AddWindowButtons(Panel into)
        {
            var minimize=WindowAction("Minimize",MinimizeWithMotion);
            var maximize=WindowAction("Maximize",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
            var close=WindowAction("Close",Close);
            into.Children.Add(minimize);into.Children.Add(maximize);into.Children.Add(close);
            StateChanged+=(s,e)=>
            {
                var icon=Design.ChromeIcon(WindowState==WindowState.Maximized?"Restore":"Maximize");
                icon.Opacity=WindowInk;
                maximize.Content=icon;
            };
        }
        const double WindowInk=Design.WindowInk;
        Border playerDock;
        DockPanel modernBody;
        // The player buttons float over the right end of the player bar, so they follow the page's margins.
        internal void PlaceDock()
        {
            if(playerDock==null)return;
            var m=modernBody!=null?modernBody.Margin:new Thickness(16,8,16,14);
            playerDock.Margin=new Thickness(0,0,m.Right+PlayerBar.BarRight,24+PlayerBar.BarBottom+7-(14-m.Bottom));
        }
        BigPlayerView bigPlayerView;
        PlayerBar playerBar;
        Button playerArrow,historyButton;
        HistoryPanel historyPanel;
        Viewbox barOff,barOn;
        readonly SolidColorBrush dockPillBrush=new SolidColorBrush(Color.FromArgb(22,255,255,255));
        static readonly SolidColorBrush dockPlayerTint=MakeFrozen(Color.FromArgb(70,12,12,14));
        static SolidColorBrush MakeFrozen(Color color){var brush=new SolidColorBrush(color);brush.Freeze();return brush;}
        static readonly System.Windows.Media.Effects.DropShadowEffect dockGlow=MakeGlow();
        static System.Windows.Media.Effects.DropShadowEffect MakeGlow(){var glow=new System.Windows.Media.Effects.DropShadowEffect {Color=Colors.White,ShadowDepth=0,BlurRadius=9,Opacity=.55,RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance};glow.Freeze();return glow;}
        bool playerDockShown,bigPlayerOpen,playerBarOpen,playerBarShown;
        DateTime lastMediaSeen=DateTime.MinValue;
        // A tooltip opens to the left, so a button further right clears its neighbor by tipClearance.
        // The look of a button by the bottom right: nothing but a soft round highlight behind its icon while the pointer is over it.
        static ControlTemplate DockTemplate()
        {
            var template=new ControlTemplate(typeof(Button));
            var face=new FrameworkElementFactory(typeof(Border),"Face");
            face.SetValue(Border.BackgroundProperty,Brushes.Transparent);
            face.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
            var content=new FrameworkElementFactory(typeof(ContentPresenter),"Icon");
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            face.AppendChild(content);
            template.VisualTree=face;
            var hover=new Trigger {Property=UIElement.IsMouseOverProperty,Value=true};
            template.Triggers.Add(hover);
            return template;
        }
        Button PlayerDockAction(string icon,string tip,string name,Action toggle,Func<bool> isOpen,double tipClearance)
        {
            var button=new Button{Content=Design.Icon(icon,18),Style=(Style)Resources["RailAction"],Template=DockTemplate(),Width=32,Height=28,Opacity=.65,Focusable=false};
            button.ToolTip=RailTooltip(tip,button,true,null,tipClearance,true);   // the title appears above the icon
            ToolTipService.SetInitialShowDelay(button,500);
            ToolTipService.SetBetweenShowDelay(button,500);
            System.Windows.Automation.AutomationProperties.SetName(button,name);
            button.Click+=(s,e)=>toggle();
            // The icon is bright and the highlight shows while the pointer is over it; nothing moves or eases.
            // No highlight behind the icon: while the pointer is over it the icon is bright and glows softly. (It takes no keyboard focus, so Space does not
            // press it again after a click.) Opening or closing a player from it keeps that look while the pointer is still on it.
            Action hover=()=>{button.BeginAnimation(OpacityProperty,null);button.Opacity=1;button.Effect=dockGlow;};
            button.MouseEnter+=(s,e)=>hover();
            button.Click+=(s,e)=>Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(()=>{if(button.IsMouseOver)hover();}));
            button.MouseLeave+=(s,e)=>{button.BeginAnimation(OpacityProperty,null);button.Opacity=isOpen()?1:.65;button.Effect=null;};
            return button;
        }        // The player buttons only appear while there is media to control. A short grace period
        // and any open player keep them from flickering away between tracks.
        internal void SetMediaAvailable(bool available)
        {
            if(available)lastMediaSeen=DateTime.UtcNow;
            bool show=preferences.MediaControls&&(available||mediaPlayer!=null||bigPlayerOpen||bigPlayerWindow!=null||DateTime.UtcNow-lastMediaSeen<TimeSpan.FromSeconds(2));
            if(show==playerDockShown)return;
            playerDockShown=show;
            ApplyPlayerBar();
            var slide=(TranslateTransform)playerDock.RenderTransform;
            if(show)
            {
                playerDock.Visibility=Visibility.Visible;
                Design.Animate(playerDock,OpacityProperty,playerDock.Opacity==1?0:playerDock.Opacity,1,200);
                slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(14,0,TimeSpan.FromMilliseconds(280)){EasingFunction=new BackEase{EasingMode=EasingMode.EaseOut,Amplitude=.7}});
                return;
            }
            var fade=new DoubleAnimation(playerDock.Opacity,0,TimeSpan.FromMilliseconds(170));
            fade.Completed+=(s,e)=>{if(!playerDockShown)playerDock.Visibility=Visibility.Collapsed;};
            playerDock.BeginAnimation(OpacityProperty,fade);
            slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,10,TimeSpan.FromMilliseconds(170)));
        }
        Button WindowAction(string name,Action action){return Design.WindowButton((Style)Resources["ChromeAction"],name,action);}
        // Only one player is on screen at a time: opening one closes the others, and the bar steps aside until they are gone.
        // Switching from one player to another counts too: while the old one closes (before the new one exists) the bar must not pop up in between.
        bool PlayerElsewhere {get{return bigPlayerOpen||bigPlayerWindow!=null||mediaPlayer!=null||switchingPlayers;}}
        bool switchingPlayers;
        void CloseOtherPlayers(string keep)
        {
            switchingPlayers=keep=="big"||keep=="window"||keep=="mini";
            try
            {
                if(keep!="big")SetBigPlayerOpen(false);
                if(keep!="window"&&bigPlayerWindow!=null)bigPlayerWindow.CloseImmediately();
                if(keep!="mini"&&mediaPlayer!=null)mediaPlayer.CloseImmediately();
            }
            finally{switchingPlayers=false;}
        }
        void TogglePlayerBar()
        {
            if(playerBarShown){SetPlayerBarOpen(false);return;}
            CloseOtherPlayers("bar");
            SetPlayerBarOpen(true);
            ApplyPlayerBar();
        }
        // The bar along the bottom shows only while media is detected, only if it was switched on, and only when no other player is up.
        void SetPlayerBarOpen(bool open)
        {
            if(open==playerBarOpen)return;
            playerBarOpen=open;
            preferences.PlayerBarOpen=open;
            saveTimer.Stop();saveTimer.Start();
            ApplyPlayerBar();
        }
        // With the bar up, the page stops at the bar's top edge: below it is the player bar.
        // The window buttons are drawn above the page (which runs up to the top edge behind them); their pill is dark enough that what scrolls under it does not show through.
        Border windowButtons;
        void UpdatePageClip()
        {
            if(pageHost==null||pageHost.ActualHeight<=0||pageHost.ActualWidth<=0)return;
            double width=pageHost.ActualWidth,height=pageHost.ActualHeight;
            // With the glass the page runs on underneath the bar, so there is something behind it to see through (its own end still keeps clear of the bar: see
            // pageInset). Without the glass the page ends where the bar begins.
            double bottom=(!GlassOn&&playerBarShown)?Math.Max(0,height-(PlayerBar.BarHeight+PlayerBar.BarBottom)):height;
            if(bottom>=height){pageHost.Clip=null;return;}
            Geometry shape=new RectangleGeometry(new Rect(0,0,width,bottom));
            if(shape.CanFreeze)shape.Freeze();
            pageHost.Clip=shape;
        }        internal void ApplyPlayerBar()
        {
            bool show=playerBarOpen&&playerDockShown&&!PlayerElsewhere;
            if(show==playerBarShown)return;
            playerBarShown=show;
            ShowPlayerOpen(playerArrow,show);
            ((ToolTip)playerArrow.ToolTip).Content=show?"Hide player bar":"Show player bar";
            Design.Animate(barOn,OpacityProperty,barOn.Opacity,show?1:0,200);
            Design.Animate(barOff,OpacityProperty,barOff.Opacity,show?0:1,200);
            playerBar.SetOpen(show);
            UpdatePageClip();
            // The page makes room above the bar, and the buttons' pill fades, since the bar is behind them now.
            // The page runs on underneath the bar (the bar is glass), so what scrolls past shows through it; the page's end keeps clear of the bar.
            pageInset=show?PlayerBar.PageInset:0;
            // Reserve the scroll extent once. At the bottom of a long page,
            // visually ease out the offset that would otherwise snap on close.
            if(content!=null)
            {
                double excess=!show&&contentScroll!=null?Math.Max(0,contentScroll.VerticalOffset-
                    Math.Max(0,contentScroll.ScrollableHeight-PlayerBar.PageInset)):0;
                content.Margin=new Thickness(0,PageTop,0,pageInset);
                if(excess>0&&!Design.Instant)
                {
                    var shift=new TranslateTransform();content.RenderTransform=shift;
                    shift.BeginAnimation(TranslateTransform.YProperty,PlayerBar.Smooth(new DoubleAnimation(-excess,0,TimeSpan.FromMilliseconds(200)){
                        EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop}));
                }
            }
            // The pill hands over to the bar without ever showing inside it: its glass and border go the moment the bar starts growing (the bar starts as exactly
            // the pill's shape), and come back only once the bar has shrunk all the way into it. (Fading them across the motion showed a box inside the bar.)
            if(show)SetPillFace(false,true);
            else if(playerBar.ShrinksIntoPill)playerBar.Shrunk=()=>{if(!playerBarShown)SetPillFace(true,true);};
            else SetPillFace(true);
        }
        // The pill's own face: its glass (with its border) and its light veil. Hidden at once when the bar grows out of it; shown with a short fade when the
        // bar has shrunk into it (the bar fades out over it at the same time), so the border does not appear in a flash.
        void SetPillFace(bool on,bool fade=false)
        {
            var veil=Color.FromArgb(on?(byte)22:(byte)0,255,255,255);
            if(fade&&!Design.Instant)
            {
                var span=TimeSpan.FromMilliseconds(PlayerBar.PillHandOver);
                dockPillBrush.BeginAnimation(SolidColorBrush.ColorProperty,PlayerBar.Smooth(new ColorAnimation(veil,on?span:TimeSpan.FromMilliseconds(110)){EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}}));
                if(dockGlass!=null)dockGlass.BeginAnimation(OpacityProperty,PlayerBar.Smooth(new DoubleAnimation(dockGlass.Opacity,on?1:0,on?span:TimeSpan.FromMilliseconds(110)){EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}}));
                return;
            }
            dockPillBrush.BeginAnimation(SolidColorBrush.ColorProperty,null);dockPillBrush.Color=veil;
            if(dockGlass!=null){dockGlass.BeginAnimation(OpacityProperty,null);dockGlass.Opacity=on?1:0;}
        }
        // Centering on the cursor's monitor would hang the window off a smaller or portrait display.
        void AvoidTooSmallScreen()
        {
            var area=System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
            if(area.Width>=Width&&area.Height>=Height)return;
            var main=SystemParameters.WorkArea;
            WindowStartupLocation=WindowStartupLocation.Manual;
            Left=main.Left+Math.Max(0,(main.Width-Width)/2);
            Top=main.Top+Math.Max(0,(main.Height-Height)/2);
        }
        void InitializeAdaptiveTheme()
        {
            Design.EnableSliderJump();
            InstallWindowMotion();
            root.Children.Insert(0,ambientBackdrop);Panel.SetZIndex(ambientBackdrop,0);
            // Moving colors sit just above the still ones, under everything else, with a little shade so text stays easy to read.
            flowHost.Children.Add(flowBackdrop);
            root.Children.Insert(1,flowHost);Panel.SetZIndex(flowHost,1);
            StateChanged+=(s,e)=>
            {
                SettleSettingsWhenHidden();
                HoldFlowForShell();
            };
            IsVisibleChanged+=(s,e)=>
            {
                SettleSettingsWhenHidden();
                HoldFlowForShell();
            };
            // While the window is being dragged larger or smaller the colors rest, so every frame goes to resizing.
            var resizeSettle=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(220)};
            resizeSettle.Tick+=(s,e)=>{resizeSettle.Stop();HoldFlowForShell();WakePages();};
            SizeChanged+=(s,e)=>{flowBackdrop.Hold(true);resizeSettle.Stop();resizeSettle.Start();if(e.WidthChanged||e.HeightChanged)RestPages();};
            gifShade=new Border {IsHitTestVisible=false,Visibility=Visibility.Collapsed,Background=new LinearGradientBrush(new GradientStopCollection {new GradientStop(Color.FromArgb(50,0,0,0),0),new GradientStop(Color.FromArgb(155,0,0,0),1)},new Point(0,0),new Point(0,1))};
            Panel.SetZIndex(gifShade,2);
            root.Children.Add(gifShade);
            paletteTimer.Tick+=async(s,e)=>await ReadAmbientMedia();
            // A change the music app reports (a skip) is read at once for the colors too, instead of at the next look.
            if(!TestMode)paletteSession.Changed+=()=>{try{Dispatcher.BeginInvoke(new Action(async()=>await ReadAmbientMedia()));}catch(Exception){}};
            Loaded+=(s,e)=>{if(!TestMode)paletteTimer.Start();};
            SizeChanged+=(s,e)=>SizeSettingsPanel();
            KeyDown+=(s,e)=>
            {
                if(e.Key==Key.Escape&&settingsOpen&&!e.Handled)
                {
                    SetSettingsOpen(false);
                    e.Handled=true;
                }
                else if(e.Key==Key.Escape&&zoomed&&!e.Handled)
                {
                    // A way out that needs no shortcut: Lucent keeps the keyboard even while the zoom is up.
                    zoomed=false;zoomHoldActive=false;
                    UpdateEffects();
                    e.Handled=true;
                }
                else if(e.Key==Key.Escape&&bigPlayerOpen&&!e.Handled)
                {
                    SetBigPlayerOpen(false);
                    e.Handled=true;
                }
                else if(!e.Handled)ForwardScrollKey(e);
            };
        }
        // Scrollbars are hidden and the viewers are not focus stops, so keys no
        // control consumed still have to reach the visible page.
        void ForwardScrollKey(KeyEventArgs e)
        {
            var scroll=settingsOpen?settingsScroll:contentScroll;if(scroll==null||e.KeyboardDevice.Modifiers!=ModifierKeys.None)return;
            var focused=Keyboard.FocusedElement;bool unfocused=focused==null||ReferenceEquals(focused,this);
            switch(e.Key)
            {
                case Key.PageUp:scroll.PageUp();break;
                case Key.PageDown:scroll.PageDown();break;
                case Key.Home:scroll.ScrollToTop();break;
                case Key.End:scroll.ScrollToEnd();break;
                case Key.Up:if(!unfocused)return;scroll.LineUp();break;
                case Key.Down:if(!unfocused)return;scroll.LineDown();break;
                default:return;
            }
            e.Handled=true;
        }
        // How long nothing has been playing. After a few seconds of it every player (mini, big, popped out) is closed: there is nothing for them to show.
        DateTime noMediaSince;
        const double NoMediaSeconds=4;
        void CloseWhenNoMedia(bool available)
        {
            if(available){noMediaSince=default(DateTime);return;}
            if(noMediaSince==default(DateTime))noMediaSince=DateTime.UtcNow;
            if(TestMode||!PlayerElsewhere||(DateTime.UtcNow-noMediaSince).TotalSeconds<NoMediaSeconds)return;
            CloseOtherPlayers("none");
        }
        async Task ReadAmbientMedia()
        {
            // With the window hidden or minimized the app does not draw anything for the music, but a player window of its own (mini, popped out) still needs to know when the music is gone.
            bool hidden=!IsVisible||WindowState==WindowState.Minimized;
            if(movingWindow||readingPalette||closing||!preferences.MediaControls||(hidden&&mediaPlayer==null&&bigPlayerWindow==null))return;
            readingPalette=true;
            try
            {
                var track=await paletteSession.Read();
                if(closing)return;
                CloseWhenNoMedia(track!=null);
                if(hidden)return;
                SetMediaAvailable(track!=null);PlayHistory.Add(track);
                ambientTrack=track;
                if(bigPlayerView!=null&&!bigPlayerOpen&&track!=null)bigPlayerView.Core.PrepareArtwork(track.Artwork);
                UpdateFlowBackdrop();
                if(customBackgroundLoaded&&preferences.Artwork)
                {
                    UpdateHome();
                    animatedBackground.RefreshAccent();
                    UpdateAmbientColor();
                    return;
                }
                PrepareTrackColors(track);
                // The Now playing card shows the new song with the new colors, not before them.
                colorSync.AfterFlush(UpdateHome);
            }
            catch{ }finally{readingPalette=false;}
        }
        // Works out the colors of a song's cover (once per song) and starts the change to them.
        void PrepareTrackColors(MediaTrack track)
        {
            string key=track==null?"":track.Source+"|"+track.Title+"|"+track.Artist;
            if(key==paletteTrack&&MediaSession.SameArtwork(paletteArtwork,track==null?null:track.Artwork))return;
            paletteTrack=key;paletteArtwork=track==null?null:track.Artwork;paletteBitmap=null;mediaAccent=Color.FromRgb(46,46,48);
            if(paletteArtwork!=null)using(var stream=new MemoryStream(paletteArtwork))
            {
                var bitmap=new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption=BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth=128;
                bitmap.StreamSource=stream;
                bitmap.EndInit();
                bitmap.Freeze();
                paletteBitmap=bitmap;
                mediaAccent=Design.Palette(PaletteField);
            }
            UpdateAmbientColor();
        }
        // The bar asks before it shows a new song: the song's colors begin to change first (the bar may read the song before the app's own read does), and the song is
        // shown at the same moment the colors start.
        void HoldForColors(MediaTrack track,Action show)
        {
            if(TestMode||track==null||preferences.PerformanceMode||!Adaptive||(customBackgroundLoaded&&preferences.Artwork)||!IsVisible||WindowState==WindowState.Minimized){show();return;}
            try{PrepareTrackColors(track);}catch(Exception){show();return;}
            colorSync.AfterFlush(show);
        }
        // The drifting colors of the artwork behind the app (the same motion as the mini player). They show while something is playing and the
        // setting is on; they only move while it is playing, and rest when it is paused, when the window is minimized or hidden.
        // The same colors as the players: the same cover, light, color and shade (only how fast it drifts differs), so the app, the bar and every player match.
        readonly FlowingBackdrop flowBackdrop=new FlowingBackdrop {Player=true,LightCap=185,Lively=true,Speed=1.9,Travel=1.5,Shade=.45,Detail=FlowingBackdrop.BigDetail};
        readonly Grid flowHost=new Grid {Visibility=Visibility.Collapsed,IsHitTestVisible=false};
        BitmapSource flowCover;
        // The cover as the backdrops see it: its minor colors pulled to the one it has the most of. (The sections keep following the cover's average.)
        BitmapSource fieldSource,fieldResult;
        BitmapSource PaletteField
        {
            get
            {
                if(paletteBitmap==null)return null;
                if(!ReferenceEquals(fieldSource,paletteBitmap)){fieldSource=paletteBitmap;fieldResult=Design.TowardDominant(paletteBitmap);}
                return fieldResult;
            }
        }
        void ApplyGlassBlur()
        {
            var gif=GlassOn&&preferences.Artwork&&customBackgroundLoaded&&gifShade!=null?animatedBackground:null;
            foreach(var glass in new[]{tabGlass,settingsGlass,buttonsGlass})
            {
                if(glass==null)continue;
                glass.SetGlassBackdrop(ambientBackdrop,flowHost,gif,gifShade);
                glass.BlurOn=GlassOn;
            }
            if(pageHost!=null)
                foreach(var glass in new[]{barGlass,dockGlass})
                    if(glass!=null)glass.SetGlassBackdrop(ambientBackdrop,flowHost,gif,gifShade,pageHost);
            if(barGlass!=null)barGlass.BlurOn=GlassOn;
            if(dockGlass!=null)dockGlass.BlurOn=GlassOn&&!bigPlayerOpen;
        }
        // True when the moving colors are being worked out for a new cover.
        // The backgrounds put away while the full-window player covers everything, and brought back when it closes.
        bool backdropsCovered;
        System.Windows.Threading.DispatcherTimer coverTimer;
        void CoverBackdrops(bool covered)
        {
            if(covered==backdropsCovered)return;
            backdropsCovered=covered;
            ambientBackdrop.Visibility=covered?Visibility.Hidden:Visibility.Visible;
            UpdateFlowBackdrop();
        }
        bool UpdateFlowBackdrop()
        {
            // Behind the open full-window player nothing of the backgrounds is drawn.
            if(backdropsCovered){flowHost.Visibility=Visibility.Hidden;flowBackdrop.SetActive(false);return false;}
            bool started=false;
            bool allowed=preferences.AnimatedBackground&&!preferences.PerformanceMode&&!(customBackgroundLoaded&&preferences.Artwork);
            bool music=allowed&&Adaptive&&paletteBitmap!=null;
            // With nothing playing (or the music's colors off) the idle colors drift instead: deep blue, indigo and teal.
            // (Not in the tests' window, which never pauses the colors the way the app does while settings move.)
            bool idle=allowed&&!music&&!TestMode;
            bool want=music||idle;
            flowHost.Visibility=want?Visibility.Visible:Visibility.Collapsed;
            if(want)
            {
                var field=music?paletteBitmap:FlowingBackdrop.IdleCover();
                if(!ReferenceEquals(flowCover,field)){flowCover=field;started=flowBackdrop.SetCover(field);}
                // The moving colors are a fixed amount, not tied to the color amount, which would have left them nearly invisible.
                flowHost.Opacity=1;
            }
            // The colors keep drifting while the song is paused (they only rest when nothing is loaded): freezing the moment you paused looked broken.
            flowBackdrop.SetActive(want&&(ambientTrack!=null||idle));
            ApplyGlassBlur();
            return started;
        }
        // The window's colors, the moving colors, the bar's band and the tint of the sections and the bar all follow the cover, and they change together
        // (the sections used to change first, because the others take a moment to work out).
        readonly ColorSync colorSync=new ColorSync();
        // The colors of what is playing show in the interface unless adaptive colors are off, or performance mode (which turns off what is only for show).
        bool Adaptive {get{return (preferences.AdaptiveTheme&&preferences.MediaControls)&&!preferences.PerformanceMode;}}
        // Media controls switched off or on: off closes every player, hides the player buttons and the bar, and drops the music's colors; on, the next read brings them back.
        void ApplyMediaControls()
        {
            if(!preferences.MediaControls)
            {
                CloseOtherPlayers("none");
                SetMediaAvailable(false);
                ambientTrack=null;
                PrepareTrackColors(null);
                UpdateFlowBackdrop();
                UpdateHome();
            }
            UpdateAmbientColor();
        }
        // The bar is glass when the setting is on and performance mode is not.
        bool GlassOn {get{return preferences.Glass&&!preferences.PerformanceMode;}}
        // Performance mode and the glass setting, applied to the bar, the page behind it and the colors.
        void ApplyGlass()
        {
            Design.Instant=preferences.PerformanceMode;
            if(playerBar==null)return;
            playerBar.Backdrop.On=!preferences.PerformanceMode;
            playerBar.SetGlass(GlassOn);ApplyGlassBlur();
            UpdatePageClip();
            UpdateAmbientColor();
        }
        void UpdateAmbientColor()
        {
            // Surfaces are plain white veils, so the backdrop alone carries the color.
            Color accent=Adaptive?customBackgroundLoaded&&preferences.Artwork?animatedBackground.AccentColor:mediaAccent:Color.FromRgb(46,46,48);
            double strength=Math.Max(0,Math.Min(1,preferences.ThemeIntensity));
            bool colored=Adaptive&&(paletteArtwork!=null||customBackgroundLoaded||mediaAccent!=Color.FromRgb(46,46,48));
            colorSync.Enabled=!TestMode&&!preferences.PerformanceMode;
            ambientBackdrop.Sync=flowBackdrop.Sync=colorSync;
            if(playerBar!=null)playerBar.Backdrop.Sync=colorSync;
            int round=colorSync.Begin(),waiting=0;
            if(ambientBackdrop.SetPalette(accent,strength,colored,Adaptive&&!(customBackgroundLoaded&&preferences.Artwork)?PaletteField:null))waiting++;
            // The sections follow what the cover is made of as a whole, not its most colorful patch (a black cover with a little green is still a dark cover).
            Color tone=colored&&paletteBitmap!=null&&Adaptive&&!(customBackgroundLoaded&&preferences.Artwork)?Design.Average(paletteBitmap):accent;
            if(playerBar!=null&&playerBar.Backdrop.SetCover(Adaptive&&!(customBackgroundLoaded&&preferences.Artwork)?PaletteField:null,accent,colored,strength))waiting++;
            if(UpdateFlowBackdrop())waiting++;
            // The tint of the sections and of the bar begins with the others (at once when none of them has anything new to work out).
            double tint=colored?strength:0;bool band=!preferences.PerformanceMode,glassy=GlassOn;
            colorSync.Expect(round,waiting,()=>
            {
                UpdateSurfacePalette(accent,tint,tone);
                if(playerBar!=null)TransitionColor(playerBar.Surface,SolidColorBrush.ColorProperty,PlayerBar.SurfaceColor(tone,tint,band,glassy));
            });
        }
        readonly SolidColorBrush optionSurface=new SolidColorBrush(Color.FromRgb(32,32,33));
        readonly SolidColorBrush selectionSurface=new SolidColorBrush(Color.FromRgb(48,48,49));
        readonly SolidColorBrush trackSurface=new SolidColorBrush(Color.FromRgb(46,46,47));
        readonly SolidColorBrush settingsGroupSurface=new SolidColorBrush(Color.FromArgb(15,255,255,255));
        // The blurred page supplies the artwork. Reveal a little more of it near the header.
        readonly LinearGradientBrush settingsSurface=new LinearGradientBrush(Color.FromRgb(13,13,14),Color.FromRgb(10,10,11),90);
        readonly SolidColorBrush settingsOptionSurface=new SolidColorBrush(Color.FromRgb(40,40,42)),settingsSelectionSurface=new SolidColorBrush(Color.FromRgb(51,51,53));
        readonly SolidColorBrush tooltipSurface=new SolidColorBrush(Color.FromRgb(24,24,26)),settingsTooltipSurface=new SolidColorBrush(Color.FromRgb(24,24,26));
        void InitializeMutablePalette()
        {
            // Starting at the final veils avoids fading through gray on launch.
            foreach(var stop in cardSurface.GradientStops)stop.Color=Veil(11);
            foreach(var stop in settingsSurface.GradientStops)
                stop.BeginAnimation(GradientStop.ColorProperty,new ColorAnimation(stop.Color,stop.Color,TimeSpan.Zero));
            sidebarSurface.Color=RailFor(Colors.Black,0);
            displaySurface.Color=Veil(11);
            selectedDisplaySurface.Color=Veil(26);
            optionSurface.Color=Veil(22);
            selectionSurface.Color=Veil(38);
            trackSurface.Color=Veil(26);
            // WPF may freeze brushes when a style first resolves a resource.
            // An attached clock keeps our shared, animated palette mutable.
            foreach(var brush in new[]{optionSurface,selectionSurface,trackSurface,settingsGroupSurface,tooltipSurface})
                brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(brush.Color,brush.Color,TimeSpan.Zero));
        }
        // The sidebar is darker than the page beside it.
        // The sections of a page are a deeper shade of the color coming from what is playing, so they read as part of it; plain veil with nothing playing.
        static Color SectionTint(Color accent,double strength)
        {
            if(strength<=0)return Veil(11);
            // The cover's average color, a little brighter and more colorful, laid over the page as a see-through tint: a dark cover gives dark sections, a warm one warm sections.
            // Never whitish: a pale or grey cover gives a mid grey tint, not a light one; the colors of the cover are what stand out.
            double own=accent.R*.2126+accent.G*.7152+accent.B*.0722,luma=Math.Min(86,30+own*.42),s=Math.Max(0,Math.Min(1,strength));
            Func<byte,byte> channel=c=>(byte)Math.Max(0,Math.Min(150,luma+(c-own)*2.2));
            return Color.FromArgb((byte)(8+8*s),channel(accent.R),channel(accent.G),channel(accent.B));
        }
        // The sidebar is a light shade over the page: lighter still over a bright cover, so it never turns into a dark slab.
        static Color RailFor(Color accent,double strength)
        {
            if(strength<=0)return Color.FromArgb(0,255,255,255); // the sidebar has no background of its own: the colors of the window show through it
            double lightness=(accent.R*.2126+accent.G*.7152+accent.B*.0722)/255;
            // A dark veil in the cover's own color, so the sidebar follows it too.
            return Color.FromArgb(0,(byte)(accent.R*.25),(byte)(accent.G*.25),(byte)(accent.B*.25));
        }
        static Color Veil(byte alpha){return Color.FromArgb(alpha,255,255,255);}
        void UpdateSurfacePalette(Color accent,double strength,Color tone)
        {
            // Keep the underlying page palette intact throughout the Settings transition.
            var section=SectionTint(tone,strength);
            foreach(var stop in cardSurface.GradientStops)TransitionColor(stop,GradientStop.ColorProperty,section);
            TransitionColor(sidebarSurface,SolidColorBrush.ColorProperty,RailFor(tone,strength));
            TransitionColor(displaySurface,SolidColorBrush.ColorProperty,section);
            TransitionColor(selectedDisplaySurface,SolidColorBrush.ColorProperty,Veil(26));
            TransitionColor(optionSurface,SolidColorBrush.ColorProperty,Veil(22));
            TransitionColor(selectionSurface,SolidColorBrush.ColorProperty,Veil(38));
            TransitionColor(trackSurface,SolidColorBrush.ColorProperty,Veil(26));
            // Use the same blend as the page, with a near-black base even under bright covers.
            TransitionColor(settingsSurface.GradientStops[0],GradientStop.ColorProperty,Color.FromArgb((byte)(255-107*strength),13,13,14));
            TransitionColor(settingsSurface.GradientStops[1],GradientStop.ColorProperty,Color.FromArgb((byte)(255-24*strength),10,10,11));
            double gain=210d/Math.Max(80d,Math.Max(accent.R,Math.Max(accent.G,accent.B)));
            Color rich=Color.FromRgb((byte)Math.Min(255,16+accent.R*gain*strength*.31),(byte)Math.Min(255,16+accent.G*gain*strength*.31),(byte)Math.Min(255,16+accent.B*gain*strength*.31));
            TransitionColor(tooltipSurface,SolidColorBrush.ColorProperty,rich);
        }
        void TransitionColor(Animatable target,DependencyProperty property,Color color)
        {
            Color from=(Color)target.GetValue(property);if(from==color)return;
            target.BeginAnimation(property,new ColorAnimation(from,color,TimeSpan.FromMilliseconds(Design.Instant?0:500)){EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
        }
        // Index control captions once, without reading editable values or creating visual templates.
        static void CollectSettingsLabels(DependencyObject node,List<string> labels)
        {
            if(node is TextBox||node is ItemsControl)return;
            var text=node as TextBlock;
            if(text!=null){labels.Add(text.Text);return;}
            var content=node as ContentControl;
            if(content!=null&&content.Content is string){labels.Add((string)content.Content);return;}
            foreach(var child in LogicalTreeHelper.GetChildren(node))
                if(child is DependencyObject)CollectSettingsLabels((DependencyObject)child,labels);
        }
        void BuildFloatingSettings()
        {
            // Hidden retains the measured layout; first opening has no layout build.
            settingsLayer=new Grid {Visibility=Visibility.Hidden,Background=Brushes.Transparent};
            KeyboardNavigation.SetTabNavigation(settingsLayer,KeyboardNavigationMode.Cycle);
            settingsLayer.Resources["AdaptiveControlBrush"]=settingsOptionSurface;
            settingsLayer.Resources["AdaptiveSelectionBrush"]=settingsSelectionSurface;
            settingsLayer.Resources["AdaptiveTrackBrush"]=new SolidColorBrush(Color.FromRgb(57,57,60));
            settingsLayer.Resources["AdaptiveTooltipBrush"]=settingsTooltipSurface;
            settingsLayer.Resources["AdaptiveSettingBrush"]=settingsGroupSurface;
            var shade=new Border {Background=new SolidColorBrush(Color.FromArgb(120,0,0,0))};
            settingsShade=shade;
            shade.MouseLeftButtonDown+=(s,e)=>SetSettingsOpen(false);
            settingsLayer.Children.Add(shade);
            var layout=new Grid();
            var menu=new DockPanel {Background=Brushes.Black,Margin=new Thickness(0),LastChildFill=true};
            var brand=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(18,14,18,14)};
            brand.Children.Add(Art.Logo(23));
            brand.Children.Add(new TextBlock {Text="lucent",FontSize=18,FontWeight=FontWeights.Bold,Margin=new Thickness(10,0,0,0)});
            DockPanel.SetDock(brand,Dock.Bottom);
            menu.Children.Add(brand);
            var search=settingsSearch=new TextBox {VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(39,0,40,0),
                FontSize=13,FontWeight=FontWeights.Medium,Padding=new Thickness(0),Background=Brushes.Transparent};
            System.Windows.Automation.AutomationProperties.SetName(search,"Search settings");
            var searchBox=new Grid {Height=42};
            var searchFrame=new Border {CornerRadius=new CornerRadius(11),Background=new SolidColorBrush(Veil(18))};
            searchBox.Children.Add(searchFrame);searchBox.Children.Add(search);
            var lens=Design.Icon("Search",18);lens.HorizontalAlignment=HorizontalAlignment.Left;lens.Margin=new Thickness(14,0,0,0);
            lens.Opacity=.7;lens.IsHitTestVisible=false;searchBox.Children.Add(lens);
            search.IsKeyboardFocusWithinChanged+=(s,e)=>searchFrame.Background=new SolidColorBrush(Veil(search.IsKeyboardFocusWithin?(byte)29:(byte)18));
            var placeholder=new TextBlock {Text="Search settings…",Foreground=Muted,FontSize=13,FontWeight=FontWeights.Medium,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(41,0,0,0),IsHitTestVisible=false};
            searchBox.Children.Add(placeholder);
            var clear=WindowAction("Close",()=>{search.Clear();search.Focus();});
            clear.ToolTip=null;clear.Tag="ClearSearch";clear.Visibility=Visibility.Collapsed;
            clear.HorizontalAlignment=HorizontalAlignment.Right;clear.Margin=new Thickness(0,0,6,0);
            System.Windows.Automation.AutomationProperties.SetName(clear,"Clear settings search");
            searchBox.Children.Add(clear);
            searchBox.MouseLeftButtonDown+=(s,e)=>{if(!e.Handled&&!search.IsMouseOver&&!clear.IsMouseOver)search.Focus();};
            var noMatches=new TextBlock {Text="No matching settings",Foreground=Muted,FontSize=14,
                HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,44,0,0),Visibility=Visibility.Collapsed};
            var index=new Dictionary<string,string>();
            var categories=new StackPanel();
            var groups=new[]
            {
                new {Title="Lucent",Names=new[]{"General","Shortcuts","Appearance","Backgrounds"}},
                new {Title="Media and Discord",Names=new[]{"Audio","Mini Player","Discord RPC"}},
                new {Title="App information",Names=new[]{"Stats","About"}}
            };
            foreach(var group in groups)
            {
                categories.Children.Add(new TextBlock {Text=group.Title,Foreground=Muted,FontSize=12,
                    Margin=new Thickness(9,categories.Children.Count==0?0:24,0,9),FontWeight=FontWeights.SemiBold});
                foreach(string name in group.Names)
                {
                    string category=name;
                    var button=SettingsCategoryButton(name,()=>category==settingsCategory);
                    button.Click+=(s,e)=>SelectSettingsCategory(category);
                    settingsCategoryButtons[name]=button;
                    categories.Children.Add(button);
                }
            }
            // One highlight behind every row, which slides to whichever row is selected.
            settingsPill=new Border {Height=32,VerticalAlignment=VerticalAlignment.Top,CornerRadius=new CornerRadius(9),Background=new SolidColorBrush(Color.FromRgb(44,44,46)),IsHitTestVisible=false,RenderTransform=new TranslateTransform()};
            categories.SizeChanged+=(s,e)=>MoveSettingsPill(false);
            var categoryList=new Grid {Margin=new Thickness(10,0,10,0)};
            categoryList.Children.Add(settingsPill);
            categoryList.Children.Add(categories);
            menu.Children.Add(categoryList);
            search.TextChanged+=(s,e)=>
            {
                placeholder.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                clear.Visibility=search.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
                string query=search.Text.Trim();
                var words=query.Split(new[]{' ','-'},StringSplitOptions.RemoveEmptyEntries);
                foreach(var entry in settingsCategoryButtons)
                {
                    if(!index.ContainsKey(entry.Key))
                    {
                        SectionPanel section;
                        var labelsForSearch=new List<string> {entry.Key,SettingsSearchTerms(entry.Key),SettingsBlurb(entry.Key)};
                        if(settingsSections.TryGetValue(entry.Key,out section))CollectSettingsLabels(section.Content,labelsForSearch);
                        index[entry.Key]=string.Join(" ",labelsForSearch);
                    }
                    bool show=words.All(word=>index[entry.Key].IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0);
                    entry.Value.Visibility=show?Visibility.Visible:Visibility.Collapsed;
                    if(settingsCards.ContainsKey(entry.Key))settingsCards[entry.Key].Visibility=entry.Value.Visibility;
                }
                noMatches.Visibility=settingsCards.Values.Any(card=>card.Visibility==Visibility.Visible)?Visibility.Collapsed:Visibility.Visible;
                if(query.Length>0&&!settingsOverviewShown)ShowSettingsOverview(true);
            };
            // The overview: the search box, then one card per category.
            settingsOverview=new StackPanel();
            searchBox.Margin=new Thickness(0,0,0,16);
            settingsOverview.Children.Add(searchBox);
            var cardGroups=new List<WrapPanel>();
            foreach(var group in groups)
            {
                var headingText=new TextBlock {Text=group.Title,FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=Muted,
                    Margin=new Thickness(0,0,0,2)};
                var cards=new WrapPanel {Margin=new Thickness(-6,0,-6,0)};
                foreach(string name in group.Names)
                {
                    var card=SettingsCategoryCard(name);
                    settingsCards[name]=card;
                    cards.Children.Add(card);
                }
                cardGroups.Add(cards);
                settingsOverview.Children.Add(new StackPanel {Margin=new Thickness(0,0,0,12),Children={headingText,cards}});
            }
            settingsOverview.Children.Add(noMatches);
            search.PreviewKeyDown+=(s,e)=>{
                if(e.Key!=Key.Enter||string.IsNullOrWhiteSpace(search.Text))return;
                var match=settingsCards.FirstOrDefault(pair=>pair.Value.Visibility==Visibility.Visible);
                if(match.Key!=null)SelectSettingsCategory(match.Key);
                e.Handled=true;
            };
            Action arrangeCategories=()=>
            {
                foreach(var group in cardGroups)
                {
                    var cards=group.Children.Cast<Border>().Where(x=>x.Visibility!=Visibility.Collapsed).ToArray();
                    var section=(StackPanel)group.Parent;
                    section.Visibility=cards.Length>0?Visibility.Visible:Visibility.Collapsed;
                    double space=group.ActualWidth;
                    if(space<1)continue;
                    int across=space>=620?2:1;
                    for(int i=0;i<cards.Length;i++)
                    {
                        cards[i].Width=Math.Max(1,Math.Floor(space/across)-12);
                        cards[i].BorderThickness=i+across<cards.Length?new Thickness(0,0,0,1):new Thickness(0);
                    }
                }
            };
            foreach(var group in cardGroups)group.SizeChanged+=(s,e)=>arrangeCategories();
            search.TextChanged+=(s,e)=>arrangeCategories();
            var right=new DockPanel {Background=settingsSurface,Margin=new Thickness(0),LastChildFill=true};
            layout.Children.Add(right);
            var heading=new DockPanel {Margin=new Thickness(22,22,16,26)};DockPanel.SetDock(heading,Dock.Top);right.Children.Add(heading);
            var close=WindowAction("Close",()=>SetSettingsOpen(false));close.ToolTip=null;close.VerticalAlignment=VerticalAlignment.Top;DockPanel.SetDock(close,Dock.Right);heading.Children.Add(close);
            // In a category, a button takes you back to the grid of categories.
            settingsBack=Action("‹  All settings",()=>ShowSettingsOverview(true));
            settingsBack.Padding=new Thickness(12,6,14,6);settingsBack.MinHeight=0;settingsBack.Margin=new Thickness(0,0,12,0);settingsBack.VerticalAlignment=VerticalAlignment.Top;settingsBack.Visibility=Visibility.Collapsed;
            DockPanel.SetDock(settingsBack,Dock.Left);heading.Children.Add(settingsBack);
            var labels=new StackPanel();
            settingsHeading=Text("Appearance",24,true);
            settingsDescription=Text("",13);
            settingsDescription.Foreground=Muted;
            // The close button and title share a 30-DIP row. A category's
            // description sits below that row and never shifts the close button.
            settingsHeading.Margin=new Thickness(0);
            settingsHeading.VerticalAlignment=VerticalAlignment.Center;
            labels.Children.Add(new Grid {Height=30,Children={settingsHeading}});
            labels.Children.Add(settingsDescription);
            heading.Children.Add(labels);
            settingsContent=new ContentControl {Focusable=false,Margin=new Thickness(22,0,18,20),RenderTransform=new TranslateTransform()};
            settingsScroll=new LucentScroller {Content=settingsContent,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false,Padding=new Thickness(0,0,7,0)};
            right.Children.Add(settingsScroll);
            settingsCard=new Border {RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform(1,1),Child=layout,CornerRadius=new CornerRadius(20),ClipToBounds=true,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,28,0,0)};
            settingsCard.SizeChanged+=(s,e)=>layout.Clip=new RectangleGeometry(new Rect(0,0,layout.ActualWidth,layout.ActualHeight),19,19);
            KeyboardNavigation.SetTabNavigation(settingsCard,KeyboardNavigationMode.Cycle);settingsLayer.Children.Add(settingsCard);
            // The blurred copy of the app behind settings must sit exactly over the app: the brush is mapped to the app's own size, not to the bounds of everything drawn in it
            // (parts of the app draw past its edge, like the blur under the player bar, and that made the copy look zoomed in).
            settingsBackdropBrush=new VisualBrush(root){AutoLayoutContent=false,Stretch=Stretch.Fill,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top,TileMode=TileMode.None,ViewboxUnits=BrushMappingMode.Absolute,ViewportUnits=BrushMappingMode.RelativeToBoundingBox,Viewport=new Rect(0,0,1,1)};
            settingsBackdrop.Fill=settingsBackdropBrush;
            FitSettingsBackdrop();root.SizeChanged+=(s,e)=>FitSettingsBackdrop();
            settingsBackdropLayer.Children.Add(settingsBackdrop);
            windowSurface.ClipToBounds=true;
            Panel.SetZIndex(settingsBackdropLayer,19);
            windowSurface.Children.Add(settingsBackdropLayer);
            Panel.SetZIndex(settingsLayer,20);
            windowSurface.Children.Add(settingsLayer);
            Closed+=(s,e)=>CancelSettingsMotionStart();
            ShowSettingsOverview(false);
            SizeSettingsPanel();
            SetSettingsMotion(0);
        }
        // Aims the growing motion of the settings window at the settings gear, so it looks as if it comes from there.
        void AimSettingsOrigin()
        {
            var gear=settingsRailButton;
            if(settingsCard==null||gear==null||!gear.IsLoaded||settingsCard.Width<=0||settingsCard.Height<=0)return;
            var middle=gear.TranslatePoint(new Point(gear.ActualWidth/2,gear.ActualHeight/2),windowSurface);
            var corner=VisualTreeHelper.GetOffset(settingsCard);
            settingsCard.RenderTransformOrigin=new Point((middle.X-corner.X)/settingsCard.Width,(middle.Y-corner.Y)/settingsCard.Height);
        }
        void FitSettingsBackdrop()
        {
            double width=root.ActualWidth,height=root.ActualHeight;
            if(width<=0||height<=0)return;
            const double bleed=24;   // the backdrop rectangle reaches this far past every edge so its blur has no faded border
            settingsBackdropBrush.Viewbox=new Rect(-bleed,-bleed,width+2*bleed,height+2*bleed);
        }
        void SizeSettingsPanel()
        {
            if(settingsCard==null)return;
            settingsCard.Width=Math.Min(980,Math.Max(600,ActualWidth-130));
            settingsCard.Height=Math.Min(710,Math.Max(400,ActualHeight-110));
        }
        readonly Dictionary<string,Border> settingsCards=new Dictionary<string,Border>();
        StackPanel settingsOverview;
        Button settingsBack;
        bool settingsOverviewShown;
        // What each category is for, in a line.
        static string SettingsBlurb(string name)
        {
            switch(name)
            {
                case "General":return "Startup and system tray";
                case "Appearance":return "Colors, motion and visual effects";
                case "Audio":return "Volume and loud-sound limiting";
                case "Shortcuts":return "Hotkeys for Lucent and your games";
                case "Backgrounds":return "Custom backgrounds and GIFs";
                case "Mini Player":return "Position, controls and lyrics";
                case "Discord RPC":return "Show your game on Discord";
                case "Stats":return "Your activity in Lucent";
                default:return "Version, updates and app details";
            }
        }
        static string SettingsSearchTerms(string name)
        {
            switch(name)
            {
                case "General":return "startup Windows tray launch close";
                case "Appearance":return "theme colors adaptive background motion";
                case "Shortcuts":return "keys bind resolution crosshair zoom music next previous quick panel hotkey";
                case "Backgrounds":return "gif animated custom picture preview import wallpaper";
                case "Audio":return "sound volume footsteps limiter threshold hearing";
                case "Mini Player":return "media music position topmost lyrics size center background movement speed hide controls idle window size reset";
                case "Discord RPC":return "Rich Presence status activity playing game with Lucent profile PTB Canary";
                case "Stats":return "statistics numbers usage time launches zoom resolution games";
                default:return "Lucent version";
            }
        }
        // Settings opens as a grid of categories; a category opens on its own page, with a button back to the grid.
        void ShowSettingsOverview(bool animate)
        {
            if(settingsOverview==null||settingsOverviewShown)return;
            settingsOverviewShown=true;
            settingsBack.Visibility=Visibility.Collapsed;
            settingsHeading.Text="Settings";settingsHeading.Foreground=Brushes.White;
            settingsDescription.Text="";settingsDescription.Visibility=Visibility.Collapsed;

            SetSettingsContent(settingsOverview,animate);
        }
        Border SettingsCategoryCard(string name)
        {
            var icon=Design.SettingsIcon(name,21);
            icon.Opacity=.89;icon.Margin=new Thickness(5,0,18,0);icon.VerticalAlignment=VerticalAlignment.Center;
            var copy=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            copy.Children.Add(new TextBlock {Text=name,FontSize=15,FontWeight=FontWeights.SemiBold});
            copy.Children.Add(new TextBlock {Text=SettingsBlurb(name),FontSize=13,Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0)});
            var arrow=Design.Icon("Chevron",12);
            arrow.RenderTransformOrigin=new Point(.5,.5);arrow.RenderTransform=new ScaleTransform(-1,1);
            arrow.Opacity=.38;arrow.Margin=new Thickness(10,0,6,0);arrow.VerticalAlignment=VerticalAlignment.Center;
            var row=new DockPanel();
            DockPanel.SetDock(icon,Dock.Left);row.Children.Add(icon);
            DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);
            row.Children.Add(copy);
            var button=new Button {Content=row,Style=(Style)Resources["SettingsRow"],HorizontalContentAlignment=HorizontalAlignment.Stretch,Height=72};
            System.Windows.Automation.AutomationProperties.SetName(button,name);
            button.Click+=(s,e)=>SelectSettingsCategory(name);
            var hover=new SolidColorBrush(Colors.White){Opacity=0};
            var surface=new Border {Child=button,Background=hover,CornerRadius=new CornerRadius(11),Margin=new Thickness(0,5,0,5)};
            Action<bool> highlight=on=>
            {
                Design.Animate(hover,Brush.OpacityProperty,hover.Opacity,on?.07:0,120);
                Design.Animate(arrow,OpacityProperty,arrow.Opacity,on?.95:.38,120);
            };
            button.MouseEnter+=(s,e)=>highlight(true);
            button.MouseLeave+=(s,e)=>highlight(button.IsKeyboardFocusWithin);
            button.IsKeyboardFocusWithinChanged+=(s,e)=>highlight(button.IsKeyboardFocusWithin||button.IsMouseOver);
            return new Border {Child=surface,BorderBrush=new SolidColorBrush(Veil(22)),Margin=new Thickness(6,0,6,0)};
        }
        void SelectSettingsCategory(string name)
        {
            SectionPanel section;
            if(!settingsSections.TryGetValue(name,out section)||name==settingsCategory&&!settingsOverviewShown)return;
            settingsCategory=name;settingsOverviewShown=false;settingsBack.Visibility=Visibility.Visible;
            var panel=section.Content;
            var oldParent=panel.Parent as Border;
            if(oldParent!=null)
            {
                oldParent.Child=null;
                panel.Margin=new Thickness(0);
                if(panel.Children.Count>0&&panel.Children[0] is TextBlock)panel.Children[0].Visibility=Visibility.Collapsed;
            }
            settingsHeading.Text=name;
            settingsDescription.Visibility=Visibility.Visible;settingsDescription.Text=SettingsBlurb(name);
            settingsDescription.Margin=new Thickness(0,6,0,0);
            SetSettingsContent(panel,true);
            if(settingsPill.IsVisible)
            {
                foreach(var item in settingsCategoryButtons)SetCategoryInk(item.Value,item.Key==name||item.Value.IsMouseOver);
                MoveSettingsPill(!preferences.PerformanceMode);
            }
        }
        void SetSettingsContent(FrameworkElement panel,bool animate)
        {
            var rise=(TranslateTransform)settingsContent.RenderTransform;
            double opacity=settingsContent.Opacity,lift=rise.Y;
            settingsContent.Content=panel;
            settingsScroll.ScrollToTop();
            if(!animate||!settingsContent.IsVisible||preferences.PerformanceMode||settingsCard.Opacity<.01)
            {
                settingsContent.BeginAnimation(OpacityProperty,null);
                rise.BeginAnimation(TranslateTransform.YProperty,null);
                return;
            }
            // A second navigation can take over an in-progress fade without hiding the page again.
            settingsContent.BeginAnimation(OpacityProperty,PlayerBar.Smooth(new DoubleAnimation(opacity<.999?opacity:0,1,TimeSpan.FromMilliseconds(240))
                {EasingFunction=new SineEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop}));
            rise.BeginAnimation(TranslateTransform.YProperty,PlayerBar.Smooth(new DoubleAnimation(Math.Abs(lift)>.01?lift:10,0,TimeSpan.FromMilliseconds(380))
                {EasingFunction=new PlayerBar.SpringEase(1,.95),FillBehavior=FillBehavior.Stop}));
        }
        Button SettingsCategoryButton(string name,Func<bool> selected)
        {
            var row=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Opacity=.6};
            var icon=Design.SettingsIcon(name,16);
            icon.Margin=new Thickness(0,0,11,0);
            icon.VerticalAlignment=VerticalAlignment.Center;
            row.Children.Add(icon);
            row.Children.Add(new TextBlock {Text=name,FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
            var button=new Button {Content=row,Style=(Style)Resources["SettingsRow"],Margin=new Thickness(0,1,0,1)};
            System.Windows.Automation.AutomationProperties.SetName(button,name);
            button.MouseEnter+=(s,e)=>SetCategoryInk(button,true);
            button.MouseLeave+=(s,e)=>SetCategoryInk(button,selected());
            return button;
        }
        static void SetCategoryInk(Button button,bool bright)
        {
            var row=(UIElement)button.Content;
            Design.Animate(row,OpacityProperty,row.Opacity,bright?1:.6,bright?90:160);
        }
        void MoveSettingsPill(bool animate)
        {
            if(settingsPill==null)return;
            var target=settingsCategoryButtons[settingsCategory];
            settingsPill.Visibility=target.Visibility;
            double y=VisualTreeHelper.GetOffset(target).Y;
            var slide=(TranslateTransform)settingsPill.RenderTransform;
            if(!animate)
            {
                slide.BeginAnimation(TranslateTransform.YProperty,null);
                slide.Y=y;
                return;
            }
            // A fixed 250 ms whatever the distance, starting quickly and settling gently.
            var motion=new DoubleAnimationUsingKeyFrames();
            motion.KeyFrames.Add(new SplineDoubleKeyFrame(y,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(250)),new KeySpline(.25,.1,.25,1)));
            slide.BeginAnimation(TranslateTransform.YProperty,motion);
        }
        void ArrangeShortcutTiles(SectionPanel general)
        {
            var tiles=new WrapPanel {Margin=new Thickness(0,12,0,0)};
            foreach(var row in general.Content.Children.OfType<DockPanel>().ToArray())
            {
                general.Children.Remove(row);row.Margin=new Thickness(0);row.VerticalAlignment=VerticalAlignment.Center;
                var button=row.Children.OfType<Button>().FirstOrDefault();
                if(button!=null)
                {
                    button.Background=new SolidColorBrush(Color.FromRgb(20,20,21));
                    button.Margin=new Thickness(8,0,0,0);
                    button.Padding=new Thickness(10,8,10,8);
                    button.MinHeight=30;
                    button.FontSize=12;
                }
                var label=row.Children.OfType<TextBlock>().FirstOrDefault();
                if(label!=null)
                {
                    label.FontWeight=FontWeights.SemiBold;
                    label.Margin=new Thickness(0);
                    label.FontSize=13;
                }
                if(label!=null)
                {
                    row.Children.Remove(label);
                    var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                    copy.Children.Add(label);
                    copy.Children.Add(new TextBlock{Text="Global",FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Muted,Margin=new Thickness(0,2,0,0)});
                    var icon=Design.Icon(label.Text=="Quick panel"?"QuickPanel":label.Text.Contains("pause")?"Play":label.Text.Contains("Next")?"Next":label.Text.Contains("Previous")?"Previous":label.Text.Contains("crosshair")?"Crosshair":label.Text.Contains("resolution")?"Resolution":"Keyboard",18);
                    icon.Margin=new Thickness(0,0,10,0);
                    DockPanel.SetDock(icon,Dock.Left);
                    row.Children.Add(icon);
                    row.Children.Add(copy);
                }
                tiles.Children.Add(new Border {Child=row,Background=settingsGroupSurface,CornerRadius=new CornerRadius(14),Padding=new Thickness(12,7,8,7),Height=52,Margin=new Thickness(0,0,8,8)});
            }
            tiles.SizeChanged+=(s,e)=>
            {
                double width=e.NewSize.Width>570?(e.NewSize.Width-20)/2:e.NewSize.Width-10;
                foreach(FrameworkElement child in tiles.Children)child.Width=Math.Max(200,width);
            };
            general.Children.Add(tiles);
        }
        void SetSettingsOpen(bool open)
        {
            if(settingsLayer==null||settingsOpen==open)return;
            int transition=++settingsTransition;
            CancelSettingsMotionStart();
            double from=settingsCard.Opacity;
            SetSettingsMotion(from);
            bool firstFrame=settingsLayer.Visibility!=Visibility.Visible;
            settingsOpen=open;
            if(!open||firstFrame)EndBackgroundPreview();
            HideStatus();
            settingsCard.IsHitTestVisible=open;
            if(open)
            {
                // A fresh opening starts on the overview. A reversed close keeps the current category.
                if(firstFrame)
                {
                    keyboardNav=false;
                    navDelay.Stop();
                    RevealNavigation(false);
                    settingsSearch.Clear();
                    ShowSettingsOverview(false);
                    SizeSettingsPanel();
                    // Keep the original gear in the blurred backdrop while the overlay owns input.
                    root.IsHitTestVisible=false;
                    settingsBackdropLayer.Visibility=preferences.PerformanceMode?Visibility.Collapsed:Visibility.Visible;
                    settingsLayer.Visibility=Visibility.Visible;
                }
            }
            else if(settingsCard.IsKeyboardFocusWithin)Keyboard.ClearFocus();
            if(!TestMode)HoldFlowForShell();
            UpdateBackgroundPlayback();

            double to=open?1:0;
            if(preferences.PerformanceMode||!IsVisible||WindowState==WindowState.Minimized||Math.Abs(to-from)<.001)
            {
                FinishSettingsMotion(open);
                if(open&&IsActive)settingsCard.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                return;
            }
            if(settingsCard.CacheMode==null)settingsCard.CacheMode=new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX);
            Action start=()=>
            {
                if(transition!=settingsTransition)return;
                CancelSettingsMotionStart();
                AimSettingsOrigin();
                if(open&&IsActive&&!settingsCard.IsKeyboardFocusWithin)settingsCard.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                if(transition!=settingsTransition)return;
                var length=TimeSpan.FromMilliseconds(Math.Max(90,(open?220:170)*Math.Abs(to-from)));
                var ease=open?new KeySpline(.2,.9,.25,1):new KeySpline(.4,0,.2,1);
                // One clock keeps all three surfaces in sync without routing every frame through the window.
                var fade=CreateSettingsClock(from,to,length,ease);
                fade.Completed+=(s,e)=>{if(transition==settingsTransition)FinishSettingsMotion(open);};
                settingsCard.ApplyAnimationClock(OpacityProperty,fade);
                settingsShade.ApplyAnimationClock(OpacityProperty,fade);
                settingsBackdropLayer.ApplyAnimationClock(OpacityProperty,fade);
                var scale=(ScaleTransform)settingsCard.RenderTransform;
                var grow=CreateSettingsClock(SettingsScale(from),SettingsScale(to),length,ease);
                scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty,grow);
                scale.ApplyAnimationClock(ScaleTransform.ScaleYProperty,grow);
            };
            if(!firstFrame||settingsCard.IsArrangeValid&&settingsCard.ActualWidth>0){start();return;}
            // Only a cold opening waits for layout. A timer covers an occluded window that receives no render events.
            settingsMotionRendering=(s,e)=>start();
            CompositionTarget.Rendering+=settingsMotionRendering;
            settingsMotionFallback=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(40)};
            settingsMotionFallback.Tick+=(s,e)=>start();
            settingsMotionFallback.Start();
        }
        static AnimationClock CreateSettingsClock(double from,double to,TimeSpan length,KeySpline ease)
        {
            var motion=new DoubleAnimationUsingKeyFrames();
            motion.KeyFrames.Add(new LinearDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            motion.KeyFrames.Add(new SplineDoubleKeyFrame(to,KeyTime.FromTimeSpan(length),ease));
            PlayerBar.Smooth(motion);
            motion.Freeze();
            return motion.CreateClock();
        }
        static double SettingsScale(double progress){return .92+.08*progress;}
        void SetSettingsMotion(double progress)
        {
            // Write the base values before removing the clocks so an interrupted transition stays put.
            var scale=(ScaleTransform)settingsCard.RenderTransform;
            settingsCard.Opacity=settingsShade.Opacity=settingsBackdropLayer.Opacity=progress;
            scale.ScaleX=scale.ScaleY=SettingsScale(progress);
            settingsCard.ApplyAnimationClock(OpacityProperty,null);
            settingsShade.ApplyAnimationClock(OpacityProperty,null);
            settingsBackdropLayer.ApplyAnimationClock(OpacityProperty,null);
            scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty,null);
            scale.ApplyAnimationClock(ScaleTransform.ScaleYProperty,null);
        }
        void CancelSettingsMotionStart()
        {
            if(settingsMotionRendering!=null){CompositionTarget.Rendering-=settingsMotionRendering;settingsMotionRendering=null;}
            if(settingsMotionFallback!=null){settingsMotionFallback.Stop();settingsMotionFallback=null;}
        }
        void SettleSettingsWhenHidden()
        {
            if(settingsLayer==null||settingsLayer.Visibility!=Visibility.Visible||IsVisible&&WindowState!=WindowState.Minimized)return;
            settingsTransition++;
            CancelSettingsMotionStart();
            FinishSettingsMotion(settingsOpen);
        }
        void FinishSettingsMotion(bool open)
        {
            SetSettingsMotion(open?1:0);
            settingsCard.CacheMode=null;
            if(open)return;
            settingsLayer.Visibility=Visibility.Hidden;
            settingsBackdropLayer.Visibility=Visibility.Collapsed;
            root.IsHitTestVisible=true;
            if(IsActive&&navOpen)settingsRailButton.Focus();
            if(!TestMode)HoldFlowForShell();
            UpdateBackgroundPlayback();
        }
        bool SettingsShowing {get{return settingsOpen||settingsLayer!=null&&settingsLayer.Visibility==Visibility.Visible;}}
        void HoldFlowForShell()
        {
            flowBackdrop.Hold(movingWindow||WindowState==WindowState.Minimized||!IsVisible||(!TestMode&&SettingsShowing));
        }
    }
}
