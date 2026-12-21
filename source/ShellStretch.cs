using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using TextBlock=Lucent.SmoothText;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// Window stretch on the Display page: pick a game's window, choose its resolution, and the game fills the screen
// stretched while the screen keeps its own resolution (WindowStretch.cs does the work). Games stretched before can be stretched again by themselves
// when they come to the front.
namespace Lucent
{
    // Both the selected window and the open menu use the same compact row. An
    // icon may finish loading after the picker has switched to a different app.
    internal sealed class StretchChoiceRow : DockPanel
    {
        public StretchChoiceRow()
        {
            var face=new Grid {Width=20,Height=20,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};
            var fallback=Design.Icon("Monitor",16);
            fallback.Opacity=.65;
            var image=new Image {Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            face.Children.Add(fallback);face.Children.Add(image);
            SetDock(face,Dock.Left);Children.Add(face);
            var title=new TextBlock {VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
            title.SetBinding(TextBlock.TextProperty,"Label");
            Children.Add(title);
            DataContextChanged+=(s,e)=>
            {
                image.Source=null;fallback.Visibility=Visibility.Visible;
                var target=e.NewValue as StretchTarget;
                if(target==null||string.IsNullOrEmpty(target.Path)||target.Path.StartsWith(@"\\",StringComparison.Ordinal))return;
                GameLibrary.LoadIcon(target.Path,Dispatcher,source=>
                {
                    if(!ReferenceEquals(DataContext,target))return;
                    image.Source=source;fallback.Visibility=Visibility.Collapsed;
                });
            };
        }
    }

    internal sealed partial class Shell
    {
        WindowStretcher stretcher;
        StretchTarget stretchTarget;
        // A window stopped by hand is left alone by the automatic stretch while it stays open.
        IntPtr stretchHeld;
        string stretchNote;
        Action stretchCardRefresh,stretchAmountRefresh;
        DispatcherTimer stretchWatch;
        List<LibraryGame> stretchLibrary;
        // The looks under the slider: the resolution each one looks like (on a 16:9 screen; on others the slider value is worked out for that screen).
        internal static readonly int[][] StretchPresets={new[]{1680,1050},new[]{1440,1080},new[]{1280,1024}};

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);

        string profileStretchPath;
        double profileStretchAmount;
        bool profileStretchRunning;
        double CurrentStretch {get{return profileStretchRunning?profileStretchAmount:preferences.StretchAmount;}}
        void BeginProfileStretch(GameProfile game)
        {
            profileStretchPath=game.Executable;profileStretchAmount=game.Stretch;
            UpdateStretchWatch();StretchTick();
        }
        void EndProfileStretch()
        {
            if(profileStretchPath==null)return;
            profileStretchPath=null;
            if(profileStretchRunning)StopStretch(null,false);
            UpdateStretchWatch();
        }
        void InitStretch()
        {
            if(TestMode)return;
            preferences.StretchAmount=Math.Max(1,Math.Min(1.8,preferences.StretchAmount));
            UpdateStretchWatch();
        }
        void LoadStretchLibrary()
        {
            if(TestMode)return;
            Task.Run(()=>GameLibrary.Scan()).ContinueWith(task=>
            {
                if(task.Status!=TaskStatus.RanToCompletion)return;
                Dispatcher.BeginInvoke(new Action(()=>
                {
                    if(closing)return;
                    stretchLibrary=task.Result;
                    pendingStretchChoices=null;
                    RefreshStretchCard();
                }));
            });
        }
        // The automatic stretch looks at the window in front once a second.
        void UpdateStretchWatch()
        {
            bool want=!TestMode&&!closing&&(profileStretchPath!=null||(preferences.StretchAuto&&preferences.StretchPrograms.Count>0));
            if(want&&stretchWatch==null){stretchWatch=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};stretchWatch.Tick+=(s,e)=>StretchTick();}
            if(stretchWatch!=null){if(want)stretchWatch.Start();else stretchWatch.Stop();}
        }
        void StretchTick()
        {
            if(closing||stretcher!=null||(profileStretchPath==null&&!preferences.StretchAuto))return;
            if(stretchHeld!=IntPtr.Zero&&!IsWindow(stretchHeld))stretchHeld=IntPtr.Zero;
            var front=StretchTargets.Front();
            if(front==IntPtr.Zero||front==stretchHeld)return;
            StretchTarget target;try{target=StretchTargets.Describe(front);}catch(Exception){return;}
            if(target==null)return;
            if(profileStretchPath!=null)
            {
                if(profileStretchAmount>1&&string.Equals(target.Path,profileStretchPath,StringComparison.OrdinalIgnoreCase))
                {
                    profileStretchRunning=true;
                    StartStretch(target,false);
                }
                return;
            }
            // The profile timer can run later than this timer. Let its exact path match take precedence.
            if(preferences.Profiles.Any(p=>p.UseStretch&&!string.IsNullOrEmpty(p.Executable)&&string.Equals(p.Executable,target.Path,StringComparison.OrdinalIgnoreCase)))return;
            if(!preferences.StretchPrograms.Any(p=>string.Equals(p,target.Program,StringComparison.OrdinalIgnoreCase)))return;
            StartStretch(target,false);
        }

        // Is this window's program a game (in Lucent's game library, or installed in one's folder)?
        static bool IsGameWindow(StretchTarget target,List<LibraryGame> library)
        {
            if(target.Path==null||library==null)return false;
            string folder=null;try{folder=InstalledGames.Folder(target.Path);}catch(Exception){}
            foreach(var game in library)
            {
                if(string.Equals(game.Executable,target.Path,StringComparison.OrdinalIgnoreCase))return true;
                if(folder==null||string.IsNullOrEmpty(game.Executable))continue;
                string gameFolder=null;try{gameFolder=InstalledGames.Folder(game.Executable);}catch(Exception){}
                if(gameFolder!=null&&string.Equals(gameFolder,folder,StringComparison.OrdinalIgnoreCase))return true;
            }
            return false;
        }
        internal static DataTemplate StretchTemplate()
        {
            return new DataTemplate(typeof(StretchTarget)){VisualTree=new FrameworkElementFactory(typeof(StretchChoiceRow))};
        }
        // The windows that can be stretched, games first.
        Task<List<StretchTarget>> pendingStretchChoices;
        internal Task<List<StretchTarget>> StretchChoicesAsync()
        {
            if(pendingStretchChoices!=null&&!pendingStretchChoices.IsCompleted)return pendingStretchChoices;
            var library=stretchLibrary;
            var remembered=new HashSet<string>(preferences.StretchPrograms,StringComparer.OrdinalIgnoreCase);
            return pendingStretchChoices=Task.Run(()=>
            {
                var windows=StretchTargets.List();
                foreach(var target in windows)target.Game=IsGameWindow(target,library)||remembered.Contains(target.Program);
                return windows.Where(t=>t.Game).Concat(windows.Where(t=>!t.Game)).ToList();
            });
        }

        // ---- stretching
        internal void StartStretch(StretchTarget target,bool byHand)
        {
            if(TestMode||target==null)return;
            if(stretcher!=null)StopStretch(null,false);
            stretchHeld=IntPtr.Zero;stretchTarget=target;
            var engine=new WindowStretcher();
            engine.Failed+=message=>Dispatcher.BeginInvoke(new Action(()=>{if(stretcher==engine){stretchNote=message;stretchHeld=target.Window;SetStatus(message);}}));
            engine.Ended+=()=>Dispatcher.BeginInvoke(new Action(()=>
            {
                if(stretcher!=engine)return;
                stretcher=null;profileStretchRunning=false;
                if(stretchNote==null||stretchNote.StartsWith("Stretching"))stretchNote="Back to normal: "+target.Label+" closed.";
                RefreshStretchCard();
            }));
            stretcher=engine;
            engine.Apply(new StretchRequest {Window=target.Window,Stretch=CurrentStretch});
            if(!profileStretchRunning&&!preferences.StretchPrograms.Any(p=>string.Equals(p,target.Program,StringComparison.OrdinalIgnoreCase))){preferences.StretchPrograms.Add(target.Program);SaveSoon();UpdateStretchWatch();}
            stretchNote="Stretching "+target.Label+". Alt-tab shows your normal screen; the stretch comes back with the game.";
            if(byHand)SetForegroundWindow(target.Window);
            RefreshStretchCard();
        }
        // Puts the window back. Stopped by hand, the automatic stretch leaves that window alone while it is open.
        internal void StopStretch(string message,bool byHand)
        {
            var engine=stretcher;if(engine==null)return;
            stretcher=null;profileStretchRunning=false;
            if(byHand&&stretchTarget!=null)stretchHeld=stretchTarget.Window;
            try{engine.Dispose();}catch(Exception){}
            stretchNote=message??"Back to normal.";
            RefreshStretchCard();
        }
        // Apply the chosen shape immediately to a running window.
        void SetStretchAmount(double amount)
        {
            amount=Math.Max(1,Math.Min(1.8,amount));
            if(profileStretchRunning)profileStretchAmount=amount;
            else{preferences.StretchAmount=amount;SaveSoon();}
            var engine=stretcher;
            if(engine!=null&&stretchTarget!=null)engine.Apply(new StretchRequest {Window=stretchTarget.Window,Stretch=CurrentStretch});
        }
        void CloseStretch()
        {
            if(stretchWatch!=null)stretchWatch.Stop();
            var engine=stretcher;stretcher=null;
            if(engine!=null)try{engine.Dispose();}catch(Exception){}
        }

        // ---- the card on the Display page
        void RefreshStretchCard(){if(quickPanel!=null&&quickPanel.IsOpen)quickPanel.SyncStretch();var refresh=stretchCardRefresh;if(refresh!=null)Dispatcher.BeginInvoke(refresh);}
        internal Button StretchPicker(Func<StretchTarget> target,Action<string> changed,out Action update)
        {
            var button=new Button {
                HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,5,0,6)
            };
            var row=new DockPanel();
            var arrow=Design.DisclosureArrow();
            DockPanel.SetDock(arrow,Dock.Right);
            row.Children.Add(arrow);
            var resolution=new TextBlock {FontSize=14,FontWeight=FontWeights.SemiBold,Margin=new Thickness(10,0,10,0)};
            DockPanel.SetDock(resolution,Dock.Right);
            row.Children.Add(resolution);
            row.Children.Add(new TextBlock {Text="Resolution",FontSize=13,VerticalAlignment=VerticalAlignment.Center});
            button.Content=row;
            Action refresh=()=>{
                resolution.Text=StretchResolution(CurrentStretch,target());
                if(changed!=null)changed(resolution.Text);
            };
            update=refresh;
            System.Windows.Automation.AutomationProperties.SetName(button,"Window stretch resolution");
            Popup picker=null;
            button.Click+=(s,e)=>{
                if(picker!=null&&picker.IsOpen){picker.IsOpen=false;button.Focus();return;}
                picker=OpenStretchPicker(button,(ScaleTransform)arrow.RenderTransform,target(),amount=>{
                    PanelAdjustStretch(amount);refresh();
                });
            };
            button.IsVisibleChanged+=(s,e)=>{if(!button.IsVisible&&picker!=null)picker.IsOpen=false;};
            button.Loaded+=(s,e)=>refresh();
            return button;
        }

        // Keep native editing, selection and caret behavior while drawing both dimensions with Lucent's text renderer.
        sealed class StretchDimensions:DockPanel
        {
            public readonly TextBox WidthInput;
            public readonly SmoothText WidthLabel,HeightLabel;

            public StretchDimensions(string accessibleName)
            {
                Height=36;
                HeightLabel=Number();
                HeightLabel.Margin=new Thickness(8,0,0,0);
                DockPanel.SetDock(HeightLabel,Dock.Right);
                Children.Add(HeightLabel);
                WidthInput=new TextBox {
                    MaxLength=6,Height=36,Padding=new Thickness(4,0,4,0),
                    FontFamily=HeightLabel.FontFamily,FontSize=HeightLabel.FontSize,FontWeight=HeightLabel.FontWeight,
                    VerticalContentAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center,
                    Foreground=Brushes.Transparent,SelectionTextBrush=Brushes.Transparent,CaretBrush=Brushes.White
                };
                TextOptions.SetTextFormattingMode(WidthInput,TextFormattingMode.Ideal);
                System.Windows.Automation.AutomationProperties.SetName(WidthInput,accessibleName);
                WidthLabel=Number();
                WidthLabel.TextAlignment=TextAlignment.Center;
                WidthLabel.IsHitTestVisible=false;
                WidthInput.TextChanged+=(s,e)=>WidthLabel.Text=WidthInput.Text;
                Children.Add(new Grid {ClipToBounds=true,Children={WidthInput,WidthLabel}});
            }

            static SmoothText Number()
            {
                return new SmoothText {FontFamily=Design.Font,FontSize=14,FontWeight=FontWeights.SemiBold,
                    Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};
            }
        }

        Popup OpenStretchPicker(Button anchor,ScaleTransform arrow,StretchTarget target,Action<double> choose)
        {
            var active=ActiveStretch??target;
            var screen=active!=null&&IsWindow(active.Window)?Forms.Screen.FromHandle(active.Window):Forms.Screen.PrimaryScreen;
            if(screen==null)return null;
            int width=screen.Bounds.Width,height=screen.Bounds.Height;
            int minimum=(int)Math.Ceiling(width/1.8/2)*2;
            int currentWidth=StretchShape.Width(width,CurrentStretch);
            var body=new StackPanel {Width=264};
            var popup=new Popup {
                PlacementTarget=anchor,Placement=PlacementMode.Custom,CustomPopupPlacementCallback=CenteredBelow,
                StaysOpen=true,AllowsTransparency=true,
                Child=new Border {Background=new SolidColorBrush(Color.FromRgb(26,26,29)),CornerRadius=new CornerRadius(14),Padding=new Thickness(12),Child=body}
            };
            var title=Text("Window resolution",15,true);
            title.Foreground=Brushes.White;
            body.Children.Add(title);
            Action<int> apply=pixels=>{
                popup.IsOpen=false;
                choose(width/(double)pixels);
                anchor.Focus();
            };
            var options=new SortedSet<int> {width};
            foreach(var preset in StretchPresets)
            {
                double amount=StretchShape.ForResolution(preset[0],preset[1],width,height);
                if(amount>=1&&amount<=1.8)options.Add(StretchShape.Width(width,amount));
            }
            foreach(int pixels in options.Reverse())
            {
                string ratio=pixels==width?"Native":AspectName(pixels,height);
                var item=Action(pixels+" × "+height+"     "+ratio,()=>apply(pixels));
                item.Margin=new Thickness(0,1,0,1);
                item.Padding=new Thickness(10,6,10,6);
                item.HorizontalAlignment=HorizontalAlignment.Stretch;
                item.HorizontalContentAlignment=HorizontalAlignment.Left;
                item.Background=pixels==currentWidth?selectionSurface:Brushes.Transparent;
                item.Foreground=Brushes.White;
                body.Children.Add(item);
            }
            var dimensions=new StretchDimensions("Exact window width"){Margin=new Thickness(0,0,8,0)};
            dimensions.HeightLabel.Text="× "+height;
            var input=dimensions.WidthInput;
            input.Text=currentWidth.ToString();
            var hint=Text("Even width from "+minimum+" to "+width+" px",12);
            hint.Foreground=Muted;hint.Margin=new Thickness(2,8,2,2);
            Action submit=()=>{
                int value;
                if(!int.TryParse(input.Text,out value)||value<minimum||value>width||value%2!=0)
                {
                    hint.Foreground=Brushes.White;
                    input.Focus();input.SelectAll();return;
                }
                apply(value);
            };
            var custom=new DockPanel {Margin=new Thickness(0,10,0,0)};
            var set=Action("Apply",submit);
            set.Margin=new Thickness(4,0,0,0);set.Padding=new Thickness(12,6,12,6);set.Foreground=Brushes.White;
            DockPanel.SetDock(set,Dock.Right);custom.Children.Add(set);
            custom.Children.Add(dimensions);
            body.Children.Add(custom);body.Children.Add(hint);
            body.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape){e.Handled=true;popup.IsOpen=false;anchor.Focus();}
                else if(e.Key==Key.Enter&&input.IsKeyboardFocusWithin){e.Handled=true;submit();}
            };
            KeyboardNavigation.SetTabNavigation(body,KeyboardNavigationMode.Cycle);
            popup.Opened+=(s,e)=>{arrow.ScaleY=-1;input.Focus();input.SelectAll();};
            // Auto-dismiss closes on mouse-down before the button receives its click.
            // Leave that click to the toggle and dismiss other presses explicitly.
            var owner=Window.GetWindow(anchor);
            MouseButtonEventHandler outside=(s,e)=>{
                if(!anchor.IsMouseOver&&!popup.IsMouseOver)popup.IsOpen=false;
            };
            EventHandler dismiss=(s,e)=>popup.IsOpen=false;
            if(owner!=null)
            {
                owner.PreviewMouseDown+=outside;
                owner.Deactivated+=dismiss;
                owner.LocationChanged+=dismiss;
            }
            popup.Closed+=(s,e)=>{
                arrow.ScaleY=1;
                if(owner==null)return;
                owner.PreviewMouseDown-=outside;
                owner.Deactivated-=dismiss;
                owner.LocationChanged-=dismiss;
            };
            popup.IsOpen=true;
            return popup;
        }
        FrameworkElement StretchCard()
        {
            var card=Section("Window stretch","Fill the screen without changing your display resolution.");
            // the window
            var picker=new ComboBox {ItemTemplate=StretchTemplate(),MinHeight=38,FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,4),HorizontalAlignment=HorizontalAlignment.Stretch,MinWidth=240};
            TextSearch.SetTextPath(picker,"Label");
            System.Windows.Automation.AutomationProperties.SetName(picker,"Window to stretch");
            card.Children.Add(Step("Window"));
            card.Children.Add(picker);
            Func<StretchTarget> pickedTarget=()=>picker.SelectedItem as StretchTarget;
            Action showLook;
            card.Children.Add(StretchPicker(pickedTarget,null,out showLook));
            stretchAmountRefresh=showLook;
            var start=Action("Stretch",()=>{});
            if(Resources.Contains("PrimaryAction"))start.Style=(Style)Resources["PrimaryAction"];
            start.Padding=new Thickness(18,9,18,9);start.Margin=new Thickness(0,8,0,4);
            start.HorizontalAlignment=HorizontalAlignment.Stretch;start.HorizontalContentAlignment=HorizontalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(start,"Start window stretch");
            card.Children.Add(start);
            var auto=Toggle("Auto-stretch remembered games",preferences.StretchAuto,value=>{preferences.StretchAuto=value;SaveSoon();UpdateStretchWatch();RefreshStretchCard();});
            card.Children.Add(auto);
            var remembered=new WrapPanel {Margin=new Thickness(0,-6,0,4)};card.Children.Add(remembered);
            var how=Text("Use Windowed mode in your game. Lucent keeps the pointer inside the stretched window.",12);
            how.Foreground=Muted;how.TextWrapping=TextWrapping.Wrap;how.Margin=new Thickness(0,6,0,2);card.Children.Add(how);
            var status=Text("",12);status.Foreground=Muted;status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(0,6,0,6);card.Children.Add(status);

            bool filling=false;
            int scanVersion=0;
            Action<List<StretchTarget>,int> applyChoices=(choices,version)=>
            {
                if(closing||version!=scanVersion)return;
                bool running=stretcher!=null;
                // the windows (the stretched one stays picked)
                filling=true;
                var picked=running?stretchTarget:pickedTarget();
                if(picked!=null&&!choices.Any(c=>c.Window==picked.Window)&&running)choices=new[]{picked}.Concat(choices).ToList();
                picker.ItemsSource=choices;
                var keep=picked==null?null:choices.FirstOrDefault(c=>c.Window==picked.Window);
                var first=keep??choices.FirstOrDefault(c=>c.Game);picker.SelectedIndex=first==null?-1:choices.IndexOf(first);
                if(picker.SelectedIndex<0&&choices.Count>0)picker.SelectedIndex=0;
                picker.IsEnabled=!running;
                filling=false;
                showLook();
                start.Content=running?"Stop":"Stretch";
                System.Windows.Automation.AutomationProperties.SetName(start,running?"Stop window stretch":"Start window stretch");
                start.IsEnabled=running||pickedTarget()!=null;
                auto.IsChecked=preferences.StretchAuto;
                // the games stretched before
                remembered.Children.Clear();
                remembered.Visibility=preferences.StretchAuto&&preferences.StretchPrograms.Count>0?Visibility.Visible:Visibility.Collapsed;
                foreach(var entry in preferences.StretchPrograms.ToList())
                {
                    string program=entry;
                    var chip=Action(StretchTarget.CleanName(program)+"   ✕",()=>{preferences.StretchPrograms.RemoveAll(p=>string.Equals(p,program,StringComparison.OrdinalIgnoreCase));SaveSoon();UpdateStretchWatch();RefreshStretchCard();});
                    chip.Background=optionSurface;chip.Padding=new Thickness(10,5,10,5);chip.FontSize=12;chip.ToolTip="Stop stretching "+program+" by itself";
                    System.Windows.Automation.AutomationProperties.SetName(chip,"Forget "+program);
                    remembered.Children.Add(chip);
                }
                string text=stretchNote;
                if(text==null)text=choices.Count==0?"Open a game in Windowed mode to get started.":"";
                status.Visibility=text.Length==0?Visibility.Collapsed:Visibility.Visible;
                status.Text=text;
            };
            Action refresh=async ()=>
            {
                int version=++scanVersion;
                bool running=stretcher!=null;
                picker.IsEnabled=!running;
                start.Content=running?"Stop":"Stretch";
                System.Windows.Automation.AutomationProperties.SetName(start,running?"Stop window stretch":"Start window stretch");
                start.IsEnabled=running||pickedTarget()!=null;
                List<StretchTarget> choices;
                try
                {
                    choices=TestMode?new List<StretchTarget>{new StretchTarget {Title="VALORANT",Program="VALORANT-Win64-Shipping",Game=true}}:await StretchChoicesAsync();
                }
                catch(Exception){choices=new List<StretchTarget>();}
                // This refresh also runs before the first window has entered its dispatcher loop.
                if(Dispatcher.CheckAccess())applyChoices(choices,version);
                else await Dispatcher.InvokeAsync(()=>applyChoices(choices,version));
            };
            stretchCardRefresh=refresh;
            picker.DropDownOpened+=(s,e)=>{if(stretcher==null&&!TestMode)refresh();};
            picker.SelectionChanged+=(s,e)=>{if(!filling)showLook();};
            start.Click+=(s,e)=>
            {
                if(TestMode)return;
                if(stretcher!=null){StopStretch(null,true);return;}
                var target=pickedTarget();
                if(target==null||!IsWindow(target.Window)){stretchNote="That window closed: pick it again.";refresh();return;}
                StartStretch(target,true);
            };
            refresh();
            if(stretchLibrary==null&&!TestMode)LoadStretchLibrary();
            return card;
        }
    }
}
