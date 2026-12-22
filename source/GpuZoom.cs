using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using SharpDX;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Device = SharpDX.Direct3D11.Device;
using Forms = System.Windows.Forms;

namespace Lucent
{
    // What the overlay should show right now. Zoom of 1 with no shadow lift means nothing is drawn.
    internal sealed class ZoomRequest
    {
        public double Zoom=1;
        // Zoom around the pointer, so whatever is under it stays put and the real pointer stays accurate. Otherwise the middle of the screen.
        public bool Follow;
        // 0 to 1: how much the magnified picture is sharpened, since stretching pixels softens it.
        public double Sharpness;
        // Adaptive sharpening: the shader weighs it by the local contrast and by how far it is zoomed.
        public bool Adaptive;
        // Smart Night Vision: a shadow lift done per pixel on the GPU, which keeps bright areas from washing out.
        public double Lift,Black;
        public float[] Tint=new float[]{1,1,1};
        public bool HideCursor=true;
        // Sharper zoom: draw it here, with the sharpening shader, even when Windows could do the zooming.
        public bool Sharper;
        // Use the system compositor for centered zoom. No desktop duplication or
        // overlay presentation is needed unless a pixel shader is requested.
        internal bool UseNativeZoom(int monitors)
        {
            return monitors==1&&Zoom>1.001&&!Follow&&!Sharper&&
                Lift<=0;
        }
        internal bool Wanted {get{return Zoom>1.001||Lift>0;}}
    }

    // The values the shader uses for one drawn frame.
    internal sealed class ZoomLook
    {
        public float Zoom=1,FocusX=.5f,FocusY=.5f,Sharpen,Lift,Black;
        public bool Adaptive;
        public float[] Tint=new float[]{1,1,1};
    }

    // Desktop capture and zoom stay in GPU textures.
    // The display is being changed (a new resolution, a game taking the screen): not a failure, the capture is set up again in a moment.
    internal sealed class DisplayNotReady : InvalidOperationException
    {
        public DisplayNotReady(string message):base(message){}
    }
    internal sealed class DesktopGpuZoom : IDisposable
    {
        volatile bool stopping;
        volatile ZoomRequest request=new ZoomRequest();
        Thread worker;
        public event Action<string> Failed;
        // Test hooks. The real overlay is always on the primary display and always hidden from screen capture.
        internal Forms.Screen Target=Forms.Screen.PrimaryScreen;
        // The overlay follows the primary display: after a display change it is looked up again, instead of staying with the display as it was.
        readonly Forms.Screen firstTarget;
        public DesktopGpuZoom(){firstTarget=Target;}
        Forms.Screen Live(){return ReferenceEquals(Target,firstTarget)||ReferenceEquals(Target,followed)?Forms.Screen.PrimaryScreen:Target;}
        Forms.Screen followed;
        internal bool AllowCapture;
        internal IntPtr OverlayHandle;
        internal long FramesDrawn;
        bool useComposition=true,preferGraphicsCapture;
        DateTime retryGraphicsAfter;
        void ResetCapture()
        {
            preferGraphicsCapture=false;
            retryGraphicsAfter=DateTime.UtcNow.AddMinutes(1);
        }
        // Test hook: read these screen pixels back from each finished frame, before it is shown.
        internal int[][] SamplePoints;
        internal volatile int[][] Sampled;
        public void Apply(double zoomFactor){Apply(new ZoomRequest {Zoom=zoomFactor});}
        public void Apply(ZoomRequest next)
        {
            request=next;
            if(worker!=null)return;
            worker=new Thread(Run) {IsBackground=true,Name="Lucent Vision",Priority=ThreadPriority.AboveNormal};
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }
        public void Dispose()
        {
            stopping=true;
            if(worker!=null&&worker!=Thread.CurrentThread)worker.Join(2500);
        }
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
        // Keep the source window contributing to desktop composition. At 255 a
        // full-screen layered window can completely occlude the game underneath.
        internal const byte VisionOpacity=254;
        internal static byte RevealOpacity(double elapsed)
        {
            double t=Math.Max(0,Math.Min(1,elapsed/.16));
            return (byte)Math.Round(VisionOpacity*t*t*(3-2*t));
        }
        sealed class DisplayWindow : Forms.Form
        {
            public DisplayWindow()
            {
                FormBorderStyle=Forms.FormBorderStyle.None;
                StartPosition=Forms.FormStartPosition.Manual;
                AutoScaleMode=Forms.AutoScaleMode.None;
                ShowInTaskbar=false;TopMost=true;
                // Until the first pictures are drawn into it, the window would show its plain background, which was a white flash.
                BackColor=System.Drawing.Color.Black;
                SetStyle(Forms.ControlStyles.AllPaintingInWmPaint|Forms.ControlStyles.Opaque|Forms.ControlStyles.UserPaint,true);
            }
            protected override void OnPaintBackground(Forms.PaintEventArgs e){}
            protected override void OnPaint(Forms.PaintEventArgs e){}
            int warmup;
            readonly Stopwatch fade=new Stopwatch();
            byte alpha;
            public bool Revealing {get{return alpha<VisionOpacity;}}
            public void FrameDrawn()
            {
                if(!Revealing)return;
                if(warmup>0)
                {
                    if(--warmup>0)return;
                    fade.Restart();
                }
                byte next=RevealOpacity(fade.Elapsed.TotalSeconds);
                if(next!=alpha&&!SetLayeredWindowAttributes(Handle,0,next,2))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                alpha=next;
                if(!Revealing)fade.Stop();
            }
            protected override bool ShowWithoutActivation {get{return true;}}
            // No activation (0x08000000), layered (0x80000), tool window (0x80) and transparent (0x20). Without the layered bit the transparent
            // bit does not let the mouse through, and the overlay swallowed every click and key aimed at whatever was under it.
            protected override Forms.CreateParams CreateParams
            {
                get {var cp=base.CreateParams;cp.ExStyle|=0x080800A0;return cp;}
            }
            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                // A layered window is only shown once it has been given its opacity.
                SetLayeredWindowAttributes(Handle,0,0,2);
            }
            // Whatever the pointer is over, it is never over the overlay.
            protected override void WndProc(ref Forms.Message m)
            {
                if(m.Msg==0x0084){m.Result=(IntPtr)(-1);return;}
                base.WndProc(ref m);
            }
            [DllImport("user32.dll",SetLastError=true)]
            static extern bool SetLayeredWindowAttributes(IntPtr window,uint key,byte alpha,uint flags);
            [DllImport("user32.dll")]
            static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
            // Shown without activation, a window can end up beneath another topmost window. This puts the overlay on top of them all,
            // without moving, resizing or activating anything.
            public void ShowOnTop()
            {
                alpha=0;warmup=3;fade.Reset();
                SetLayeredWindowAttributes(Handle,0,0,2);
                Show();
                SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0001|0x0002|0x0010|0x0040);
            }
        }
        [DllImport("Magnification.dll")] static extern bool MagInitialize();
        [DllImport("Magnification.dll")] static extern bool MagShowSystemCursor(bool show);
        [DllImport("Magnification.dll")] static extern bool MagUninitialize();

        // A display change, a game taking the screen or a lock screen makes Windows end the capture. Those are not failures:
        // the capture is simply set up again, and only a problem that keeps coming back stops the zoom.
        static bool Recoverable(Exception error)
        {
            if(error is DisplayNotReady)return true;
            var problem=error as SharpDXException;
            if(problem==null)return false;
            var code=problem.ResultCode;
            return code==SharpDX.DXGI.ResultCode.AccessLost||code==SharpDX.DXGI.ResultCode.DeviceRemoved||code==SharpDX.DXGI.ResultCode.DeviceReset||code==SharpDX.DXGI.ResultCode.NotCurrentlyAvailable||code==SharpDX.DXGI.ResultCode.SessionDisconnected;
        }
        // Zoom eases toward its target, about a fifth of a second to settle, instead of jumping.
        internal static double Approach(double shown,double target,double seconds)
        {
            double next=shown+(target-shown)*(1-Math.Exp(-seconds/.055));
            return Math.Abs(target-next)<.004?target:next;
        }
        void Run()
        {
            int failures=0;
            while(!stopping)
            {
                var access=DesktopOverlayAccess.Shared;
                if(!request.Wanted||!access.TryEnter(this)){Thread.Sleep(16);continue;}
                try
                {
                    try{Session();}
                    catch(Exception){if(!preferGraphicsCapture)throw;ResetCapture();}
                    finally{access.Leave(this);}
                    if(stopping)break;
                    // The display layout changed; capture the new one.
                    failures=0;
                    Thread.Sleep(60);
                }
                catch(Exception error)
                {
                    if(stopping)break;
                    if(Recoverable(error)&&++failures<=60){Thread.Sleep(100);continue;}
                    if(Failed!=null)Failed("GPU display effect stopped: "+error.Message);
                    break;
                }
            }
        }
        void Session()
        {
            bool cursorApi=false,cursorHidden=false;
            VisionTimer timer=null;
            try
            {
                // The color effect that is on the display is read every frame, which needs the display tools running whether or not the pointer is hidden.
                cursorApi=MagInitialize();
                if(!cursorApi)throw new InvalidOperationException("Windows could not start its display tools for zoom.");
                using(var host=new DisplayWindow())
                using(var drawnPointer=new OverlayPointer())
                using(var factory=new Factory1())
                {
                    if(ReferenceEquals(Target,firstTarget)||ReferenceEquals(Target,followed)){followed=Forms.Screen.PrimaryScreen;Target=followed;}
                    var bounds=Target.Bounds;
                    host.Bounds=bounds;
                    OverlayHandle=host.Handle;
                    if(!AllowCapture&&!SetWindowDisplayAffinity(host.Handle,0x11))
                        throw new InvalidOperationException("Windows could not exclude the GPU overlay from desktop capture.");
                    Adapter1 adapter=null;
                    Output output=null;
                    foreach(var candidate in factory.Adapters1)
                    {
                        foreach(var display in candidate.Outputs)
                        {
                            var rectangle=display.Description.DesktopBounds;
                            if(rectangle.Left==bounds.Left&&rectangle.Top==bounds.Top&&rectangle.Right==bounds.Right&&rectangle.Bottom==bounds.Bottom)
                            {adapter=candidate;output=display;break;}
                            display.Dispose();
                        }
                        if(adapter!=null)break;
                        candidate.Dispose();
                    }
                    if(adapter==null)throw new DisplayNotReady("The primary display is unavailable for GPU capture.");
                    // A display turned on its side is captured in its own native orientation, so the picture is turned the other way when drawn.
                    int rotation=Math.Max(0,Math.Min(3,(int)output.Description.Rotation-1));
                    using(adapter)
                    using(output)
                    using(var device=new Device(adapter,DeviceCreationFlags.BgraSupport))
                    using(var output1=output.QueryInterface<Output1>())
                    using(var stream=preferGraphicsCapture?new VisionCapture(device,bounds):null)
                    using(var capture=stream==null?output1.DuplicateOutput(device):null)
                    using(var renderer=new ZoomRenderer(device,factory,host.Handle,bounds.Width,bounds.Height,stream==null?rotation:0,useComposition))
                    {
                        var health=new VisionCaptureHealth();
                        bool visible=false,haveFrame=false;
                        ZoomRequest presented=null;
                        double shown=1;
                        var clock=Stopwatch.StartNew();
                        long nextBoundsCheck=0,previousDrawMs=0;
                        double last=clock.Elapsed.TotalSeconds;
                        var look=new ZoomLook();
                        var matrix=new float[25];
#if SNAPSHOT_EXE && !LUCENT_STABLE
                        var timing=new VisionTiming();
#endif
                        while(!stopping)
                        {
                            Forms.Application.DoEvents();
                            if(DesktopOverlayAccess.Shared.StretchActive)return;
                            if(clock.ElapsedMilliseconds>=nextBoundsCheck)
                            {
                                if(Live().Bounds!=bounds)return;
                                nextBoundsCheck=clock.ElapsedMilliseconds+250;
                            }
                            var wanted=request;
                            double now=clock.Elapsed.TotalSeconds,elapsed=Math.Min(.1,now-last);
                            last=now;
                            double target=Math.Max(1,Math.Min(4,wanted.Zoom));
                            shown=Approach(shown,target,elapsed);
                            bool zoomedIn=shown>1.001;
                            if(!zoomedIn&&!wanted.Wanted)
                            {
                                if(stream!=null){preferGraphicsCapture=false;return;}
                                if(visible)
                                {
                                    host.Hide();visible=false;haveFrame=false;health=new VisionCaptureHealth();
#if SNAPSHOT_EXE && !LUCENT_STABLE
                                    timing=new VisionTiming();
#endif
                                }
                                drawnPointer.Conceal();
                                if(timer!=null){timer.Dispose();timer=null;}
                                if(cursorHidden&&MagShowSystemCursor(true))cursorHidden=false;
                                Thread.Sleep(16);
                                continue;
                            }
                            // Keep the Windows cursor out of the captured frame. When this mode shows a pointer,
                            // draw it at the current position above the overlay once the first frame is ready.
                            if(timer==null)timer=new VisionTimer();
                            bool ownPointer=!zoomedIn||wanted.Follow||!wanted.HideCursor;
                            if(!cursorHidden)
                            {
                                if(!MagShowSystemCursor(false))
                                    throw new InvalidOperationException("Windows could not hide the pointer for zoom.");
                                cursorHidden=true;haveFrame=false;
                            }
                            if(ownPointer&&visible)drawnPointer.Follow();else drawnPointer.Conceal();
                            // While nothing moves (no easing zoom, no pointer-following, the same settings) the overlay is only drawn again when the desktop
                            // gives a new picture, and the wait for it is short so the pointer stays smooth. It used to draw the whole screen again at every
                            // refresh (300 times a second on a fast screen) even when nothing had changed.
                            bool changing=!visible||host.Revealing||renderer.Pending||Math.Abs(shown-target)>0||wanted.Follow||!ReferenceEquals(wanted,presented);
                            bool fresh=false;
                            int timeout=changing?2:4;
                            // Capture paces steady frames. During easing, wait briefly for a new frame
                            // rather than spinning on an unchanged desktop with unsynced presentation.
#if SNAPSHOT_EXE && !LUCENT_STABLE
                            long tick=Stopwatch.GetTimestamp();
#endif
                            if(stream!=null)
                            {
                                fresh=stream.Acquire(timeout,bounds);
#if SNAPSHOT_EXE && !LUCENT_STABLE
                                timing.Acquired(tick,fresh?1:0,renderer,wanted,bounds,true);
#endif
                                if(fresh){stream.CopyTo(renderer);haveFrame=true;}
                                else if(!haveFrame&&clock.ElapsedMilliseconds>1500){ResetCapture();return;}
                            }
                            else
                            {
                                OutputDuplicateFrameInformation info;
                                SharpDX.DXGI.Resource resource;
                                var result=capture.TryAcquireNextFrame(timeout,out info,out resource);
#if SNAPSHOT_EXE && !LUCENT_STABLE
                                timing.Acquired(tick,result.Success&&haveFrame?info.AccumulatedFrames:0,renderer,wanted,bounds,false);
#endif
                                if(result!=SharpDX.DXGI.ResultCode.WaitTimeout)
                                {
                                    result.CheckError();
                                    try
                                    {
                                        // A frame that only moved the pointer has no new picture (LastPresentTime is zero).
                                        if(info.LastPresentTime!=0||!haveFrame)
                                        {
                                            using(resource)using(var texture=resource.QueryInterface<Texture2D>())renderer.Capture(texture);
                                            haveFrame=true;fresh=true;
                                        }
                                        else if(resource!=null)resource.Dispose();
                                    }
                                    finally{capture.ReleaseFrame();}
                                }
                                bool captureBehind=health.Observe(clock.ElapsedMilliseconds,fresh?info.AccumulatedFrames:0,previousDrawMs);
                                previousDrawMs=0;
                                if(captureBehind&&!renderer.Pending&&DateTime.UtcNow>=retryGraphicsAfter)
                                {
                                    preferGraphicsCapture=true;
                                    return;
                                }
                            }
                            if(!haveFrame){Thread.Sleep(2);continue;}
                            if(!fresh&&!changing)continue;
                            presented=wanted;
                            if(!NativeEffects.MagGetFullscreenColorEffect(matrix))
                                throw new InvalidOperationException("Windows could not read the active display colors.");
                            look.Zoom=(float)shown;
                            look.Sharpen=(float)Math.Max(0,Math.Min(1,wanted.Sharpness));look.Adaptive=wanted.Adaptive;
                            look.Lift=(float)Math.Max(0,Math.Min(1,wanted.Lift));
                            look.Black=(float)Math.Max(0,Math.Min(1,wanted.Black));
                            look.Tint=wanted.Tint;
                            if(wanted.Follow)
                            {
                                var pointer=Forms.Cursor.Position;
                                look.FocusX=(float)Math.Max(0,Math.Min(1,(pointer.X-bounds.Left)/(double)bounds.Width));
                                look.FocusY=(float)Math.Max(0,Math.Min(1,(pointer.Y-bounds.Top)/(double)bounds.Height));
                            }
                            else look.FocusX=look.FocusY=.5f;
                            renderer.SampleSpots=SamplePoints;
#if SNAPSHOT_EXE && !LUCENT_STABLE
                            timing.ReadyToDraw();
#endif
                            long beforeDraw=clock.ElapsedMilliseconds;
                            try{renderer.Present(look,matrix);}
                            catch(COMException)
                            {
                                // Rebuild with a fresh HWND if the compositor rejected a surface update.
                                if(!renderer.UsesComposition)throw;
                                useComposition=false;
                                return;
                            }
                            catch(SharpDXException error)
                            {
                                if(!renderer.UsesComposition||Recoverable(error))throw;
                                useComposition=false;
                                return;
                            }
                            previousDrawMs=clock.ElapsedMilliseconds-beforeDraw;
#if SNAPSHOT_EXE && !LUCENT_STABLE
                            timing.Submitted(renderer.PublishStarted,renderer.Pending);
#endif
                            if(renderer.Pending)continue;
                            if(SamplePoints!=null)Sampled=renderer.Sampled;
                            Interlocked.Increment(ref FramesDrawn);
                            if(!visible){host.ShowOnTop();visible=true;drawnPointer.Raise();}
                            else if(host.Revealing)host.FrameDrawn();
                        }
                    }
                }
            }
            finally
            {
                if(cursorHidden)MagShowSystemCursor(true);
                if(cursorApi)MagUninitialize();
                if(timer!=null)timer.Dispose();
            }
        }
    }

#if SNAPSHOT_EXE && !LUCENT_STABLE
    // Snapshot-only timing counters. No pixels, window names, or game identifiers.
    internal sealed class VisionTiming
    {
        long start,acquired,wait,draw,peak,ready,prepare,publish;
        bool zoom;
        long longest;
        int source,submitted,busy,lastPresent=-1;
        static long lastToggle;
        static volatile bool crosshair;
        internal static bool Crosshair
        {
            set {crosshair=value;Interlocked.Exchange(ref lastToggle,Stopwatch.GetTimestamp());}
        }
        static readonly System.Collections.Generic.Queue<string> recent=new System.Collections.Generic.Queue<string>();
        static int writing;
        public void Acquired(long tick,int count,ZoomRenderer renderer,ZoomRequest look,System.Drawing.Rectangle bounds,bool graphics)
        {
            long now=Stopwatch.GetTimestamp();
            acquired=now;
            if(start==0||tick-start>Stopwatch.Frequency*3){start=tick;wait=draw=peak=prepare=publish=source=submitted=0;lastPresent=-1;}
            zoom|=look.Zoom>1;
            longest=Math.Max(longest,now-tick);
            wait+=now-tick;
            source+=count;
            if(now-start<Stopwatch.Frequency)return;
            int present=renderer.PresentCounter();
            int delta=lastPresent>=0&&present>=lastPresent?present-lastPresent:-1;
            var line=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0:HH:mm:ss} {1}x{2} {3} interval={4:F0}ms source={5} submitted={6} presentDelta={7} wait={8:F1}ms draw={9:F1}ms maxDraw={10:F1}ms",
                DateTime.Now,bounds.Width,bounds.Height,zoom?"Zoom":"Night",
                (now-start)*1000.0/Stopwatch.Frequency,source,submitted,delta,wait*1000.0/Stopwatch.Frequency,
                draw*1000.0/Stopwatch.Frequency,peak*1000.0/Stopwatch.Frequency);
            line+=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                " prepare={0:F1}ms render={1:F1}ms publish={2:F1}ms {3}",
                prepare*1000.0/Stopwatch.Frequency,(draw-prepare-publish)*1000.0/Stopwatch.Frequency,
                publish*1000.0/Stopwatch.Frequency,present==-2?"DirectComposition":"DXGI");
            line+=string.Format(System.Globalization.CultureInfo.InvariantCulture," capture={0} maxWait={1:F1}ms",graphics?"WGC":"Duplication",longest*1000.0/Stopwatch.Frequency);
            long toggle=Interlocked.Read(ref lastToggle);
            line+=" path="+renderer.OutputPath+" busy="+busy+" crosshair="+crosshair+
                " toggleAgeMs="+(toggle==0?-1:Math.Max(0,now-toggle)*1000/Stopwatch.Frequency);
            busy=0;zoom=false;longest=0;
            lastPresent=present;start=now;wait=draw=peak=prepare=publish=source=submitted=0;
            lock(recent){recent.Enqueue(line);while(recent.Count>90)recent.Dequeue();}
            if(Interlocked.Exchange(ref writing,1)==0)ThreadPool.QueueUserWorkItem(_=>{
                try{
                    string[] lines;lock(recent)lines=recent.ToArray();
                    System.IO.File.WriteAllLines(System.IO.Path.Combine(StateStore.Folder,"vision-timing.log"),lines);
                }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
                finally{Interlocked.Exchange(ref writing,0);}
            });
        }
        public void ReadyToDraw(){ready=Stopwatch.GetTimestamp();}
        public void Submitted(long handoff,bool pending)
        {
            long now=Stopwatch.GetTimestamp(),elapsed=now-acquired;
            prepare+=ready-acquired;publish+=now-handoff;
            draw+=elapsed;peak=Math.Max(peak,elapsed);
            if(pending)busy++;else submitted++;
        }
    }
#endif
    // Keep the existing visual on screen while changing its backing store.
    internal sealed class VisionSurface : IDisposable
    {
        [DllImport("dcomp.dll",PreserveSig=false)]
        static extern void DCompositionCreateDevice(IntPtr dxgi,ref Guid iid,out IDevice device);
        [ComImport,Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            void Commit();
            void WaitForCommitCompletion();
            void GetFrameStatistics(IntPtr statistics);
            void CreateTargetForHwnd(IntPtr hwnd,int topmost,out ITarget target);
            void CreateVisual(out IVisual visual);
            void CreateSurface(int width,int height,Format format,int alphaMode,out ISurface surface);
        }
        [ComImport,Guid("eacdd04c-117e-4e17-88f4-d1b12b0e3d89"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITarget {void SetRoot(IVisual root);}
        [ComImport,Guid("4d93059d-097b-4651-9a60-f0f25116e2f3"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVisual
        {
            // Slots preceding SetContent in IDCompositionVisual (dcomp.h).
            void OffsetX1();void OffsetX2();void OffsetY1();void OffsetY2();
            void Transform1();void Transform2();void TransformParent();void Effect();
            void Interpolation();void BorderMode();void Clip1();void Clip2();
            void SetContent(IntPtr content);
        }
        [StructLayout(LayoutKind.Sequential)]struct Offset { public int X,Y; }
        [ComImport,Guid("BB8A4953-2C99-4F5A-96F5-4819027FA3AC"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISurface
        {
            void BeginDraw(IntPtr rect,ref Guid iid,out IntPtr texture,out Offset point);
            void EndDraw();
        }
        IDevice compositor;
        ITarget target;
        IVisual visual;
        ISurface surface;
        SwapChain1 chain;
        Texture2D buffer;
        bool attached,attempted;
        int slow;
        long lastSuccess;
        internal bool Buffered {get{return attached;}}
        void UseSurface()
        {
            IntPtr content=Marshal.GetIUnknownForObject(surface);
            try{visual.SetContent(content);}
            finally{Marshal.Release(content);}
        }
        void ReleaseChain()
        {
            if(buffer!=null){buffer.Dispose();buffer=null;}
            if(chain!=null){chain.Dispose();chain=null;}
            attached=false;
        }
        void CreateChain(Device gpu,Factory1 factory,int width,int height)
        {
            attempted=true;
            var desc=new SwapChainDescription1{
                Width=width,Height=height,Format=Format.B8G8R8A8_UNorm,
                SampleDescription=new SampleDescription(1,0),Usage=Usage.RenderTargetOutput,
                BufferCount=2,Scaling=Scaling.Stretch,SwapEffect=SwapEffect.FlipSequential,
                AlphaMode=SharpDX.DXGI.AlphaMode.Ignore
            };
            using(var modern=factory.QueryInterface<Factory2>())
                chain=new SwapChain1(modern,gpu,ref desc,null);
            buffer=chain.GetBackBuffer<Texture2D>(0);
            lastSuccess=Stopwatch.GetTimestamp();
        }
        static readonly Guid surfaceId=typeof(Surface).GUID;
        internal VisionSurface(Device gpu,IntPtr window,int width,int height)
        {
            try
            {
                var iid=typeof(IDevice).GUID;
                using(var dxgi=gpu.QueryInterface<SharpDX.DXGI.Device>())
                    DCompositionCreateDevice(dxgi.NativePointer,ref iid,out compositor);
                compositor.CreateTargetForHwnd(window,1,out target);
                compositor.CreateVisual(out visual);
                compositor.CreateSurface(width,height,Format.B8G8R8A8_UNorm,3,out surface);
                UseSurface();
                target.SetRoot(visual);
            }
            catch{Dispose();throw;}
        }
        internal bool Publish(Device gpu,Factory1 factory,DeviceContext context,Texture2D frame,bool night)
        {
            long start=Stopwatch.GetTimestamp();
            // Some drivers serialize every surface update behind the game's GPU
            // work. Switch once after sustained stalls, without hiding the window.
            if(chain!=null||(!attempted&&night&&slow>=8))
            {
                try
                {
                    if(chain==null)CreateChain(gpu,factory,frame.Description.Width,frame.Description.Height);
                    context.CopyResource(frame,buffer);
                    Result result;
                    try{result=chain.Present(0,PresentFlags.DoNotWait);}
                    catch(SharpDXException ex){result=ex.ResultCode;}
                    if(result==SharpDX.DXGI.ResultCode.WasStillDrawing&&
                        Stopwatch.GetTimestamp()-lastSuccess<Stopwatch.Frequency/8)return false;
                    result.CheckError();
                    if(!attached)
                    {
                        visual.SetContent(chain.NativePointer);
                        compositor.Commit();
                        attached=true;
                    }
                    lastSuccess=Stopwatch.GetTimestamp();
                    return true;
                }
                catch(SharpDXException){UseSurface();ReleaseChain();}
                catch(COMException){UseSurface();ReleaseChain();}
            }
            IntPtr pointer;Offset offset;var iid=surfaceId;
            surface.BeginDraw(IntPtr.Zero,ref iid,out pointer,out offset);
            try
            {
                using(var update=new Surface(pointer))
                using(var destination=update.QueryInterface<Texture2D>())
                    context.CopySubresourceRegion(frame,0,null,destination,0,offset.X,offset.Y,0);
            }
            finally{surface.EndDraw();}
            compositor.Commit();
            slow=night&&Stopwatch.GetTimestamp()-start>Stopwatch.Frequency/90?slow+1:0;
            return true;
        }
        public void Dispose()
        {
            if(target!=null){Marshal.ReleaseComObject(target);target=null;}
            if(visual!=null){Marshal.ReleaseComObject(visual);visual=null;}
            ReleaseChain();
            if(surface!=null){Marshal.ReleaseComObject(surface);surface=null;}
            if(compositor!=null){Marshal.ReleaseComObject(compositor);compositor=null;}
        }
    }

    internal sealed class ZoomRenderer : IDisposable
    {
        static readonly Lazy<byte[]> vertexCode=new Lazy<byte[]>(()=>DesktopOverlayShader.Compile(Shader,"VS","vs_4_0"));
        static readonly Lazy<byte[]> pixelCode=new Lazy<byte[]>(()=>DesktopOverlayShader.Compile(Shader,"Zoom","ps_4_0"));
        readonly Device device;
        readonly DeviceContext context;
        readonly VisionSurface composition;
        readonly Factory1 displayFactory;
        internal bool Pending {get;private set;}
        internal string OutputPath {get{return composition==null?"window":composition.Buffered?"flip":"surface";}}
        internal bool UsesComposition{get{return composition!=null;}}
        readonly SwapChain swap;
        readonly bool flip;
#if SNAPSHOT_EXE && !LUCENT_STABLE
        internal long PublishStarted;
        internal int PresentCounter()
        {
            if(composition!=null)return -2;
            if(flip)try{return swap.FrameStatistics.PresentCount;}catch(SharpDXException){}
            return -1;
        }
#endif
        readonly Texture2D current;
        readonly ShaderResourceView currentView;
        readonly RenderTargetView target;
        readonly VertexShader vertex;
        readonly PixelShader zoomShader;
        readonly SamplerState sampler;
        readonly SharpDX.Direct3D11.Buffer parameters;
        readonly int width,height,rotation;
        float[] colorMatrix,correction;
        readonly float[] values=new float[40];
        Texture2D offscreen,backBuffer,staging;
        RenderTargetView offscreenTarget;
        internal int[][] SampleSpots,Sampled;

        // With a window the renderer presents to it. With IntPtr.Zero it only draws to a texture it owns, which is how it is tested.
        public ZoomRenderer(Device device,Factory1 factory,IntPtr window,int width,int height):this(device,factory,window,width,height,0){}
        // width and height are the desktop picture as it appears. rotation is 0 to 3 quarter turns (90 degrees each, clockwise) that the display is turned,
        // in which case the captured picture is height wide and width tall.
        public ZoomRenderer(Device device,Factory1 factory,IntPtr window,int width,int height,int rotation,bool useComposition=true)
        {
            this.device=device;displayFactory=factory;context=device.ImmediateContext;
            this.width=width;this.height=height;this.rotation=rotation;
            int sourceWidth=rotation%2==1?height:width,sourceHeight=rotation%2==1?width:height;
            if(window!=IntPtr.Zero&&useComposition)
            {
                try{composition=new VisionSurface(device,window,width,height);}
                catch(COMException){}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
            }
            if(window!=IntPtr.Zero&&composition==null)
            {
                using(var queue=device.QueryInterface<SharpDX.DXGI.Device1>())queue.MaximumFrameLatency=1;
                // Let DWM consume the newest buffer directly, without copying each
                // frame into a second window surface. Keep the legacy path for older drivers.
                var description=new SwapChainDescription {
                    BufferCount=2,ModeDescription=new ModeDescription(width,height,new Rational(0,1),Format.B8G8R8A8_UNorm),
                    IsWindowed=true,OutputHandle=window,SampleDescription=new SampleDescription(1,0),
                    Usage=Usage.RenderTargetOutput,SwapEffect=SwapEffect.FlipDiscard
                };
                try{swap=new SwapChain(factory,device,description);flip=true;}
                catch(SharpDXException){
                    description.SwapEffect=SwapEffect.Discard;
                    swap=new SwapChain(factory,device,description);
                }
                factory.MakeWindowAssociation(window,WindowAssociationFlags.IgnoreAll);
                backBuffer=swap.GetBackBuffer<Texture2D>(0);
                target=new RenderTargetView(device,backBuffer);
            }
            current=Texture(sourceWidth,sourceHeight,Format.B8G8R8A8_UNorm,BindFlags.ShaderResource);
            currentView=new ShaderResourceView(device,current);
            vertex=new VertexShader(device,vertexCode.Value);
            zoomShader=new PixelShader(device,pixelCode.Value);
            sampler=new SamplerState(device,new SamplerStateDescription {
                Filter=Filter.MinMagMipLinear,AddressU=TextureAddressMode.Clamp,AddressV=TextureAddressMode.Clamp,
                AddressW=TextureAddressMode.Clamp,MaximumLod=float.MaxValue
            });
            parameters=new SharpDX.Direct3D11.Buffer(device,160,ResourceUsage.Default,BindFlags.ConstantBuffer,CpuAccessFlags.None,ResourceOptionFlags.None,0);
        }
        Texture2D Texture(int w,int h,Format format,BindFlags bind)
        {
            return new Texture2D(device,new Texture2DDescription {Width=w,Height=h,MipLevels=1,ArraySize=1,
                Format=format,SampleDescription=new SampleDescription(1,0),Usage=ResourceUsage.Default,BindFlags=bind});
        }
        // Keeps the newest desktop picture. It is drawn again each frame, so easing and pointer-following do not wait for the screen to change.
        public void Capture(Texture2D source)
        {
            var size=source.Description;var expected=current.Description;
            if(size.Width!=expected.Width||size.Height!=expected.Height)throw new InvalidOperationException("The captured picture ("+size.Width+" x "+size.Height+") is not the size of the display ("+expected.Width+" x "+expected.Height+").");
            context.PixelShader.SetShaderResource(0,null);
            context.CopyResource(source,current);
        }
        public void Render(Texture2D source,float zoom,float[] activeColors)
        {
            Capture(source);
            Present(new ZoomLook {Zoom=zoom},activeColors);
        }
        public void Present(ZoomLook look,float[] activeColors)
        {
            if(composition!=null)
            {
                var frame=RenderOffscreen(look,activeColors);
                if(SampleSpots!=null)Sample(frame);
#if SNAPSHOT_EXE && !LUCENT_STABLE
                PublishStarted=Stopwatch.GetTimestamp();
#endif
                Pending=!composition.Publish(device,displayFactory,context,frame,look.Lift>0);
                return;
            }
            Draw(look,activeColors,target);
            if(SampleSpots!=null&&backBuffer!=null)Sample(backBuffer);
            // Desktop duplication already waits for fresh content. Another vblank here
            // can leave a newly captured frame waiting behind the previous one.
#if SNAPSHOT_EXE && !LUCENT_STABLE
            PublishStarted=Stopwatch.GetTimestamp();
#endif
            if(swap!=null)swap.Present(0,PresentFlags.None);
            context.PixelShader.SetShaderResource(0,null);
        }
        // Reads a few pixels of the frame just drawn, which is how the real overlay is checked while it stays hidden from screen capture.
        void Sample(Texture2D drawn)
        {
            if(staging==null)staging=new Texture2D(device,new Texture2DDescription{Width=width,Height=height,MipLevels=1,ArraySize=1,Format=Format.B8G8R8A8_UNorm,SampleDescription=new SampleDescription(1,0),Usage=ResourceUsage.Staging,CpuAccessFlags=CpuAccessFlags.Read,BindFlags=BindFlags.None});
            context.CopyResource(drawn,staging);
            DataStream stream;var box=context.MapSubresource(staging,0,MapMode.Read,SharpDX.Direct3D11.MapFlags.None,out stream);
            var read=new int[SampleSpots.Length][];
            for(int i=0;i<read.Length;i++)
            {
                var px=new byte[4];stream.Position=(long)SampleSpots[i][1]*box.RowPitch+SampleSpots[i][0]*4L;stream.Read(px,0,4);
                read[i]=new int[]{px[2],px[1],px[0]};
            }
            context.UnmapSubresource(staging,0);stream.Dispose();
            Sampled=read;
        }
        // Draws one frame into a texture instead of the window.
        internal Texture2D RenderOffscreen(ZoomLook look,float[] activeColors)
        {
            if(offscreen==null)
            {
                offscreen=Texture(width,height,Format.B8G8R8A8_UNorm,BindFlags.RenderTarget|BindFlags.ShaderResource);
                offscreenTarget=new RenderTargetView(device,offscreen);
            }
            Draw(look,activeColors,offscreenTarget);
            context.PixelShader.SetShaderResource(0,null);
            return offscreen;
        }
        void Draw(ZoomLook look,float[] activeColors,RenderTargetView view)
        {
            if(!ColorMath.Equal(colorMatrix,activeColors))
            {
                colorMatrix=(float[])activeColors.Clone();
                correction=ZoomColorCompensation.Build(colorMatrix);
                values[39]=ColorMath.Equal(colorMatrix,ColorMath.Identity())?1f:0f;
            }
            values[0]=1f/width;values[1]=1f/height;values[2]=look.Sharpen;values[3]=look.Zoom;
            Array.Copy(correction,0,values,4,correction.Length);
            values[28]=look.FocusX;values[29]=look.FocusY;values[30]=look.Lift;values[31]=look.Black;
            values[32]=look.Tint[0];values[33]=look.Tint[1];values[34]=look.Tint[2];values[35]=rotation;
            values[38]=look.Adaptive?1f:0f;
            context.UpdateSubresource(values,parameters);
            context.InputAssembler.PrimitiveTopology=PrimitiveTopology.TriangleList;
            context.VertexShader.Set(vertex);
            context.PixelShader.SetConstantBuffer(0,parameters);
            context.PixelShader.SetSampler(0,sampler);
            context.OutputMerger.SetRenderTargets(view);
            context.Rasterizer.SetViewport(0,0,width,height);
            context.PixelShader.SetShaderResources(0,currentView);
            context.PixelShader.Set(zoomShader);
            context.Draw(3,0);
        }
        public void Dispose()
        {
            context.ClearState();
            if(composition!=null)composition.Dispose();
            parameters.Dispose();sampler.Dispose();zoomShader.Dispose();vertex.Dispose();
            if(offscreenTarget!=null)offscreenTarget.Dispose();
            if(offscreen!=null)offscreen.Dispose();
            if(target!=null)target.Dispose();
            if(staging!=null)staging.Dispose();
            if(backBuffer!=null)backBuffer.Dispose();
            currentView.Dispose();current.Dispose();
            if(swap!=null)swap.Dispose();
            context.Dispose();
        }
        const string Shader=@"
Texture2D nowFrame:register(t0);
SamplerState linearSampler:register(s0);
cbuffer Settings:register(b0){float2 pixel;float sharpen;float zoom;float4 forward0,forward1,forward2,inverse0,inverse1,inverse2;float2 focus;float lift;float black;float4 tint;float2 padding;float2 spare;}
struct V {float4 position:SV_POSITION;float2 uv:TEXCOORD0;};
V VS(uint id:SV_VertexID){
    V o;o.uv=float2((id<<1)&2,id&2);
    o.position=float4(o.uv*float2(2,-2)+float2(-1,1),0,1);return o;
}
// Where a point of the desktop as it appears is in the captured picture, which is in the display's own orientation.
float2 toSource(float2 d){
    int turns=(int)(tint.w+.5);
    if(turns==1)return float2(d.y,1-d.x);
    if(turns==2)return float2(1-d.x,1-d.y);
    if(turns==3)return float2(1-d.y,d.x);
    return d;
}
float3 mapped(float3 c){
    return float3(dot(forward0.xyz,c)+forward0.w,dot(forward1.xyz,c)+forward1.w,dot(forward2.xyz,c)+forward2.w);
}
float4 Zoom(V input):SV_TARGET{
    float magnify=max(1,zoom);
    // The point at the focus stays where it is; everything else spreads out from it. The sampled spot always stays on the screen.
    float2 at=(input.uv-focus)/magnify+focus;
    float3 desired=nowFrame.SampleLevel(linearSampler,toSource(at),0).rgb;
    if(sharpen>0){
        // Stretching pixels softens the picture, so pull edges back in, one output pixel wide and with a cap so lines do not ring.
        float2 step=pixel/magnify;
        float3 east=nowFrame.SampleLevel(linearSampler,toSource(at+float2(step.x,0)),0).rgb,west=nowFrame.SampleLevel(linearSampler,toSource(at-float2(step.x,0)),0).rgb;
        float3 south=nowFrame.SampleLevel(linearSampler,toSource(at+float2(0,step.y)),0).rgb,north=nowFrame.SampleLevel(linearSampler,toSource(at-float2(0,step.y)),0).rgb;
        float3 around=(east+west+south+north)*.25;
        float3 detail=desired-around;
        float amount=sharpen*2.4;
        if(spare.x>.5){
            // Adaptive: how much the picture changes within a pixel on each side decides how much to sharpen. Differences too small to be an edge are
            // noise and are left alone, edges that are already strong are eased off so they do not ring, and the further it is zoomed in, the more it
            // was softened, so the more it is pulled back.
            // Measured a whole pixel of the original picture away, so the answer is the same wherever the pixel falls along an edge.
            float3 e2=nowFrame.SampleLevel(linearSampler,toSource(at+float2(pixel.x,0)),0).rgb,w2=nowFrame.SampleLevel(linearSampler,toSource(at-float2(pixel.x,0)),0).rgb;
            float3 s2=nowFrame.SampleLevel(linearSampler,toSource(at+float2(0,pixel.y)),0).rgb,n2=nowFrame.SampleLevel(linearSampler,toSource(at-float2(0,pixel.y)),0).rgb;
            float3 high=max(max(max(e2,w2),max(s2,n2)),desired),low=min(min(min(e2,w2),min(s2,n2)),desired);
            float3 range=high-low;
            float contrast=max(range.r,max(range.g,range.b));
            float weight=smoothstep(.012,.05,contrast)*(1-smoothstep(.22,.5,contrast));
            // Ease in at low magnification and limit overshoot around fine details.
            amount*=weight*lerp(.35,1.0,smoothstep(1.0,2.4,magnify));
            float3 limit=min(range*.15,.12);
            desired=saturate(desired+clamp(detail*amount,-limit,limit));
        }else desired=saturate(desired+clamp(detail*amount,-.16,.16));
    }
    if(lift>0){
        // Lift brightness once. Independent channel curves amplify tiny color
        // differences in nearly black pixels (especially blue night scenes).
        float luma=dot(desired,float3(.2126,.7152,.0722));
        float raised=pow(saturate(luma),1/(1+lift*1.8));
        float room=1-max(desired.r,max(desired.g,desired.b));
        desired+=min(room,(raised-luma)*(1-luma*luma));
        float floorLevel=black*.2;
        desired=saturate((desired-floorLevel)/(1-floorLevel))*tint.rgb;
    }
    // Most desktop transforms need no iterative correction. Avoid twelve extra
    // passes of matrix arithmetic for pixels the direct inverse already resolves.
    [branch]if(spare.y>0.5)return float4(desired,1);
    float gray=max(desired.r,max(desired.g,desired.b));
    float3 residual=desired-mapped(gray.xxx);
    float3 value=saturate(gray.xxx+float3(dot(inverse0.xyz,residual),dot(inverse1.xyz,residual),dot(inverse2.xyz,residual)));
    [branch]if(all(abs(saturate(mapped(value))-desired)<0.0001))return float4(value,1);
    [unroll]for(int i=0;i<12;i++){
        float3 error=saturate(mapped(value))-desired;
        float3 gradient=forward0.xyz*error.r+forward1.xyz*error.g+forward2.xyz*error.b;
        value=saturate(value-inverse0.w*gradient);
    }
    return float4(value,1);
}
";
    }
}
