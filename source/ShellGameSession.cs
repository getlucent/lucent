using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Threading;
using ResolutionSwitcher;

// The game session: when a game starts, Lucent gets the PC ready (the fastest power plan, the chosen apps closed, memory freed); when the game closes,
// it puts things back (the power plan from before, the closed apps reopened). The card is on the Boost page.
// A game is noticed the way Home and Playtime notice it (a game profile, Discord's list of games, the installed games), looked for every three seconds.
namespace Lucent
{
    internal sealed partial class Shell
    {
        GameSessionState gameSession;
        DispatcherTimer sessionWatch;
        bool sessionBusy,sessionTicking;
        int sessionMisses;
        string sessionNote;
        // The game whose session was ended by hand: no new session for it until it closes.
        string sessionHeld;
        Action sessionCardRefresh;

        void InitGameSession()
        {
            if(TestMode)return;
            var left=GameSessionState.Load(StateStore.Folder);
            if(left!=null&&left.Active){gameSession=left;sessionNote="Picked up after Lucent restarted: "+left.Game;}
            UpdateSessionWatch();
        }
        void UpdateSessionWatch()
        {
            bool want=!TestMode&&!closing&&(preferences.SessionOn||gameSession!=null||(preferences.Profiles.Any(p=>p.BoostMode=="Custom"&&!string.IsNullOrEmpty(p.Executable))));
            if(want&&sessionWatch==null){sessionWatch=new DispatcherTimer {Interval=TimeSpan.FromSeconds(3)};sessionWatch.Tick+=async(s,e)=>await SessionTick();}
            if(sessionWatch!=null){if(want)sessionWatch.Start();else sessionWatch.Stop();}
        }
        async Task SessionTick()
        {
            if(sessionTicking||sessionBusy||closing)return;
            sessionTicking=true;
            try
            {
                var profiles=preferences.Profiles.ToArray();
                var game=await Task.Run(()=>{try{return RunningGameNow(profiles,true);}catch(Exception){return null;}});
                if(closing||sessionBusy)return;
                if(game!=null)
                {
                    sessionMisses=0;
                    if(sessionHeld!=null&&string.Equals(sessionHeld,game.Executable??game.Name,StringComparison.OrdinalIgnoreCase))return;
                    sessionHeld=null;
                    if(gameSession!=null&&!string.Equals(gameSession.Executable,game.Executable,StringComparison.OrdinalIgnoreCase))
                        await EndGameSession(null);
                    if(!closing&&gameSession==null&&GameProfile.WantsSession(SessionProfile(game.Executable),preferences.SessionOn))await StartGameSession(game.Name,game.Executable);
                    return;
                }
                sessionHeld=null;
                // gone for three looks in a row (about nine seconds; a game that restarts itself is not ended)
                if(gameSession!=null&&++sessionMisses>=3)await EndGameSession(null);
            }
            finally{sessionTicking=false;}
        }
        GameProfile SessionProfile(string path)
        {
            return string.IsNullOrEmpty(path)?null:preferences.Profiles.FirstOrDefault(p=>string.Equals(p.Executable,path,StringComparison.OrdinalIgnoreCase));
        }
        internal async Task StartGameSession(string name,string executable)
        {
            if(gameSession!=null||sessionBusy||TestMode)return;
            sessionBusy=true;
            var state=new GameSessionState {Active=true,Started=DateTime.Now,Game=name,Executable=executable};
            Guid plan=preferences.SessionPlan;
            bool power=preferences.SessionPower,clean=preferences.SessionCleanRam;
            var chosen=preferences.SessionCloseApps.ToList();var excluded=preferences.BoostExclusions.ToArray();
            var profile=SessionProfile(executable);
            if(profile!=null&&profile.BoostMode=="Custom")
            {
                plan=Guid.Empty;power=profile.FastPower;clean=profile.FreeMemory;chosen.Clear();
            }
            var done=new List<string>();
            try{await Task.Run(()=>PrepareSession(state,power,clean,chosen,excluded,done,plan));}
            catch(Exception error){done.Add(error.Message);}
            gameSession=state;sessionBusy=false;sessionMisses=0;
            sessionNote="In a game session: "+name+(done.Count>0?" · "+string.Join(" · ",done.ToArray()):"");
            UpdateSessionWatch();RefreshSessionCard();
            if(preferences.ProfileToast)GameToast.Show("Game session: "+name,done.Count>0?string.Join("  ·  ",done.ToArray()):"Ready to play",executable);
        }
        // Off the UI thread, each change saved in the session first.
        void PrepareSession(GameSessionState state,bool power,bool clean,List<string> chosen,string[] excluded,List<string> done,Guid plan)
        {
            state.Save(StateStore.Folder);
            if(power)
            {
                var plans=PowerPlans.List();Guid active=PowerPlans.Active();
                var target=PowerPlans.Resolve(plans,plan);
                if(target==null)done.Add(plan==Guid.Empty?"no fast power plan on this PC":"selected power plan unavailable");
                else if(active==Guid.Empty)done.Add("could not read current power plan");
                else if(active==target.Id)done.Add(target.Name);
                else
                {
                    state.PowerBefore=active.ToString();state.PowerSet=target.Id.ToString();state.PowerChanged=true;state.Save(StateStore.Folder);
                    if(PowerPlans.SetActive(target.Id))done.Add(target.Name);
                    else{state.PowerChanged=false;state.Save(StateStore.Folder);done.Add("the power plan could not be changed");}
                }
            }
            var close=GameLaunchers.ToClose(chosen,state.Executable);
            if(close.Count>0)
            {
                state.Closed=close;state.ClosedApps=true;state.Save(StateStore.Folder);
                var result=boost.StopSelected(close,excluded);
                done.Add(result.AffectedApps>0?"closed "+result.AffectedApps+(result.AffectedApps==1?" app":" apps"):"the chosen apps were not running");
            }
            if(clean)
            {
                try{RamCleanup.RunAutomatically(excluded);done.Add("memory freed");}catch(Exception){}
            }
        }
        internal async Task EndGameSession(string message)
        {
            var state=gameSession;if(state==null||sessionBusy)return;
            sessionBusy=true;bool reopen=preferences.SessionReopen;string back=null;
            try{back=await Task.Run(()=>UndoSession(state,reopen));}catch(Exception error){back=error.Message;}
            GameSessionState.Clear(StateStore.Folder);
            gameSession=null;sessionBusy=false;sessionMisses=0;
            sessionNote=message??("Session ended: "+state.Game+(back!=null?" · "+back:""));
            UpdateSessionWatch();RefreshSessionCard();
        }
        string UndoSession(GameSessionState state,bool reopen)
        {
            var parts=new List<string>();
            if(state.PowerChanged&&!string.IsNullOrEmpty(state.PowerBefore))
            {
                // only when the plan is still the one the session set (one picked by hand while playing is kept)
                if(PowerPlans.Active().ToString()==state.PowerSet){if(PowerPlans.SetActive(new Guid(state.PowerBefore)))parts.Add(PowerPlans.NameOf(new Guid(state.PowerBefore))+" again");}
            }
            if(state.ClosedApps&&reopen&&boost.HasRestorableApps)
            {
                var result=boost.RestoreStopped();
                if(result!=null&&result.AffectedApps>0)parts.Add("reopened "+result.AffectedApps+(result.AffectedApps==1?" app":" apps"));
            }
            return parts.Count==0?null:string.Join(" · ",parts.ToArray());
        }
        // Lucent is closing: the power plan goes back now (the apps are not reopened as the app quits).
        void CloseGameSession()
        {
            if(sessionWatch!=null)sessionWatch.Stop();
            var state=gameSession;if(state==null||TestMode)return;
            try{UndoSession(state,false);GameSessionState.Clear(StateStore.Folder);}catch(Exception){}
            gameSession=null;
        }

        // ---- the card on the Boost page
        void RefreshSessionCard(){var refresh=sessionCardRefresh;if(refresh!=null)Dispatcher.BeginInvoke(refresh);}
        // The apps that can be closed for a game: the common ones in Boost's list, shown when they are running now or already chosen.
        static readonly string[] SessionCommonApps={"discord","spotify","medal","steam","epic","brave","chrome","edge","firefox","opera","onedrive","overwolf","xbox","teams","wallpaper","obs","telegram","whatsapp","dropbox","googledrive","adobe","blitz","nvidia-overlay","steelseries-ui","icue"};
        FrameworkElement GameSessionCard()
        {
            var card=new StackPanel();
            var automaticPanel=new StackPanel();
            var on=ProfileSwitch(automaticPanel,"Start a session automatically",preferences.SessionOn,value=>{
                preferences.SessionOn=value;UpdateSessionWatch();RefreshSessionCard();
            });
            on.ContentTemplate=VisionTitle("Automatic game sessions",19);
            on.Height=32;
            var sessionPanel=SettingsSurface(automaticPanel);
            sessionPanel.Margin=new Thickness(0,0,0,14);card.Children.Add(sessionPanel);
            var performance=new StackPanel();
            var background=new StackPanel();
            card.Children.Add(ResponsiveColumns(SettingsSurface(performance),SettingsSurface(background)));
            var heading=Text("Performance",19,true);heading.Margin=new Thickness(0,0,0,10);
            performance.Children.Add(heading);
            var planPicker=ProfilePicker("Game session power plan");
            planPicker.Margin=new Thickness(0,5,0,4);
            var planTitle=Text("Power plan",14,true);planTitle.Margin=new Thickness(0,6,0,0);
            performance.Children.Add(planTitle);performance.Children.Add(planPicker);
            List<PowerPlans.Plan> plans=null;
            Action<List<PowerPlans.Plan>> fillPlans=available=>
            {
                plans=null;
                var names=new List<string>{"Keep current","Fastest available"};
                names.AddRange(available.Select(p=>p.Name));
                int index=!preferences.SessionPower?0:preferences.SessionPlan==Guid.Empty?1:
                    available.FindIndex(p=>p.Id==preferences.SessionPlan)+2;
                if(preferences.SessionPower&&preferences.SessionPlan!=Guid.Empty&&index==1)
                {
                    index=names.Count;names.Add("Saved plan unavailable");
                }
                planPicker.ItemsSource=names;planPicker.SelectedIndex=index;plans=available;
            };
            planPicker.SelectionChanged+=(s,e)=>
            {
                int index=planPicker.SelectedIndex;
                if(plans==null||index<0||index>=plans.Count+2)return;
                preferences.SessionPower=index!=0;
                preferences.SessionPlan=index<2?Guid.Empty:plans[index-2].Id;
                SaveSoon();RefreshSessionCard();
            };
            fillPlans(PowerPlans.List());
            planPicker.DropDownOpened+=(s,e)=>fillPlans(PowerPlans.List());
            ProfileSwitch(performance,"Free memory at launch",preferences.SessionCleanRam,value=>preferences.SessionCleanRam=value);
            var powerNote=Text("",12);powerNote.Foreground=Muted;powerNote.Margin=new Thickness(0,6,0,4);
            performance.Children.Add(powerNote);

            var closeTitle=Text("Close apps at launch",19,true);closeTitle.Margin=new Thickness(0,0,0,10);background.Children.Add(closeTitle);
            ProfileSwitch(background,"Reopen apps when the game closes",preferences.SessionReopen,value=>preferences.SessionReopen=value);
            var closeNote=Text("Select apps to close. Required launchers stay open.",12);
            closeNote.Foreground=Muted;closeNote.Margin=new Thickness(0,2,0,8);
            background.Children.Add(closeNote);
            var apps=new WrapPanel();
            background.Children.Add(apps);

            // A custom profile can be active even with automatic sessions off.
            var footer=new DockPanel {Margin=new Thickness(0,4,0,0)};
            var end=Action("End session now",async()=>{var state=gameSession;if(state!=null)sessionHeld=state.Executable??state.Game;await EndGameSession(null);});
            end.Margin=new Thickness(14,0,0,0);
            System.Windows.Automation.AutomationProperties.SetName(end,"End game session");
            DockPanel.SetDock(end,Dock.Right);footer.Children.Add(end);
            var status=Text("",12);status.Foreground=Muted;status.Margin=new Thickness(0);status.VerticalAlignment=VerticalAlignment.Center;
            footer.Children.Add(status);automaticPanel.Children.Add(footer);

            var running=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action refresh=null;
            refresh=()=>
            {
                on.IsChecked=preferences.SessionOn;
                var automatic=PowerPlans.Fastest(plans);
                var chosenPlan=plans.FirstOrDefault(p=>p.Id==preferences.SessionPlan);
                powerNote.Text=!preferences.SessionPower?"Windows keeps its current plan.":
                    preferences.SessionPlan==Guid.Empty?(automatic==null?"No performance plan installed.":"Next session · "+automatic.Name):
                    chosenPlan==null?"Saved plan unavailable":"Next session · "+chosenPlan.Name;
                powerNote.Visibility=powerNote.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
                apps.Children.Clear();
                var shown=SessionCommonApps.Where(id=>running.Contains(id)||preferences.SessionCloseApps.Contains(id,StringComparer.OrdinalIgnoreCase))
                    .Select(id=>BackgroundAppBoost.Catalog.FirstOrDefault(d=>d.Id.Equals(id,StringComparison.OrdinalIgnoreCase))).Where(d=>d!=null).ToList();
                foreach(var definition in shown)
                {
                    var app=definition;bool chosen=preferences.SessionCloseApps.Contains(app.Id,StringComparer.OrdinalIgnoreCase);
                    var chip=Action((chosen?"✓  ":"")+app.DisplayName,()=>
                    {
                        if(preferences.SessionCloseApps.Contains(app.Id,StringComparer.OrdinalIgnoreCase))preferences.SessionCloseApps.RemoveAll(x=>x.Equals(app.Id,StringComparison.OrdinalIgnoreCase));
                        else preferences.SessionCloseApps.Add(app.Id);
                        SaveSoon();RefreshSessionCard();
                    });
                    chip.FontSize=12;chip.Padding=new Thickness(11,6,11,6);chip.MinHeight=30;chip.Margin=new Thickness(0,0,6,6);
                    chip.Background=chosen?System.Windows.Media.Brushes.White:optionSurface;
                    chip.Foreground=chosen?System.Windows.Media.Brushes.Black:System.Windows.Media.Brushes.White;
                    System.Windows.Automation.AutomationProperties.SetHelpText(chip,app.Reason);
                    System.Windows.Automation.AutomationProperties.SetName(chip,"Close "+app.DisplayName+" for games");
                    apps.Children.Add(chip);
                }
                if(shown.Count==0){var none=Text("No eligible apps running",13);none.Foreground=Muted;none.Margin=new Thickness(0,16,0,10);apps.Children.Add(none);}
                end.Visibility=gameSession!=null?Visibility.Visible:Visibility.Collapsed;end.IsEnabled=!sessionBusy;
                string text=sessionNote;
                if(gameSession!=null&&text==null)text="In a game session: "+gameSession.Game;
                if(text==null)text=preferences.SessionOn?(string.IsNullOrEmpty(playingNow)?"Waiting for a game.":"Ready for the next game."):"Turn on to use these settings when a game starts.";
                status.Text=text;
            };
            sessionCardRefresh=refresh;
            refresh();
            // which of the apps are running (read off the UI thread)
            if(!TestMode)
                Task.Run(()=>
                {
                    var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach(var p in Process.GetProcesses()){try{names.Add(p.ProcessName);}catch(Exception){}finally{p.Dispose();}}
                    var found=BackgroundAppBoost.Catalog.Where(d=>d.ProcessNames.Any(names.Contains)).Select(d=>d.Id).ToList();

                    return found;
                }).ContinueWith(t=>
                {
                    if(t.Status!=TaskStatus.RanToCompletion)return;
                    Dispatcher.BeginInvoke(new Action(()=>{running.Clear();running.UnionWith(t.Result);refresh();}));
                });
            return card;
        }
    }
}
