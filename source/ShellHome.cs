using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TextBlock=Lucent.SmoothText;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ResolutionSwitcher;

namespace Lucent
{
    // The Home page: where the display is right now, the few things worth switching quickly, what is playing and the main shortcuts.
    internal sealed partial class Shell
    {
        // Everything on Home that can change while it is open. Each entry re-reads its own value.
        readonly List<Action> homeUpdaters=new List<Action>();
        MediaTrack ambientTrack;
        FrameworkElement HomePage()
        {
            // The title alone, with the small Customize button at its right.
            var stack=new StackPanel {Margin=new Thickness(0,16,0,5)};
            var head=new DockPanel {Margin=new Thickness(0,0,0,22)};
            var bar=HomeEditBar();DockPanel.SetDock(bar,Dock.Right);bar.VerticalAlignment=VerticalAlignment.Center;
            head.Children.Add(bar);
            var homeTitle=Text("Home",32,true);
            head.Children.Add(homeTitle);
            stack.Children.Add(head);
            stack.Children.Add(HomeUpdateCard());
            // The cards flow in the order and widths you chose (Customize Home): half-width cards sit two to a row, full-width ones take a row.
            homeFlow=new HomeFlow();
            homeSlots.Clear();
            var cards=new Dictionary<string,FrameworkElement>{{"now",HomeNowCard()},{"mixer",HomeMixerCard()},{"display",HomeDisplayCard()},{"pc",HomePcCard()},{"shortcuts",HomeShortcuts()},{"playtime",HomePlaytimeCard()}};
            foreach(var key in HomeLayoutText.Keys)homeSlots.Add(MakeHomeSlot(key,cards[key]));
            stack.Children.Add(homeFlow);
            ApplyHomeLayout();
            UpdateHome();
            return stack;
        }
        // ---- Customize Home: hide, reorder and resize the cards. Saved in preferences.HomeLayout.
        HomeFlow homeFlow;
        readonly List<HomeSlot> homeSlots=new List<HomeSlot>();
        bool homeEditing;
        Button homeEditButton,homeResetButton;
        FrameworkElement HomeEditBar()
        {
            var bar=new StackPanel {Orientation=Orientation.Horizontal};
            homeResetButton=Action("Reset layout",ResetHomeLayout);
            homeResetButton.Visibility=Visibility.Collapsed;
            homeEditButton=Action("",()=>SetHomeEditing(!homeEditing));
            homeEditButton.ToolTip="Customize Home";
            System.Windows.Automation.AutomationProperties.SetName(homeEditButton,"Customize Home");
            ShowHomeEditButton(false);
            var quick=Action("",ToggleQuickPanel);
            var face=new StackPanel {Orientation=Orientation.Horizontal};
            var icon=Design.Icon("QuickPanel",18);icon.Margin=new Thickness(0,0,9,0);
            face.Children.Add(icon);
            face.Children.Add(new TextBlock {Text="Quick panel",FontSize=14,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
            quick.Content=face;quick.Height=36;quick.VerticalAlignment=VerticalAlignment.Center;quick.Padding=new Thickness(14,0,14,0);quick.Margin=new Thickness(0,0,6,0);
            quick.ToolTip="Open the quick panel";
            System.Windows.Automation.AutomationProperties.SetName(quick,"Open quick panel");
            bar.Children.Add(quick);
            var bind=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
            BindRow(bind,"Quick panel",()=>preferences.PanelKey,v=>preferences.PanelKey=v,ToggleQuickPanel,"");
            var row=(DockPanel)bind.Children[0];row.Margin=new Thickness(0);
            var field=(Button)row.Children[0];field.ToolTip="Set the quick panel shortcut. Esc clears it.";
            field.Height=36;field.Padding=new Thickness(14,0,14,0);field.Margin=new Thickness(0);
            bar.Children.Add(bind);
            bar.Children.Add(homeResetButton);bar.Children.Add(homeEditButton);
            return bar;
        }
        // An icon while Home is as it is; "Done" while it is being customized.
        void ShowHomeEditButton(bool editing)
        {
            if(editing){homeEditButton.Content="Done";homeEditButton.Padding=new Thickness(14,8,14,8);homeEditButton.Width=double.NaN;return;}
            var icon=Design.Icon("Customize",18);icon.HorizontalAlignment=HorizontalAlignment.Center;icon.VerticalAlignment=VerticalAlignment.Center;
            homeEditButton.Content=icon;homeEditButton.Padding=new Thickness(0);homeEditButton.Width=38;homeEditButton.Height=36;homeEditButton.MinHeight=0;
            homeEditButton.HorizontalContentAlignment=HorizontalAlignment.Center;
        }
        internal void SetHomeEditing(bool on)
        {
            homeEditing=on;
            ShowHomeEditButton(on);
            homeResetButton.Visibility=on?Visibility.Visible:Visibility.Collapsed;
            if(homeFlow!=null)homeFlow.Editing=on;
            foreach(var slot in homeSlots)slot.ShowTools(on);
            ApplyHomeLayout();
        }
        void ResetHomeLayout()
        {
            preferences.HomeLayout=HomeLayoutText.Clean("");
            var entries=HomeLayoutText.Parse(preferences.HomeLayout);
            homeSlots.Sort((a,b)=>entries.FindIndex(x=>x.Key==a.Key).CompareTo(entries.FindIndex(x=>x.Key==b.Key)));
            foreach(var slot in homeSlots){var entry=entries.First(x=>x.Key==slot.Key);slot.Full=entry.Full;slot.Hidden=entry.Hidden;}
            SaveSoon();ApplyHomeLayout();
        }
        HomeSlot MakeHomeSlot(string key,FrameworkElement card)
        {
            var slot=new HomeSlot(key,card);
            slot.DragHandle=Action("",()=>{});
            slot.DragHandle.Content=Design.Icon("Reorder",14);
            slot.DragHandle.Cursor=Cursors.SizeAll;
            slot.DragHandle.Focusable=false;
            slot.DragHandle.ToolTip="Drag "+HomeLayoutText.Title(key);
            System.Windows.Automation.AutomationProperties.SetName(slot.DragHandle,"Drag "+HomeLayoutText.Title(key));
            slot.Earlier=Action("‹",()=>MoveHomeSlot(slot,-1));
            slot.Later=Action("›",()=>MoveHomeSlot(slot,1));
            slot.Size=Action("",()=>{slot.Full=!slot.Full;HomeLayoutChanged();});
            slot.Visible=Action("",()=>{slot.Hidden=!slot.Hidden;HomeLayoutChanged();});
            foreach(var button in new[]{slot.DragHandle,slot.Earlier,slot.Later,slot.Size,slot.Visible}){button.Padding=new Thickness(11,4,11,4);button.MinHeight=0;button.FontSize=12;button.Margin=new Thickness(4,0,0,0);}
            System.Windows.Automation.AutomationProperties.SetName(slot.Earlier,"Move "+HomeLayoutText.Title(key)+" earlier");
            System.Windows.Automation.AutomationProperties.SetName(slot.Later,"Move "+HomeLayoutText.Title(key)+" later");
            System.Windows.Automation.AutomationProperties.SetName(slot.Size,"Resize "+HomeLayoutText.Title(key));
            System.Windows.Automation.AutomationProperties.SetName(slot.Visible,"Hide or show "+HomeLayoutText.Title(key));
            slot.BuildTools();
            Point? dragOrigin=null;
            slot.DragHandle.PreviewMouseLeftButtonDown+=(s,e)=>dragOrigin=e.GetPosition(slot.DragHandle);
            slot.DragHandle.PreviewMouseLeftButtonUp+=(s,e)=>dragOrigin=null;
            slot.DragHandle.PreviewMouseMove+=(s,e)=>
            {
                if(!homeEditing||!dragOrigin.HasValue||e.LeftButton!=MouseButtonState.Pressed)return;
                var delta=e.GetPosition(slot.DragHandle)-dragOrigin.Value;
                if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&
                   Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                dragOrigin=null;
                slot.DragHandle.ReleaseMouseCapture();
                DragDrop.DoDragDrop(slot.DragHandle,new DataObject(typeof(HomeSlot),slot),DragDropEffects.Move);
                foreach(var tile in homeSlots)tile.MarkDrop(null);
                e.Handled=true;
            };
            Func<DragEventArgs,HomeSlot> dragged=e=>
            {
                var source=e.Data.GetDataPresent(typeof(HomeSlot))?e.Data.GetData(typeof(HomeSlot)) as HomeSlot:null;
                return homeEditing&&source!=slot&&homeSlots.Contains(source)?source:null;
            };
            slot.DragOver+=(s,e)=>
            {
                bool allowed=dragged(e)!=null;
                e.Effects=allowed?DragDropEffects.Move:DragDropEffects.None;
                slot.MarkDrop(allowed?(bool?)(e.GetPosition(slot).Y>=slot.ActualHeight/2):null);
                e.Handled=true;
            };
            slot.DragLeave+=(s,e)=>slot.MarkDrop(null);
            slot.Drop+=(s,e)=>
            {
                var source=dragged(e);
                slot.MarkDrop(null);
                e.Effects=source==null?DragDropEffects.None:DragDropEffects.Move;
                if(source!=null)DropHomeSlot(source,slot,e.GetPosition(slot).Y>=slot.ActualHeight/2);
                e.Handled=true;
            };
            var entry=HomeLayoutText.Parse(preferences.HomeLayout).First(x=>x.Key==key);
            slot.Full=entry.Full;slot.Hidden=entry.Hidden;
            return slot;
        }
        void MoveHomeSlot(HomeSlot slot,int direction)
        {
            int at=homeSlots.IndexOf(slot),to=at+direction;
            if(to<0||to>=homeSlots.Count)return;
            homeSlots.RemoveAt(at);homeSlots.Insert(to,slot);
            HomeLayoutChanged();
        }
        void DropHomeSlot(HomeSlot source,HomeSlot target,bool after)
        {
            int current=homeSlots.IndexOf(source),targetIndex=homeSlots.IndexOf(target);
            if(current<0||targetIndex<0||source==target)return;
            int insert=targetIndex+(after?1:0);
            if(insert>current)insert--;
            if(insert!=current)MoveHomeSlot(source,insert-current);
        }
        void HomeLayoutChanged()
        {
            preferences.HomeLayout=HomeLayoutText.Serialize(homeSlots.Select(s=>new HomeLayoutText.Entry {Key=s.Key,Full=s.Full,Hidden=s.Hidden}));
            SaveSoon();ApplyHomeLayout();
        }
        // Puts the slots into the panel in order, with their widths and labels.
        void ApplyHomeLayout()
        {
            if(homeFlow==null)return;
            homeFlow.Children.Clear();
            for(int i=0;i<homeSlots.Count;i++)
            {
                var slot=homeSlots[i];
                HomeFlow.SetFull(slot,slot.Full);
                slot.Refresh(i>0,i<homeSlots.Count-1,homeEditing);
                homeFlow.Children.Add(slot);
            }
            homeFlow.InvalidateMeasure();
        }
        internal void UpdateHome()
        {
            foreach(var update in homeUpdaters)update();
        }
        static void SetText(TextBlock label,string text){if(label.Text!=text)label.Text=text;}
        // Only there when a newer version is out.
        FrameworkElement HomeUpdateCard()
        {
#if LUCENT_STABLE
            return new Border {Visibility=Visibility.Collapsed};
#else
            var card=Section("Update available","");
            var line=new TextBlock {FontSize=14,Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
            card.Children.Add(line);
            var buttons=new WrapPanel();
            var get=Action("Get the update",OpenUpdatePage);
            get.Style=(Style)Resources["PrimaryAction"];
            buttons.Children.Add(get);
            buttons.Children.Add(Action("See what is new",()=>{SetSettingsOpen(true);SelectSettingsCategory("About");}));
            card.Children.Add(buttons);
            card.Visibility=Visibility.Collapsed;
            homeUpdaters.Add(()=>
            {
                var info=updateInfo;
                card.Visibility=info==null?Visibility.Collapsed:Visibility.Visible;
                if(info!=null)SetText(line,"Lucent "+info.DisplayVersion+" is out. You have "+Design.Version+".");
            });
            return card;
#endif
        }
        // ---- Your PC: how busy and how warm it is, as rings. Everything is read, nothing is changed.
        SystemStats systemStats;
        readonly Dictionary<string,StatRing> pcRings=new Dictionary<string,StatRing>();
        readonly Dictionary<string,FrameworkElement> pcTiles=new Dictionary<string,FrameworkElement>();
        TextBlock pcNote;
        bool samplingPc;
        int pcSkip;
        SectionPanel pcCard;
        Button cpuHelp;
        bool cpuHelpOpen;
        SystemSnapshot lastSnapshot;
        bool PcRingChosen(string name){return Array.IndexOf(preferences.PcRings.Split(new[]{","},StringSplitOptions.RemoveEmptyEntries),name)>=0;}
        // The circles the user chose in Settings; the graphics ones also need a card that can be read.
        // 62 C or 144 F: just the number and the letter, Celsius unless Fahrenheit is chosen in Settings.
        string Degrees(double celsius){return preferences.Fahrenheit?Math.Round(celsius*9/5+32)+"\u00B0F":Math.Round(celsius)+"\u00B0C";}
        internal void UpdatePcRings()
        {
            if(pcCard==null)return;
            ShowSystemStats(lastSnapshot);
        }
        FrameworkElement HomePcCard()
        {
            var card=Section("Your PC","");
            pcCard=card;
            var rings=new WrapPanel {Margin=new Thickness(0,12,0,0)};
            foreach(string name in SystemStats.RingNames)
            {
                var ring=new StatRing();
                var caption=new TextBlock {Text=name,FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Muted,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,7,0,0)};
                var tile=new StackPanel {Margin=new Thickness(0,0,14,14),Width=84};
                tile.Children.Add(ring);tile.Children.Add(caption);
                rings.Children.Add(tile);pcRings[name]=ring;pcTiles[name]=tile;
            }
            pcNote=Text("",12);pcNote.Foreground=Muted;pcNote.TextWrapping=TextWrapping.Wrap;pcNote.Margin=new Thickness(0,0,0,2);
            cpuHelp=Action("Set up CPU temperature",()=>{
                cpuHelpOpen=!cpuHelpOpen;
                UpdatePcRings();
            });
            cpuHelp.Style=(Style)Resources["TextAction"];
            cpuHelp.HorizontalAlignment=HorizontalAlignment.Left;
            cpuHelp.FontSize=12;
            cpuHelp.Foreground=Muted;
            card.Children.Add(rings);card.Children.Add(cpuHelp);card.Children.Add(pcNote);
            ShowSystemStats(null);
            return card;
        }
        internal void ShowSystemStats(SystemSnapshot snapshot)
        {
            Action<string,double,string> put=(name,fraction,text)=>pcRings[name].Set(fraction,text);
            lastSnapshot=snapshot;
            pcCard.Visibility=preferences.PcRings.Length==0?Visibility.Collapsed:Visibility.Visible;
            bool missing=snapshot!=null&&snapshot.CpuTemp<0&&PcRingChosen("CPU temp");
            cpuHelp.Visibility=missing?Visibility.Visible:Visibility.Collapsed;
            if(!missing)cpuHelpOpen=false;
            pcNote.Visibility=cpuHelpOpen?Visibility.Visible:Visibility.Collapsed;
            if(snapshot==null)
            {
                foreach(string name in SystemStats.RingNames){put(name,-1,"\u2014");pcTiles[name].Visibility=PcRingChosen(name)&&(name=="CPU"||name=="RAM")?Visibility.Visible:Visibility.Collapsed;}
                pcNote.Text="";
                return;
            }
            put("CPU",snapshot.Cpu<0?-1:snapshot.Cpu/100,snapshot.Cpu<0?"\u2014":Math.Round(snapshot.Cpu)+"%");
            put("CPU temp",snapshot.CpuTemp<0?-1:snapshot.CpuTemp/100,snapshot.CpuTemp<0?"\u2014":Degrees(snapshot.CpuTemp));
            // Only show a ring for a measured temperature.
            pcTiles["CPU temp"].Visibility=snapshot.CpuTemp>=0&&PcRingChosen("CPU temp")?Visibility.Visible:Visibility.Collapsed;
            put("RAM",snapshot.RamFraction,snapshot.RamFraction<0?"\u2014":Math.Round(snapshot.RamFraction*100)+"%");
            bool graphics=snapshot.Gpu>=0||snapshot.GpuTemp>=0;
            foreach(string name in new[]{"GPU","GPU temp","Video memory"})pcTiles[name].Visibility=graphics&&PcRingChosen(name)?Visibility.Visible:Visibility.Collapsed;
            foreach(string name in new[]{"CPU","RAM"})pcTiles[name].Visibility=PcRingChosen(name)?Visibility.Visible:Visibility.Collapsed;
            put("GPU",snapshot.Gpu<0?-1:snapshot.Gpu/100,snapshot.Gpu<0?"\u2014":Math.Round(snapshot.Gpu)+"%");
            put("GPU temp",snapshot.GpuTemp<0?-1:snapshot.GpuTemp/100,snapshot.GpuTemp<0?"\u2014":Degrees(snapshot.GpuTemp));
            put("Video memory",snapshot.VramFraction,snapshot.VramFraction<0?"\u2014":Math.Round(snapshot.VramFraction*100)+"%");
            pcNote.Text=cpuHelpOpen?"No CPU sensor is reporting a temperature. In HWiNFO64, open Sensors and enable Shared Memory Support in Settings. Leave Sensors running.":"";
        }
        // Looks at the PC every couple of seconds while Home is showing, off the UI thread.
        internal async Task RefreshSystemStats()
        {
            if(TestMode||closing||samplingPc||page!="Home"||settingsOpen||!IsVisible||WindowState==WindowState.Minimized)return;
            // Performance mode looks at the PC a third as often.
            if(preferences.PerformanceMode&&(++pcSkip%3)!=0)return;
            samplingPc=true;
            try
            {
                if(systemStats==null)systemStats=new SystemStats();
                var reader=systemStats;
                var snapshot=await Task.Run(()=>reader.Sample());
                if(!closing)ShowSystemStats(snapshot);
            }
            catch(Exception){}
            finally{samplingPc=false;}
        }
        FrameworkElement HomeMixerCard()
        {
            var card=Section("Audio mixer","");
            var channels=new System.Windows.Controls.Primitives.UniformGrid {Columns=3,Margin=new Thickness(-10,2,-10,0)};
            channels.SizeChanged+=(s,e)=>channels.Columns=e.NewSize.Width<660?1:3;
            var system=new HomeChannel(this,"System",true);
            var discord=new HomeChannel(this,"Discord",false);
            var music=new HomeChannel(this,"Music",false);
            channels.Children.Add(system);channels.Children.Add(discord);channels.Children.Add(music);
            card.Children.Add(channels);
            // Use the dashboard's existing clock. Media changes also wake the music channel
            // immediately without enumerating every Windows audio session on every UI update.
            Action refresh=()=>
            {
                if(TestMode||closing||page!="Home"||settingsOpen||!card.IsVisible||WindowState==WindowState.Minimized)return;
                var track=PanelTrack;
                string source=track==null?null:track.Source;
                if(AppVolume.Key(source)=="discord")source=null;
                system.Read(null);discord.Read("Discord.exe");music.Read(source);
            };
            card.IsVisibleChanged+=(s,e)=>refresh();
            dashboardUpdaters.Add(refresh);homeUpdaters.Add(refresh);
            return card;
        }
        sealed class HomeChannel:StackPanel
        {
            readonly Shell shell;
            readonly bool master;
            readonly string title;
            readonly Slider slider=new Slider {Minimum=0,Maximum=100,Height=32,TickFrequency=1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,IsEnabled=false};
            readonly TextBlock number=new TextBlock {FontWeight=FontWeights.SemiBold,FontSize=13,VerticalAlignment=VerticalAlignment.Center};
            readonly Button speaker;
            string source,icon;
            bool muted,syncing,reading;
            int revision;
            DateTime nextRead;
            public HomeChannel(Shell owner,string name,bool system)
            {
                slider.Style=(Style)owner.Resources["SlimSlider"];shell=owner;title=name;master=system;Margin=new Thickness(10,4,10,0);
                var row=new DockPanel();
                speaker=owner.Action("",ToggleMute);
                speaker.Width=speaker.Height=32;speaker.MinHeight=0;speaker.Padding=new Thickness(0);
                speaker.HorizontalContentAlignment=HorizontalAlignment.Center;speaker.Margin=new Thickness(0,0,9,0);
                DockPanel.SetDock(speaker,Dock.Left);row.Children.Add(speaker);
                DockPanel.SetDock(number,Dock.Right);row.Children.Add(number);
                row.Children.Add(new TextBlock {Text=name,FontSize=14,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
                Children.Add(row);Children.Add(slider);
                System.Windows.Automation.AutomationProperties.SetName(slider,"Home "+name+" volume");
                slider.ValueChanged+=(s,e)=>
                {
                    if(syncing||shell.TestMode||!slider.IsEnabled)return;
                    revision++;
                    float level=(float)(slider.Value/100);
                    if(!(master?SystemVolume.TrySet(level):AppVolume.TrySet(source,level)))slider.IsEnabled=false;
                    Show();
                };
                Show();
            }
            void ToggleMute()
            {
                if(shell.TestMode||!slider.IsEnabled)return;
                revision++;
                if(master?SystemVolume.TryMute(!muted):AppVolume.TryMute(source,!muted))muted=!muted;
                else slider.IsEnabled=false;
                Show();
            }
            void Show()
            {
                bool enabled=slider.IsEnabled;
                speaker.IsEnabled=enabled;slider.Opacity=enabled?1:.32;
                string glyph=enabled&&(muted||slider.Value==0)?"Mute":slider.Value<50&&enabled?"VolumeLow":"Volume";
                if(icon!=glyph){speaker.Content=Design.Icon(glyph,19);icon=glyph;}
                string action=(muted?"Unmute ":"Mute ")+title;
                System.Windows.Automation.AutomationProperties.SetName(speaker,action);speaker.ToolTip=action;
                number.Foreground=enabled?Brushes.White:Muted;
                SetText(number,enabled?(muted?"Muted  ·  ":"")+slider.Value+"%":master?"Unavailable":"Inactive");
                ToolTip=enabled?null:master?"No audio output is available.":title=="Music"?"Play a song in a supported music app.":"Discord needs an active audio session.";
            }
            public void Read(string app)
            {
                if(shell.TestMode||shell.closing)return;
                if(source!=app)
                {
                    source=app;revision++;nextRead=DateTime.MinValue;
                    slider.IsEnabled=false;muted=false;Show();
                }
                if((!master&&string.IsNullOrEmpty(app))||reading||slider.IsMouseCaptureWithin||DateTime.UtcNow<nextRead)return;
                int stamp=revision;
                reading=true;nextRead=DateTime.UtcNow.AddMilliseconds(800);
                // The first read may start before Application.Run installs the WPF
                // synchronization context. Always post results to the owning dispatcher.
                var ui=Dispatcher;
                Task.Run(()=>
                {
                    float level;bool silent;
                    bool found=master?SystemVolume.TryGet(out level,out silent):AppVolume.TryGet(app,out level,out silent);
                    return Tuple.Create(found,level,silent);
                }).ContinueWith(task=>
                {
                    if(ui.HasShutdownStarted)return;
                    ui.BeginInvoke(new Action(()=>
                    {
                        reading=false;
                        if(shell.closing||stamp!=revision||slider.IsMouseCaptureWithin)return;
                        var result=task.Status==TaskStatus.RanToCompletion?task.Result:null;
                        bool found=result!=null&&result.Item1;
                        syncing=true;
                        try
                        {
                            slider.Value=found?Math.Round(result.Item2*100):0;
                            slider.IsEnabled=found;muted=found&&result.Item3;Show();
                        }
                        finally{syncing=false;}
                    }));
                });
            }
        }
        FrameworkElement HomeDisplayCard()
        {
            var card=Section("Your display","");
            var size=new TextBlock {FontSize=40,FontWeight=FontWeights.Bold,FontFamily=Design.DisplayFont,Margin=new Thickness(0,6,0,2)};
            var facts=new TextBlock {FontSize=14,Foreground=Muted,Margin=new Thickness(0,0,0,16)};
            card.Children.Add(size);
            card.Children.Add(facts);
            var buttons=new WrapPanel();
            var switchButton=Action("Switch resolution",()=>{TogglePair();UpdateHome();});
            switchButton.Style=(Style)Resources["PrimaryAction"];
            switchButton.ToolTip="Swap between your two quick-switch sizes";
            buttons.Children.Add(switchButton);
            buttons.Children.Add(Action("Open display",()=>ShowPage("Resolution")));
            card.Children.Add(buttons);
            homeUpdaters.Add(()=>
            {
                var mode=selected==null?null:DisplayService.GetCurrentMode(selected.DeviceName);
                if(mode==null){SetText(size,"Display unavailable");SetText(facts,"");return;}
                SetText(size,SizeLabel(mode));
                SetText(facts,mode.Frequency+" Hz  ·  "+mode.BitsPerPixel+"-bit color  ·  "+AspectName(mode.Width,mode.Height)+(displays.Count>1?"  ·  "+displays.Count+" displays":""));
            });
            return card;
        }
        static BitmapSource DecodeCover(byte[] bytes)
        {
            try
            {
                using(var stream=new System.IO.MemoryStream(bytes))
                {
                    var image=new BitmapImage();
                    image.BeginInit();
                    image.CacheOption=BitmapCacheOption.OnLoad;
                    image.DecodePixelWidth=184;
                    image.StreamSource=stream;
                    image.EndInit();
                    image.Freeze();
                    return image;
                }
            }
            catch(Exception){return null;}
        }        FrameworkElement HomeShortcuts()
        {
            var card=Section("Shortcuts","");
            var rows=new StackPanel();
            card.Children.Add(rows);
            foreach(var entry in new[]{new KeyValuePair<string,Func<int>>("Switch resolution",()=>preferences.SwitchKey),new KeyValuePair<string,Func<int>>("Crosshair",()=>preferences.CrosshairKey),new KeyValuePair<string,Func<int>>("Play or pause",()=>preferences.PlayKey)})
            {
                var read=entry.Value;
                var row=new DockPanel {Margin=new Thickness(0,3,0,3)};
                var key=new TextBlock {FontSize=13,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center};
                DockPanel.SetDock(key,Dock.Right);
                row.Children.Add(key);
                row.Children.Add(new TextBlock {Text=entry.Key,FontSize=14,VerticalAlignment=VerticalAlignment.Center});
                rows.Children.Add(row);
                homeUpdaters.Add(()=>SetText(key,BindText(read())));
            }
            var change=Action("Change shortcuts  →",()=>{SetSettingsOpen(true);SelectSettingsCategory("Shortcuts");});
            change.Style=(Style)Resources["TextAction"];
            change.Padding=new Thickness(0,10,0,0);
            card.Children.Add(change);
            return card;
        }
    }

    // The standard Home layout, and how a layout is written down in the settings file: "display:h;!pc:f;..." (h half width, f full width, ! hidden).
    internal static class HomeLayoutText
    {
        internal sealed class Entry {public string Key;public bool Full,Hidden;}
        internal static readonly string[] Keys={"now","mixer","display","pc","shortcuts","playtime"};
        internal static string Title(string key)
        {
            switch(key)
            {
                case "display":return "Your display";
                case "now":return "Right now";
                case "mixer":return "Audio mixer";
                case "pc":return "Your PC";
                case "playtime":return "Playtime";
                default:return "Shortcuts";
            }
        }
        static bool DefaultFull(string key){return key=="now"||key=="mixer";}
        // Anything unknown or repeated is dropped and anything missing is added back, so a damaged value can never lose a card.
        internal static List<Entry> Parse(string text)
        {
            var result=new List<Entry>();
            foreach(string raw in (text??"").Split(';'))
            {
                string token=raw.Trim();
                if(token.Length==0)continue;
                bool hidden=token.StartsWith("!");
                if(hidden)token=token.Substring(1);
                string[] parts=token.Split(':');
                string key=parts[0].Trim().ToLowerInvariant();
                // "Now playing" became "Right now" (the game and the song): it keeps its place, and is shown again, wider.
                if(key=="playing"){key="now";hidden=false;parts=new[]{key,"f"};}
                if(Array.IndexOf(Keys,key)<0||result.Any(e=>e.Key==key))continue;
                bool full=parts.Length>1?parts[1].Trim().ToLowerInvariant()=="f":DefaultFull(key);
                result.Add(new Entry {Key=key,Full=full,Hidden=hidden});
            }
            foreach(string key in Keys)if(!result.Any(e=>e.Key==key))
            {
                // Insert the mixer after Right now without rearranging any saved cards.
                var entry=new Entry {Key=key,Full=DefaultFull(key)};
                if(key=="now")result.Insert(0,entry);
                else if(key=="mixer")result.Insert(result.FindIndex(e=>e.Key=="now")+1,entry);
                else result.Add(entry);
            }
            return result;
        }
        internal static string Serialize(IEnumerable<Entry> entries){return string.Join(";",entries.Select(e=>(e.Hidden?"!":"")+e.Key+":"+(e.Full?"f":"h")));}
        internal static string Clean(string text){return Serialize(Parse(text));}
    }

    // One card on Home, with the small controls that appear over it while Home is being customized.
    internal sealed class HomeSlot:Grid
    {
        public readonly string Key;
        public readonly FrameworkElement Card;
        public bool Full,Hidden;
        public Button DragHandle,Earlier,Later,Size,Visible;
        StackPanel tools;
        readonly Border dropLine=new Border {Height=2,CornerRadius=new CornerRadius(1),Margin=new Thickness(14,2,14,2),
            Background=Brushes.White,IsHitTestVisible=false,Visibility=Visibility.Collapsed};
        public HomeSlot(string key,FrameworkElement card)
        {
            Key=key;Card=card;ClipToBounds=true;AllowDrop=true;Background=Brushes.Transparent;Children.Add(card);
            // A card that steps aside or comes back by itself (Now playing) makes the cards around it flow again.
            System.ComponentModel.DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty,typeof(UIElement)).AddValueChanged(card,(s,e)=>
            {
                var flow=VisualTreeHelper.GetParent(this) as HomeFlow;
                if(flow!=null)flow.InvalidateMeasure();
            });
        }
        public void BuildTools()
        {
            tools=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,14,14,0),Visibility=Visibility.Collapsed};
            tools.Children.Add(DragHandle);
            tools.Children.Add(Earlier);tools.Children.Add(Later);tools.Children.Add(Size);tools.Children.Add(Visible);
            Children.Add(tools);
            Children.Add(dropLine);
        }
        public void MarkDrop(bool? after)
        {
            dropLine.Visibility=after.HasValue?Visibility.Visible:Visibility.Collapsed;
            if(after.HasValue)dropLine.VerticalAlignment=after.Value?VerticalAlignment.Bottom:VerticalAlignment.Top;
        }
        public void ShowTools(bool on){if(tools!=null)tools.Visibility=on?Visibility.Visible:Visibility.Collapsed;}
        public void Refresh(bool canEarlier,bool canLater,bool editing)
        {
            Earlier.IsEnabled=canEarlier;Later.IsEnabled=canLater;
            Size.Content=Full?"Half width":"Full width";
            Visible.Content=Hidden?"Show":"Hide";
            // While customizing, a hidden card stays on the page, dimmed, so it can be brought back.
            Card.Opacity=Hidden?.4:1;
            Visibility=Hidden&&!editing?Visibility.Collapsed:Visibility.Visible;
            ShowTools(editing);
        }
        // A card that is hidden, or has nothing to show (Now playing with nothing playing), takes no room.
        public bool Absent(bool editing){return (Hidden&&!editing)||Card.Visibility==Visibility.Collapsed;}
    }

    // Lays Home's cards out: half-width ones two to a row, full-width ones on a row of their own, everything in one column when the window is narrow.
    internal sealed class HomeFlow:Panel
    {
        public static readonly DependencyProperty FullProperty=DependencyProperty.RegisterAttached("Full",typeof(bool),typeof(HomeFlow),new FrameworkPropertyMetadata(false,FrameworkPropertyMetadataOptions.AffectsParentMeasure));
        public static bool GetFull(DependencyObject element){return (bool)element.GetValue(FullProperty);}
        public static void SetFull(DependencyObject element,bool value){element.SetValue(FullProperty,value);}
        bool editing;
        public bool Editing{get{return editing;}set{editing=value;InvalidateMeasure();}}
        const double Gap=16,Narrow=760;
        readonly List<List<HomeSlot>> rows=new List<List<HomeSlot>>();
        readonly List<double> heights=new List<double>();
        protected override Size MeasureOverride(Size available)
        {
            double width=double.IsInfinity(available.Width)?820:available.Width;
            bool narrow=width<Narrow;
            rows.Clear();heights.Clear();
            List<HomeSlot> open=null;
            foreach(UIElement element in InternalChildren)
            {
                var slot=element as HomeSlot;
                if(slot==null)continue;
                if(slot.Absent(editing)){slot.Measure(new Size(0,0));continue;}
                if(narrow||GetFull(slot)){rows.Add(new List<HomeSlot> {slot});open=null;}
                else if(open!=null){open.Add(slot);open=null;}
                else{open=new List<HomeSlot> {slot};rows.Add(open);}
            }
            double half=Math.Max(0,(width-Gap)/2),total=0;
            foreach(var row in rows)
            {
                double rowHeight=0;
                foreach(var slot in row)
                {
                    slot.Measure(new Size(narrow||GetFull(slot)?width:half,double.PositiveInfinity));
                    rowHeight=Math.Max(rowHeight,slot.DesiredSize.Height);
                }
                heights.Add(rowHeight);total+=rowHeight;
            }
            return new Size(width,total);
        }
        protected override Size ArrangeOverride(Size finalSize)
        {
            bool narrow=finalSize.Width<Narrow;
            double y=0;
            for(int i=0;i<rows.Count;i++)
            {
                double x=0;
                foreach(var slot in rows[i])
                {
                    double width=narrow||GetFull(slot)?finalSize.Width:Math.Max(0,(finalSize.Width-Gap)/2);
                    slot.Arrange(new Rect(x,y,width,heights[i]));
                    x+=width+Gap;
                }
                y+=heights[i];
            }
            foreach(UIElement element in InternalChildren)
            {
                var slot=element as HomeSlot;
                if(slot!=null&&slot.Absent(editing))slot.Arrange(new Rect(0,0,0,0));
            }
            return finalSize;
        }
    }
}
