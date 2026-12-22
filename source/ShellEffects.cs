using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Shell;
using Forms=System.Windows.Forms;
using ResolutionSwitcher;
using System.Windows.Media.Imaging;

namespace Lucent
{
    // Sends the current look to the color worker and the zoom overlay.
    internal sealed partial class Shell
    {
        void Changed()
        {
            if(building)return;
            applyLook=true;
            if(activeProfile=="Desktop")preferences.Desktop=current.Copy();
            SaveSoon();
            if(!effectTimer.IsEnabled)effectTimer.Start();
        }
        void SaveSoon(){if(building||TestMode)return;saveTimer.Stop();saveTimer.Start();}
        internal Look EffectiveLook()
        {
            if(applyLook&&!comparing)return current.Copy();
            return new Look {Zoom=current.Zoom};
        }
        internal ZoomRequest BuildZoomRequest(Look look)
        {
            bool activeZoom=zoomed&&!comparing;
            return new ZoomRequest
            {
                Zoom=activeZoom?look.Zoom:1,Follow=false,HideCursor=true,
                Sharpness=activeZoom?.6:0,Adaptive=activeZoom,
                // Window stretch owns screen capture while it runs, so zoom stays with Windows then.
                Sharper=activeZoom&&preferences.SharperZoom&&!DesktopOverlayAccess.Shared.StretchActive,
                Lift=look.DarkEnabled?look.DarkStrength/100:0,
                Black=look.BlackLevel/100,Tint=ColorMath.TintFor(look.DarkColor)
            };
        }
        bool nativeZoom;
        void UpdateEffects()
        {
            if(TestMode||closing)return;
            var look=EffectiveLook();
            var request=BuildZoomRequest(look);
            nativeZoom=request.UseNativeZoom(Forms.Screen.AllScreens.Length);
            if(nativeZoom)request.Zoom=1;
            UpdateGpuZoom(request);
            UpdateZoomWheel(zoomed&&!comparing);
            UpdateRadar();
            var colors=ColorMath.Build(look);
            bool hasColor=!ColorMath.Equal(colors,ColorMath.Identity());
            if(effects==null)
            {
                if(!hasColor&&!nativeZoom)return;
                var client=new EffectsClient();
                effects=client;
                client.Status=message=>Dispatcher.BeginInvoke(new Action(()=>
                {
                    if(effects==client)SetStatus(message);
                }));
                client.Error=message=>Dispatcher.BeginInvoke(new Action(()=>
                {
                    if(effects!=client)return;
                    DisableEffects();
                    // A leftover record from a session that did not end cleanly is put right by itself, and the colors are asked for again.
                    if(message.IndexOf("recovery record",StringComparison.OrdinalIgnoreCase)>=0&&RecoverColorsQuietly()){applyLook=true;effectTimer.Start();return;}
                    SetStatus(message);
                }));
            }
            effects.Set(look,nativeZoom);
        }
        // The color worker writes a recovery record before it changes the screen colors and removes it when it has put them back. If Lucent was
        // closed from outside or crashed in between, the record stays. Recovering only puts the colors back if nobody changed them since, so it
        // is safe to do by itself; it is tried at start-up and when turning colors on finds a record, but never more than once a minute.
        DateTime lastQuietRecovery=DateTime.MinValue;
        internal bool RecoverColorsQuietly()
        {
            if(TestMode||DateTime.UtcNow-lastQuietRecovery<TimeSpan.FromMinutes(1))return false;
            lastQuietRecovery=DateTime.UtcNow;
            if(!File.Exists(Path.Combine(StateStore.Folder,"software-recovery.xml")))return true;
            try{NativeEffects.Recover();return !File.Exists(Path.Combine(StateStore.Folder,"software-recovery.xml"));}
            catch(Exception){return false;}
        }
        DesktopGpuZoom gpuZoom;
        ZoomWheelHook zoomWheel;
        // While zoom is on, the mouse wheel changes how far it zooms, and does not scroll whatever is under it. The hook only exists while zoom is on.
        void UpdateZoomWheel(bool on)
        {
            if(on&&zoomWheel==null)
            {
                zoomWheel=new ZoomWheelHook(delta=>ZoomBy(delta/120d));
                if(!zoomWheel.Start()){zoomWheel=null;SetStatus("Windows would not let Lucent read the mouse wheel for zoom.");}
            }
            else if(!on&&zoomWheel!=null){zoomWheel.Dispose();zoomWheel=null;}
        }
        // Send wheel changes directly to whichever renderer owns this zoom.
        const double WheelStep=1.2;
        // Every time zoom starts it starts from 1.1x, whatever the wheel last made it: how far you zoomed in last time is not kept.
        internal const double StartZoom=Look.MinimumZoom;
        void StartZoomLevel()
        {
            current.Zoom=StartZoom;
            if(activeProfile=="Desktop")preferences.Desktop=current.Copy();
            SaveSoon();
        }
        internal void ZoomBy(double notches)
        {
            double level=Math.Max(Look.MinimumZoom,Math.Min(Look.MaximumZoom,current.Zoom*Math.Pow(WheelStep,notches)));
            if(Math.Abs(level-current.Zoom)<.0005)return;
            current.Zoom=level;
            if(activeProfile=="Desktop")preferences.Desktop=current.Copy();
            SaveSoon();
            if(TestMode||closing)return;
            if(nativeZoom&&effects!=null)effects.Set(EffectiveLook(),true);
            else if(gpuZoom!=null)gpuZoom.Apply(BuildZoomRequest(EffectiveLook()));
        }
        SoundRadar radar;
        // The sound radar follows the look that is in use, so a game profile can turn it on for that game alone.
        void UpdateRadar()
        {
            bool want=current.RadarOn&&!comparing;
            if(!want)
            {
                if(radar!=null){radar.Dispose();radar=null;}
                return;
            }
            if(radar==null)
            {
                var created=new SoundRadar();
                radar=created;
                created.Failed+=message=>Dispatcher.BeginInvoke(new Action(()=>
                {
                    if(radar!=created)return;
                    radar=null;created.Dispose();
                    current.RadarOn=false;
                    if(radarToggle!=null)radarToggle.IsChecked=false;
                    SetStatus(message);
                }));
            }
            radar.Apply(new RadarOptions {Sensitivity=current.RadarSensitivity,Opacity=current.RadarOpacity,Size=current.RadarSize,Place=current.RadarPlace});
        }
        void UpdateGpuZoom(double zoomFactor){UpdateGpuZoom(new ZoomRequest {Zoom=zoomFactor});}
        void UpdateGpuZoom(ZoomRequest request)
        {
            if(!request.Wanted)
            {
                if(gpuZoom!=null)gpuZoom.Apply(request);
                return;
            }
            try
            {
                if(gpuZoom==null)
                {
                    var created=new DesktopGpuZoom();
                    gpuZoom=created;
                    created.Failed+=message=>Dispatcher.BeginInvoke(new Action(()=>{
                        if(gpuZoom==created){zoomed=false;zoomHoldActive=false;gpuZoom=null;created.Dispose();Message(message);}
                    }));
                }
                gpuZoom.Apply(request);
            }
            catch(Exception error)
            {
                UpdateGpuZoom(1);
                SetStatus(error.Message);
            }
        }
        void DisableEffects()
        {
            applyLook=false;
            zoomed=false;
            nativeZoom=false;

            UpdateGpuZoom(1);

            if(gpuZoom!=null){gpuZoom.Dispose();gpuZoom=null;}
            if(radar!=null){radar.Dispose();radar=null;}
            UpdateZoomWheel(false);
            var client=effects;
            effects=null;
            if(client!=null)client.Dispose();
        }
    }
}
