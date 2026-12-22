using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lucent
{
    // Windows only takes whole pixels for where a zoomed picture starts. Cutting the fraction off moved the middle by up to a zoomed pixel,
    // differently on every wheel step, so a crosshair wobbled. This picks the nearest zoom whose start is a whole pixel both ways.
    internal static class ZoomCenter
    {
        // Half a wheel step (1.2x), so two steps never swap places.
        const double Reach=.0912;
        internal static void Fit(int width,int height,double wanted,out float factor,out int left,out int top)
        {
            double zoom=Math.Max(Look.MinimumZoom,Math.Min(Look.MaximumZoom,wanted));
            factor=(float)zoom;
            left=(int)Math.Round(width*(1-1/zoom)/2);
            top=(int)Math.Round(height*(1-1/zoom)/2);
            int a=width,b=height;
            while(b!=0){int rest=a%b;a=b;b=rest;}
            // Cutting whole shares off each side keeps the screen's shape: a shares in all, twice cut of them gone.
            int cut=(int)Math.Round(a*(1-1/zoom)/2);
            double best=Reach;
            for(int c=Math.Max(1,cut-1);c<=cut+1&&2*c<a;c++)
            {
                double exact=a/(double)(a-2*c),away=Math.Abs(Math.Log(exact/zoom));
                if(exact>Look.MaximumZoom+.0001||away>=best)continue;
                best=away;factor=(float)exact;left=width/a*c;top=height/a*c;
            }
        }
    }

    // Reads the mouse wheel while zoom is on, so it can change the zoom level, and keeps the wheel from also scrolling or switching
    // weapons in whatever is underneath. It exists only while zoom is on, only sees the wheel (no clicks, no keys, no movement), and
    // sends nothing anywhere.
    internal sealed class ZoomWheelHook:IDisposable
    {
        delegate IntPtr HookProc(int code,IntPtr message,IntPtr data);
        [StructLayout(LayoutKind.Sequential)]struct Point{public int X,Y;}
        [StructLayout(LayoutKind.Sequential)]struct MouseData{public Point Position;public uint Data,Flags,Time;public IntPtr Extra;}
        [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetWindowsHookEx(int kind,HookProc proc,IntPtr module,uint thread);
        [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandle(string name);
        const int LowLevelMouse=14;
        const int Wheel=0x020A;
        readonly Action<int> turned;
        HookProc proc;
        IntPtr hook;

        // turned gets the wheel's movement: 120 for each notch away from the user (zoom in), -120 toward the user.
        public ZoomWheelHook(Action<int> turned){this.turned=turned;}
        public bool Start()
        {
            if(hook!=IntPtr.Zero)return true;
            proc=Callback;
            using(var process=Process.GetCurrentProcess())hook=SetWindowsHookEx(LowLevelMouse,proc,GetModuleHandle(process.MainModule.ModuleName),0);
            return hook!=IntPtr.Zero;
        }
        IntPtr Callback(int code,IntPtr message,IntPtr data)
        {
            if(code>=0&&message.ToInt32()==Wheel)
            {
                var info=(MouseData)Marshal.PtrToStructure(data,typeof(MouseData));
                int delta=(short)(info.Data>>16);
                if(delta!=0)
                {
                    try{turned(delta);}catch(Exception){}
                    // The wheel belongs to zoom while zoom is on.
                    return new IntPtr(1);
                }
            }
            return CallNextHookEx(hook,code,message,data);
        }
        public void Dispose()
        {
            if(hook!=IntPtr.Zero){UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}
            proc=null;
        }
    }
}
