using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// Window stretch on the Display page: pick a game's window, set the stretch on the slider (or a resolution under it), and the game fills the screen
// stretched while the screen keeps its own resolution (WindowStretch.cs does the work). Games stretched before can be stretched again by themselves
// when they come to the front.
namespace Lucent
{
    internal sealed partial class Shell
    {
        WindowStretcher stretcher;
        StretchTarget stretchTarget;
        // A window stopped by hand is left alone by the automatic stretch while it stays open.
        IntPtr stretchHeld;
        string stretchNote;
        Action stretchCardRefresh;
        DispatcherTimer stretchWatch;
        List<LibraryGame> stretchLibrary;
        // The looks under the slider: the resolution each one looks like (on a 16:9 screen; on others the slider value is worked out for that screen).
        internal static readonly int[][] StretchPresets={new[]{1680,1050},new[]{1440,1080},new[]{1280,1024}};

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);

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
                Dispatcher.BeginInvoke(new Action(()=>{stretchLibrary=task.Result;RefreshStretchCard();}));
            });
        }
        // The automatic stretch looks at the window in front once a second.
        void UpdateStretchWatch()
        {
            bool want=!TestMode&&preferences.StretchAuto&&preferences.StretchPrograms.Count>0;
            if(want&&stretchWatch==null){stretchWatch=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};stretchWatch.Tick+=(s,e)=>StretchTick();}
            if(stretchWatch!=null){if(want)stretchWatch.Start();else stretchWatch.Stop();}
        }
        void StretchTick()
        {
            if(closing||stretcher!=null||!preferences.StretchAuto)return;
            if(stretchHeld!=IntPtr.Zero&&!IsWindow(stretchHeld))stretchHeld=IntPtr.Zero;
            var front=StretchTargets.Front();
            if(front==IntPtr.Zero||front==stretchHeld)return;
            StretchTarget target;try{target=StretchTargets.Describe(front);}catch(Exception){return;}
            if(target==null||!preferences.StretchPrograms.Any(p=>string.Equals(p,target.Program,StringComparison.OrdinalIgnoreCase)))return;
            StartStretch(target,false);
        }

        // Is this window's program a game (in Lucent's game library, or installed in one's folder)?
        bool IsGameWindow(StretchTarget target)
        {
            if(target.Path==null||stretchLibrary==null)return false;
            string folder=null;try{folder=InstalledGames.Folder(target.Path);}catch(Exception){}
            foreach(var game in stretchLibrary)
            {
                if(string.Equals(game.Executable,target.Path,StringComparison.OrdinalIgnoreCase))return true;
                if(folder==null||string.IsNullOrEmpty(game.Executable))continue;
                string gameFolder=null;try{gameFolder=InstalledGames.Folder(game.Executable);}catch(Exception){}
                if(gameFolder!=null&&string.Equals(gameFolder,folder,StringComparison.OrdinalIgnoreCase))return true;
            }
            return false;
        }
        // The windows that can be stretched, games first.
        List<StretchTarget> StretchChoices()
        {
            List<StretchTarget> all;try{all=StretchTargets.List();}catch(Exception){all=new List<StretchTarget>();}
            foreach(var target in all)target.Game=IsGameWindow(target)||preferences.StretchPrograms.Any(p=>string.Equals(p,target.Program,StringComparison.OrdinalIgnoreCase));
            return all.Where(t=>t.Game).Concat(all.Where(t=>!t.Game)).ToList();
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
                stretcher=null;
                if(stretchNote==null||stretchNote.StartsWith("Stretching"))stretchNote="Back to normal: "+target.Program+" closed.";
                RefreshStretchCard();
            }));
            stretcher=engine;
            engine.Apply(new StretchRequest {Window=target.Window,Stretch=preferences.StretchAmount});
            if(!preferences.StretchPrograms.Any(p=>string.Equals(p,target.Program,StringComparison.OrdinalIgnoreCase))){preferences.StretchPrograms.Add(target.Program);SaveSoon();UpdateStretchWatch();}
            stretchNote="Stretching "+target.Program+". Alt-tab shows your normal screen; the stretch comes back with the game.";
            if(byHand)SetForegroundWindow(target.Window);
            RefreshStretchCard();
        }
        // Puts the window back. Stopped by hand, the automatic stretch leaves that window alone while it is open.
        internal void StopStretch(string message,bool byHand)
        {
            var engine=stretcher;if(engine==null)return;
            stretcher=null;
            if(byHand&&stretchTarget!=null)stretchHeld=stretchTarget.Window;
            try{engine.Dispose();}catch(Exception){}
            stretchNote=message??"Back to normal.";
            RefreshStretchCard();
        }
        // The slider moved: a running stretch follows at once.
        void SetStretchAmount(double amount)
        {
            preferences.StretchAmount=Math.Max(1,Math.Min(1.8,amount));SaveSoon();
            var engine=stretcher;
            if(engine!=null&&stretchTarget!=null)engine.Apply(new StretchRequest {Window=stretchTarget.Window,Stretch=preferences.StretchAmount});
        }
        void CloseStretch()
        {
            if(stretchWatch!=null)stretchWatch.Stop();
            var engine=stretcher;stretcher=null;
            if(engine!=null)try{engine.Dispose();}catch(Exception){}
        }

        // ---- the card on the Display page
        void RefreshStretchCard(){var refresh=stretchCardRefresh;if(refresh!=null)Dispatcher.BeginInvoke(refresh);}
        FrameworkElement StretchCard()
        {
            var card=Section("Window stretch","Stretches a game to fill your screen, without changing your screen's resolution. No black screen, nothing to restart.");
            // the window
            var picker=new ComboBox {MinHeight=38,FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,4),HorizontalAlignment=HorizontalAlignment.Stretch,MinWidth=240};
            System.Windows.Automation.AutomationProperties.SetName(picker,"Window to stretch");
            card.Children.Add(picker);
            // the stretch: the slider, what it looks like, and the resolutions under it
            var heading=new DockPanel {Margin=new Thickness(0,10,0,0)};
            var look=Text("",18,true);DockPanel.SetDock(look,Dock.Right);heading.Children.Add(look);
            heading.Children.Add(Text("Stretch",15));
            card.Children.Add(heading);
            var slider=new Slider {Minimum=1,Maximum=1.8,Value=preferences.StretchAmount,Height=48,Margin=new Thickness(0,5,0,2),SmallChange=.01,LargeChange=.05,IsMoveToPointEnabled=true,ToolTip="Stretch"};
            System.Windows.Automation.AutomationProperties.SetName(slider,"Stretch");
            card.Children.Add(slider);
            var presets=new WrapPanel {Margin=new Thickness(0,0,0,4)};card.Children.Add(presets);
            var start=Action("Stretch",()=>{});
            if(Resources.Contains("PrimaryAction"))start.Style=(Style)Resources["PrimaryAction"];
            start.Padding=new Thickness(18,9,20,9);start.Margin=new Thickness(0,10,7,4);
            System.Windows.Automation.AutomationProperties.SetName(start,"Start window stretch");
            card.Children.Add(start);
            var auto=Toggle("Stretch my games again by themselves when they're in front",preferences.StretchAuto,value=>{preferences.StretchAuto=value;SaveSoon();UpdateStretchWatch();RefreshStretchCard();});
            card.Children.Add(auto);
            var remembered=new WrapPanel {Margin=new Thickness(0,-6,0,4)};card.Children.Add(remembered);
            var how=Text("Set the game to Windowed in its own video settings. Lucent makes its window narrower and draws it across the whole screen; the mouse stays inside it.",12);
            how.Foreground=Muted;how.TextWrapping=TextWrapping.Wrap;how.Margin=new Thickness(0,6,0,2);card.Children.Add(how);
            var status=Text("",12);status.Foreground=Muted;status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(0,6,0,6);card.Children.Add(status);

            bool filling=false;
            // the windows in the list (it shows their names as plain text, drawn like all of Lucent's text)
            var listed=new List<StretchTarget>();
            Func<StretchTarget> pickedTarget=()=>picker.SelectedIndex>=0&&picker.SelectedIndex<listed.Count?listed[picker.SelectedIndex]:null;
            Func<System.Drawing.Rectangle> screenNow=()=>
            {
                try{var target=stretchTarget??pickedTarget();return (target!=null&&IsWindow(target.Window)?Forms.Screen.FromHandle(target.Window):Forms.Screen.PrimaryScreen).Bounds;}
                catch(Exception){return new System.Drawing.Rectangle(0,0,1920,1080);}
            };
            Action showLook=()=>
            {
                var screen=screenNow();double amount=preferences.StretchAmount;
                int width=StretchShape.Width(screen.Width,amount);
                look.Text=amount<1.005?"Off · "+screen.Width+" × "+screen.Height:width+" × "+screen.Height+(AspectName(width,screen.Height)!="Other"?"  ·  "+AspectName(width,screen.Height):"");
                presets.Children.Clear();
                var chips=new List<Tuple<string,double>>{Tuple.Create("Off",1.0)};
                foreach(var preset in StretchPresets)chips.Add(Tuple.Create(preset[0]+" × "+preset[1]+"  ·  "+AspectName(preset[0],preset[1]),StretchShape.ForResolution(preset[0],preset[1],screen.Width,screen.Height)));
                foreach(var chip in chips)
                {
                    double value=chip.Item2;bool chosen=Math.Abs(value-amount)<.006;
                    if(value<1-.001||value>1.8+.001)continue;
                    var button=Action((chosen?"✓  ":"")+chip.Item1,()=>{slider.Value=value;});
                    button.Background=chosen?selectionSurface:optionSurface;button.Padding=new Thickness(12,7,12,7);
                    button.ToolTip=value<1.005?"No stretch":"Looks like "+chip.Item1.Replace("  ·  "," (")+") stretched to fill the screen";
                    System.Windows.Automation.AutomationProperties.SetName(button,"Stretch look "+chip.Item1);
                    presets.Children.Add(button);
                }
            };
            Action refresh=null;
            refresh=()=>
            {
                bool running=stretcher!=null;
                // the windows (the stretched one stays picked)
                filling=true;
                var picked=running?stretchTarget:pickedTarget();
                var choices=TestMode?new List<StretchTarget>{new StretchTarget {Title="VALORANT",Program="VALORANT-Win64-Shipping",Game=true}}:StretchChoices();
                if(picked!=null&&!choices.Any(c=>c.Window==picked.Window)&&running)choices.Insert(0,picked);
                listed=choices;picker.ItemsSource=choices.Select(c=>c.Label).ToList();
                var keep=picked==null?null:choices.FirstOrDefault(c=>c.Window==picked.Window);
                var first=keep??choices.FirstOrDefault(c=>c.Game);picker.SelectedIndex=first==null?-1:choices.IndexOf(first);
                if(picker.SelectedIndex<0&&choices.Count>0)picker.SelectedIndex=0;
                picker.IsEnabled=!running;
                filling=false;
                showLook();
                start.Content=running?"■  Stop":"▶  Stretch";
                System.Windows.Automation.AutomationProperties.SetName(start,running?"Stop window stretch":"Start window stretch");
                start.IsEnabled=running||pickedTarget()!=null;
                auto.IsChecked=preferences.StretchAuto;
                // the games stretched before
                remembered.Children.Clear();
                remembered.Visibility=preferences.StretchAuto&&preferences.StretchPrograms.Count>0?Visibility.Visible:Visibility.Collapsed;
                foreach(var entry in preferences.StretchPrograms.ToList())
                {
                    string program=entry;
                    var chip=Action(program+"   ✕",()=>{preferences.StretchPrograms.RemoveAll(p=>string.Equals(p,program,StringComparison.OrdinalIgnoreCase));SaveSoon();UpdateStretchWatch();RefreshStretchCard();});
                    chip.Background=optionSurface;chip.Padding=new Thickness(10,5,10,5);chip.FontSize=12;chip.ToolTip="Stop stretching "+program+" by itself";
                    System.Windows.Automation.AutomationProperties.SetName(chip,"Forget "+program);
                    remembered.Children.Add(chip);
                }
                string text=stretchNote;
                if(text==null)text=choices.Count==0?"Open your game first (Windowed), then pick it here.":"Pick your game's window, set the stretch, and press Stretch.";
                status.Text=text;
            };
            stretchCardRefresh=refresh;
            picker.DropDownOpened+=(s,e)=>{if(stretcher==null&&!TestMode)refresh();};
            picker.SelectionChanged+=(s,e)=>{if(!filling)showLook();};
            slider.ValueChanged+=(s,e)=>{SetStretchAmount(slider.Value);showLook();};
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
