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
    // The Visual tools page.
    internal sealed partial class Shell
    {
        FrameworkElement DarkPage()
        {
            var stack=new StackPanel {Margin=new Thickness(0,16,0,5)};
            var zoom=Section("Zoom","");
            zoom.Children.RemoveAt(0);
            zoomToggle=Toggle("Enable Zoom",preferences.ZoomShortcutEnabled,SetZoomShortcutEnabled);
            zoomToggle.ContentTemplate=VisionTitle("Zoom");
            zoomToggle.Margin=new Thickness(0,0,0,6);
            zoom.Children.Add(zoomToggle);
            var modeRow=new UniformGrid {Rows=1,Margin=new Thickness(0,0,-6,0)};
            foreach(string name in new[]{"Hold","Toggle"})
            {
                string chosen=name;
                var chip=Action(name,()=>SetZoomMode(chosen=="Hold"));
                SetupVisionOption(chip,name,name==(preferences.HoldMouse5Zoom?"Hold":"Toggle"));
                zoomModeChoices.Add(chip);
                modeRow.Children.Add(chip);
            }
            zoom.Children.Add(modeRow);
            var how=Text("Use your shortcut to zoom. Scroll to adjust from 1.1× to 4×.",13);
            how.Foreground=Muted;how.Margin=new Thickness(0,9,0,0);
            zoom.Children.Add(how);
            var gamesOnly=Toggle("Only zoom in games",preferences.ZoomGamesOnly,on=>
            {
                preferences.ZoomGamesOnly=on;
                if(on&&preferences.ZoomBind!=0)ScanGames(false);
                if(zoomed){zoomHoldActive=false;zoomed=false;UpdateEffects();}
                SaveSoon();
            });
            gamesOnly.Margin=new Thickness(0,14,0,12);
            zoom.Children.Add(gamesOnly);
            var sharper=Toggle("Sharper zoom",preferences.SharperZoom,on=>
            {
                preferences.SharperZoom=on;
                if(zoomed)UpdateEffects();
                SaveSoon();
            });
            sharper.Margin=new Thickness(0,0,0,0);
            zoom.Children.Add(sharper);
            var sharperHint=Text("Sharpens the zoomed picture. Uses more of your graphics card while zoomed.",13);
            sharperHint.Foreground=Muted;sharperHint.Margin=new Thickness(0,4,0,14);
            zoom.Children.Add(sharperHint);
            var zoomShortcut=new StackPanel();
            AddZoomBind(zoomShortcut,"Zoom bind");
            var bindLine=(DockPanel)zoomShortcut.Children[0];
            var bindTitle=(TextBlock)bindLine.Children[1];bindTitle.Text="Zoom shortcut";bindTitle.Margin=new Thickness(0);
            bindTitle.FontWeight=FontWeights.SemiBold;
            CardFooter(zoom,zoomShortcut,3);

            var radarBox=Section("Sound radar","");
            radarBox.Children.RemoveAt(0);
            radarToggle=Toggle("Show where loud sounds come from",current.RadarOn,v=>
            {
                current.RadarOn=v;
                Changed();
            });
            radarToggle.ContentTemplate=VisionTitle("Sound radar");
            radarToggle.Margin=new Thickness(0,0,0,6);
            radarBox.Children.Add(radarToggle);
            radarBox.Children.Add(Choices(new[]{"Small","Medium","Large"},()=>current.RadarSize,chosen=>current.RadarSize=chosen,radarSizeChoices));
            var soundHint=Text("The arcs show where loud sounds come from.",13);
            soundHint.Foreground=Muted;soundHint.Margin=new Thickness(0,9,0,0);radarBox.Children.Add(soundHint);
            radarBox.Children.Add(Step("Position"));
            radarBox.Children.Add(Choices(new[]{"Top","Center","Bottom"},()=>current.RadarPlace,chosen=>current.RadarPlace=chosen,radarPlaceChoices));
            VisionLevel(radarBox,"Radar sensitivity",0,100,current.RadarSensitivity,v=>current.RadarSensitivity=v,"%");
            VisionLevel(radarBox,"Radar opacity",10,100,current.RadarOpacity,v=>current.RadarOpacity=v,"%");

            // ---- Night Vision
            var box=Section("Night Vision","");
            darkBoostToggle=Toggle("Enable Night Vision",current.DarkEnabled,v=>
            {
                current.DarkEnabled=v;
                Changed();
            });
            // Use the title as the toggle label. Keep the original accessible name.
            box.Children.RemoveAt(0);
            darkBoostToggle.ContentTemplate=VisionTitle("Night Vision");
            darkBoostToggle.Margin=new Thickness(0,0,0,6);
            box.Children.Add(darkBoostToggle);
            var colors=new WrapPanel();
            foreach(string name in new[]{"Green","Amber","Cyan","White"})
            {
                string chosen=name;
                var chip=Action(name,()=>
                {
                    current.DarkColor=chosen;
                    UpdateLookChoices();
                    Changed();
                });
                chip.Tag=name;
                StyleVisionChoice(chip,name==current.DarkColor);
                darkColorChoices.Add(chip);
                colors.Children.Add(chip);
            }
            VisionPalette(colors);
            box.Children.Add(colors);
            VisionLevel(box,"Strength",0,100,current.DarkStrength,v=>current.DarkStrength=v,"%");
            VisionLevel(box,"Black level",0,100,current.BlackLevel,v=>current.BlackLevel=v,"%");

            // Its shortcut sits at the bottom of the card, like the zoom one.
            var shortcut=new StackPanel();
            BindRow(shortcut,"Night Vision toggle",()=>preferences.DarkKey,v=>preferences.DarkKey=v,DarkBindPressed,"Night Vision shortcut");
            VisionShortcut(shortcut,"Night Vision shortcut","Hold and scroll to adjust strength.");
            CardFooter(box,shortcut,4);

            var light=new StackPanel();
            visionSample=new VisionSample();
            light.Children.Add(visionSample);
            light.Children.Add(ResponsiveColumns(box,zoom));
            visionSample.IsVisibleChanged+=(sender,args)=>RefreshVisionSample();
            darkBoostToggle.Click+=(sender,args)=>RefreshVisionSample();
            radarSample=new RadarSample();
            radarSample.IsVisibleChanged+=(sender,args)=>RefreshVisionSample();
            radarBox.Children.Insert(1,radarSample);
            var radarPage=new Grid {MaxWidth=560,HorizontalAlignment=HorizontalAlignment.Stretch};
            radarPage.Children.Add(radarBox);
            stack.Children.Add(ToolSections(new[]{"Night Vision & Zoom","Sound radar"},
                new FrameworkElement[]{light,radarPage}));
            return stack;
        }
        // The shortcut row at the bottom of a card: a line, then the row with the same space above and below it.
        static void CardFooter(SectionPanel card,StackPanel shortcut,double above)
        {
            var row=(DockPanel)shortcut.Children[0];row.Margin=new Thickness(0,14,0,14);
            ((Button)row.Children[0]).Margin=new Thickness(0);
            var inside=card.Content.Margin;card.Content.Margin=new Thickness(inside.Left,inside.Top,inside.Right,0);
            card.Children.Add(new Border {Margin=new Thickness(0,above,0,0),BorderBrush=new SolidColorBrush(Color.FromArgb(25,255,255,255)),
                BorderThickness=new Thickness(0,1,0,0),Child=shortcut});
        }
        void VisionShortcut(StackPanel shortcut,string title,string description)
        {
            var bind=(DockPanel)shortcut.Children[0];
            var bindLabel=(TextBlock)bind.Children[1];
            bind.Children.Remove(bindLabel);bindLabel.Text=title;bindLabel.FontWeight=FontWeights.SemiBold;
            var bindContent=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            bindLabel.Margin=new Thickness(0,0,0,3);bindContent.Children.Add(bindLabel);
            var hint=Text(description,13);hint.Foreground=Muted;hint.Margin=new Thickness(0);
            bindContent.Children.Add(hint);bind.Children.Add(bindContent);
        }
        static void SetupVisionOption(Button chip,string name,bool active)
        {
            chip.Tag=name;chip.Padding=new Thickness(4,0,4,0);chip.FontSize=13;chip.MinHeight=0;chip.Height=36;
            chip.Margin=new Thickness(0,0,6,0);chip.HorizontalAlignment=HorizontalAlignment.Stretch;
            chip.HorizontalContentAlignment=HorizontalAlignment.Center;chip.ContentTemplate=VisionTitle(name,13);
            System.Windows.Automation.AutomationProperties.SetName(chip,name);
            Design.SetStill(chip,true);
            StyleVisionChoice(chip,active);
        }
        void VisionLevel(StackPanel section,string label,double min,double max,double value,Action<double> change,string suffix,Action refresh=null)
        {
            var parent=section is SectionPanel?((SectionPanel)section).Content:section;
            var row=new DockPanel {Margin=new Thickness(0,8,0,8)};
            var ring=new StatRing();
            var face=new Viewbox {Width=60,Height=60,Child=ring,Margin=new Thickness(0,0,18,0),IsHitTestVisible=false};
            DockPanel.SetDock(face,Dock.Left);row.Children.Add(face);
            var controls=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            var caption=Text(label,14,true);caption.Margin=new Thickness(0,0,0,3);
            controls.Children.Add(caption);
            var level=new Slider {Minimum=min,Maximum=max,Value=value,Height=32,SmallChange=1,IsMoveToPointEnabled=true};
            System.Windows.Automation.AutomationProperties.SetName(level,label);
            sliders[label]=level;
            Action draw=()=>ring.SetControl(refresh==null?level.Value/100:(level.Value-min)/(max-min),Math.Round(level.Value)+suffix);
            draw();
            level.ValueChanged+=(s,e)=>{draw();change(level.Value);if(refresh!=null)refresh();else RefreshVisionSample();Changed();};
            controls.Children.Add(level);row.Children.Add(controls);parent.Children.Add(row);
        }
        // A small heading inside a card.
        static TextBlock Step(string text)
        {
            var label=new TextBlock {Text=text,FontSize=12,FontWeight=FontWeights.Bold,Foreground=Muted,Margin=new Thickness(0,16,0,6)};
            return label;
        }
        // A row of choices where exactly one is picked. The list keeps them so loading a look can mark the right one.
        FrameworkElement Choices(string[] names,Func<string> get,Action<string> set,List<Button> into)
        {
            var row=new UniformGrid {Rows=1,Margin=new Thickness(0,0,-6,0)};
            foreach(string name in names)
            {
                string chosen=name;
                var chip=Action(name,()=>
                {
                    set(chosen);
                    UpdateLookChoices();
                    Changed();
                });
                SetupVisionOption(chip,name,name==get());
                into.Add(chip);
                row.Children.Add(chip);
            }
            return row;
        }
        CheckBox zoomToggle;
        void SetZoomShortcutEnabled(bool enabled)
        {
            preferences.ZoomShortcutEnabled=enabled;
            if(zoomToggle!=null)zoomToggle.IsChecked=enabled;
            zoomHoldActive=false;
            zoomGameWindow=IntPtr.Zero;
            if(zoomed){zoomed=false;UpdateEffects();}
            waitHoldRelease=enabled&&preferences.ZoomBind!=0&&IsHoldBindingDown(preferences.ZoomBind);
            zoomBindWasDown=waitHoldRelease;
            StartZoomPolling();
            SaveSoon();
        }
        CheckBox radarToggle;
        // The mode chips: Hold or Toggle. This is a preference, not part of a look.
        void SetZoomMode(bool hold)
        {
            preferences.HoldMouse5Zoom=hold;
            zoomHoldActive=false;
            if(zoomed){zoomed=false;UpdateEffects();}
            foreach(var chip in zoomModeChoices)StyleVisionChoice(chip,Equals(chip.Tag,hold?"Hold":"Toggle"));
            SaveSoon();
        }
        readonly List<Button> radarSizeChoices=new List<Button>(),radarPlaceChoices=new List<Button>(),zoomModeChoices=new List<Button>(),darkModeChoices=new List<Button>();
        // The same switch as the checkbox, for a shortcut pressed in a game.
        void ToggleDarkBoost()
        {
            current.DarkEnabled=!current.DarkEnabled;
            if(darkBoostToggle!=null)darkBoostToggle.IsChecked=current.DarkEnabled;
            RefreshVisionSample();
            Changed();
        }
        // ---- Night Vision: the toggle shortcut held down, plus the mouse wheel, changes the strength (up for more). A quick tap with no wheel still switches it on or off,
        // so the shortcut now acts when it is let go. The wheel is only read, and kept from scrolling the game, while the shortcut is held.
        ZoomWheelHook darkWheel;
        bool darkHold,darkWheelUsed;
        System.Threading.Timer darkReleaseTimer;
        const double DarkWheelStep=5;
        void DarkBindPressed()
        {
            if(darkHold)return;
            if(TestMode){ToggleDarkBoost();return;}
            darkWheelUsed=false;
            darkWheel=new ZoomWheelHook(delta=>DarkWheel(delta));
            if(!darkWheel.Start()){darkWheel=null;ToggleDarkBoost();return;}
            darkHold=true;
            // Watched from a thread of its own, so the release is seen at once even while the app is busy.
            darkReleaseTimer=new System.Threading.Timer(state=>
            {
                if(IsHoldBindingDown(preferences.DarkKey))return;
                var timer=darkReleaseTimer;darkReleaseTimer=null;if(timer!=null)timer.Dispose();
                try{Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Send,new Action(DarkBindReleased));}catch(Exception){}
            },null,0,4);
        }
        void DarkBindReleased()
        {
            if(!darkHold)return;
            darkHold=false;
            if(darkWheel!=null){darkWheel.Dispose();darkWheel=null;}
            if(!darkWheelUsed)ToggleDarkBoost();
        }
        internal void DisposeDarkHold()
        {
            var timer=darkReleaseTimer;darkReleaseTimer=null;if(timer!=null)timer.Dispose();
            if(darkWheel!=null){darkWheel.Dispose();darkWheel=null;}
            darkHold=false;
        }
        // One notch is 5 percent. Turning the wheel also switches Night Vision on if it was off: it would otherwise change a strength nobody can see.
        internal void DarkWheel(int delta)
        {
            darkWheelUsed=true;
            double next=Math.Max(0,Math.Min(100,current.DarkStrength+DarkWheelStep*(delta/120d)));
            if(!current.DarkEnabled){current.DarkEnabled=true;if(darkBoostToggle!=null)darkBoostToggle.IsChecked=true;}
            Slider slider;
            // The slider carries the value to the look, the shown number and the screen.
            if(sliders.TryGetValue("Strength",out slider)&&Math.Abs(slider.Value-current.DarkStrength)<.5)slider.Value=next;
            else{current.DarkStrength=next;Changed();}
        }
        void ToggleZoom()
        {
            zoomed=!zoomed;
            if(zoomed){StartZoomLevel();Count(c=>c.ZoomUses++);}
            UpdateEffects();
        }
    }
}
