using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Lucent
{
    internal sealed partial class Shell
    {
        static void StyleVisionChoice(Button button,bool active)
        {
            StyleChoice(button,active);
            if(active)button.Background=Brushes.White;
            button.Foreground=active?Brushes.Black:Brushes.White;
            System.Windows.Automation.AutomationProperties.SetItemStatus(button,active?"Selected":"");
        }
        VisionSample visionSample;
        RadarSample radarSample;
        void RefreshVisionSample()
        {
            if(visionSample!=null&&visionSample.IsVisible)visionSample.Update(current);
            if(radarSample!=null&&radarSample.IsVisible)radarSample.Update(current);
        }

        static DataTemplate VisionTitle(string title,double size=20)
        {
            var text=new FrameworkElementFactory(typeof(SmoothText));
            text.SetValue(SmoothText.TextProperty,title);
            text.SetValue(SmoothText.FontSizeProperty,size);
            text.SetValue(SmoothText.FontWeightProperty,FontWeights.Bold);
            return new DataTemplate {VisualTree=text};
        }

        static void VisionPalette(WrapPanel row)
        {
            var colors=new Dictionary<string,string>{
                {"Green","#61DE8F"},{"Amber","#FFBA56"},{"Cyan","#56DFEA"},{"White","#F1F1F3"},
                {"Red","#FF666C"},{"Orange","#FF944B"},{"Yellow","#FFDC58"},{"Blue","#648FFF"},{"Magenta","#EC72D7"}};
            row.Margin=new Thickness(0,0,-6,2);
            foreach(Button chip in row.Children)
            {
                string name=(string)chip.Tag;
                string hex;
                var layout=new FrameworkElementFactory(typeof(StackPanel));
                layout.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);
                var dot=new FrameworkElementFactory(typeof(Ellipse));
                dot.SetValue(FrameworkElement.WidthProperty,10d);
                dot.SetValue(FrameworkElement.HeightProperty,10d);
                dot.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
                dot.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,6,0));
                if(colors.TryGetValue(name,out hex))
                    dot.SetValue(Shape.FillProperty,new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)));
                if(name=="White")dot.SetValue(Shape.StrokeProperty,Brushes.Gray);
                layout.AppendChild(dot);
                var label=new FrameworkElementFactory(typeof(SmoothText));
                label.SetValue(SmoothText.TextProperty,name);
                label.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
                layout.AppendChild(label);
                chip.ContentTemplate=new DataTemplate {VisualTree=layout};
                chip.Padding=new Thickness(3,0,3,0);chip.Margin=new Thickness(0,0,6,6);
                chip.MinWidth=0;chip.MinHeight=0;chip.Height=36;chip.FontSize=12;
                chip.HorizontalAlignment=HorizontalAlignment.Stretch;chip.HorizontalContentAlignment=HorizontalAlignment.Center;
                System.Windows.Automation.AutomationProperties.SetName(chip,name);
                Design.SetStill(chip,true);
            }
            row.SizeChanged+=(s,e)=>{
                for(int i=0;i<row.Children.Count;i++)
                {
                    int columns=i<4?4:3;
                    ((Button)row.Children[i]).Width=Math.Max(0,Math.Floor(e.NewSize.Width/columns)-6);
                }
            };
        }
    }

    // The divider clips two identically framed copies of the in-game panorama.
    internal sealed class VisionSample : Grid
    {
        WriteableBitmap surface;
        byte[] pixels,output;
        readonly Grid divider;
        readonly Border baselineBadge;
        readonly SmoothText baseline=new SmoothText {FontSize=12,FontWeight=FontWeights.SemiBold};
        bool liveLift;
        bool rendering;
        int revision;
        readonly RectangleGeometry crop=new RectangleGeometry();
        readonly TranslateTransform position=new TranslateTransform();
        readonly SmoothText caption=new SmoothText {FontSize=12,FontWeight=FontWeights.SemiBold};
        double split=.5;
        string lastTint;
        double lastLift=-1,lastBlack;

        internal VisionSample()
        {
            Height=152;Margin=new Thickness(0,0,0,14);Cursor=Cursors.SizeWE;Focusable=true;
            System.Windows.Automation.AutomationProperties.SetName(this,"Compare vision settings. Drag or use left and right arrows.");
            var originalPane=new Rectangle();
            var previewPane=new Rectangle {Clip=crop};
            Children.Add(originalPane);Children.Add(previewPane);
            IsVisibleChanged+=(s,e)=>{
                if(!IsVisible||previewPane.Fill!=null)return;
                LoadPhoto(originalPane,previewPane);
                lastLift=-1;
            };
            divider=new Grid {Width=28,HorizontalAlignment=HorizontalAlignment.Left,RenderTransform=position};
            divider.Children.Add(new Border {Width=1,Background=Brushes.White,Opacity=.85});
            divider.Children.Add(new Border {Height=28,CornerRadius=new CornerRadius(14),Background=Brushes.White,
                Child=new Path {Data=Geometry.Parse("M4,1 L1,4 L4,7 M10,1 L13,4 L10,7"),Stroke=Brushes.Black,
                    StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center}});
            Children.Add(divider);
            baselineBadge=Badge(baseline,HorizontalAlignment.Left);
            Children.Add(baselineBadge);
            Children.Add(Badge(caption,HorizontalAlignment.Right));
            SizeChanged+=(s,e)=>{Clip=new RectangleGeometry(new Rect(RenderSize),15,15);MoveSplit(split);};
            MouseLeftButtonDown+=(s,e)=>{if(!Focusable)return;Focus();CaptureMouse();MoveSplit(e.GetPosition(this).X/ActualWidth);e.Handled=true;};
            MouseMove+=(s,e)=>{if(IsMouseCaptured)MoveSplit(e.GetPosition(this).X/ActualWidth);};
            MouseLeftButtonUp+=(s,e)=>{if(IsMouseCaptured)ReleaseMouseCapture();};
            KeyDown+=(s,e)=>{
                if(e.Key!=Key.Left&&e.Key!=Key.Right)return;
                MoveSplit(split+(e.Key==Key.Left?-.05:.05));e.Handled=true;
            };
        }
        internal static Border Badge(SmoothText label,HorizontalAlignment side)
        {
            return new Border {HorizontalAlignment=side,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(12),
                Background=new SolidColorBrush(Color.FromArgb(176,10,10,14)),CornerRadius=new CornerRadius(7),Padding=new Thickness(9,5,9,5),Child=label};
        }
        void MoveSplit(double value)
        {
            double limit=Math.Min(.44,Math.Max(.15,196/Math.Max(1,ActualWidth)));
            split=Math.Max(.13,Math.Min(1-limit,value));
            double x=Math.Round(ActualWidth*split);
            crop.Rect=new Rect(x,0,Math.Max(0,ActualWidth-x),ActualHeight);position.X=x-14;
        }

        internal void Update(Look look)
        {
            bool night=look.DarkEnabled&&look.DarkStrength>0;
            bool pending=!night&&look.DarkStrength>0;
            divider.Visibility=baselineBadge.Visibility=pending?Visibility.Visible:Visibility.Collapsed;
            Cursor=pending?Cursors.SizeWE:Cursors.Arrow;
            Focusable=pending;
            baseline.Text="Original";
            caption.Text=pending?"Preview only":night?"Live":"Adjust strength to preview";
            if(lastTint==look.DarkColor&&lastLift==look.DarkStrength&&
                lastBlack==look.BlackLevel&&night==liveLift)return;
            liveLift=night;
            lastTint=look.DarkColor;lastLift=look.DarkStrength;lastBlack=look.BlackLevel;
            revision++;
            RenderNext();
        }
        // Keep one worker and two reusable buffers. Drags replace the pending look
        // instead of queueing a render for every mouse position.
        static readonly Lazy<BitmapSource> photoSource=new Lazy<BitmapSource>(()=>ReadPhoto("VisionPreview.png",1536));
        internal static BitmapSource ReadPhoto(string resource,int width)
        {
            var photo=new BitmapImage();
            using(var stream=typeof(VisionSample).Assembly.GetManifestResourceStream("Lucent."+resource))
            {
                photo.BeginInit();
                photo.CacheOption=BitmapCacheOption.OnLoad;
                photo.StreamSource=stream;
                photo.DecodePixelWidth=width;
                photo.EndInit();
            }
            var source=new FormatConvertedBitmap(photo,PixelFormats.Bgr32,null,0);
            source.Freeze();
            return source;
        }
        void LoadPhoto(Rectangle originalPane,Rectangle previewPane)
        {
            var source=photoSource.Value;
            int w=source.PixelWidth,h=source.PixelHeight;
            pixels=new byte[w*h*4];
            output=new byte[pixels.Length];
            source.CopyPixels(pixels,w*4,0);
            surface=new WriteableBitmap(source);
            originalPane.Fill=new ImageBrush(source){Stretch=Stretch.UniformToFill};
            previewPane.Fill=new ImageBrush(surface){Stretch=Stretch.UniformToFill};
        }

        void RenderNext()
        {
            if(rendering||surface==null||!IsVisible)return;
            rendering=true;
            int request=revision;
            // Live effects already cover the preview. Only simulate disabled controls.
            var tint=ColorMath.TintFor(lastTint);
            double strength=liveLift?0:lastLift/100,black=lastBlack/100;
            var dispatcher=Dispatcher;
            System.Threading.Tasks.Task.Run(()=>{
                RenderPhoto(tint,strength,black);
                dispatcher.BeginInvoke(new Action(()=>{
                    rendering=false;
                    if(request!=revision)
                    {
                        if(IsVisible)RenderNext();
                        else lastLift=-1; // Refresh on return if a drag ended as the tab closed.
                        return;
                    }
                    surface.WritePixels(new Int32Rect(0,0,surface.PixelWidth,surface.PixelHeight),output,surface.PixelWidth*4,0);
                }));
            });
        }

        // Extra precision keeps the first visible shades above black distinct.
        readonly double[] curve=new double[4097];
        void RenderPhoto(float[] tint,double strength,double black)
        {
            if(strength<=0)
            {
                Array.Copy(pixels,output,pixels.Length);
                return;
            }
            for(int i=0;i<curve.Length;i++)
            {
                double luma=i/4096d;
                curve[i]=255*(ColorMath.SmartShadow(luma,strength,0)-luma);
            }
            double floor=255*black*.2,scale=1/(1-black*.2);
            for(int i=0;i<pixels.Length;i+=4)
            {
                int b=pixels[i],g=pixels[i+1],r=pixels[i+2];
                double index=(r*.2126+g*.7152+b*.0722)*(4096d/255);
                int lo=Math.Min(4095,(int)index);
                double lift=curve[lo]+(curve[lo+1]-curve[lo])*(index-lo);
                double delta=Math.Min(255-Math.Max(r,Math.Max(g,b)),lift)-floor;
                output[i]=(byte)Math.Round(Math.Max(0,b+delta)*scale*tint[2]);
                output[i+1]=(byte)Math.Round(Math.Max(0,g+delta)*scale*tint[1]);
                output[i+2]=(byte)Math.Round(Math.Max(0,r+delta)*scale*tint[0]);
                output[i+3]=pixels[i+3];
            }
        }
    }

    internal sealed class RadarSample : Grid
    {
        static readonly Lazy<BitmapSource> scene=new Lazy<BitmapSource>(()=>VisionSample.ReadPhoto("Radar.png",1024));
        readonly Image radar=new Image {IsHitTestVisible=false};
        double lastSensitivity=-1;
        bool pending;
        internal RadarSample()
        {
            Height=148;Margin=new Thickness(0,6,0,8);
            var backdrop=new Border {CornerRadius=new CornerRadius(12),IsHitTestVisible=false};
            Children.Add(backdrop);
            IsVisibleChanged+=(s,e)=>{
                if(IsVisible&&backdrop.Background==null)
                    backdrop.Background=new ImageBrush(scene.Value){Stretch=Stretch.UniformToFill};
            };
            Children.Add(new Border {Background=new SolidColorBrush(Color.FromArgb(65,0,0,0)),CornerRadius=new CornerRadius(12)});
            Children.Add(radar);
            System.Windows.Automation.AutomationProperties.SetName(this,"Simulated directional sound");
        }
        internal void Update(Look look)
        {
            var options=new RadarOptions {Size=look.RadarSize};
            radar.Width=radar.Height=options.Pixels*.34;
            radar.Margin=new Thickness(0,8,0,8);
            radar.VerticalAlignment=look.RadarPlace=="Top"?VerticalAlignment.Top:look.RadarPlace=="Bottom"?VerticalAlignment.Bottom:VerticalAlignment.Center;
            radar.Opacity=look.RadarOpacity/100;
            if(lastSensitivity==look.RadarSensitivity)return;
            lastSensitivity=look.RadarSensitivity;
            if(pending)return;
            pending=true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render,new Action(()=>{
                pending=false;
                double[] levels={.15,.84,.42,.12,.06,.24,.31,.16};
                for(int i=0;i<levels.Length;i++)levels[i]=SoundDirections.Shape(levels[i],lastSensitivity);
                using(var bitmap=RadarRenderer.Render(levels,168))
                {
                    var rect=new System.Drawing.Rectangle(0,0,bitmap.Width,bitmap.Height);
                    var data=bitmap.LockBits(rect,System.Drawing.Imaging.ImageLockMode.ReadOnly,bitmap.PixelFormat);
                    try
                    {
                        var frame=BitmapSource.Create(bitmap.Width,bitmap.Height,96,96,PixelFormats.Pbgra32,null,data.Scan0,data.Stride*bitmap.Height,data.Stride);
                        frame.Freeze();radar.Source=frame;
                    }
                    finally{bitmap.UnlockBits(data);}
                }
            }));
        }
    }
}
