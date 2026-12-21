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
    // The memory dashboard on the Game Boost page.
    internal sealed partial class Shell
    {
        FrameworkElement BoostPage(){return BuildBoostWorkspace();}
        readonly DispatcherTimer memoryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        TextBlock memoryUsed, memoryAvailable, memoryResult;
        StatRing memoryMeter;
        MemoryHistory memoryHistory;
        TextBlock memoryDelta;
        // The dashboard already samples RAM. Keep only the last 30 seconds, and
        // reset after a pause instead of drawing a line across missing readings.
        internal sealed class MemoryHistory : FrameworkElement
        {
            readonly List<Point> samples=new List<Point>();
            readonly Stopwatch clock=Stopwatch.StartNew();
            readonly Pen guide=new Pen(new SolidColorBrush(Color.FromArgb(32,255,255,255)),1);
            readonly Pen line=new Pen(new SolidColorBrush(Color.FromRgb(98,199,255)),2){LineJoin=PenLineJoin.Round};
            readonly Brush area=new LinearGradientBrush(Color.FromArgb(84,74,175,255),Color.FromArgb(0,74,175,255),90);
            internal int Count {get{return samples.Count;}}
            internal string Change
            {
                get
                {
                    if(samples.Count<2)return "Live";
                    var latest=samples[samples.Count-1];
                    double mb=Math.Round((latest.Y-samples[0].Y)*1024);
                    double elapsed=Math.Max(1,Math.Round(latest.X-samples[0].X));
                    return mb.ToString("+0;-0;0")+" MB  ·  "+elapsed+" sec";
                }
            }
            internal void Record(double used){RecordAt(clock.Elapsed.TotalSeconds,used);}
            internal void RecordAt(double time,double used)
            {
                if(samples.Count>0&&time-samples[samples.Count-1].X>3)samples.Clear();
                samples.RemoveAll(p=>time-p.X>30);
                // Settling after cleanup may produce several readings per second.
                if(samples.Count>0&&(int)samples[samples.Count-1].X==(int)time)samples.RemoveAt(samples.Count-1);
                samples.Add(new Point(time,used));InvalidateVisual();
            }
            protected override void OnRender(DrawingContext dc)
            {
                double w=ActualWidth-12,h=ActualHeight-12;
                if(w<1||h<1||samples.Count==0)return;
                for(int i=0;i<3;i++)dc.DrawLine(guide,new Point(6,6+i*h/2),new Point(w+6,6+i*h/2));
                double last=samples[samples.Count-1].X,lo=samples.Min(p=>p.Y),hi=samples.Max(p=>p.Y);
                double range=Math.Max(.25,(hi-lo)*1.25),middle=(hi+lo)/2;
                double window=Math.Max(5,last-samples[0].X);
                var path=new StreamGeometry();Point end=new Point();
                using(var ctx=path.Open())
                {
                    for(int i=0;i<samples.Count;i++)
                    {
                        var p=samples[i];end=new Point(6+w*(1-(last-p.X)/window),6+h*(.5-(p.Y-middle)/range));
                        if(i==0){ctx.BeginFigure(new Point(end.X,h+6),true,false);ctx.LineTo(end,false,false);}
                        else ctx.LineTo(end,true,false);
                    }
                    ctx.LineTo(new Point(end.X,h+6),false,false);
                }
                dc.DrawGeometry(area,line,path);
                dc.DrawEllipse(line.Brush,null,end,4,4);
            }
        }


        bool cleaningMemory,memoryInitialized;
        TextBlock memoryDetail;
        public static readonly DependencyProperty DisplayedMemoryProperty=DependencyProperty.Register(
            "DisplayedMemory",typeof(double),typeof(Shell),new PropertyMetadata(0d,(owner,args)=>
            {
                var shell=(Shell)owner;
                if(shell.memoryUsed!=null)shell.memoryUsed.Text=((double)args.NewValue).ToString("0.00")+" GB";
            }));
        void AnimateMemory(RamCleanup.MemoryReading reading)
        {
            double used=reading.Used/1073741824d;
            var duration=TimeSpan.FromMilliseconds(650);
            var easing=new CubicEase {EasingMode=EasingMode.EaseOut};
            if(memoryInitialized)BeginAnimation(DisplayedMemoryProperty,new DoubleAnimation((double)GetValue(DisplayedMemoryProperty),used,duration) {EasingFunction=easing,FillBehavior=FillBehavior.Stop});
            SetValue(DisplayedMemoryProperty,used);
            memoryHistory.Record(used);memoryDelta.Text=memoryHistory.Change;
            memoryMeter.SetControl(reading.Load/100d,reading.Load+"%");
            memoryInitialized=true;
            memoryAvailable.Text=FormatRam(reading.Available)+" available   ·   "+FormatRam(reading.Total)+" total";
        }
        FrameworkElement BuildMemoryDashboard()
        {
            var card=new StackPanel {Margin=new Thickness(0,0,0,16)};
            var usage=new StackPanel();
            var history=new StackPanel();
            var header=new DockPanel {Margin=new Thickness(0,0,0,10)};
            var period=memoryDelta=Text("Live",12,true);period.Foreground=Muted;period.Margin=new Thickness(0);
            period.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(period,Dock.Right);header.Children.Add(period);
            var heading=Text("Memory history",16,true);heading.Margin=new Thickness(0);header.Children.Add(heading);
            history.Children.Add(header);
            memoryHistory=new MemoryHistory {Height=72};
            history.Children.Add(memoryHistory);
            var readingRow=new DockPanel {Height=104,VerticalAlignment=VerticalAlignment.Center};
            usage.Children.Add(readingRow);
            card.Children.Add(ResponsiveColumns(SettingsSurface(usage),SettingsSurface(history),1.6));
            memoryMeter=new StatRing();
            var gauge=new Viewbox {Width=80,Height=80,Child=memoryMeter,Margin=new Thickness(0,0,16,0)};
            DockPanel.SetDock(gauge,Dock.Left);readingRow.Children.Add(gauge);
            var numbers=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            var label=Text("Memory in use",14,true);label.Margin=new Thickness(0);numbers.Children.Add(label);
            memoryUsed=Text("",32,true);memoryUsed.Margin=new Thickness(0,1,0,3);numbers.Children.Add(memoryUsed);
            memoryAvailable=Text("",12);memoryAvailable.Foreground=Muted;memoryAvailable.Margin=new Thickness(0);numbers.Children.Add(memoryAvailable);
            memoryResult=Text("",18,true);memoryResult.Margin=new Thickness(4,12,4,0);
            memoryDetail=Text("",13);memoryDetail.Foreground=Muted;memoryDetail.Margin=new Thickness(4,4,4,0);
            var clean=Action("Clean RAM",()=>{});
            clean.Style=(Style)Resources["PrimaryAction"];
            cleanRamButton=clean;


            clean.Click+=async(sender,args)=>
            {
                if(TestMode||cleaningMemory)return;
                cleanedMark++;
                var stopSweeping=ShowMemoryCleanup(clean);
                try
                {
                    var before=RamCleanup.ReadMemory();
                    var detail=await Task.Run(()=>RamCleanup.RunAutomatically(preferences.BoostExclusions));
                    // Windows keeps releasing trimmed memory for a while, so wait for the reading to settle.
                    memoryDetail.Text="Measuring how much was freed…";
                    var settling=new MemorySettler(RamCleanup.ReadMemory().Used);
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    var after=RamCleanup.ReadMemory();
                    while(!closing&&!settling.Add(clock.Elapsed.TotalSeconds,after.Used))
                    {
                        AnimateMemory(after);
                        await Task.Delay(MemorySettler.SampleMilliseconds);
                        after=RamCleanup.ReadMemory();
                    }
                    if(closing)return;
                    double change=((double)before.Used-settling.Lowest)/1073741824d;
                    Count(c=>c.MemoryCleanups++);
                    memoryResult.Text=change>0?change.ToString("0.00")+" GB reclaimed":"Cleanup complete";
                    memoryDetail.Text="Before  "+FormatRam(before.Used)+"    →    After  "+FormatRam(settling.Lowest)
                        +(change<0?"  ·  RAM use rose during cleanup.":"");
                    memoryDetail.ToolTip=detail;
                    AnimateMemory(after);
                    memoryResult.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(350)));
                }
                catch(Exception error){memoryResult.Text="Cleanup could not finish";memoryDetail.Text=error.Message;}
                finally
                {
                    stopSweeping();memoryMeter.BeginAnimation(OpacityProperty,null);
                    cleaningMemory=false;clean.Content=CleanedContent();clean.IsEnabled=true;
                    // "Cleaned" stays for five seconds, then the button is ready to clean again.
                    int shown=++cleanedMark;
                    Task.Delay(5000).ContinueWith(_=>Dispatcher.BeginInvoke(new Action(()=>{if(shown==cleanedMark&&!cleaningMemory&&!closing)clean.Content="Clean RAM";})));
                }
            };
            // A fixed size, so swapping the label for the broom cannot resize the button.
            clean.Width=156;clean.Height=42;clean.FontSize=14;clean.MinHeight=0;clean.Padding=new Thickness(10,0,10,0);clean.HorizontalContentAlignment=HorizontalAlignment.Center;clean.Margin=new Thickness(18,0,0,0);
            clean.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(clean,Dock.Right);
            readingRow.Children.Add(clean);readingRow.Children.Add(numbers);
            memoryResult.Visibility=memoryDetail.Visibility=Visibility.Collapsed;
            card.Children.Add(memoryResult);
            card.Children.Add(memoryDetail);
            return card;
        }
        int cleanedMark;
        // "Cleaned RAM" with a green check in front of it.
        static FrameworkElement CleanedContent()
        {
            var row=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            row.Children.Add(GreenCheck(16,new Thickness(0,0,8,0)));
            row.Children.Add(new TextBlock {Text="Cleaned RAM",FontSize=14,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
            return row;
        }
        // A check mark drawn as a shape, so it is exactly centered whatever the font does.
        internal static FrameworkElement GreenCheck(double size,Thickness margin)
        {
            var mark=new System.Windows.Shapes.Path {Data=Geometry.Parse("M3,10.5 L8,15.5 L17,5"),Stroke=new SolidColorBrush(Color.FromRgb(36,170,92)),StrokeThickness=3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            var canvas=new Canvas {Width=20,Height=20};canvas.Children.Add(mark);
            return new Viewbox {Width=size,Height=size,Margin=margin,VerticalAlignment=VerticalAlignment.Center,Child=canvas};
        }
        static string FormatRam(ulong bytes){return(bytes/1073741824d).ToString("0.00")+" GB";}
        void RefreshMemoryDashboard()
        {
            if(memoryUsed==null||cleaningMemory)return;
            try{AnimateMemory(RamCleanup.ReadMemory());}
            catch(Exception error){memoryAvailable.Text=error.Message;}
        }
        // Puts the sweeping broom on the button. The returned action stops every animation,
        // since a repeating one would otherwise keep the window redrawing after it is gone.
        Action ShowMemoryCleanup(Button clean)
        {
            cleaningMemory=true;clean.IsEnabled=false;
            Action stopBroom;
            var busy=new StackPanel {Orientation=Orientation.Horizontal};
            busy.Children.Add(SweepingBroom(out stopBroom));
            clean.Content=busy;
            memoryResult.Visibility=memoryDetail.Visibility=Visibility.Visible;
            memoryResult.Text="Reclaiming memory";
            memoryDetail.Text="Checking eligible background apps…";
            memoryMeter.BeginAnimation(OpacityProperty,new DoubleAnimation(.5,1,TimeSpan.FromMilliseconds(600)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
            return stopBroom;
        }
        // A broom swinging from the top of its handle, kicking up puffs of dust ahead of it.
        static FrameworkElement SweepingBroom(out Action stop)
        {
            const double PivotX=19,PivotY=1;   // the pivot is in the broom's own canvas
            // The canvas is larger than the broom and the broom sits inside it, so the swing and the dust are never cut off at the edge.
            var scene=new Canvas {Width=34,Height=34,Margin=new Thickness(0),VerticalAlignment=VerticalAlignment.Center,ClipToBounds=false,LayoutTransform=new ScaleTransform(1.2,1.2)};
            var swing=new RotateTransform(0,PivotX,PivotY);
            var broom=new Canvas {Width=28,Height=22,RenderTransform=swing};Canvas.SetLeft(broom,3);Canvas.SetTop(broom,5);
            broom.Children.Add(new System.Windows.Shapes.Path {Data=Geometry.Parse("M19,1 L12,11"),Stroke=Brushes.Black,StrokeThickness=2.2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
            broom.Children.Add(new System.Windows.Shapes.Path {Data=Geometry.Parse("M9,9.5 L15.5,13.5 L12.5,21 Q7,20.5 3.5,17.5 Z"),Fill=Brushes.Black,Stroke=Brushes.Black,StrokeThickness=1,StrokeLineJoin=PenLineJoin.Round});
            broom.Children.Add(new System.Windows.Shapes.Path {Data=Geometry.Parse("M8.6,13.5 L6.4,17.5 M11.6,14.8 L9.8,19"),Stroke=Brushes.White,StrokeThickness=1,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
            scene.Children.Add(broom);
            swing.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(-15,15,TimeSpan.FromMilliseconds(380)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
            var puffs=new List<UIElement>();var drifts=new List<TranslateTransform>();
            for(int i=0;i<3;i++)
            {
                var drift=new TranslateTransform();
                var puff=new System.Windows.Shapes.Ellipse {Width=3,Height=3,Fill=Brushes.Black,Opacity=0,RenderTransform=drift};
                Canvas.SetLeft(puff,7+i*2.5);Canvas.SetTop(puff,25-i);
                scene.Children.Add(puff);puffs.Add(puff);drifts.Add(drift);
                var begin=TimeSpan.FromMilliseconds(i*250);
                var fade=new DoubleAnimationUsingKeyFrames {BeginTime=begin,RepeatBehavior=RepeatBehavior.Forever,Duration=TimeSpan.FromMilliseconds(760)};
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(.55,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(760))));
                puff.BeginAnimation(OpacityProperty,fade);
                drift.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(0,-5-i,TimeSpan.FromMilliseconds(760)){BeginTime=begin,RepeatBehavior=RepeatBehavior.Forever});
                drift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,-4-i,TimeSpan.FromMilliseconds(760)){BeginTime=begin,RepeatBehavior=RepeatBehavior.Forever});
            }
            stop=()=>
            {
                swing.BeginAnimation(RotateTransform.AngleProperty,null);
                foreach(var puff in puffs)puff.BeginAnimation(OpacityProperty,null);
                foreach(var drift in drifts){drift.BeginAnimation(TranslateTransform.XProperty,null);drift.BeginAnimation(TranslateTransform.YProperty,null);}
            };
            return scene;
        }
    }
}
