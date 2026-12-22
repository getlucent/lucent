using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using SharpDX.Direct3D11;
using Forms=System.Windows.Forms;

namespace Lucent
{
    internal sealed class VisionTimer : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct PowerState { public uint Version,Control,State; }
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool GetProcessInformation(IntPtr process,int kind,ref PowerState state,int size);
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process,int kind,ref PowerState state,int size);
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
        const uint ExecutionSpeed=1,IgnoreTimerResolution=4;
        const uint ActiveEffectFlags=ExecutionSpeed|IgnoreTimerResolution;
        const int PowerThrottling=4;
        // Vision and Window stretch can overlap for a moment while one hands over to the other.
        // The process setting is shared, so it goes back only when the last of them ends.
        static readonly object Gate=new object();
        static int users;
        static PowerState saved;
        static bool changed;
        bool requested,held;

        public VisionTimer()
        {
            // A click-through overlay never takes foreground focus. Windows can
            // throttle its frame submissions as background work even with precise
            // timers. Request full execution speed only while rendering.
            held=true;
            lock(Gate)
            {
                if(users++==0)
                    try
                    {
                        saved=new PowerState {Version=1};
                        if(GetProcessInformation(GetCurrentProcess(),PowerThrottling,ref saved,12))
                        {
                            var active=saved;
                            active.Version=1;
                            active.Control|=ActiveEffectFlags;
                            active.State&=~ActiveEffectFlags;
                            changed=SetProcessInformation(GetCurrentProcess(),PowerThrottling,ref active,12);
                        }
                    }
                    catch(EntryPointNotFoundException){}
            }
            requested=timeBeginPeriod(1)==0;
        }
        public void Dispose()
        {
            if(requested){timeEndPeriod(1);requested=false;}
            if(!held)return;
            held=false;
            lock(Gate)
            {
                if(--users>0||!changed)return;
                SetProcessInformation(GetCurrentProcess(),PowerThrottling,ref saved,12);changed=false;
            }
        }
    }

    // Ignore the first frame after idle. It may include the whole inactive period.
    internal sealed class VisionCaptureHealth
    {
        long start=-1;
        int updates,pictures,slow;
        long renderMs;
        public bool Observe(long ms,int count,long previousDrawMs=0)
        {
            if(start<0||ms-start>1500){start=ms;updates=pictures=slow=0;renderMs=0;return false;}
            renderMs+=previousDrawMs;
            if(count>0){updates+=count;pictures++;}
            long elapsed=ms-start;
            if(elapsed<500)return false;
            // A blocked Present also accumulates desktop frames. Reopening the
            // overlay in that case interrupts the effect without fixing the wait.
            bool behind=renderMs*2<elapsed && updates*1000L>=75*elapsed && pictures*1000L<90*elapsed && pictures*2<updates;
            slow=behind?slow+1:0;
            start=ms;updates=pictures=0;renderMs=0;
            return slow>=2;
        }
    }

    // Alternate monitor source when desktop duplication batches many refreshes per frame.
    internal sealed class VisionCapture : IDisposable
    {
        [ComImport,Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IGraphicsCaptureItemInterop
        {
            IntPtr CreateForWindow(IntPtr window,ref Guid iid);
            IntPtr CreateForMonitor(IntPtr monitor,ref Guid iid);
        }
        [ComImport,Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISurfaceAccess { IntPtr GetInterface(ref Guid iid); }
        [DllImport("d3d11.dll",PreserveSig=false)]
        static extern IntPtr CreateDirect3D11DeviceFromDXGIDevice(IntPtr device);
        static T Wrap<T>(IntPtr pointer)
        {
            try{return (T)Marshal.GetObjectForIUnknown(pointer);}
            finally{Marshal.Release(pointer);}
        }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(System.Drawing.Point point,uint flags);
        readonly AutoResetEvent signal=new AutoResetEvent(false);
        IDirect3DDevice winDevice;
        GraphicsCaptureItem item;
        Direct3D11CaptureFramePool pool;
        GraphicsCaptureSession session;
        Direct3D11CaptureFrame frame;
        volatile bool closed;
        Guid textureId=typeof(Texture2D).GUID;

        public VisionCapture(Device device,System.Drawing.Rectangle bounds)
        {
            try
            {
                if(!GraphicsCaptureSession.IsSupported())throw new NotSupportedException();
                var interop=(IGraphicsCaptureItemInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
                var iid=new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
                var point=new System.Drawing.Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);
                item=Wrap<GraphicsCaptureItem>(interop.CreateForMonitor(MonitorFromPoint(point,0),ref iid));
                item.Closed+=Closed;
                using(var dxgi=device.QueryInterface<SharpDX.DXGI.Device>())
                    winDevice=Wrap<IDirect3DDevice>(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer));
                pool=Direct3D11CaptureFramePool.CreateFreeThreaded(winDevice,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,item.Size);
                session=pool.CreateCaptureSession(item);
                session.IsCursorCaptureEnabled=false;
                try{session.MinUpdateInterval=TimeSpan.Zero;}catch(MissingMethodException){}catch(COMException){}
                pool.FrameArrived+=Arrived;
                session.StartCapture();
            }
            catch{Dispose();throw;}
        }
        void Closed(GraphicsCaptureItem sender,object args){closed=true;}
        void Arrived(Direct3D11CaptureFramePool sender,object args)
        {
            try{signal.Set();}catch(ObjectDisposedException){}
        }
        public bool Acquire(int timeout,System.Drawing.Rectangle bounds)
        {
            if(closed)throw new InvalidOperationException();
            frame=pool.TryGetNextFrame();
            if(frame==null&&signal.WaitOne(timeout))frame=pool.TryGetNextFrame();
            if(frame==null)return false;
            var newer=pool.TryGetNextFrame();
            if(newer!=null){frame.Dispose();frame=newer;}
            if(frame.ContentSize.Width!=bounds.Width||frame.ContentSize.Height!=bounds.Height)
                throw new InvalidOperationException("Monitor size changed.");
            return true;
        }
        public void CopyTo(ZoomRenderer renderer)
        {
            try
            {
                var access=(ISurfaceAccess)(object)frame.Surface;
                using(var texture=new Texture2D(access.GetInterface(ref textureId)))renderer.Capture(texture);
            }
            finally{frame.Dispose();frame=null;}
        }
        public void Dispose()
        {
            if(pool!=null)pool.FrameArrived-=Arrived;
            if(item!=null)item.Closed-=Closed;
            if(frame!=null)frame.Dispose();
            if(session!=null)session.Dispose();
            if(pool!=null)pool.Dispose();
            if(winDevice!=null)winDevice.Dispose();
            signal.Dispose();
        }
    }
}
