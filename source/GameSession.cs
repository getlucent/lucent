using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Serialization;

// The game session, everything that is not on screen: the power plans (Windows' own power API, no admin needed), which launchers a running game
// needs (they are never closed while it runs), and the session file (what was changed, saved first, so a crash or a restart is put right).
namespace Lucent
{
    internal static class PowerPlans
    {
        internal sealed class Plan {public Guid Id;public string Name;}
        internal static readonly Guid Balanced=new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"),HighPerformance=new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"),
            UltimatePerformance=new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61"),PowerSaver=new Guid("a1841308-3541-4fab-bc81-f71556f20b4a");
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root,out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root,ref Guid scheme);
        [DllImport("powrprof.dll")] static extern uint PowerEnumerate(IntPtr root,IntPtr schemeGuid,IntPtr subgroup,uint accessFlags,uint index,byte[] buffer,ref uint size);
        [DllImport("powrprof.dll")] static extern uint PowerReadFriendlyName(IntPtr root,ref Guid scheme,IntPtr subgroup,IntPtr setting,byte[] buffer,ref uint size);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
        const uint ACCESS_SCHEME=16;
        internal static Guid Active()
        {
            IntPtr pointer;
            if(PowerGetActiveScheme(IntPtr.Zero,out pointer)!=0)return Guid.Empty;
            try{return (Guid)Marshal.PtrToStructure(pointer,typeof(Guid));}
            finally{LocalFree(pointer);}
        }
        internal static bool SetActive(Guid plan){return PowerSetActiveScheme(IntPtr.Zero,ref plan)==0;}
        internal static List<Plan> List()
        {
            var plans=new List<Plan>();
            for(uint i=0;i<64;i++)
            {
                var buffer=new byte[16];uint size=16;
                if(PowerEnumerate(IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,ACCESS_SCHEME,i,buffer,ref size)!=0)break;
                var id=new Guid(buffer);plans.Add(new Plan {Id=id,Name=NameOf(id)});
            }
            return plans;
        }
        internal static string NameOf(Guid plan)
        {
            uint size=0;
            if(PowerReadFriendlyName(IntPtr.Zero,ref plan,IntPtr.Zero,IntPtr.Zero,null,ref size)!=0||size==0)return plan.ToString();
            var buffer=new byte[size];
            if(PowerReadFriendlyName(IntPtr.Zero,ref plan,IntPtr.Zero,IntPtr.Zero,buffer,ref size)!=0)return plan.ToString();
            return System.Text.Encoding.Unicode.GetString(buffer).TrimEnd('\0');
        }
        // A plan made for speed: Windows' High or Ultimate Performance, or one named so (a copy, or one a game tool added).
        internal static bool IsFast(Plan plan)
        {
            if(plan==null)return false;
            if(plan.Id==HighPerformance||plan.Id==UltimatePerformance)return true;
            string name=(plan.Name??"").ToLowerInvariant();
            return (name.Contains("ultimate")||name.Contains("high perf")||name.Contains("performance"))&&!name.Contains("saver")&&!name.Contains("balanced");
        }
        // The plan a session switches to: Ultimate Performance first, then High performance, then any other plan made for speed. Null when the PC has none.
        internal static Plan Resolve(List<Plan> plans,Guid preferred)
        {
            return preferred==Guid.Empty?Fastest(plans):plans.FirstOrDefault(p=>p.Id==preferred);
        }
        internal static Plan Fastest(List<Plan> plans)
        {
            return plans.FirstOrDefault(p=>p.Id==UltimatePerformance)
                ??plans.FirstOrDefault(p=>IsFast(p)&&(p.Name??"").ToLowerInvariant().Contains("ultimate"))
                ??plans.FirstOrDefault(p=>p.Id==HighPerformance)
                ??plans.FirstOrDefault(IsFast);
        }
    }

    internal static class GameLaunchers
    {
        // The launchers (by Boost's ids) a game needs while it runs, from where the game is installed: they are never closed in a session.
        internal static HashSet<string> NeededBy(string executable)
        {
            var needed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string path=(executable??"").Replace('/','\\').ToLowerInvariant();
            if(path.Contains("\\steamapps\\"))needed.Add("steam");
            if(path.Contains("\\epic games\\"))needed.UnionWith(new[]{"epic","epic-helper"});
            if(path.Contains("\\riot games\\")||path.Contains("valorant")||path.Contains("league of legends"))needed.UnionWith(new[]{"riot-client","riot-interface"});
            if(path.Contains("\\xboxgames\\")||path.Contains("\\windowsapps\\"))needed.Add("xbox");
            if(path.Contains("battle.net")||path.Contains("blizzard")||path.Contains("call of duty")||path.Contains("overwatch"))needed.Add("battlenet");
            if(path.Contains("\\ea games\\")||path.Contains("\\electronic arts\\")||path.Contains("\\origin games\\"))needed.Add("ea");
            if(path.Contains("ubisoft"))needed.Add("ubisoft");
            if(path.Contains("roblox"))needed.Add("roblox");
            if(path.Contains("overwolf"))needed.Add("overwolf");
            // with no path to go by, keep every launcher
            if(path.Length==0)needed.UnionWith(new[]{"steam","epic","epic-helper","riot-client","riot-interface","xbox","battlenet","ea","ubisoft"});
            return needed;
        }
        // The apps to close for a game: the chosen ones, less the launchers it needs.
        internal static List<string> ToClose(IEnumerable<string> chosen,string executable)
        {
            var needed=NeededBy(executable);
            return (chosen??Enumerable.Empty<string>()).Where(id=>!needed.Contains(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    // What a session changed, saved before each change.
    public sealed class GameSessionState
    {
        public bool Active;public DateTime Started;public string Game,Executable;
        public string PowerBefore,PowerSet;public bool PowerChanged;
        public bool ClosedApps;public List<string> Closed=new List<string>();
        internal static string PathOf(string folder){return Path.Combine(folder,"game-session.xml");}
        internal void Save(string folder)
        {
            Directory.CreateDirectory(folder);
            string path=PathOf(folder),temp=path+".tmp";
            using(var stream=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))new XmlSerializer(typeof(GameSessionState)).Serialize(stream,this);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }
        internal static GameSessionState Load(string folder)
        {
            try{string path=PathOf(folder);if(!File.Exists(path))return null;using(var stream=File.OpenRead(path))return (GameSessionState)new XmlSerializer(typeof(GameSessionState)).Deserialize(stream);}
            catch(Exception){return null;}
        }
        internal static void Clear(string folder){try{File.Delete(PathOf(folder));}catch(Exception){}}
    }
}
