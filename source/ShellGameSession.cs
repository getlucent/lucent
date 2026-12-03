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
            bool want=!TestMode&&(preferences.SessionOn||gameSession!=null);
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
                    if(gameSession==null&&preferences.SessionOn)await StartGameSession(game.Name,game.Executable);
                    return;
                }
                sessionHeld=null;
                // gone for three looks in a row (about nine seconds; a game that restarts itself is not ended)
                if(gameSession!=null&&++sessionMisses>=3)await EndGameSession(null);
            }
            finally{sessionTicking=false;}
        }
        internal async Task StartGameSession(string name,string executable)
        {
            if(gameSession!=null||sessionBusy||TestMode)return;
            sessionBusy=true;
            var state=new GameSessionState {Active=true,Started=DateTime.Now,Game=name,Executable=executable};
            bool power=preferences.SessionPower,clean=preferences.SessionCleanRam;
            var chosen=preferences.SessionCloseApps.ToList();var excluded=preferences.BoostExclusions.ToArray();
            var done=new List<string>();
            try{await Task.Run(()=>PrepareSession(state,power,clean,chosen,excluded,done));}
            catch(Exception error){done.Add(error.Message);}
            gameSession=state;sessionBusy=false;sessionMisses=0;
            sessionNote="In a game session: "+name+(done.Count>0?" · "+string.Join(" · ",done.ToArray()):"");
            UpdateSessionWatch();RefreshSessionCard();
            if(preferences.ProfileToast)GameToast.Show("Game session: "+name,done.Count>0?string.Join("  ·  ",done.ToArray()):"Ready to play",executable);
        }
        // Off the UI thread, each change saved in the session first.
        void PrepareSession(GameSessionState state,bool power,bool clean,List<string> chosen,string[] excluded,List<string> done)
        {
            state.Save(StateStore.Folder);
            if(power)
            {
                var plans=PowerPlans.List();Guid active=PowerPlans.Active();
                var current=plans.FirstOrDefault(p=>p.Id==active)??new PowerPlans.Plan {Id=active,Name=PowerPlans.NameOf(active)};
                if(PowerPlans.IsFast(current))done.Add(current.Name);
                else
                {
                    var fastest=PowerPlans.Fastest(plans);
                    if(fastest==null)done.Add("no fast power plan on this PC");
                    else
                    {
                        state.PowerBefore=active.ToString();state.PowerSet=fastest.Id.ToString();state.PowerChanged=true;state.Save(StateStore.Folder);
                        if(PowerPlans.SetActive(fastest.Id))done.Add(fastest.Name);
                        else{state.PowerChanged=false;state.Save(StateStore.Folder);done.Add("the power plan could not be changed");}
                    }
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
            var card=Section("Game session","When a game starts, Lucent gets your PC ready, and puts things back when the game closes.");
            var on=Toggle("Get my PC ready when a game starts",preferences.SessionOn,value=>{preferences.SessionOn=value;SaveSoon();UpdateSessionWatch();RefreshSessionCard();});
            card.Children.Add(on);
            var options=new StackPanel {Margin=new Thickness(18,0,0,0)};card.Children.Add(options);
            var power=Toggle("Use the fastest power plan while I play",preferences.SessionPower,value=>{preferences.SessionPower=value;SaveSoon();RefreshSessionCard();});
            var powerNote=Text("",12);powerNote.Foreground=Muted;powerNote.Margin=new Thickness(0,-6,0,6);powerNote.TextWrapping=TextWrapping.Wrap;
            var ram=Toggle("Free memory when the game starts",preferences.SessionCleanRam,value=>{preferences.SessionCleanRam=value;SaveSoon();});
            options.Children.Add(power);options.Children.Add(powerNote);options.Children.Add(ram);
            var closeTitle=Text("Close these apps when a game starts",13,true);closeTitle.Margin=new Thickness(0,10,0,2);options.Children.Add(closeTitle);
            var closeNote=Text("Launchers your game needs (Steam, Epic, Riot and the like) always stay open while it runs.",12);closeNote.Foreground=Muted;closeNote.TextWrapping=TextWrapping.Wrap;options.Children.Add(closeNote);
            var apps=new WrapPanel {Margin=new Thickness(0,6,0,2)};options.Children.Add(apps);
            var reopen=Toggle("Reopen them when the game closes",preferences.SessionReopen,value=>{preferences.SessionReopen=value;SaveSoon();});
            options.Children.Add(reopen);
            var status=Text("",12);status.Foreground=Muted;status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(0,8,0,4);card.Children.Add(status);
            var end=Action("End session now",async()=>{var state=gameSession;if(state!=null)sessionHeld=state.Executable??state.Game;await EndGameSession(null);});
            System.Windows.Automation.AutomationProperties.SetName(end,"End game session");
            card.Children.Add(end);

            var running=new HashSet<string>(StringComparer.OrdinalIgnoreCase);string planNow=null;
            Action refresh=null;
            refresh=()=>
            {
                on.IsChecked=preferences.SessionOn;
                options.IsEnabled=preferences.SessionOn;options.Opacity=preferences.SessionOn?1:.5;
                powerNote.Text=planNow==null?"":"Now: "+planNow+(gameSession!=null&&gameSession.PowerChanged?" (for this game)":"");
                powerNote.Visibility=planNow==null?Visibility.Collapsed:Visibility.Visible;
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
                    chip.Background=chosen?selectionSurface:optionSurface;chip.ToolTip=app.Reason;
                    System.Windows.Automation.AutomationProperties.SetName(chip,"Close "+app.DisplayName+" for games");
                    apps.Children.Add(chip);
                }
                if(shown.Count==0){var none=Text("None of the usual background apps is running right now.",12);none.Foreground=Muted;apps.Children.Add(none);}
                end.Visibility=gameSession!=null?Visibility.Visible:Visibility.Collapsed;end.IsEnabled=!sessionBusy;
                string text=sessionNote;
                if(gameSession!=null&&text==null)text="In a game session: "+gameSession.Game;
                if(text==null)text=preferences.SessionOn?(string.IsNullOrEmpty(playingNow)?"Waiting for a game.":"Ready: the next game you start gets a session."):"Off.";
                status.Text=text;
            };
            sessionCardRefresh=refresh;
            refresh();
            // which of the apps are running, and the power plan now (read off the UI thread)
            if(!TestMode)
                Task.Run(()=>
                {
                    var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach(var p in Process.GetProcesses()){try{names.Add(p.ProcessName);}catch(Exception){}finally{p.Dispose();}}
                    var found=BackgroundAppBoost.Catalog.Where(d=>d.ProcessNames.Any(names.Contains)).Select(d=>d.Id).ToList();
                    string plan=null;try{plan=PowerPlans.NameOf(PowerPlans.Active());}catch(Exception){}
                    return Tuple.Create(found,plan);
                }).ContinueWith(t=>
                {
                    if(t.Status!=TaskStatus.RanToCompletion)return;
                    Dispatcher.BeginInvoke(new Action(()=>{running.Clear();running.UnionWith(t.Result.Item1);planNow=t.Result.Item2;refresh();}));
                });
            return card;
        }
    }
}
