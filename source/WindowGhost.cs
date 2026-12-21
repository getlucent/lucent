using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lucent
{
    // Going to the tray and coming back from it, drawn by Windows itself: a live picture of the window (a DWM thumbnail, the same kind Alt+Tab shows) is placed
    // in a see-through window over it, and only that picture shrinks and fades, while the real window is already hidden (cloaked) from the first frame.
    // Nothing of the app is laid out or drawn again during the motion, so it starts on the click and does not depend on how busy the app is.
    // (Windows' own minimize motion is not used: it is off on many PCs, under Settings > Accessibility > Animation effects.)
    internal sealed class WindowGhost : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]struct Box{public int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Sequential)]struct ThumbnailProperties{public int Flags;public Box Destination;public Box Source;public byte Opacity;public int Visible;public int ClientAreaOnly;}
        [DllImport("dwmapi.dll")]static extern int DwmRegisterThumbnail(IntPtr destination,IntPtr source,out IntPtr thumbnail);
        [DllImport("dwmapi.dll")]static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
        [DllImport("dwmapi.dll")]static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail,ref ThumbnailProperties properties);
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Box box);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr GetWindowLongPtr(IntPtr window,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]static extern IntPtr SetWindowLongPtr(IntPtr window,int index,IntPtr value);
        const int ExtendedStyle=-20,Transparent=0x20,NoActivateStyle=0x08000000;
        const int Cloaked=13,DestinationFlag=1,OpacityFlag=4,VisibleFlag=8;
        const uint NoActivate=0x10,ShowFlag=0x40;

        Window ghost;IntPtr ghostHandle,thumbnail;int motion;EventHandler tick,settle;
        System.Windows.Threading.DispatcherTimer deadline;
        double amount;
        internal bool Moving {get{return tick!=null;}}

        // Hides (or shows) a window from the screen while it stays shown to the app and to Windows, so its picture can still be taken.
        internal static bool Cloak(Window window,bool on)
        {
            var handle=new WindowInteropHelper(window).Handle;
            if(handle==IntPtr.Zero)return false;
            int value=on?1:0;
            try{return DwmSetWindowAttribute(handle,Cloaked,ref value,sizeof(int))==0;}catch(Exception){return false;}
        }
        // The see-through window is made once, ahead of time, so the first motion does not wait for it.
        internal void Prepare()
        {
            if(ghost!=null)return;
            ghost=new Window {WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ShowInTaskbar=false,ShowActivated=false,ResizeMode=ResizeMode.NoResize,
                Focusable=false,IsHitTestVisible=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-32000,Top=-32000,Width=10,Height=10,Title=""};
            ghostHandle=new WindowInteropHelper(ghost).EnsureHandle();
            // The thumbnail is visual only, even when it briefly overlaps another window.
            var style=GetWindowLongPtr(ghostHandle,ExtendedStyle).ToInt64();
            SetWindowLongPtr(ghostHandle,ExtendedStyle,new IntPtr(style|Transparent|NoActivateStyle));
        }
        // away: the picture shrinks a little and fades out. Otherwise it grows into place and fades in. ready runs once the picture is on the screen (the real
        // window can be hidden then without a gap: a see-through window shows nothing until it has drawn itself once). done runs when it is over.
        internal bool Play(Window window,bool away,Action ready,Action done,bool mini=false)
        {
            // Reverse at the last displayed position on a rapid tray click.
            double start=Moving?amount:away?0:1;
            Stop();
            Prepare();
            var source=new WindowInteropHelper(window).Handle;
            Box box;
            if(source==IntPtr.Zero||!GetWindowRect(source,out box)||box.Right-box.Left<40||box.Bottom-box.Top<40)return false;
            int width=box.Right-box.Left,height=box.Bottom-box.Top;
            ghost.Show();
            // Above everything (it only lives for a moment), so a window in between never covers the motion.
            SetWindowPos(ghostHandle,new IntPtr(-1),box.Left,box.Top,width,height,NoActivate|ShowFlag);
            if(DwmRegisterThumbnail(ghostHandle,source,out thumbnail)!=0){thumbnail=IntPtr.Zero;ghost.Hide();return false;}
            int mine=++motion;
            double length=mini?165:Math.Max(75,(away?195:235)*(away?1-start:start));
            bool failed=false;
            Action<double> show=p=>
            {
                // p: 0 is the window whole and in place, 1 is gone.
                amount=p;double scale=1-(mini?.018:.045)*p;
                int w=(int)Math.Round(width*scale),h=(int)Math.Round(height*scale);
                int x=(width-w)/2,y=(int)Math.Round((height-h)*.5+(mini?0:10*p));
                var properties=new ThumbnailProperties {Flags=DestinationFlag|OpacityFlag|VisibleFlag,Destination=new Box {Left=x,Top=y,Right=x+w,Bottom=y+h},Opacity=(byte)Math.Round(255*(1-p)),Visible=1};
                failed=DwmUpdateThumbnailProperties(thumbnail,ref properties)!=0;
            };
            show(start);
            if(failed){Stop();return false;}
            // A minimized or occluded display may stop raising Rendering entirely.
            deadline=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(650)};
            deadline.Tick+=(s,e)=>{if(mine!=motion)return;Stop();if(done!=null)done();};
            deadline.Start();
            Stopwatch clock=null;int waited=0;
            tick=(s,e)=>
            {
                if(mine!=motion)return;
                if(clock==null)
                {
                    // Two frames for the see-through window to be on the screen with the picture in it; then the motion starts from its beginning.
                    if(++waited<2&&away&&start==0)return;
                    if(ready!=null)ready();
                    if(mine!=motion)return;
                    clock=Stopwatch.StartNew();
                    return;
                }
                double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/length);
                // Away it eases off gently (a softer start and end than a sharp speed-up); coming back it lands softly, slowing for a long time as it arrives.
                double p=mini?1-Math.Pow(1-t,2):away?(1-Math.Cos(t*Math.PI))/2*(.35+.65*t):1-Math.Pow(1-t,4);
                show(start+((away?1:0)-start)*p);
                if(failed){Stop();if(done!=null)done();return;}
                if(t<1)return;
                if(away){Stop();if(done!=null)done();return;}
                // Coming back, the real window is shown first and the picture taken away two frames later, once the window is drawn under it: taking the
                // picture away first left a moment with neither on the screen, which flashed at the end of opening.
                CompositionTarget.Rendering-=tick;tick=null;
                if(done!=null)done();
                if(mine!=motion)return;
                deadline.Stop();deadline=null;
                int after=0;
                settle=(s2,e2)=>{if(mine==motion&&++after>=2)Stop();};
                CompositionTarget.Rendering+=settle;
            };
            CompositionTarget.Rendering+=tick;
            return true;
        }
        public void Dispose()
        {
            Stop();
            if(ghost!=null){ghost.Close();ghost=null;ghostHandle=IntPtr.Zero;}
        }
        internal void Stop()
        {
            motion++;
            if(deadline!=null){deadline.Stop();deadline=null;}
            if(settle!=null){CompositionTarget.Rendering-=settle;settle=null;}
            if(tick!=null){CompositionTarget.Rendering-=tick;tick=null;}
            if(thumbnail!=IntPtr.Zero){DwmUnregisterThumbnail(thumbnail);thumbnail=IntPtr.Zero;}
            if(ghost!=null&&ghost.IsVisible)ghost.Hide();
        }
    }
}
