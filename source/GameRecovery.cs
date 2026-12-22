using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using ResolutionSwitcher;

namespace Lucent
{
    public sealed class SavedVolume
    {
        public string Source;public float Target;
        public List<SavedLevel> Levels=new List<SavedLevel>();
    }
    public sealed class SavedLevel {public string Session;public float Level;}

    // What a game's settings changed on this PC, written before each change. Color and the power plan keep their own files.
    // Lucent normally puts these back itself; the file matters only when it was closed by a crash or from Task Manager.
    public sealed class GameRecovery
    {
        public string Executable,Device;
        public int Width,Height,Hz,SetWidth,SetHeight,SetHz;
        public List<SavedVolume> Volumes=new List<SavedVolume>();
        internal bool HasDisplay {get{return !string.IsNullOrEmpty(Device)&&Width>0&&Height>0&&SetWidth>0&&SetHeight>0;}}
        internal bool Empty {get{return !HasDisplay&&Volumes.Count==0;}}

        internal static string PathOf(string folder){return Path.Combine(folder,"game-restore.xml");}
        internal static void Store(string folder,GameRecovery value)
        {
            try
            {
                if(value==null||value.Empty){File.Delete(PathOf(folder));return;}
                StateStore.Write(PathOf(folder),value);
            }
            // Recovery is a safety net. Failing to write it must not stop the game's settings.
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static GameRecovery Load(string folder)
        {
            try
            {
                string path=PathOf(folder);if(!File.Exists(path))return null;
                GameRecovery value;
                using(var stream=File.OpenRead(path))value=(GameRecovery)new XmlSerializer(typeof(GameRecovery)).Deserialize(stream);
                if(value.Volumes==null)value.Volumes=new List<SavedVolume>();
                value.Volumes.RemoveAll(v=>v==null||string.IsNullOrEmpty(v.Source)||v.Levels==null||v.Levels.Count==0);
                foreach(var volume in value.Volumes)
                    volume.Levels.RemoveAll(l=>l==null||string.IsNullOrEmpty(l.Session)||float.IsNaN(l.Level)||l.Level<0||l.Level>1);
                return value.Empty?null:value;
            }
            catch(InvalidOperationException){return null;}
            catch(IOException){return null;}
            catch(UnauthorizedAccessException){return null;}
        }
        // The game is still running with the same settings: its display mode stays, and only what to go back to is remembered.
        internal bool StillWanted(GameProfile game)
        {
            if(game==null||!HasDisplay||!string.Equals(game.Executable,Executable,StringComparison.OrdinalIgnoreCase))return false;
            if(!game.UseResolution&&game.RefreshHz<=0)return false;
            return (game.UseResolution?game.ResolutionWidth:Width)==SetWidth&&(game.UseResolution?game.ResolutionHeight:Height)==SetHeight&&
                (game.RefreshHz>0?game.RefreshHz:Hz)==SetHz;
        }
        // Only a mode Lucent set is undone. After a restart, or a change made by hand, the display is left as it is.
        internal bool Owns(int width,int height,int hz){return HasDisplay&&width==SetWidth&&height==SetHeight&&hz==SetHz;}

        // The last thing a crashing Lucent does. If this does not work either, the next start tries again from the same file.
        internal static void RestoreDisplayNow(string folder)
        {
            try
            {
                var saved=Load(folder);if(saved==null||!saved.HasDisplay)return;
                var now=DisplayService.GetCurrentMode(saved.Device);
                if(now==null||!saved.Owns(now.Width,now.Height,now.Frequency))return;
                var before=DisplayService.GetModes(saved.Device).FirstOrDefault(m=>m.Width==saved.Width&&m.Height==saved.Height&&
                    m.Frequency==saved.Hz&&m.BitsPerPixel==now.BitsPerPixel);
                if(before!=null)DisplayService.Apply(before,now,false,false);
            }
            catch(Exception){}
        }
    }
}
