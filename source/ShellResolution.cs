using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Shell;
using Forms=System.Windows.Forms;
using ResolutionSwitcher;
using System.Windows.Media.Imaging;

namespace Lucent
{
    // The Resolution page and everything that reads or changes a display mode.
    internal sealed partial class Shell
    {
        int displaySection;
        FrameworkElement ResolutionPage()
        {
            var stack=new StackPanel {Margin=new Thickness(0,16,0,5)};
            // The displays as the same cards as on the Color page (they used to be a list showing the graphics card's name).
            var monitors=MonitorCards("Resolution",new Thickness(0,0,0,8));
            // A single display already has its own live summary below.
            if(displays.Count>1)stack.Children.Add(monitors);
            var modesPanel=new StackPanel();
            stack.Children.Add(modesPanel);
            Action refresh=null;
            refresh=()=>
            {
                if(selected==null)return;
                lastDisplaySignature=DisplaySignature();
                modesPanel.Children.Clear();
                var currentMode=DisplayService.GetCurrentMode(selected.DeviceName);
                if(currentMode==null)return;
                var modes=DisplayService.GetModes(selected.DeviceName);
                var overview=new StackPanel();
                var actions=new StackPanel();
                actions.Children.Add(BuildResolutionPair(modes,currentMode,refresh));
                actions.Children.Add(CustomResolutionCard());
                overview.Children.Add(DisplayHero(modes,currentMode));
                overview.Children.Add(ResponsiveColumns(ResolutionChoices(modes,currentMode,refresh),actions));
                var stretch=ResponsiveColumns(StretchCard(),BuildScaling(selected.DeviceName));
                modesPanel.Children.Add(ToolSections(
                    new[]{"Resolution","Stretch & scaling"},
                    new FrameworkElement[]{overview,stretch},displaySection,index=>displaySection=index));
            };
            resolutionRefresh=refresh;
            refresh();
            return stack;
        }
        // The nearest everyday name for a shape, so the sizes can be grouped the way people think of them.
        static string AspectName(int width,int height)
        {
            double ratio=(double)width/height;
            var known=new[]{new KeyValuePair<string,double>("16:9",16/9d),new KeyValuePair<string,double>("16:10",1.6),new KeyValuePair<string,double>("21:9",64/27d),new KeyValuePair<string,double>("4:3",4/3d),new KeyValuePair<string,double>("5:4",1.25),new KeyValuePair<string,double>("3:2",1.5),new KeyValuePair<string,double>("1:1",1)};
            foreach(var shape in known)if(Math.Abs(ratio-shape.Value)<.02)return shape.Key;
            return "Other";
        }
        // Draw in display coordinates so portrait, ultrawide and conventional screens
        // show their real proportions. The stand stays the same size.
        static FrameworkElement MonitorModel(DisplayMode mode)
        {
            double ratio=mode.Width/(double)Math.Max(1,mode.Height);
            double width=Math.Min(156,86*ratio),height=width/ratio;
            var model=new Grid {Width=166,Height=114,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,24,0)};
            System.Windows.Automation.AutomationProperties.SetName(model,"Active display preview");
            var silver=new LinearGradientBrush(new GradientStopCollection {
                new GradientStop(Color.FromRgb(62,64,71),0),new GradientStop(Color.FromRgb(181,183,191),.82),
                new GradientStop(Color.FromRgb(111,113,120),1)},90);
            var screen=new StackPanel {VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            var bezel=new Border {Width=width+7,Height=height+7,Padding=new Thickness(3),BorderThickness=new Thickness(1),
                BorderBrush=new LinearGradientBrush(Color.FromRgb(162,164,173),Color.FromRgb(74,76,83),90),
                CornerRadius=new CornerRadius(7),Background=Brushes.Black};
            var glass=new Grid();
            glass.Children.Add(new Border {CornerRadius=new CornerRadius(3),
                Background=new LinearGradientBrush(Color.FromRgb(18,18,19),Color.FromRgb(3,3,4),65)});
            var light=new RadialGradientBrush {Center=new Point(.88,1.42),GradientOrigin=new Point(.88,1.42),
                RadiusX=1.225,RadiusY=1.825};
            light.GradientStops.Add(new GradientStop(Color.FromArgb(0,255,255,255),.793));
            light.GradientStops.Add(new GradientStop(Color.FromArgb(80,255,255,255),.8));
            light.GradientStops.Add(new GradientStop(Color.FromArgb(45,255,255,255),.82));
            light.GradientStops.Add(new GradientStop(Color.FromArgb(6,255,255,255),1));
            var reflection=new Border {CornerRadius=new CornerRadius(3),Background=light,Opacity=.38};
            glass.Children.Add(reflection);
            var mark=Art.Logo(Math.Min(width,height)*.31);
            mark.HorizontalAlignment=HorizontalAlignment.Center;
            mark.VerticalAlignment=VerticalAlignment.Center;
            glass.Children.Add(mark);
            bezel.Child=glass;
            model.MouseEnter+=(s,e)=>reflection.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(.68,TimeSpan.FromMilliseconds(200)));
            model.MouseLeave+=(s,e)=>reflection.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(.38,TimeSpan.FromMilliseconds(260)));
            screen.Children.Add(bezel);
            screen.Children.Add(new Border {Width=24,Height=14,Background=silver});
            screen.Children.Add(new Border {Width=54,Height=3,CornerRadius=new CornerRadius(2),Background=new SolidColorBrush(Color.FromRgb(181,183,191))});
            model.Children.Add(screen);return model;
        }
        // A circle on a 4:3 source makes stretching and letterboxing visible.
        static DrawingBrush DisplayPattern(bool calibration)
        {
            var art=new DrawingGroup();
            var bounds=new Rect(0,0,160,120);
            art.ClipGeometry=new RectangleGeometry(bounds);
            using(var dc=art.Open())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(11,14,55),Color.FromRgb(102,88,228),35),null,bounds);
                dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(87,218,255),Color.FromRgb(19,38,151),65),null,
                    Geometry.Parse("M0,68 C60,98 85,6 160,16 L160,120 0,120 Z"));
                dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(7,28,114),Color.FromRgb(97,77,221),35),null,
                    Geometry.Parse("M0,97 C81,109 95,11 160,16 L160,120 0,120 Z"));
                dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(205,163,255),Color.FromRgb(46,27,146),80),null,
                    Geometry.Parse("M0,112 C80,83 125,128 160,50 L160,120 0,120 Z"));
                if(calibration)
                {
                    var pen=new Pen(new SolidColorBrush(Color.FromArgb(95,255,255,255)),1);
                    for(int i=1;i<8;i++)dc.DrawLine(pen,new Point(i*20,0),new Point(i*20,120));
                    for(int i=1;i<6;i++)dc.DrawLine(pen,new Point(0,i*20),new Point(160,i*20));
                    dc.DrawEllipse(null,new Pen(Brushes.White,3),new Point(80,60),37,37);
                }
            }
            var brush=new DrawingBrush(art){Stretch=Stretch.Fill};brush.Freeze();return brush;
        }

        FrameworkElement DisplayHero(List<DisplayMode> modes,DisplayMode mode)
        {
            var hero=new Border {Height=144,Margin=new Thickness(0,0,0,14),CornerRadius=new CornerRadius(16),Background=cardSurface};
            var layout=new DockPanel {Margin=new Thickness(24,0,24,0),VerticalAlignment=VerticalAlignment.Center};
            var model=MonitorModel(mode);DockPanel.SetDock(model,Dock.Left);layout.Children.Add(model);
            var rate=RefreshPicker(modes,mode);
            rate.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(rate,Dock.Right);layout.Children.Add(rate);
            var info=new StackPanel();
            var title=Text("Active display",14,true);title.Margin=new Thickness(0);
            info.Children.Add(title);
            var size=Text(SizeLabel(mode),32,true);size.Margin=new Thickness(0,4,0,8);info.Children.Add(size);
            var facts=new StackPanel {Orientation=Orientation.Horizontal};
            foreach(string fact in new[]{AspectName(mode.Width,mode.Height),mode.BitsPerPixel+"-bit color",(mode.Width*(double)mode.Height/1000000).ToString("0.00")+" MP"})
            {
                if(facts.Children.Count>0)facts.Children.Add(new Border {Background=Muted,Opacity=.65,Width=1,Height=12,Margin=new Thickness(12,0,12,0)});
                facts.Children.Add(new TextBlock {Text=fact,FontSize=13,FontWeight=FontWeights.Medium});
            }
            info.Children.Add(facts);info.VerticalAlignment=VerticalAlignment.Center;layout.Children.Add(info);hero.Child=Design.Glass(layout,16);
            return hero;
        }
        // Sizes grouped by shape, favorites first and the display's own shape ahead of the rest.
        FrameworkElement ResolutionChoices(List<DisplayMode> modes,DisplayMode currentMode,Action refresh)
        {
            var card=Section("Resolution","");
            var sizes=modes.GroupBy(x=>new{x.Width,x.Height}).Select(g=>g.First()).ToList();
            var favorites=sizes.Where(m=>preferences.Favorites.Contains(m.Width+"x"+m.Height)).OrderByDescending(m=>m.Width*m.Height).ToList();
            string own=AspectName(currentMode.Width,currentMode.Height);
            var groups=sizes.GroupBy(m=>AspectName(m.Width,m.Height)).Select(g=>new{Name=g.Key,Items=g.OrderByDescending(m=>m.Width*m.Height).ToList()})
                .OrderByDescending(g=>g.Name==own?1:0).ThenBy(g=>g.Name=="Other"?1:0).ThenByDescending(g=>g.Items.Count).ToList();
            if(groups.Count==0)return card;
            if(favorites.Count>0)groups.Insert(0,new {Name="Favorites",Items=favorites});
            if(resolutionTab==null||!groups.Any(g=>g.Name==resolutionTab))resolutionTab=own;
            if(!groups.Any(g=>g.Name==resolutionTab))resolutionTab=groups[0].Name;
            var tabs=new UniformGrid {Columns=Math.Min(groups.Count,4),Margin=new Thickness(0,6,-6,8)};
            var chips=new UniformGrid {Columns=2,Margin=new Thickness(0,0,-8,-8)};
            var selectors=new List<Button>();
            Action select=()=>{
                foreach(var button in selectors)
                {
                    bool active=Equals(button.Tag,resolutionTab);
                    button.Background=active?Brushes.White:optionSurface;
                    button.Foreground=active?Brushes.Black:Brushes.White;
                    System.Windows.Automation.AutomationProperties.SetItemStatus(button,active?"Selected":"");
                }
                chips.Children.Clear();
                foreach(var mode in groups.First(g=>g.Name==resolutionTab).Items)
                    chips.Children.Add(ResolutionChip(mode,currentMode,refresh));
            };
            foreach(var group in groups)
            {
                string name=group.Name;
                var tab=Action(name,()=>{if(resolutionTab!=name){resolutionTab=name;select();}});
                tab.Tag=name;tab.Height=34;tab.MinHeight=0;tab.FontSize=12;
                tab.Padding=new Thickness(2,0,2,0);tab.Margin=new Thickness(0,0,6,6);
                tab.HorizontalAlignment=HorizontalAlignment.Stretch;tab.HorizontalContentAlignment=HorizontalAlignment.Center;
                System.Windows.Automation.AutomationProperties.SetName(tab,"Sizes "+name);
                selectors.Add(tab);tabs.Children.Add(tab);
            }
            card.Children.Add(tabs);card.Children.Add(chips);
            select();
            return card;
        }
        // The shape tab picked in Resolution (kept while the page is rebuilt).
        string resolutionTab;
        // The whole chip lights while the pointer is on the size. The star beside it lights only itself.
        Border ResolutionChip(DisplayMode mode,DisplayMode currentMode,Action refresh)
        {
            int w=mode.Width,h=mode.Height;string id=w+"x"+h;
            bool isActive=w==currentMode.Width&&h==currentMode.Height;
            var row=new DockPanel();
            var favorite=Action("",()=>
            {
                if(preferences.Favorites.Contains(id))preferences.Favorites.Remove(id);else preferences.Favorites.Add(id);
                SaveSoon();
                refresh();
            });
            // No box behind the star: the star itself brightens and glows under the pointer, and a favorite stays lit.
            bool starred=preferences.Favorites.Contains(id);
            var star=new TextBlock {Text=starred?"\u2605":"\u2606",FontSize=15,Opacity=starred?.9:.5,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            favorite.Style=(Style)Resources["PlainAction"];
            favorite.Content=star;
            favorite.Tag="Favorite";
            favorite.ToolTip="Toggle favorite";favorite.Padding=new Thickness(9,0,9,0);favorite.Margin=new Thickness(0);
            favorite.MouseEnter+=(s,e)=>
            {
                star.Effect=new System.Windows.Media.Effects.DropShadowEffect {Color=Colors.White,BlurRadius=11,ShadowDepth=0,Opacity=.85};
                Design.Animate(star,OpacityProperty,star.Opacity,1,100);
            };
            favorite.MouseLeave+=(s,e)=>
            {
                star.Effect=null;
                Design.Animate(star,OpacityProperty,star.Opacity,starred?.9:.5,160);
            };            DockPanel.SetDock(favorite,Dock.Right);
            row.Children.Add(favorite);
            var modeButton=Action((isActive?"✓  ":"")+w+" × "+h,()=>{ApplyResolution(w,h);refresh();});
            modeButton.Style=(Style)Resources["PlainAction"];
            modeButton.Padding=new Thickness(14,11,0,11);
            modeButton.Margin=new Thickness(0);
            modeButton.HorizontalAlignment=HorizontalAlignment.Stretch;
            modeButton.HorizontalContentAlignment=HorizontalAlignment.Left;
            row.Children.Add(modeButton);
            var lift=new Border {CornerRadius=new CornerRadius(10),Background=new SolidColorBrush(Color.FromArgb(30,255,255,255)),Opacity=0,IsHitTestVisible=false};
            modeButton.MouseEnter+=(s,e)=>Design.Animate(lift,OpacityProperty,lift.Opacity,1,100);
            modeButton.MouseLeave+=(s,e)=>Design.Animate(lift,OpacityProperty,lift.Opacity,0,160);
            var layers=new Grid();
            layers.Children.Add(row);
            layers.Children.Add(lift);
            return new Border {Margin=new Thickness(0,0,8,8),CornerRadius=new CornerRadius(10),Background=isActive?selectionSurface:optionSurface,Child=layers,Tag=lift};
        }
        // Only the rates this display supports at its size and color depth, as a dropdown beside what it is doing now.
        FrameworkElement RefreshPicker(List<DisplayMode> modes,DisplayMode mode)
        {
            var rates=modes.Where(x=>x.Width==mode.Width&&x.Height==mode.Height&&x.BitsPerPixel==mode.BitsPerPixel).Select(x=>x.Frequency).Distinct().OrderByDescending(x=>x).Select(x=>x+" Hz").ToList();
            string now=mode.Frequency+" Hz";
            if(!rates.Contains(now))rates.Insert(0,now);
            var panel=new StackPanel();
            var caption=Text("Refresh rate",14,true);
            caption.Margin=new Thickness(0,0,0,6);
            panel.Children.Add(caption);
            var pick=new ComboBox {Background=new SolidColorBrush(Color.FromArgb(175,20,20,24)),ItemsSource=rates,SelectedItem=now,MinHeight=40,Width=176,HorizontalAlignment=HorizontalAlignment.Left,FontSize=14,FontWeight=FontWeights.SemiBold,ItemTemplate=Design.TextTemplate(null),ToolTip="Only the rates this display supports at this size"};
            System.Windows.Automation.AutomationProperties.SetName(pick,"Refresh rate");
            bool busy=false;
            pick.SelectionChanged+=async(s,e)=>
            {
                string choice=pick.SelectedItem as string;int rate;
                if(busy||choice==null||!int.TryParse(choice.Replace(" Hz",""),out rate)||rate==mode.Frequency||TestMode)return;
                busy=true;
                try
                {
                    string device=selected.DeviceName;
                    var result=await Task.Factory.StartNew(()=>RefreshRateTransaction.ApplySupported(device,rate));
                    if(!result.Kept){Message(result.Error);pick.SelectedItem=now;}
                    else
                    {
                        RefreshSound.Play();
                        RefreshDisplayViews();
                        SetStatus("Refresh rate applied: "+rate+" Hz");
                    }
                }
                finally{busy=false;}
            };
            panel.Children.Add(pick);
            return panel;
        }
        FrameworkElement CustomResolutionCard()
        {
            var card=Section("Custom resolutions","Add or test a size your display driver doesn't list.");
            var custom=Action("Open custom resolutions...",()=>
            {
                if(TestMode)return;
                using(var dialog=new CustomResolutionDialog())dialog.ShowDialog();
            });
            custom.Margin=new Thickness(0,8,0,0);custom.HorizontalAlignment=HorizontalAlignment.Stretch;
            custom.HorizontalContentAlignment=HorizontalAlignment.Center;card.Children.Add(custom);
            return card;
        }
        // Video and Resolution show the same choice, and every display action reads it from here.
        void SelectDisplay(DisplayInfo display)
        {
            if(display==null||ReferenceEquals(display,selected))return;
            selected=display;
            foreach(var set in monitorCardSets.Values)foreach(Button card in set.Children)StyleMonitorCard(card,ReferenceEquals(card.Tag,selected));
            displayStatus.Text=CurrentModeText();
            if(resolutionRefresh!=null)resolutionRefresh();
        }
        static string DisplayModeText(DisplayMode mode){return mode==null?"Unavailable":mode.ResolutionText+" · "+mode.Frequency+" Hz";}
        string DisplaySignature()
        {
            return string.Join("|",DisplayService.GetDisplays().Select(x=>x.DeviceName+"="+DisplayModeText(DisplayService.GetCurrentMode(x.DeviceName))));
        }
        void ListenForDisplayChanges(){Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=OnDisplaySettingsChanged;}
        void OnDisplaySettingsChanged(object sender,EventArgs args){Dispatcher.BeginInvoke(new Action(RefreshDisplayViews));}
        // Resolution can change from a hotkey, the tray, a game or Windows itself, so every view re-reads it.
        void RefreshDisplayViews()
        {
            if(!TestMode)PlayerBar.FollowDisplay(this,true);
            if(closing)return;
            var fresh=DisplayService.GetDisplays();
            if(!fresh.Select(x=>x.DeviceName).SequenceEqual(displays.Select(x=>x.DeviceName)))
            {
                RebuildDisplayPages(fresh);
                return;
            }
            foreach(var page in monitorModeLabels.Values)foreach(var label in page)label.Value.Text=DisplayModeText(DisplayService.GetCurrentMode(label.Key.DeviceName));
            displayStatus.Text=CurrentModeText();
            if(resolutionRefresh!=null&&lastDisplaySignature!=DisplaySignature())resolutionRefresh();
            UpdateHome();
        }
        void RebuildDisplayPages(List<DisplayInfo> fresh)
        {
            string device=selected==null?null:selected.DeviceName;
            displays=fresh;
            selected=fresh.FirstOrDefault(x=>x.DeviceName==device)??fresh.FirstOrDefault(x=>x.IsPrimary)??fresh.FirstOrDefault();
            building=true;
            visionChoices.Clear();
            pages["Video"]=VideoPage();
            pages["Resolution"]=ResolutionPage();
            RefreshProfiles();
            building=false;
            foreach(string key in new[]{"Video","Resolution"}){ContentControl holder;if(pageHolders.TryGetValue(key,out holder))holder.Content=pages[key];}
        }
        void ApplyResolution(int w,int h,bool returning=false)
        {
            if(TestMode||selected==null)return;
            var before=DisplayService.GetCurrentMode(selected.DeviceName);
            var target=DisplayService.FindResolutionOnlyMode(DisplayService.GetModes(selected.DeviceName),w,h,before);
            if(target==null)
            {
                Message("That resolution is not reported at the current refresh rate and color depth.");
                return;
            }
            using(var gate=new Mutex(false,LegacyNames.CustomTrialMutex))
            {
                bool owns=false;
                try
                {
                    try
                    {
                        owns=gate.WaitOne(0);
                    }
                    catch(AbandonedMutexException)
                    {
                        owns=true;
                    }
                    if(!owns)
                    {
                        Message("Another display test is active. Finish it first.");
                        return;
                    }
                    var result=DisplayService.Apply(target,before,false,false);
                    if(!result.IsSuccess)Message(result.ErrorMessage);
                    else
                    {
                        if(returning)SwitchSound.PlayBack();
                        else SwitchSound.Play();
                        RefreshDisplayViews();
                        Count(c=>c.ResolutionSwitches++);SetStatus("Applied "+target.ResolutionText+" · "+before.Frequency+" Hz");
                    }
                }
                finally
                {
                    if(owns)gate.ReleaseMutex();
                }
            }
        }
        Button displaySwitchField;
        Action resolutionRefresh;string lastDisplaySignature;
        void TogglePair()
        {
            if(selected==null)return;
            var m=DisplayService.GetCurrentMode(selected.DeviceName);
            if(m==null)return;
            bool first=m.Width==preferences.PairAWidth&&m.Height==preferences.PairAHeight;
            ApplyResolution(first?preferences.PairBWidth:preferences.PairAWidth,first?preferences.PairBHeight:preferences.PairAHeight,!first);
        }
        FrameworkElement BuildResolutionPair(List<DisplayMode> modes,DisplayMode currentMode,Action refresh)
        {
            var pair=Section("Quick switch","");
            var available=modes.Where(m=>m.Frequency==currentMode.Frequency&&m.BitsPerPixel==currentMode.BitsPerPixel)
                .GroupBy(m=>new{m.Width,m.Height}).Select(g=>g.First()).OrderByDescending(m=>m.Width*m.Height).ToList();
            // Some drivers omit the active timing from their list of supported modes.
            // Keep the live size visible without replacing the user's saved pair.
            if(!available.Any(m=>m.Width==currentMode.Width&&m.Height==currentMode.Height))available.Insert(0,currentMode);
            var active=available.First(m=>m.Width==currentMode.Width&&m.Height==currentMode.Height);
            var a=new ComboBox {ItemsSource=available,DisplayMemberPath="ResolutionText",SelectedItem=available.FirstOrDefault(m=>m.Width==preferences.PairAWidth&&m.Height==preferences.PairAHeight),MinHeight=40,FontSize=15,FontWeight=FontWeights.SemiBold};
            var b=new ComboBox {ItemsSource=available,DisplayMemberPath="ResolutionText",SelectedItem=available.FirstOrDefault(m=>m.Width==preferences.PairBWidth&&m.Height==preferences.PairBHeight),MinHeight=40,FontSize=15,FontWeight=FontWeights.SemiBold};
            if(a.SelectedItem==null)a.SelectedItem=active;
            if(b.SelectedItem==null)b.SelectedItem=active;
            a.IsEnabled=b.IsEnabled=available.Count>1;
            a.DisplayMemberPath=b.DisplayMemberPath="";a.ItemTemplate=b.ItemTemplate=Design.TextTemplate("ResolutionText");
            // The two sizes side by side, their names above them and a swap mark between the two boxes, level with them.
            var sides=new Grid {Margin=new Thickness(0,8,0,14)};
            sides.ColumnDefinitions.Add(new ColumnDefinition());sides.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});sides.ColumnDefinitions.Add(new ColumnDefinition());
            sides.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});sides.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            // The size in use is marked with a small white check beside its name.
            Func<FrameworkElement> inUse=()=>
            {
                var mark=new Grid {Width=16,Height=16,VerticalAlignment=VerticalAlignment.Center,ToolTip="In use"};
                mark.Children.Add(new System.Windows.Shapes.Ellipse {Fill=new SolidColorBrush(Color.FromRgb(245,245,247))});
                mark.Children.Add(new System.Windows.Shapes.Path {Data=Geometry.Parse("M4.6,8.3 L7,10.6 L11.4,5.6"),Stroke=Brushes.Black,StrokeThickness=1.8,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round});
                return mark;
            };
            Func<string,FrameworkElement,int,DockPanel> head=(name,state,column)=>
            {
                var line=new DockPanel {Margin=new Thickness(2,0,2,7)};
                DockPanel.SetDock(state,Dock.Right);line.Children.Add(state);
                var label=Text(name,11,true);label.Foreground=Muted;label.VerticalAlignment=VerticalAlignment.Center;label.Margin=new Thickness(0);line.Children.Add(label);
                Grid.SetColumn(line,column);sides.Children.Add(line);
                return line;
            };
            var aState=inUse();var bState=inUse();
            head("First",aState,0);head("Second",bState,2);
            Grid.SetRow(a,1);sides.Children.Add(a);
            Grid.SetRow(b,1);Grid.SetColumn(b,2);sides.Children.Add(b);
            var swap=Design.Icon("Swap",20);swap.Margin=new Thickness(12,0,12,0);swap.VerticalAlignment=VerticalAlignment.Center;swap.Opacity=.7;
            Grid.SetRow(swap,1);Grid.SetColumn(swap,1);sides.Children.Add(swap);
            pair.Children.Add(sides);
            var hint=Text("",13);hint.Foreground=Muted;
            // The switch button on the left and the shortcut on the right, on one line, centered on each other.
            var actions=new DockPanel();pair.Children.Add(actions);
            var toggle=Action("Switch resolution",()=>
            {
                TogglePair();
                refresh();
            });
            toggle.Style=(Style)Resources["PrimaryAction"];toggle.VerticalAlignment=VerticalAlignment.Center;toggle.Margin=new Thickness(0,0,16,0);
            DockPanel.SetDock(toggle,Dock.Left);actions.Children.Add(toggle);
            var shortcut=new StackPanel {VerticalAlignment=VerticalAlignment.Center};actions.Children.Add(shortcut);
            // The shortcut is set here, in a button, and stays the same one as in Settings.
            // This card is rebuilt when the displays change; the old button must not stay in the list of fields that follow the shortcut.
            List<Button> switchFields;
            if(shortcutFields.TryGetValue("Switch resolution",out switchFields)&&displaySwitchField!=null)switchFields.Remove(displaySwitchField);
            BindRow(shortcut,"Switch resolution",()=>preferences.SwitchKey,v=>preferences.SwitchKey=v,TogglePair,"Shortcut");
            if(shortcut.Children.Count>0)
            {
                var line=(DockPanel)shortcut.Children[0];line.Margin=new Thickness(0);
                // The word sits on the button's middle line (its letters hang a little high on their own).
                foreach(var child in line.Children){var word=child as TextBlock;if(word!=null)word.Margin=new Thickness(0,3,0,0);}
                foreach(var child in line.Children){var key=child as Button;if(key!=null)key.Margin=new Thickness(0);}
            }
            displaySwitchField=shortcutFields["Switch resolution"][shortcutFields["Switch resolution"].Count-1];
            pair.Children.Add(hint);
            Action update=()=>
            {
                var first=a.SelectedItem as DisplayMode;var second=b.SelectedItem as DisplayMode;
                bool valid=first!=null&&second!=null&&first.Width==preferences.PairAWidth&&first.Height==preferences.PairAHeight&&
                    second.Width==preferences.PairBWidth&&second.Height==preferences.PairBHeight&&(first.Width!=second.Width||first.Height!=second.Height);
                toggle.IsEnabled=valid;
                hint.Text=valid?"":available.Count<2?"No other sizes available at "+currentMode.Frequency+" Hz.":"Pick two different sizes.";
                hint.Visibility=valid?Visibility.Collapsed:Visibility.Visible;
                bool onFirst=first!=null&&currentMode.Width==first.Width&&currentMode.Height==first.Height;
                bool onSecond=!onFirst&&second!=null&&currentMode.Width==second.Width&&currentMode.Height==second.Height;
                aState.Visibility=onFirst?Visibility.Visible:Visibility.Hidden;bState.Visibility=onSecond?Visibility.Visible:Visibility.Hidden;
                if(valid)toggle.Content="Switch to "+SizeLabel(onFirst?second:first);
            };
            // Once a user edits either size, save the pair they can see together.
            SelectionChangedEventHandler savePair=(s,e)=>
            {
                var first=a.SelectedItem as DisplayMode;var second=b.SelectedItem as DisplayMode;
                if(first!=null&&second!=null)
                {
                    preferences.PairAWidth=first.Width;preferences.PairAHeight=first.Height;
                    preferences.PairBWidth=second.Width;preferences.PairBHeight=second.Height;
                    SaveSoon();
                }
                update();
            };
            a.SelectionChanged+=savePair;b.SelectionChanged+=savePair;
            update();return pair;
        }
        static string SizeLabel(DisplayMode mode){return mode.Width+" × "+mode.Height;}

        // Show the same 640 x 480 input on a 1920 x 1080 display in each mode.
        static FrameworkElement ScalingExample(int mode)
        {
            var frame=new Grid {Width=112,Height=63,Background=Brushes.Black,Margin=new Thickness(0,0,0,6),
                Clip=new RectangleGeometry(new Rect(0,0,112,63),5,5)};
            var image=new Border {Width=mode==2?112:mode==5?84:mode==8?112d*2/3:112d/3,
                Height=mode==3?28:mode==8?56:63};
            image.Background=DisplayPattern(true);
            frame.Children.Add(image);
            return frame;
        }
        FrameworkElement BuildScaling(string device)
        {
            var card=Section("Scaling","Preview of 640 x 480 on a 1920 x 1080 display.");
            var options=new UniformGrid {Columns=2,Margin=new Thickness(0,8,0,8)};card.Children.Add(options);
            var note=Text("Reading display scaling…",12);note.Foreground=Muted;card.Children.Add(note);
            int[] values={5,3,2,8};string[] names={"Aspect ratio","No scaling","Full screen","Integer"};
            var buttons=new List<Button>();
            Action<int> highlight=value=>
            {
                for(int i=0;i<buttons.Count;i++)
                {
                    bool active=value==values[i]||(value==6&&values[i]==5)||(value==7&&values[i]==3)||(value==1&&values[i]==2);
                    buttons[i].Background=active?Brushes.White:optionSurface;
                    buttons[i].Foreground=active?Brushes.Black:Brushes.White;
                    System.Windows.Automation.AutomationProperties.SetItemStatus(buttons[i],active?"Selected":"");
                }
            };
            for(int i=0;i<values.Length;i++)
            {
                int value=values[i];string label=names[i];
                var button=Action(label,()=>{});
                button.IsEnabled=false;
                var example=new StackPanel();
                example.Children.Add(ScalingExample(value));
                example.Children.Add(new TextBlock {Text=label,FontWeight=FontWeights.SemiBold,FontSize=13,HorizontalAlignment=HorizontalAlignment.Center});
                button.Content=example;button.Padding=new Thickness(6,10,6,10);
                button.HorizontalContentAlignment=HorizontalAlignment.Center;
                button.HorizontalAlignment=HorizontalAlignment.Stretch;
                button.Margin=new Thickness(i%2==0?0:4,0,i%2==0?4:0,8);
                System.Windows.Automation.AutomationProperties.SetName(button,label);
                buttons.Add(button);
                options.Children.Add(button);
                button.Click+=async(s,e)=>
                {
                    if(TestMode)return;
                    options.IsEnabled=false;note.Text="Applying "+label.ToLowerInvariant()+"…";
                    try
                    {
                        int actual=await Task.Run(()=>
                        {
                            using(var gate=new Mutex(false,LegacyNames.CustomTrialMutex))
                            {
                                bool owned=false;
                                try
                                {
                                    try{owned=gate.WaitOne(0);}catch(AbandonedMutexException){owned=true;}
                                    if(!owned)throw new InvalidOperationException("Finish the active display test first.");
                                    using(var config=new NvidiaScalingConfig(device))config.ApplyScaling(value);
                                    using(var config=new NvidiaScalingConfig(device))return config.CurrentScaling;
                                }
                                finally{if(owned)gate.ReleaseMutex();}
                            }
                        });
                        highlight(actual);
                        note.Text=value==8&&actual!=8?"Integer requested; the driver reports a different mode. Check NVIDIA Control Panel.":label+" applied to this display.";
                    }
                    catch(Exception error){note.Text="Scaling unchanged or not confirmed: "+error.Message;}
                    finally{options.IsEnabled=true;}
                };
            }
            bool queried=false;
            card.Loaded+=async(s,e)=>
            {
                if(queried)return;queried=true;
                if(TestMode){note.Text="Scaling is not applied in test mode.";queried=false;return;}
                try
                {
                    int currentScale=0;bool[] supported=await Task.Run(()=>
                    {
                        using(var config=new NvidiaScalingConfig(device))
                        {
                            currentScale=config.CurrentScaling;
                            return values.Select(v=>!config.SharesSource).ToArray();
                        }
                    });
                    for(int i=0;i<buttons.Count;i++)
                    {
                        buttons[i].IsEnabled=supported[i];
                        buttons[i].ToolTip=supported[i]?names[i]+" on the selected display":"Not supported by this display configuration";
                    }
                    highlight(currentScale);
                    note.Text=supported.Any(v=>v)?"NVIDIA GPU scaling · unsupported modes are rejected when applied.":"Independent scaling is unavailable for cloned displays.";
                }
                catch(Exception error){note.Text="Scaling unavailable for this display.";note.ToolTip=error.Message;}
                finally{queried=false;}
            };
            return card;
        }
    }
}
