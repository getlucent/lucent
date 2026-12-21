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
    // The Video page: display cards, vibrance, eye care, color vision and the profile summary.
    internal sealed partial class Shell
    {
        // Takes an element that lives for the whole window out of the page it was in, so a page built again can hold it.
        static void Adopt(UIElement element)
        {
            var parent=element==null?null:VisualTreeHelper.GetParent(element)??LogicalTreeHelper.GetParent(element);
            var panel=parent as Panel;if(panel!=null){panel.Children.Remove(element);return;}
            var decorator=parent as Decorator;if(decorator!=null&&ReferenceEquals(decorator.Child,element)){decorator.Child=null;return;}
            var content=parent as ContentControl;if(content!=null&&ReferenceEquals(content.Content,element))content.Content=null;
        }
        FrameworkElement VideoPage()
        {
            var stack = new StackPanel { Margin = new Thickness(0, 10, 0, 5) };

            var monitors=MonitorCards("Video",new Thickness(0,0,0,8));
            if(displays.Count>1)stack.Children.Add(monitors);
            var hero=new Grid {Height=168,Margin=new Thickness(0,0,0,14)};
            hero.SizeChanged+=(s,e)=>hero.Clip=new RectangleGeometry(new Rect(hero.RenderSize),16,16);
            // The desktop effect already colors this image. A second filter here would exaggerate it.
            hero.IsVisibleChanged+=(s,e)=>{
                if(hero.IsVisible&&hero.Background==null)
                    hero.Background=new ImageBrush(VisionSample.ReadPhoto("Dome.jpg",2048)){Stretch=Stretch.UniformToFill};
            };
            var shade=new LinearGradientBrush(Color.FromArgb(0,0,0,0),Color.FromArgb(220,0,0,0),90);
            hero.Children.Add(new Border {Background=shade,Height=110,VerticalAlignment=VerticalAlignment.Bottom});
            var header=new DockPanel {Margin=new Thickness(20,0,16,14),VerticalAlignment=VerticalAlignment.Bottom};
            hero.Children.Add(header);stack.Children.Add(hero);
            displayStatus.Text=CurrentModeText();
            displayStatus.FontSize=14;displayStatus.Foreground=Brushes.White;
            displayStatus.VerticalAlignment=VerticalAlignment.Center;displayStatus.Margin=new Thickness(0);
            Adopt(displayStatus);
            var active=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            colorLookName=Text("",22,true);colorLookName.Margin=new Thickness(0,0,0,3);
            active.Children.Add(colorLookName);active.Children.Add(displayStatus);
            var compare=Action("",()=>{});
            compare.Padding=new Thickness(12,0,12,0);
            compare.Height=38;compare.VerticalAlignment=VerticalAlignment.Center;
            compare.Width=178;
            compare.HorizontalContentAlignment=HorizontalAlignment.Center;
            var idle=new SolidColorBrush(Color.FromArgb(210,14,14,17));compare.Background=idle;compare.Margin=new Thickness(0);compare.Cursor=Cursors.Hand;
            var contents=new StackPanel {Orientation=Orientation.Horizontal};
            var split=new System.Windows.Shapes.Path {
                Data=Geometry.Parse("M2,4 H18 V16 H2 Z M10,1 V19 M7,8 L5,10 7,12 M13,8 L15,10 13,12"),
                Width=20,Height=20,StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round,
                Stroke=Brushes.White,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,9,0),SnapsToDevicePixels=true
            };
            var caption=new TextBlock {Text="Hold to compare",FontSize=13,FontWeight=FontWeights.SemiBold,
                Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};
            contents.Children.Add(split);
            contents.Children.Add(caption);
            compare.Content=contents;
            System.Windows.Automation.AutomationProperties.SetName(compare,"Hold to compare");
            Action<bool> preview=held=>{
                if(comparing==held)return;
                comparing=held;RefreshColorPresets();
                caption.Text=held?"Original colors":"Hold to compare";
                compare.Background=held?Brushes.White:idle;
                split.Stroke=caption.Foreground=held?Brushes.Black:Brushes.White;
                UpdateEffects();
            };
            compare.PreviewMouseLeftButtonDown+=(sender,args)=>preview(true);
            compare.PreviewMouseLeftButtonUp+=(sender,args)=>preview(false);
            compare.LostMouseCapture+=(sender,args)=>preview(false);
            compare.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.Space)preview(true);};
            compare.PreviewKeyUp+=(sender,args)=>{if(args.Key==Key.Space)preview(false);};
            compare.LostKeyboardFocus+=(sender,args)=>preview(false);
            compare.IsVisibleChanged+=(sender,args)=>{if(!compare.IsVisible)preview(false);};
            DockPanel.SetDock(compare,Dock.Right);header.Children.Add(compare);header.Children.Add(active);
            stack.Children.Add(PresetsCard());

            var controls=new StackPanel();
            VisionLevel(controls,"Vibrance",Look.MinimumVibrance,Look.MaximumVibrance,current.Saturation,v=>current.Saturation=v,"%",RefreshColorPresets);
            var care=new DockPanel {Margin=new Thickness(0,12,0,4)};
            var warmth=new Border {Width=21,Height=21,CornerRadius=new CornerRadius(7),VerticalAlignment=VerticalAlignment.Center,
                Background=new SolidColorBrush(WarmSwatch(current.Red))};
            DockPanel.SetDock(warmth,Dock.Right);care.Children.Add(warmth);
            var eyeTitle=Text("Eye Care",19,true);eyeTitle.Margin=new Thickness(0);care.Children.Add(eyeTitle);
            controls.Children.Add(care);
            VisionLevel(controls,"Red Filter",0,100,current.Red,v=>{current.Red=v;warmth.Background=new SolidColorBrush(WarmSwatch(v));},"%",RefreshColorPresets);
            VisionLevel(controls,"Screen Dim",0,85,current.Dim,v=>current.Dim=v,"%",RefreshColorPresets);
            var correction=new StackPanel();
            var title=Text("Color Blindness",19,true);title.Margin=new Thickness(0,0,0,12);correction.Children.Add(title);
            var chips=new UniformGrid {Columns=2,Margin=new Thickness(0,0,-8,4)};
            foreach(string value in new[]{"Normal","Protanopia","Deuteranopia","Tritanopia"})
            {
                string choice=value;
                var chip=Action(value,()=>{
                    current.Vision=choice;UpdateLookChoices();Changed();
                });
                SetupVisionOption(chip,value,value==current.Vision);
                chip.Margin=new Thickness(0,0,8,8);chip.Height=42;
                visionChoices.Add(chip);chips.Children.Add(chip);
            }
            correction.Children.Add(chips);
            var spectrum=new UniformGrid {Rows=1,Height=32,Margin=new Thickness(0,6,-4,10)};
            foreach(string hex in new[]{"#F55463","#FF8D44","#FFCF45","#A5DA55","#45D28C","#35CFCA","#43B1FF","#5677ED","#9669ED","#DE67CD"})
                spectrum.Children.Add(new Border {Background=new SolidColorBrush(ParseColor(hex,Colors.White)),CornerRadius=new CornerRadius(5),Margin=new Thickness(0,0,4,0)});
            correction.Children.Add(spectrum);
            visionStrengthBox=new StackPanel();
            VisionLevel(visionStrengthBox,"Vision strength",0,100,current.VisionStrength,v=>current.VisionStrength=v,"%");
            correction.Children.Add(visionStrengthBox);
            UpdateColorMode();
            stack.Children.Add(ResponsiveColumns(SettingsSurface(controls),SettingsSurface(correction)));

            if (File.Exists(Path.Combine(StateStore.Folder, "software-recovery.xml")))
            {
                Button recover=null;
                recover=Action("Recover colors", () =>
                {
                    NativeEffects.Recover();
                    recover.Visibility=Visibility.Collapsed;
                    SetStatus("Software color recovery completed");
                });
                stack.Children.Add(recover);
            }
            return stack;
        }
        // The displays as cards (icon, name, what it is doing, a tick on the chosen one). Color and Display show the same cards and the same choice;
        // each page keeps its own set, so a page built again replaces only its own.
        readonly Dictionary<string,WrapPanel> monitorCardSets=new Dictionary<string,WrapPanel>();
        readonly Dictionary<string,List<KeyValuePair<DisplayInfo,TextBlock>>> monitorModeLabels=new Dictionary<string,List<KeyValuePair<DisplayInfo,TextBlock>>>();
        WrapPanel MonitorCards(string page,Thickness margin)
        {
            var monitors = new WrapPanel { Margin = margin };
            var labelsOfPage=new List<KeyValuePair<DisplayInfo,TextBlock>>();
            monitorCardSets[page]=monitors;monitorModeLabels[page]=labelsOfPage;
            foreach (var display in displays)
            {
                var monitor = display;
                var mode = DisplayService.GetCurrentMode(monitor.DeviceName);
                var card = Action("", () => SelectDisplay(monitor));
                card.Tag = monitor;
                card.Width=264;card.Height=68;card.Padding=new Thickness(16,7,14,7);
                card.Margin=new Thickness(0,0,14,8);card.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var row = new DockPanel();
                var mark=new Border
                {
                    Width=22,Height=22,CornerRadius=new CornerRadius(11),Background=Brushes.White,VerticalAlignment=VerticalAlignment.Center,
                    Child=new Viewbox {Width=12,Height=12,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Child=new Canvas {Width=20,Height=20,Children={new System.Windows.Shapes.Path {Data=Geometry.Parse("M3,10.5 L8,15.5 L17,5"),Stroke=Brushes.Black,StrokeThickness=3.2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round}}}}
                    };
                DockPanel.SetDock(mark,Dock.Right);row.Children.Add(mark);
                var monitorIcon=Art.Icon("Monitor",29);DockPanel.SetDock(monitorIcon,Dock.Left);row.Children.Add(monitorIcon);
                var labels = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
                string name=monitor.MonitorName;
                if(string.IsNullOrWhiteSpace(name)||name.StartsWith("Generic",StringComparison.OrdinalIgnoreCase))
                    name="Display "+(displays.IndexOf(monitor)+1);
                if(monitor.IsPrimary)name+=" · Primary";
                labels.Children.Add(new TextBlock {Text=name,FontSize=17,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
                var modeLabel=new TextBlock {Text=DisplayModeText(mode),FontSize=14};
                labelsOfPage.Add(new KeyValuePair<DisplayInfo,TextBlock>(monitor,modeLabel));
                labels.Children.Add(modeLabel);
                row.Children.Add(labels);card.ToolTip=monitor.ToString();card.Content=row;
                StyleMonitorCard(card,monitor==selected);
                monitors.Children.Add(card);
            }
            return monitors;
        }
        void StyleMonitorCard(Button card, bool active)
        {
            // An unselected display has no card of its own (a faint card read as a border); hovering it still lights it, and the selected one keeps its surface.
            card.Background=active?(Brush)selectedDisplaySurface:Brushes.Transparent;
            card.BorderBrush=active?Brushes.White:new SolidColorBrush(Color.FromArgb(20,255,255,255));
            card.BorderThickness=new Thickness(0);
            card.Effect=null;
            ((DockPanel)card.Content).Children[0].Visibility=active?Visibility.Visible:Visibility.Hidden;
        }
        static void StyleChoice(Button button,bool active)
        {
            button.SetResourceReference(Control.BackgroundProperty,active?"AdaptiveSelectionBrush":"AdaptiveControlBrush");
            button.Content=(active?"✓  ":"")+(string)button.Tag;
        }
        Border SettingsSurface(FrameworkElement body,double vertical=16)
        {
            body.Margin=new Thickness(20,vertical,20,vertical);
            return new Border {CornerRadius=new CornerRadius(16),Background=cardSurface,Child=Design.Glass(body,16)};
        }
        void UpdateColorMode()
        {
            bool enabled=StateStore.CanonicalVision(current.Vision)!="Normal";
            if(visionStrengthBox!=null){visionStrengthBox.IsEnabled=enabled;visionStrengthBox.Opacity=enabled?1:.45;}
            foreach(var chip in visionChoices)StyleVisionChoice(chip,Equals(chip.Tag,current.Vision));
        }
    }
}
