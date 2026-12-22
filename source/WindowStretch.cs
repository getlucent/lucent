using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using SharpDX;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Device=SharpDX.Direct3D11.Device;
using Forms=System.Windows.Forms;

// Window stretch: a game's window, stretched to fill its screen, without changing the screen's resolution.
// The game's window is made borderless and as narrow as the stretch asks (1440 wide on a 1920 screen for 4:3), centred, full height; the game draws
// that shape. Lucent captures the screen on the graphics card (as the zoom does) and draws just the window's part over the whole screen, in a window
// of its own that is on top, lets every click through and is left out of screen captures (so it never captures itself). The mouse is kept inside the
// game's window and Lucent draws the pointer at its stretched place, so clicks land where they are seen. Another window in front (alt-tab) hides the
// stretch at once; the game in front again shows it. Stopping puts the window back as it was.
namespace Lucent
{
    internal sealed class StretchRequest
    {
        public IntPtr Window;
        // How much wider the game is drawn: 1 is no stretch, 1.333 makes a 4:3 window fill a 16:9 screen.
        public double Stretch=4/3.0;
    }
    internal static class StretchShape
    {
        // The window's width for a stretch on a screen (full height, centred): the screen's width divided by the stretch, even.
        internal static int Width(int screenWidth,double stretch){stretch=Math.Max(1,Math.Min(2,stretch));return Math.Max(2,(int)Math.Round(screenWidth/stretch/2)*2);}
        // The stretch that makes a resolution (say 1440 x 1080) fill the screen the way it looks there.
        internal static double ForResolution(int width,int height,int screenWidth,int screenHeight){return (screenWidth/(double)screenHeight)/(width/(double)height);}
        // What a stretch looks like as a resolution on this screen (its height, and the width that gives the same shape).
        internal static string AsResolution(double stretch,int screenWidth,int screenHeight){return Width(screenWidth,stretch)+" × "+screenHeight;}
    }
    internal sealed class WindowStretcher : IDisposable
    {
        volatile bool stopping;
        volatile StretchRequest request;
        Thread worker;
        public event Action<string> Failed;
        // The window was closed (or the stretch stopped by itself).
        public event Action Ended;
        internal long FramesDrawn;
        internal Func<IntPtr,bool> ForegroundProbe=InFront;
        public bool Running {get{return worker!=null&&!stopping;}}

        public void Apply(StretchRequest next)
        {
            request=next;
            if(worker!=null)return;
            stopping=false;
            worker=new Thread(Run) {IsBackground=true,Name="Lucent window stretch"};
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }
        public void Dispose()
        {
            stopping=true;
            if(worker!=null&&worker!=Thread.CurrentThread)worker.Join(3000);
            worker=null;
        }

        // ---- the game's window
        [StructLayout(LayoutKind.Sequential)] struct RECT {public int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Sequential)] struct POINT {public int X,Y;}
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr w);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w,int cmd);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out RECT r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr w,out RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr w,ref POINT p);
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr w,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr w,int index,IntPtr value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int cx,int cy,uint flags);
        [DllImport("user32.dll")] static extern bool ClipCursor(ref RECT r);
        [DllImport("user32.dll")] static extern bool GetClipCursor(out RECT r);
        [DllImport("user32.dll",EntryPoint="ClipCursor")] static extern bool FreeCursor(IntPtr none);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
        [DllImport("Magnification.dll")] static extern bool MagInitialize();
        [DllImport("Magnification.dll")] static extern bool MagShowSystemCursor(bool show);
        [DllImport("Magnification.dll")] static extern bool MagUninitialize();
        const int GWL_STYLE=-16;
        const long WS_CAPTION=0x00C00000,WS_THICKFRAME=0x00040000,WS_SYSMENU=0x00080000,WS_MINIMIZEBOX=0x00020000,WS_MAXIMIZEBOX=0x00010000,WS_POPUP=0x80000000;
        const uint SWP_NOZORDER=0x0004,SWP_NOACTIVATE=0x0010,SWP_FRAMECHANGED=0x0020,SWP_NOSIZE=0x0001,SWP_NOMOVE=0x0002;

        // The window as it was, to put back.
        long savedStyle;RECT savedRect;bool shaped,wasZoomed;
        static bool InFront(IntPtr game)
        {
            var front=GetForegroundWindow();
            if(front==game)return true;
            uint a,b;GetWindowThreadProcessId(front,out a);GetWindowThreadProcessId(game,out b);
            return a!=0&&a==b;
        }
        static System.Drawing.Rectangle ClientOnScreen(IntPtr w)
        {
            RECT c;GetClientRect(w,out c);var p=new POINT();ClientToScreen(w,ref p);
            return new System.Drawing.Rectangle(p.X,p.Y,c.Right-c.Left,c.Bottom-c.Top);
        }
        sealed class StretchClip : IDisposable
        {
            RECT area;
            bool applied;

            static bool Same(RECT a,RECT b){return a.Left==b.Left&&a.Top==b.Top&&a.Right==b.Right&&a.Bottom==b.Bottom;}

            public void KeepInside(System.Drawing.Rectangle bounds)
            {
                var clip=new RECT {Left=bounds.Left,Top=bounds.Top,Right=bounds.Right,Bottom=bounds.Bottom};
                RECT current;
                if(GetClipCursor(out current)&&Same(clip,current))return;
                if(ClipCursor(ref clip)){area=clip;applied=true;}
            }

            public void Dispose()
            {
                if(!applied)return;
                applied=false;
                RECT current;
                if(GetClipCursor(out current)&&Same(current,area))FreeCursor(IntPtr.Zero);
            }
        }
        // The window borderless, the stretch's width, the screen's full height, centred. True when it has that shape now.
        bool Shape(IntPtr game,System.Drawing.Rectangle screen,double stretch)
        {
            if(!shaped)
            {
                wasZoomed=IsZoomed(game);if(wasZoomed||IsIconic(game))ShowWindow(game,9);
                savedStyle=GetWindowLongPtr(game,GWL_STYLE).ToInt64();GetWindowRect(game,out savedRect);shaped=true;
            }
            long style=GetWindowLongPtr(game,GWL_STYLE).ToInt64();
            long borderless=(style&~(WS_CAPTION|WS_THICKFRAME|WS_SYSMENU|WS_MINIMIZEBOX|WS_MAXIMIZEBOX))|WS_POPUP;
            if(borderless!=style)SetWindowLongPtr(game,GWL_STYLE,new IntPtr(borderless));
            int width=StretchShape.Width(screen.Width,stretch),x=screen.Left+(screen.Width-width)/2;
            SetWindowPos(game,IntPtr.Zero,x,screen.Top,width,screen.Height,SWP_NOZORDER|SWP_NOACTIVATE|SWP_FRAMECHANGED);
            var now=ClientOnScreen(game);
            return Math.Abs(now.Width-width)<=2&&Math.Abs(now.Height-screen.Height)<=2;
        }
        void PutBack(IntPtr game)
        {
            if(!shaped||!IsWindow(game))return;
            SetWindowLongPtr(game,GWL_STYLE,new IntPtr(savedStyle));
            SetWindowPos(game,IntPtr.Zero,savedRect.Left,savedRect.Top,savedRect.Right-savedRect.Left,savedRect.Bottom-savedRect.Top,SWP_NOZORDER|SWP_NOACTIVATE|SWP_FRAMECHANGED);
            if(wasZoomed)ShowWindow(game,3);
            shaped=false;
        }

        // ---- the overlay window (as the zoom's: on top, never activated, every click through it, black until drawn into)
        sealed class StretchWindow : Forms.Form
        {
            public StretchWindow()
            {
                FormBorderStyle=Forms.FormBorderStyle.None;StartPosition=Forms.FormStartPosition.Manual;AutoScaleMode=Forms.AutoScaleMode.None;
                ShowInTaskbar=false;TopMost=true;BackColor=System.Drawing.Color.Black;
                SetStyle(Forms.ControlStyles.AllPaintingInWmPaint|Forms.ControlStyles.Opaque|Forms.ControlStyles.UserPaint,true);
            }
            protected override void OnPaintBackground(Forms.PaintEventArgs e){}
            protected override void OnPaint(Forms.PaintEventArgs e){}
            protected override bool ShowWithoutActivation {get{return true;}}
            protected override Forms.CreateParams CreateParams {get{var cp=base.CreateParams;cp.ExStyle|=0x080800A0;return cp;}}
            protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);SetLayeredWindowAttributes(Handle,0,0,2);}
            protected override void WndProc(ref Forms.Message m){if(m.Msg==0x0084){m.Result=(IntPtr)(-1);return;}base.WndProc(ref m);}
            [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr window,uint key,byte alpha,uint flags);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
            int revealIn;
            public bool Showing;
            public bool Revealing {get{return revealIn>0;}}
            public void ShowOnTop(){SetLayeredWindowAttributes(Handle,0,0,2);revealIn=2;Show();Showing=true;SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0001|0x0002|0x0010|0x0040);}
            public void Conceal(){if(Showing){Hide();Showing=false;}}
            public void FrameDrawn(){if(revealIn>0&&--revealIn==0)SetLayeredWindowAttributes(Handle,0,255,2);}
        }

        void Run()
        {
            int failures=0;
            IntPtr game=IntPtr.Zero;
            var access=DesktopOverlayAccess.Shared;
            try
            {
                while(!stopping)
                {
                    // another window picked: the one before goes back first
                    if(game!=IntPtr.Zero&&game!=request.Window)PutBack(game);
                    game=request.Window;
                    if(!IsWindow(game))break;
                    if(!ForegroundProbe(game)||IsIconic(game))
                    {
                        access.SetStretch(this,false);
                        Thread.Sleep(20);
                        continue;
                    }
                    access.SetStretch(this,true);
                    if(!access.TryEnter(this)){Thread.Sleep(10);continue;}
                    try
                    {
                        try{if(!Session(game))break;}
                        finally
                        {
                            access.Leave(this);
                            access.SetStretch(this,false);
                        }
                        failures=0;
                    }
                    catch(Exception error)
                    {
                        if(stopping)break;
                        var problem=error as SharpDXException;
                        bool recoverable=problem!=null&&(problem.ResultCode==SharpDX.DXGI.ResultCode.AccessLost||problem.ResultCode==SharpDX.DXGI.ResultCode.DeviceRemoved||problem.ResultCode==SharpDX.DXGI.ResultCode.NotCurrentlyAvailable);
                        if(recoverable&&++failures<=60){Thread.Sleep(100);continue;}
                        var failed=Failed;if(failed!=null)failed(error is InvalidOperationException?error.Message:"Window stretch stopped: "+error.Message);
                        break;
                    }
                }
            }
            finally
            {
                try{PutBack(game);}catch(Exception){}
                access.Leave(this);
                access.SetStretch(this,false);
                stopping=true;
                var ended=Ended;if(ended!=null)ended();
            }
        }
        // One capture of the game's screen. False when the stretch is over (the window closed, or it was stopped).
        bool Session(IntPtr game)
        {
            if(!IsWindow(game))return false;
            var screen=Forms.Screen.FromHandle(game);var bounds=screen.Bounds;
            bool cursorApi=false,cursorHidden=false;
            try
            {
                cursorApi=MagInitialize();
                if(!cursorApi)throw new InvalidOperationException("Windows could not start its display tools for Window stretch.");
                // Like Vision, this overlay never has the focus, so Windows would treat its drawing as background work.
                using(new VisionTimer())
                using(var host=new StretchWindow())
                using(var pointer=new OverlayPointer())
                using(var cursorClip=new StretchClip())
                using(var factory=new Factory1())
                {
                    host.Bounds=bounds;
                    if(!SetWindowDisplayAffinity(host.Handle,0x11))throw new InvalidOperationException("Windows could not keep the stretch out of screen capture.");
                    Adapter1 adapter=null;Output output=null;
                    foreach(var candidate in factory.Adapters1)
                    {
                        foreach(var display in candidate.Outputs)
                        {
                            var r=display.Description.DesktopBounds;
                            if(r.Left==bounds.Left&&r.Top==bounds.Top&&r.Right==bounds.Right&&r.Bottom==bounds.Bottom){adapter=candidate;output=display;break;}
                            display.Dispose();
                        }
                        if(adapter!=null)break;
                        candidate.Dispose();
                    }
                    if(adapter==null)throw new InvalidOperationException("The game's screen could not be captured.");
                    int rotation=Math.Max(0,Math.Min(3,(int)output.Description.Rotation-1));
                    using(adapter)using(output)
                    using(var device=new Device(adapter,DeviceCreationFlags.BgraSupport))
                    using(var output1=output.QueryInterface<Output1>())
                    using(var capture=output1.DuplicateOutput(device))
                    using(var renderer=new StretchRenderer(device,factory,host.Handle,bounds.Width,bounds.Height,rotation))
                    {
                        bool haveFrame=false;double shapedFor=-1;int fights=0;
                        var reshape=Stopwatch.StartNew();var clipClock=Stopwatch.StartNew();
                        var screenCheck=Stopwatch.StartNew();
                        System.Drawing.Rectangle area=System.Drawing.Rectangle.Empty;
#if SNAPSHOT_EXE && !LUCENT_STABLE
                        var timing=new StretchTiming();
#endif
                        while(!stopping)
                        {
                            Forms.Application.DoEvents();
                            var wanted=request;
                            if(wanted.Window!=game)return true;          // another window was picked
                            if(!IsWindow(game))return false;             // the game closed
                            if(screenCheck.ElapsedMilliseconds>=200)
                            {
                                if(Forms.Screen.FromHandle(game).Bounds!=bounds)return true;
                                screenCheck.Restart();
                            }
                            bool front=ForegroundProbe(game)&&!IsIconic(game);
                            if(!front)return true; // Release the capture and cursor as soon as the game loses focus.
                            // the stretch's shape: at once when it is new (while the slider moves, at most every 120 ms), then kept while the game is in front
                            // (some games put their size back once; it is given again, at most twice a second). A game that keeps taking its own size back
                            // (fullscreen, or run as admin so Lucent may not move it) is told to the player instead of fought over.
                            if((shapedFor!=wanted.Stretch&&(shapedFor<0||reshape.ElapsedMilliseconds>120))||reshape.ElapsedMilliseconds>500)
                            {
                                bool changed=shapedFor!=wanted.Stretch;
                                var now=ClientOnScreen(game);int width=StretchShape.Width(bounds.Width,wanted.Stretch);
                                bool off=Math.Abs(now.Width-width)>2||Math.Abs(now.Height-bounds.Height)>2||now.Left!=bounds.Left+(bounds.Width-width)/2;
                                if(!shaped||off)
                                {
                                    Shape(game,bounds,wanted.Stretch);
                                    // The old frame used the previous crop.
                                    haveFrame=false;
                                }
                                fights=changed||!off?0:fights+1;
                                if(fights>=6)throw new InvalidOperationException("The game keeps its own size, so it was not stretched. Set it to Windowed in its video settings, then stretch it again.");
                                shapedFor=wanted.Stretch;reshape.Restart();
                            }
                            area=ClientOnScreen(game);
                            if(area.Width<16||area.Height<16)
                            {
                                // alt-tab: the desktop as it is, at once
                                // (the picture from before is dropped, so coming back never flashes an old frame first)
                                host.Conceal();pointer.Conceal();haveFrame=false;
                                if(cursorHidden&&MagShowSystemCursor(true))cursorHidden=false;
                                cursorClip.Dispose();
                                Thread.Sleep(15);
                                continue;
                            }
                            if(!cursorHidden)
                            {
                                if(!MagShowSystemCursor(false))
                                    throw new InvalidOperationException("Windows could not hide the pointer for Window stretch.");
                                cursorHidden=true;
                                haveFrame=false;
                                cursorClip.KeepInside(area);
                                clipClock.Restart();
                            }
                            else if(clipClock.ElapsedMilliseconds>200)
                            {
                                cursorClip.KeepInside(area);
                                clipClock.Restart();
                            }
                            if(host.Showing&&!host.Revealing)
                            {
                                pointer.SetStretchMap(area,bounds);
                                pointer.Follow();
                            }
                            OutputDuplicateFrameInformation info;SharpDX.DXGI.Resource resource;
                            var result=capture.TryAcquireNextFrame(host.Showing?6:0,out info,out resource);
                            bool fresh=false;
                            if(result!=SharpDX.DXGI.ResultCode.WaitTimeout)
                            {
                                result.CheckError();
                                try
                                {
                                    if(info.LastPresentTime!=0||!haveFrame){using(resource)using(var texture=resource.QueryInterface<Texture2D>())renderer.Capture(texture);haveFrame=fresh=true;
#if SNAPSHOT_EXE && !LUCENT_STABLE
                                        timing.Source(info.AccumulatedFrames);
#endif
                                    }
                                    else if(resource!=null)resource.Dispose();
                                }
                                finally{capture.ReleaseFrame();}
                            }
                            if(!haveFrame){Thread.Sleep(2);continue;}
                            if(!fresh&&host.Showing&&!host.Revealing)continue;
                            renderer.Present((area.Left-bounds.Left)/(float)bounds.Width,(area.Top-bounds.Top)/(float)bounds.Height,area.Width/(float)bounds.Width,area.Height/(float)bounds.Height);
                            Interlocked.Increment(ref FramesDrawn);
#if SNAPSHOT_EXE && !LUCENT_STABLE
                            timing.Submitted(bounds);
#endif
                            if(!host.Showing){host.ShowOnTop();pointer.Raise();}else host.FrameDrawn();
                        }
                        return false;
                    }
                }
            }
            finally
            {
                if(cursorHidden)MagShowSystemCursor(true);
                if(cursorApi)MagUninitialize();
            }
        }
    }

#if SNAPSHOT_EXE && !LUCENT_STABLE
    // Test builds only: how many of the desktop's frames the stretch keeps up with, each second.
    internal sealed class StretchTiming
    {
        static readonly System.Collections.Generic.Queue<string> recent=new System.Collections.Generic.Queue<string>();
        readonly Stopwatch clock=Stopwatch.StartNew();
        int source,submitted;
        public void Source(int frames){source+=Math.Max(1,frames);}
        public void Submitted(System.Drawing.Rectangle bounds)
        {
            submitted++;
            long ms=clock.ElapsedMilliseconds;if(ms<1000)return;
            string line=DateTime.Now.ToString("HH:mm:ss")+" "+bounds.Width+"x"+bounds.Height+" interval="+ms+"ms source="+source+" submitted="+submitted;
            source=submitted=0;clock.Restart();
            ThreadPool.QueueUserWorkItem(_=>{
                lock(recent)
                    try
                    {
                        recent.Enqueue(line);while(recent.Count>90)recent.Dequeue();
                        System.IO.File.WriteAllLines(System.IO.Path.Combine(StateStore.Folder,"stretch-timing.log"),recent.ToArray());
                    }
                    catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
            });
        }
    }
#endif
    // A window that can be stretched: one on the taskbar (visible, titled, not a tool window, not hidden by Windows).
    internal sealed class StretchTarget
    {
        public IntPtr Window;public string Title,Program,Path;public bool Game;
        // Keep the executable for matching only. Most games already supply their display name.
        internal static string CleanName(string name)
        {
            return System.Text.RegularExpressions.Regex.Replace((name??"").Trim(),
                @"(?:[-_ ](?:win(?:dows)?(?:[-_ ]?(?:32|64))?|x64)[-_ ]shipping|[-_]shipping)?(?:\.exe)?$","",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        }
        public string Label
        {
            get
            {
                string name=CleanName(Title);
                if(name.Length==0)name=CleanName(Program);
                return name.Length>48?name.Substring(0,47)+"…":name;
            }
        }
        public override string ToString(){return Label;}
    }
    internal static class StretchTargets
    {
        delegate bool EnumProc(IntPtr w,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w,uint cmd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr w,System.Text.StringBuilder text,int max);
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr w,int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out uint pid);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int attribute,out int value,int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,System.Text.StringBuilder name,ref int size);

        internal static string ProgramPath(uint pid)
        {
            IntPtr process=OpenProcess(0x1000,false,pid);if(process==IntPtr.Zero)return null;
            try{var name=new System.Text.StringBuilder(1024);int size=name.Capacity;return QueryFullProcessImageName(process,0,name,ref size)?name.ToString():null;}
            finally{CloseHandle(process);}
        }
        // The window as a target, or null when it is not one that can be stretched.
        internal static StretchTarget Describe(IntPtr w)
        {
            if(w==IntPtr.Zero||!IsWindowVisible(w)||GetWindow(w,4)!=IntPtr.Zero)return null;              // owned windows (dialogs) are not
            long ex=GetWindowLongPtr(w,-20).ToInt64();if((ex&0x80)!=0)return null;                       // tool windows are not
            int cloaked;if(DwmGetWindowAttribute(w,14,out cloaked,4)==0&&cloaked!=0)return null;          // hidden by Windows (other desktops, suspended apps)
            var text=new System.Text.StringBuilder(256);GetWindowText(w,text,text.Capacity);
            string title=text.ToString().Trim();if(title.Length==0)return null;
            uint pid;GetWindowThreadProcessId(w,out pid);
            if(pid==0||pid==(uint)Process.GetCurrentProcess().Id)return null;
            string path=ProgramPath(pid);
            string program=path!=null?System.IO.Path.GetFileNameWithoutExtension(path):null;
            if(program==null){try{using(var p=Process.GetProcessById((int)pid))program=p.ProcessName;}catch(Exception){return null;}}
            if(program.Equals("explorer",StringComparison.OrdinalIgnoreCase)&&title=="Program Manager")return null;
            if(program.Equals("TextInputHost",StringComparison.OrdinalIgnoreCase)||program.Equals("ApplicationFrameHost",StringComparison.OrdinalIgnoreCase)&&title=="Settings")return null;
            return new StretchTarget {Window=w,Title=title,Program=program,Path=path};
        }
        // The windows on the taskbar, front to back.
        internal static System.Collections.Generic.List<StretchTarget> List()
        {
            var found=new System.Collections.Generic.List<StretchTarget>();
            EnumWindows((w,data)=>{try{var target=Describe(w);if(target!=null)found.Add(target);}catch(Exception){}return true;},IntPtr.Zero);
            return found;
        }
        internal static IntPtr Front(){return GetForegroundWindow();}
        internal static uint ForegroundProcessId()
        {
            var window=Front();
            uint pid=0;
            if(window!=IntPtr.Zero)GetWindowThreadProcessId(window,out pid);
            return pid;
        }
    }

    // Draws one part of the captured screen (the game's window) over the whole screen.
    internal sealed class StretchRenderer : IDisposable
    {
        static readonly Lazy<byte[]> vertexCode=new Lazy<byte[]>(()=>DesktopOverlayShader.Compile(Source,"VS","vs_4_0"));
        static readonly Lazy<byte[]> pixelCode=new Lazy<byte[]>(()=>DesktopOverlayShader.Compile(Source,"Stretch","ps_4_0"));
        readonly Device device;readonly DeviceContext context;readonly SwapChain swap;
        readonly Texture2D current,backBuffer;readonly ShaderResourceView currentView;readonly RenderTargetView target;
        readonly VertexShader vertex;readonly PixelShader shader;readonly SamplerState sampler;readonly SharpDX.Direct3D11.Buffer parameters;
        readonly int width,height,rotation;
        readonly float[] coordinates=new float[8];
        public StretchRenderer(Device device,Factory1 factory,IntPtr window,int width,int height,int rotation)
        {
            this.device=device;context=device.ImmediateContext;this.width=width;this.height=height;this.rotation=rotation;
            int sourceWidth=rotation%2==1?height:width,sourceHeight=rotation%2==1?width:height;
            swap=new SwapChain(factory,device,new SwapChainDescription {BufferCount=2,ModeDescription=new ModeDescription(width,height,new Rational(0,1),Format.B8G8R8A8_UNorm),
                IsWindowed=true,OutputHandle=window,SampleDescription=new SampleDescription(1,0),Usage=Usage.RenderTargetOutput,SwapEffect=SwapEffect.Discard});
            factory.MakeWindowAssociation(window,WindowAssociationFlags.IgnoreAll);
            backBuffer=swap.GetBackBuffer<Texture2D>(0);target=new RenderTargetView(device,backBuffer);
            current=new Texture2D(device,new Texture2DDescription {Width=sourceWidth,Height=sourceHeight,MipLevels=1,ArraySize=1,Format=Format.B8G8R8A8_UNorm,SampleDescription=new SampleDescription(1,0),Usage=ResourceUsage.Default,BindFlags=BindFlags.ShaderResource});
            currentView=new ShaderResourceView(device,current);
            vertex=new VertexShader(device,vertexCode.Value);
            shader=new PixelShader(device,pixelCode.Value);
            sampler=new SamplerState(device,new SamplerStateDescription {Filter=Filter.MinMagMipLinear,AddressU=TextureAddressMode.Clamp,AddressV=TextureAddressMode.Clamp,AddressW=TextureAddressMode.Clamp,MaximumLod=float.MaxValue});
            parameters=new SharpDX.Direct3D11.Buffer(device,32,ResourceUsage.Default,BindFlags.ConstantBuffer,CpuAccessFlags.None,ResourceOptionFlags.None,0);
        }
        public void Capture(Texture2D source)
        {
            context.PixelShader.SetShaderResource(0,null);
            context.CopyResource(source,current);
        }
        // The window's part of the screen (as fractions of the screen) drawn over all of it; shown at once (not held for the screen's next refresh).
        public void Present(float x,float y,float w,float h)
        {
            coordinates[0]=x;coordinates[1]=y;coordinates[2]=w;coordinates[3]=h;coordinates[4]=rotation;
            context.UpdateSubresource(coordinates,parameters);
            context.InputAssembler.PrimitiveTopology=PrimitiveTopology.TriangleList;
            context.VertexShader.Set(vertex);
            context.PixelShader.SetConstantBuffer(0,parameters);context.PixelShader.SetSampler(0,sampler);
            context.OutputMerger.SetRenderTargets(target);context.Rasterizer.SetViewport(0,0,width,height);
            context.PixelShader.SetShaderResources(0,currentView);context.PixelShader.Set(shader);
            context.Draw(3,0);
            swap.Present(0,PresentFlags.None);
            context.PixelShader.SetShaderResource(0,null);
        }
        public void Dispose()
        {
            context.ClearState();
            parameters.Dispose();sampler.Dispose();shader.Dispose();vertex.Dispose();
            target.Dispose();backBuffer.Dispose();currentView.Dispose();current.Dispose();swap.Dispose();context.Dispose();
        }
        const string Source=@"
Texture2D screenFrame:register(t0);
SamplerState linearSampler:register(s0);
cbuffer Area:register(b0){float4 area;float4 turns;}
struct V {float4 position:SV_POSITION;float2 uv:TEXCOORD0;};
V VS(uint id:SV_VertexID){V o;o.uv=float2((id<<1)&2,id&2);o.position=float4(o.uv*float2(2,-2)+float2(-1,1),0,1);return o;}
float2 toSource(float2 d){
    int t=(int)(turns.x+.5);
    if(t==1)return float2(d.y,1-d.x);
    if(t==2)return float2(1-d.x,1-d.y);
    if(t==3)return float2(1-d.y,d.x);
    return d;
}
float4 Stretch(V input):SV_TARGET{
    float2 at=area.xy+input.uv*area.zw;
    return float4(screenFrame.SampleLevel(linearSampler,toSource(at),0).rgb,1);
}
";
    }
}
