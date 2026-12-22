using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace Lucent
{
    public class Look
    {
        public const double MinimumVibrance = 100;
        public const double MaximumVibrance = 300;
        // Zoom never goes below this, so it is always plain that zoom is on.
        public const double MinimumZoom = 1.1,MaximumZoom = 4;
        private double saturation = MinimumVibrance;

        // Keep the XML element name used by existing desktop and game profiles.
        public double Saturation
        {
            get { return saturation; }
            set { saturation = double.IsNaN(value) ? MinimumVibrance : Math.Max(MinimumVibrance, Math.Min(MaximumVibrance, value)); }
        }

        public double Red=0,Dim=0,DarkStrength=0,BlackLevel=0,Zoom=2,ZoomSharpness=30,RadarSensitivity=60,RadarOpacity=100;
        // How much of the color blindness aid is applied: 100 is the full aid, 0 none (profiles saved before this existed have the full aid).
        public double VisionStrength=100;
        public string Vision="Normal",DarkColor="Green",RadarSize="Medium",RadarPlace="Center";
        // Keep legacy fields for saved profiles and sharing. Shader zoom now adapts automatically.
        public string ZoomSharp="Adaptive";
        // Smart shadows lift the dark parts per pixel on the GPU instead of brightening everything through the display. ZoomFollow magnifies around the pointer.
        // DarkSmart is always true now: Night Vision has only the Smart shadows way (settings from before are moved to it when read).
        public bool DarkEnabled=false,DarkSmart=true,ZoomFollow=false,RadarOn=false;
        public Look Copy(){return (Look)MemberwiseClone();}
    }
    // A few counts about using Lucent, shown in Settings, Stats. They stay in the settings file on this PC and nothing reads them but Lucent.
    public class UsageStats
    {
        public long Launches,MinutesOpen,ResolutionSwitches,ZoomUses,GamesStarted,ProfileSwitches,MemoryCleanups,CrosshairUses;
        // The day the counting started, as yyyy-MM-dd.
        public string Since="";
        // "45 min", "3 h 12 min", "2 d 5 h".
        public static string Duration(long minutes)
        {
            minutes=Math.Max(0,minutes);
            if(minutes<60)return minutes+" min";
            if(minutes<60*24)return (minutes/60)+" h "+(minutes%60)+" min";
            return (minutes/(60*24))+" d "+((minutes/60)%24)+" h";
        }
    }
    // How long a game was played on one day. Kept on this PC only, in the settings file; nothing reads it but Lucent.
    public class PlayDay
    {
        public string Date="",Game="",Executable="";
        public double Minutes;
    }
    public class GameProfile
    {
        // Launch is how the store starts the game (a steam:// or Epic address). Empty for a game added by hand, which is started from its program file.
        public string Name="New profile",Executable="",Launch="";
        public Look Look=new Look();
        // What else a game's profile sets while the game runs, each only when switched on, and put back when it closes:
        // display mode, window stretch, audio levels, game session choices and crosshair.
        public bool UseResolution=false;public int ResolutionWidth,ResolutionHeight;
        public bool RestoreDisplayOnAltTab;
        // Older profiles stored only a fixed value. New library games opt into inheritance.
        public bool InheritVibrance;
        internal Look ResolveLook(double vibrance)
        {
            var resolved=Look.Copy();
            if(InheritVibrance)resolved.Saturation=vibrance;
            return resolved;
        }
        internal static bool WantsSession(GameProfile profile,bool global)
        {
            if(profile==null||profile.BoostMode=="Default")return global;
            return profile.BoostMode=="Custom"&&(profile.FreeMemory||profile.FastPower);
        }
        public int RefreshHz; // Zero keeps the current refresh rate.
        public bool UseStretch,UseMusicVolume,UseDiscordVolume;
        public double Stretch=4.0/3;
        public int MusicVolume=50,DiscordVolume=80;
        public string BoostMode="Default"; // Default follows Boost, Off skips it, Custom uses only the options below.
        public bool FastPower,FreeMemory;
        public bool UseCrosshair=false,CrosshairOn=true;public CrosshairSettings Crosshair;
    }
    public class Preferences
    {
        public Look Desktop=new Look();
        public List<GameProfile> Profiles=new List<GameProfile>();
        public List<string> FavoriteGames=new List<string>(),HiddenGames=new List<string>(),GameCovers=new List<string>();
        public List<string> Favorites=new List<string>();
        public bool Motion=true,Artwork=true,MinimizeToTray=false,HoldMouse5Zoom=false,BreakReminders=false;
        // A small notice over the game ("Applied: Rust profile") when a game's profile switches on.
        public bool ProfileToast=true;
        public int SwitchKey=0,CrosshairKey=0,ZoomKey=0,MediaKey=0,PlayKey=0,NextKey=0,PreviousKey=0,DarkKey=0;
        // The shortcut that opens the quick panel over a game.
        public int PanelKey=0;
        public bool PanelPositioned;
        public int PanelX,PanelY;
        public string BackgroundFile="";
        public List<string> CustomBackgrounds=new List<string>();
        public List<string> BoostExclusions=new List<string>();
        public bool PlayerAlwaysOnTop=true,PlayerBarOpen=false,ShowLyrics=false,ArtistPictures=false;
        public string PlayerPosition="Middle";
        public UsageStats Stats=new UsageStats();
        // Time in games per day (about the last four months), for Playtime on Home.
        public List<PlayDay> Playtime=new List<PlayDay>();
        public bool TrackPlaytime=true;
        // All-time time per game (Date unused), kept for good unlike the daily entries, and the day counting started (yyyy-MM-dd).
        public List<PlayDay> PlayTotals=new List<PlayDay>();
        public string PlaySince="";
        // Drifting artwork colors behind the app while something plays.
        public bool AnimatedBackground=true;
        // Turns off what is only for show (moving backgrounds, GIF motion) to use less GPU, CPU and memory.
        public bool ShowScrollbars=true;
        public bool PerformanceMode=false;
        // The bottom player bar is see-through glass that blurs the page behind it; off, it is a plain colored bar.
        public bool Glass=true;
        // The circles shown on Home, in this order, from: CPU, CPU temp, Memory, GPU, GPU temp, Video memory.
        public string PcRings="CPU,CPU temp,RAM,GPU,GPU temp";
        // Temperatures on Home in Fahrenheit instead of Celsius.
        public bool Fahrenheit=false;
        // How Home is laid out: its cards in order, each "name:h" (half width) or "name:f" (full width), with a "!" in front when hidden. Empty means the standard layout.
        public string HomeLayout="";
        // The display the crosshair is shown on, by its Windows device name. Empty means the main display (also used when the chosen one is not connected).
        public string CrosshairMonitor="";
        // The mini player: lyrics text size and alignment, which views hide their controls while the pointer rests, how fast its background drifts,
        // and the size each view was last given (0 means the default).
        public double MiniLyricsSize=26,MiniBackdropSpeed=1,MiniCompactWidth,MiniLyricsWidth,MiniLyricsHeight;
        public bool MiniCenterLyrics=true,MiniHideCompact,MiniHideLyrics;
        // The line being sung lights word by word.
        public bool WordLyrics=true;
        public int MinimizeBehaviorVersion;
        // Closing the window keeps Lucent running in the tray. On unless the user turns it off. MinimizeToTray above is no longer used.
        public bool CloseToTray=true,TrayHintShown=false,CheckUpdates=true;
        // The game being played on a PlayStation through PS Remote Play (the app cannot tell), and the last few picked.
        public string PlayStationGame="";
        public List<string> PlayStationRecent=new List<string>();
        // Where new versions are announced ("owner/repository" or an https address) and the last version the user was told about.
        public string UpdateSource="",NotifiedVersion="",PopupVersion="";
        // Discord Rich Presence (off until switched on): shown only while a game from a game profile is running; the elapsed time and the Get Lucent button.
        public bool DiscordOn=true,DiscordTimeline=true,DiscordButton=true,DiscordSongs=true;   // (Idle and Competing were removed: Lucent shows on Discord only with a game or a song)
        // Discord Rich Presence is on by default. Settings saved before this was decided are turned on once (version 1); after that the switch in Settings is respected.
        public int DiscordSettingVersion;
        public bool AdaptiveTheme=true;
        // Window stretch: how much wider a game's window is drawn (1 is none, 1.333 is a 4:3 look on a 16:9 screen), the programs stretched before, and
        // whether those are stretched again by themselves when they come to the front.
        public bool PanelProfiles=true,PanelColor=true,PanelTools=true,PanelStretch=true,PanelMixer=true,PanelPlayer=true;
        public double StretchAmount=4/3.0;
        public List<string> StretchPrograms=new List<string>();
        public bool StretchAuto=false;
        // The game session: when a game starts, the fastest power plan, freed memory and the chosen apps closed; all back when it closes.
        public Guid SessionPlan; // Empty selects the fastest available plan when SessionPower is enabled.
        public bool SessionOn=false,SessionPower=true,SessionCleanRam=true,SessionReopen=true;
        public List<string> SessionCloseApps=new List<string>();
        // Off: Lucent does not read what is playing at all: no player bar, mini player or player, and no colors from the music.
        public bool MediaControls=true;
        // How strongly the artwork colors the app is one fixed amount (there is no setting for it): the colors stay calm, a little like the dark, warm look of a music app.
        public const double FixedIntensity=.3;
        public double ThemeIntensity=FixedIntensity;
        public double BackgroundOpacity=.4;
        public int PairAWidth=1920,PairAHeight=1080,PairBWidth=1440,PairBHeight=1080;
        // The crosshair is one CrosshairSettings now. The old shape, size and color fields are read once to migrate older files.
        public CrosshairSettings Crosshair;
        public List<CrosshairSettings> SavedCrosshairs=new List<CrosshairSettings>();
        public string CrosshairShape="";
        public double CrosshairSize=.6;
        public int ZoomHoldKey=6,BreakMinutes=20;
        // The one zoom bind (a key or a mouse button). HoldMouse5Zoom now means the zoom mode is Hold instead of Toggle.
        // Older versions kept a separate toggle key and hold key; the first load keeps whichever one was in use.
        public int ZoomBind=0;
        public bool ZoomShortcutEnabled=true;
        public bool ZoomGamesOnly=true;
        // Lucent draws the zoom itself, sharpened, instead of leaving it to Windows. Costs GPU time while zoomed, so it is off unless chosen.
        public bool SharperZoom=false;
        public bool ZoomBindMigrated=false;
        public string CrosshairColor="#FFFFFF";
        public bool CrosshairOutline=true;
        public string CrosshairOutlineColor="#000000";
    }
    internal static class StateStore
    {
        public static string Folder=PrepareFolder();
        // Settings live in a folder called Lucent. Earlier versions used another name, so the first run copies that folder across
        // (the old one is left alone, so an older version keeps working) and nothing the user set up is lost.
        static string PrepareFolder()
        {
            string baseFolder=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string fresh=Path.Combine(baseFolder,"Lucent"),old=Path.Combine(baseFolder,LegacyNames.DataFolder);
            try{if(!Directory.Exists(fresh)&&Directory.Exists(old))CopyFolder(old,fresh);}
            catch(IOException){}catch(UnauthorizedAccessException){}
            return fresh;
        }
        internal static void CopyFolder(string from,string to)
        {
            Directory.CreateDirectory(to);
            foreach(string file in Directory.GetFiles(from))File.Copy(file,Path.Combine(to,Path.GetFileName(file)),false);
            foreach(string folder in Directory.GetDirectories(from))CopyFolder(folder,Path.Combine(to,Path.GetFileName(folder)));
        }
        public static string Config {get{return Path.Combine(Folder,"preferences.xml");}}
        // Why the last Load could not use the saved file; null when it could.
        public static string LoadProblem;
        public static Preferences Load()
        {
            LoadProblem=null;
            if(!File.Exists(Config)){var fresh=new Preferences();Normalize(fresh);return fresh;}
            var saved=TryRead(Config);if(saved!=null)return saved;
            // A damaged file must never stop the app from opening. Keep it for inspection.
            try{File.Copy(Config,Config+".damaged",true);}catch(IOException){}catch(UnauthorizedAccessException){}
            var backup=TryRead(Config+".bak");
            LoadProblem=backup!=null?"Your settings file was damaged, so the last backup was restored.":"Your settings file was damaged and no backup was usable, so defaults were loaded.";
            if(backup!=null)return backup;
            var defaults=new Preferences();Normalize(defaults);return defaults;
        }
        static Preferences TryRead(string path)
        {
            if(!File.Exists(path))return null;
            try
            {
                using(var stream=File.OpenRead(path))
                {
                    var value=(Preferences)new XmlSerializer(typeof(Preferences)).Deserialize(stream);
                    Normalize(value);return value;
                }
            }
            catch(InvalidOperationException){return null;}
            catch(IOException){return null;}
            catch(UnauthorizedAccessException){return null;}
        }
        // Everything read from disk is untrusted: fill gaps and pull values back into range.
        internal static void Normalize(Preferences value)
        {
            if(value.MinimizeBehaviorVersion<1){value.MinimizeToTray=false;value.MinimizeBehaviorVersion=1;}
            if(value.Desktop==null)value.Desktop=new Look();
            NormalizeLook(value.Desktop);
            if(value.Profiles==null)value.Profiles=new List<GameProfile>();
            value.Profiles.RemoveAll(profile=>profile==null);
            foreach(var profile in value.Profiles)
            {
                if(profile.RefreshHz<2||profile.RefreshHz>2000)profile.RefreshHz=0;
                profile.Stretch=Clamp(profile.Stretch,1,1.8,4.0/3);
                profile.MusicVolume=Math.Max(0,Math.Min(100,profile.MusicVolume));
                profile.DiscordVolume=Math.Max(0,Math.Min(100,profile.DiscordVolume));
                if(profile.BoostMode!="Custom"&&profile.BoostMode!="Off")profile.BoostMode="Default";
                if(profile.Look==null)profile.Look=new Look();NormalizeLook(profile.Look);
                if(profile.Crosshair!=null)profile.Crosshair.Clamp();else profile.UseCrosshair=false;
                if(profile.ResolutionWidth<320||profile.ResolutionHeight<200||profile.ResolutionWidth>16384||profile.ResolutionHeight>16384){profile.UseResolution=false;profile.ResolutionWidth=profile.ResolutionHeight=0;}
            }
            if(value.FavoriteGames==null)value.FavoriteGames=new List<string>();
            if(value.HiddenGames==null)value.HiddenGames=new List<string>();
            if(value.GameCovers==null)value.GameCovers=new List<string>();
            if(value.Favorites==null)value.Favorites=new List<string>();
            if(value.CustomBackgrounds==null)value.CustomBackgrounds=new List<string>();
            if(value.BoostExclusions==null)value.BoostExclusions=new List<string>();
            // Removed built-in backgrounds were stored with this prefix.
            value.CustomBackgrounds.RemoveAll(file=>file.StartsWith("library:",StringComparison.Ordinal));
            if(value.BackgroundFile==null||value.BackgroundFile.StartsWith("library:",StringComparison.Ordinal))value.BackgroundFile="";
            value.ThemeIntensity=Preferences.FixedIntensity;
            value.BackgroundOpacity=Clamp(value.BackgroundOpacity,.05,1,.4);
            value.CrosshairSize=Clamp(value.CrosshairSize,.1,4,.6);
            if(value.Crosshair==null)value.Crosshair=CrosshairPresets.FromLegacy(value.CrosshairShape,value.CrosshairSize,value.CrosshairColor,value.CrosshairOutline,value.CrosshairOutlineColor);
            value.Crosshair.Clamp();
            if(value.SavedCrosshairs==null)value.SavedCrosshairs=new List<CrosshairSettings>();
            value.SavedCrosshairs.RemoveAll(saved=>saved==null);
            if(value.SavedCrosshairs.Count>24)value.SavedCrosshairs.RemoveRange(24,value.SavedCrosshairs.Count-24);
            foreach(var saved in value.SavedCrosshairs)saved.Clamp();
            if(value.PlayerPosition!="Left"&&value.PlayerPosition!="Right")value.PlayerPosition="Middle";
            value.PcRings=SystemStats.CleanRings(value.PcRings);
            value.HomeLayout=HomeLayoutText.Clean(value.HomeLayout);
            if(value.CrosshairMonitor==null)value.CrosshairMonitor="";
            // Profiles saved with an anti-cheat's starter (start_protected_game.exe) never switched on (it closes once the game runs): they follow the game itself.
            foreach(var profile in value.Profiles)
                if(profile!=null&&!string.IsNullOrEmpty(profile.Executable))
                {
                    string game=GameLibrary.RealGame(profile.Executable);
                    if(!string.IsNullOrEmpty(game))profile.Executable=game;
                }
            if(value.PlayStationGame==null)value.PlayStationGame="";
            value.PlayStationGame=value.PlayStationGame.Trim();if(value.PlayStationGame.Length>80)value.PlayStationGame=value.PlayStationGame.Substring(0,80);
            if(value.PlayStationRecent==null)value.PlayStationRecent=new List<string>();
            value.PlayStationRecent=value.PlayStationRecent.Where(g=>!string.IsNullOrWhiteSpace(g)).Select(g=>g.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
            if(value.DiscordSettingVersion<1){value.DiscordOn=true;value.DiscordSettingVersion=1;}
            if(value.Stats==null)value.Stats=new UsageStats();
            if(value.Playtime==null)value.Playtime=new List<PlayDay>();
            string oldest=DateTime.Today.AddDays(-120).ToString("yyyy-MM-dd");DateTime parsed;
            value.Playtime.RemoveAll(d=>d==null||string.IsNullOrWhiteSpace(d.Game)||!DateTime.TryParseExact(d.Date,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out parsed)||string.CompareOrdinal(d.Date,oldest)<0||double.IsNaN(d.Minutes)||d.Minutes<=0||d.Minutes>1440);
            foreach(var day in value.Playtime)if(day.Executable==null)day.Executable="";
            if(value.PlayTotals==null)value.PlayTotals=new List<PlayDay>();
            value.PlayTotals.RemoveAll(t=>t==null||string.IsNullOrWhiteSpace(t.Game)||double.IsNaN(t.Minutes)||double.IsInfinity(t.Minutes)||t.Minutes<=0);
            foreach(var total in value.PlayTotals){if(total.Executable==null)total.Executable="";total.Date="";}
            // Settings from before the all-time totals: they start from the daily entries already kept.
            if(value.PlayTotals.Count==0)
                foreach(var group in value.Playtime.GroupBy(d=>d.Game,StringComparer.OrdinalIgnoreCase))
                    value.PlayTotals.Add(new PlayDay {Game=group.First().Game,Executable=group.Select(d=>d.Executable).FirstOrDefault(e=>!string.IsNullOrEmpty(e))??"",Minutes=group.Sum(d=>d.Minutes)});
            if(string.IsNullOrEmpty(value.PlaySince))value.PlaySince=value.Playtime.Count>0?value.Playtime.Min(d=>d.Date):DateTime.Today.ToString("yyyy-MM-dd");
            var counts=value.Stats;counts.Launches=Math.Max(0,counts.Launches);counts.MinutesOpen=Math.Max(0,counts.MinutesOpen);counts.ResolutionSwitches=Math.Max(0,counts.ResolutionSwitches);counts.ZoomUses=Math.Max(0,counts.ZoomUses);counts.GamesStarted=Math.Max(0,counts.GamesStarted);counts.ProfileSwitches=Math.Max(0,counts.ProfileSwitches);counts.MemoryCleanups=Math.Max(0,counts.MemoryCleanups);counts.CrosshairUses=Math.Max(0,counts.CrosshairUses);
            if(string.IsNullOrEmpty(counts.Since))counts.Since=DateTime.Now.ToString("yyyy-MM-dd");
            if(!value.ZoomBindMigrated){value.ZoomBind=value.HoldMouse5Zoom?value.ZoomHoldKey:value.ZoomKey;value.ZoomBindMigrated=true;}
            value.MiniLyricsSize=Clamp(value.MiniLyricsSize,14,40,26);value.MiniBackdropSpeed=Clamp(value.MiniBackdropSpeed,0,3,1);
            value.MiniCompactWidth=value.MiniCompactWidth>=300&&value.MiniCompactWidth<=1200?value.MiniCompactWidth:0;
            value.MiniLyricsWidth=value.MiniLyricsWidth>=320&&value.MiniLyricsWidth<=1200?value.MiniLyricsWidth:0;
            value.MiniLyricsHeight=value.MiniLyricsHeight>=420&&value.MiniLyricsHeight<=1800?value.MiniLyricsHeight:0;
        }
        static void NormalizeLook(Look look)
        {
            look.Red=Clamp(look.Red,0,100,0);look.Dim=Clamp(look.Dim,0,85,0);
            look.DarkStrength=Clamp(look.DarkStrength,0,100,0);look.VisionStrength=Clamp(look.VisionStrength,0,100,100);
            look.BlackLevel=Clamp(look.BlackLevel,0,100,0);
            look.Zoom=Clamp(look.Zoom,Look.MinimumZoom,Look.MaximumZoom,2);
            look.ZoomSharpness=Clamp(look.ZoomSharpness,0,100,30);
            look.ZoomSharp="Adaptive";
            look.ZoomFollow=false;   // zoom around the pointer was removed; zoom is always about the middle of the screen
            look.RadarSensitivity=Clamp(look.RadarSensitivity,0,100,60);look.RadarOpacity=Clamp(look.RadarOpacity,10,100,100);
            // There is no Fast mode for Night Vision any more: every look uses Smart shadows.
            look.DarkSmart=true;
            if(Array.IndexOf(new[]{"Small","Medium","Large"},look.RadarSize)<0)look.RadarSize="Medium";
            if(Array.IndexOf(new[]{"Center","Top","Bottom"},look.RadarPlace)<0)look.RadarPlace="Center";
            look.Vision=CanonicalVision(look.Vision);if(look.DarkColor==null)look.DarkColor="Green";if(look.DarkColor=="Clean")look.DarkColor="White";   // "Clean" and "White" were the same thing
        }
        // Earlier versions called these Red-weak, Green-weak and Blue-weak; saved profiles still carry those names.
        internal static string CanonicalVision(string value)
        {
            switch(value)
            {
                case "Protanopia":case "Red-weak":return "Protanopia";
                case "Deuteranopia":case "Green-weak":return "Deuteranopia";
                case "Tritanopia":case "Blue-weak":return "Tritanopia";
                default:return "Normal";
            }
        }
        static double Clamp(double value,double min,double max,double fallback)
        {
            return double.IsNaN(value)||double.IsInfinity(value)?fallback:Math.Max(min,Math.Min(max,value));
        }
        public static void Save(Preferences value){Write(Config,value);}
        public static void Write<T>(string path,T value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));string temporary=path+".new";
            using(var stream=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None))new XmlSerializer(typeof(T)).Serialize(stream,value);
            if(File.Exists(path))File.Replace(temporary,path,path+".bak");else File.Move(temporary,path);
        }
    }
}

