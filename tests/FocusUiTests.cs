using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lucent;
using ResolutionSwitcher;
// The focused UI tests: only the part of the interface being worked on right now, so a run takes seconds instead of minutes.
// Now: the player bar growing out of the player buttons' glass, and the glass of both. (The full suite, test-ui.cmd, still covers everything before a release.)
// Besides the checks, it records the bar at every frame while it opens and closes (its shape, and how see-through it and its content are)
// into release\test-data\focus\motion.txt, so the motion can be read frame by frame.
class FocusUiTests
{
 static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
 static RectangleGeometry BarShape(UIElement bar)
 {
  return VisualTreeHelper.GetClip(bar) as RectangleGeometry;
 }
 static object Field(object value,string name){var f=value.GetType().GetField(name,Private);if(f==null)throw new Exception("No field "+name);return f.GetValue(value);}
 static void Check(bool value,string message){if(!value)throw new Exception(message);Console.WriteLine("PASS: "+message);}
 static async Task Until(Func<bool> done,int ms=3000){var watch=System.Diagnostics.Stopwatch.StartNew();while(!done()&&watch.ElapsedMilliseconds<ms)await Task.Delay(15);}
 [STAThread]static int Main(string[] args)
 {
  var app=new Application();int exit=0;
  app.Dispatcher.BeginInvoke(new Action(async()=>{try{if(args.Length>0&&args[0]=="shell-cpu")await ShellCpu();else if(args.Length>0&&args[0]=="big-open")await BigOpen();else if(args.Length>0&&args[0]=="ui-busy")await UiBusy();else if(args.Length>0&&args[0]=="move-cost")await MoveCost();else if(args.Length>0&&args[0]=="player-bg")await PlayerBackground(args.Length>1?args[1]:"now",args.Length>2?int.Parse(args[2]):32);else if(args.Length>0&&args[0]=="big-lyrics")await BigLyrics(args.Length>1&&args[1]=="real");else if(args.Length>0&&args[0]=="lyrics-click")await LyricsOnClick();else if(args.Length>0&&args[0]=="colors-time")await ColorsTime();else if(args.Length>0&&args[0]=="session-live")await SessionLive();else if(args.Length>0&&args[0]=="stretch-live")await StretchLive(args.Skip(1).ToArray());else if(args.Length>0&&args[0]=="profile-display-live")await ProfileDisplayLive();else if(args.Length>0&&args[0]=="game-crosshair")GameCrosshair();else if(args.Length>0&&args[0]=="page-shot")await PageShot(args.Length>1?args[1]:"Resolution");else await Run();}catch(Exception error){Console.WriteLine("FAIL: "+error.Message);Console.WriteLine(error);exit=1;}finally{app.Shutdown();}}));app.Run();return exit;
 }
 static async Task Run()
 {
  StateStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus-ui-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(StateStore.Folder);
  string output=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus");Directory.CreateDirectory(output);
  var shell=new Shell(true){WindowStartupLocation=WindowStartupLocation.Manual,Left=-20000,Top=-20000,Width=1180,Height=760};shell.Show();
  await Task.Delay(900);
  var bar=(PlayerBar)Field(shell,"playerBar");var arrow=(Button)Field(shell,"playerArrow");var dock=(Border)Field(shell,"playerDock");
  var pill=(SolidColorBrush)Field(shell,"dockPillBrush");var dockGlass=(LiquidGlass)Field(shell,"dockGlass");var barGlass=(LiquidGlass)Field(shell,"barGlass");
  var content=(UIElement)Field(bar,"barContent");
  Check(PlayerBar.ScreenRate>=60,"The bar's animations know the monitor's refresh rate ("+PlayerBar.ScreenRate+" Hz)");
  Check(ReferenceEquals(dockGlass.Tint,bar.Surface)&&ReferenceEquals(barGlass.Tint,bar.Surface),"The buttons' glass and the bar's glass both wear the bar's color");
  Check(Field(bar,"face")!=null&&((UIElement)Field(bar,"barGlassLayers")).Visibility==Visibility.Collapsed,"The bar wears the buttons' glass instead of its old layers");
  shell.SetMediaAvailable(true);await Task.Delay(400);
  bar.Core.SetTrack(new MediaTrack{Title="Focus track",Artist="Focus artist",Source="Fixture",Playing=true,CanPause=true,CanPlay=true,CanNext=true,CanPrevious=true,CanSeek=true,Duration=200,Position=60});
  Check(dock.Visibility==Visibility.Visible&&pill.Color.A==22&&dockGlass.Opacity>.99,"With media, the buttons show on their glass");
  Func<Point> dockAt=()=>dock.TransformToAncestor(shell).Transform(new Point());Point before=dockAt();
  var dockInBar=((Func<Rect?>)Field(bar,"GrowFrom"))();
  var log=new StringBuilder();
  var strip=(Border)Field(shell,"tabStrip");
  var edge=BarShape(strip);
  var toggle=typeof(Shell).GetMethod("RevealNavigation",Private);
  double rest=edge.Rect.Width;
  toggle.Invoke(shell,new object[]{true});await Task.Delay(110);
  Check(BarShape(strip)==edge&&edge.Rect.Left==0&&edge.Rect.Width>rest&&edge.RadiusX==12,"The top bar expands with a fixed rounded left edge");
  toggle.Invoke(shell,new object[]{false});await Task.Delay(470);
  Check(BarShape(strip)==edge&&edge.Rect.Width==rest&&strip.OpacityMask==null,"Reversing the top bar settles on the original right edge without swapping clips");
  // Opening.
  arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  var opening=await Record(shell,bar,content,dockGlass,log,"open",900);
  File.WriteAllText(Path.Combine(output,"motion.txt"),log.ToString());
  Console.WriteLine(string.Format("After opening: visible {0}, opacity {1:0.00}, clip {2}, content {3:0.00}, pill in bar {4}",bar.Visibility,bar.Opacity,BarShape(bar)==null?"none":((RectangleGeometry)BarShape(bar)).Rect.ToString(),content.Opacity,dockInBar));
  Check(bar.Visibility==Visibility.Visible&&bar.Opacity>.99&&BarShape(bar)==null&&content.Opacity>.99,"The bar ends fully open, unclipped, with its content shown");
  Check(opening.Count>10&&opening.First().Clip!=null,"The bar starts as a clipped shape ("+opening.Count+" frames recorded)");
  if(dockInBar!=null){var first=opening.First(f=>f.Clip!=null).Clip.Value;Check(Math.Abs(first.Right-dockInBar.Value.Right)<20&&first.Width<dockInBar.Value.Width*2.5,"The bar starts from the buttons' pill: "+first+" vs pill "+dockInBar.Value);}
  // Smoothness: the shape's width should change a little each frame, never jump.
  var widths=opening.Where(f=>f.Clip!=null).Select(f=>f.Clip.Value.Width).ToList();
  double biggest=0;for(int i=1;i<widths.Count;i++)biggest=Math.Max(biggest,Math.Abs(widths[i]-widths[i-1]));
  Check(widths.Count>8&&biggest<bar.ActualWidth*.35,"The bar widens in small steps (largest step "+Math.Round(biggest)+" px of "+Math.Round(bar.ActualWidth)+")");
  Check((dockAt()-before).Length<.5,"The buttons stay put while the bar opens");
  var early=opening.Where(f=>f.Ms<70).ToList();
  Check(early.Count>3&&early.All(f=>f.ContentOpacity<.05),"The bar's content stays hidden while the glass starts to grow (no flash): "+string.Join(",",early.Take(6).Select(f=>f.ContentOpacity.ToString("0.00")).ToArray()));
  double lastOpacity=0;bool dipped=false;foreach(var f in opening){if(f.ContentOpacity<lastOpacity-.05)dipped=true;lastOpacity=f.ContentOpacity;}
  Check(!dipped,"The bar's content only fades in while opening, never back out");
  Check(opening.Where(f=>f.Ms>160).All(f=>f.DockOpacity<.01),"The pill's own glass and border are gone a moment into opening (no box inside the bar)");
  double rise=0;for(int i=1;i<opening.Count;i++)rise=Math.Max(rise,opening[i].DockOpacity-opening[i-1].DockOpacity);
  Check(rise<.01,"The pill only fades away while the bar opens, never back");
  await Until(()=>pill.Color.A==0&&dockGlass.Opacity<.01);
  Check(pill.Color.A==0&&dockGlass.Opacity<.01,"The buttons' own glass fades once the bar is up");
  // Closing.
  arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  var closing=await Record(shell,bar,content,dockGlass,log,"close",700);
  var dipFrames=closing.Where(f=>f.Clip!=null&&f.BarOpacity<.99).ToList();
  Check(dipFrames.Count==0,"The bar stays fully solid while the pill fades in over it (no see-through moment): "+dipFrames.Count+" frames dipped");
  double pillWidth=closing.Where(f=>f.Clip!=null).Select(f=>f.Clip.Value.Width).DefaultIfEmpty(150).Min();
  Check(closing.Where(f=>f.Clip!=null&&f.Clip.Value.Width>pillWidth+2).All(f=>f.DockOpacity<.01),"The pill's glass and border stay hidden while the bar is still wider than the pill: "+string.Join("; ",closing.Where(f=>f.Clip!=null&&f.Clip.Value.Width>pillWidth+2&&f.DockOpacity>=.01).Take(4).Select(f=>f.Ms.ToString("0")+"ms w"+f.Clip.Value.Width.ToString("0")+" pill "+f.DockOpacity.ToString("0.00")).ToArray())+" (pill "+pillWidth+")");
  double jump=0;for(int i=1;i<closing.Count;i++)jump=Math.Max(jump,closing[i].DockOpacity-closing[i-1].DockOpacity);
  Check(jump<.35,"The pill's border fades in at the end of closing instead of appearing at once (largest step "+jump.ToString("0.00")+")");
  await Until(()=>bar.Visibility==Visibility.Collapsed&&dockGlass.Opacity>.99);
  Check(bar.Visibility==Visibility.Collapsed&&dockGlass.Opacity>.99&&pill.Color.A==22,"Closing draws the bar back into the buttons' glass");
  Check(content.Opacity>.99&&BarShape(bar)==null,"After closing, the bar is reset for next time");
  // Switching players: bar open, then the big player (the bar steps aside), then the mini player (the big player closes and the bar must stay away).
  arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>bar.Visibility==Visibility.Visible&&BarShape(bar)==null);
  var big=(Button)Field(shell,"bigPlayerButton");var mini=(Button)Field(shell,"playerDockButton");
  big.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>bar.Visibility==Visibility.Collapsed,2500);
  Check(bar.Visibility==Visibility.Collapsed,"Opening the big player puts the bar away");
  mini.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  var trace=new StringBuilder();var watch=System.Diagnostics.Stopwatch.StartNew();bool popped=false;
  while(watch.ElapsedMilliseconds<1500){if(bar.Visibility==Visibility.Visible)popped=true;var g=BarShape(bar) as RectangleGeometry;trace.Append(string.Format("{0:0}ms {1} op {2:0.00} clip {3}; ",watch.ElapsedMilliseconds,bar.Visibility,bar.Opacity,g==null?"none":g.Rect.Width.ToString("0")));await Task.Delay(100);}
  Check(!popped&&bar.Visibility==Visibility.Collapsed&&Field(shell,"mediaPlayer")!=null,"Switching from the big player to the mini player keeps the bar away the whole time (it must not pop up in between): "+trace);
  var compact=(MediaPlayerWindow)Field(shell,"mediaPlayer");
  var face=(Grid)Field(compact,"face");
  compact.AnimateEntry();await Task.Delay(65);
  Check(face.RenderTransform.Value.OffsetY>0&&face.RenderTransform.Value.M11<1&&face.Opacity<1,"Mini player rises, scales and fades in");
  await Task.Delay(300);
  Check(face.RenderTransform.Value.IsIdentity&&face.Opacity==1,"Mini player settles at full opacity and native scale");
  compact.AnimateEntry();await Task.Delay(60);
  var atClose=face.RenderTransform.Value;
  Check(compact.BeginDismissal(),"Mini player starts whole-window dismissal during entry");
  await Task.Delay(45);
  Check(face.RenderTransform.Value==atClose,"Closing mid-entry holds the live frame without reversing");
  await Until(()=>!compact.IsVisible);
  Check(!compact.IsVisible&&Field(shell,"mediaPlayer")==null,"Mini player fully closes and releases its window");
  File.WriteAllText(Path.Combine(output,"motion.txt"),log.ToString());
  Console.WriteLine("Frames and motion log: "+output);
  shell.Close();
 }
 // The whole window's CPU when idle, then with parts of it switched off one at a time, to see what costs what.
 static async Task ShellCpu()
 {
  StateStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus-cpu-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(StateStore.Folder);
  var shell=new Shell(true){WindowStartupLocation=WindowStartupLocation.CenterScreen,Width=1180,Height=760,ShowActivated=false};shell.Show();
  await Task.Delay(2500);
  var me=System.Diagnostics.Process.GetCurrentProcess();
  Func<string,Task> measure=async name=>{await Task.Delay(600);me.Refresh();double a=me.TotalProcessorTime.TotalMilliseconds;await Task.Delay(4000);me.Refresh();Console.WriteLine(string.Format("{0,-34} {1,5:0.0}% of a core",name,(me.TotalProcessorTime.TotalMilliseconds-a)/40));};
  await measure("idle, Home page");
  shell.SetMediaAvailable(true);await Task.Delay(400);
  await measure("with the player buttons");
  ((Button)Field(shell,"playerArrow")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(1000);
  await measure("with the player bar open");
  foreach(var name in new[]{"tabGlass","buttonsGlass","dockGlass","barGlass"}){var g=Field(shell,name) as UIElement;if(g!=null)g.Visibility=Visibility.Collapsed;}
  await measure("all glass hidden");
  ((UIElement)Field(shell,"flowHost")).Visibility=Visibility.Collapsed;((UIElement)Field(shell,"ambientBackdrop")).Visibility=Visibility.Collapsed;
  await measure("backgrounds hidden too");
  ((UIElement)Field(shell,"pageHost")).Visibility=Visibility.Collapsed;
  await measure("pages hidden too");
  shell.Close();
 }
 // Opens the big player and notes, at every frame, how far its background has turned, whether it is still one cached picture, and whether the
 // app's own backgrounds are put away, to find where its colors stop.
 static async Task BigOpen()
 {
  StateStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus-big-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(StateStore.Folder);
  var shell=new Shell(true){WindowStartupLocation=WindowStartupLocation.CenterScreen,Width=1180,Height=760,ShowActivated=false};shell.Show();
  await Task.Delay(1200);
  shell.SetMediaAvailable(true);await Task.Delay(300);
  var bar=(PlayerBar)Field(shell,"playerBar");
  var track=new MediaTrack{Title="Focus track",Artist="Focus artist",Source="Fixture",Playing=true,CanPause=true,CanPlay=true,CanNext=true,CanPrevious=true,CanSeek=true,Duration=200,Position=60};
  bar.Core.SetTrack(track);
  ((Button)Field(shell,"playerArrow")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(1000);
  var view=(BigPlayerView)Field(shell,"bigPlayerView");var backdrop=view.Backdrop;
  var turns=(RotateTransform[])Field(backdrop,"turns");
  var cover=new WriteableBitmap(64,64,96,96,PixelFormats.Bgra32,null);var px=new byte[64*64*4];for(int i=0;i<px.Length;i+=4){px[i]=(byte)(i%251);px[i+1]=90;px[i+2]=(byte)(200-i%180);px[i+3]=255;}cover.WritePixels(new Int32Rect(0,0,64,64),px,256,0);
  var log=new StringBuilder();var watch=System.Diagnostics.Stopwatch.StartNew();double last=0,lastAngle=double.NaN;int still=0;double longestStill=0,stillFrom=0,worstGap=0,worstAt=0;
  EventHandler tick=(s,e)=>
  {
   double ms=watch.Elapsed.TotalMilliseconds,angle=turns[0].Angle;
   if(ms-last>worstGap&&last>0){worstGap=ms-last;worstAt=ms;}
   bool moved=double.IsNaN(lastAngle)||Math.Abs(angle-lastAngle)>1e-6;
   if(!moved){if(still==0)stillFrom=last;still++;longestStill=Math.Max(longestStill,ms-stillFrom);}else still=0;
   log.AppendLine(string.Format("{0,7:0.0} ms gap {1,5:0.0}  angle {2,9:0.0000} {3}  cached {4}  running {5}  covered {6}",ms,ms-last,angle,moved?"moves":"STILL",view.CacheMode!=null,backdrop.Running,Field(shell,"backdropsCovered")));
   last=ms;lastAngle=angle;
  };
  ((Button)Field(shell,"bigPlayerButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  backdrop.SetCover(cover);
  CompositionTarget.Rendering+=tick;await Task.Delay(2500);CompositionTarget.Rendering-=tick;
  string output=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus");Directory.CreateDirectory(output);
  File.WriteAllText(Path.Combine(output,"big-open.txt"),log.ToString());
  var grow=(ScaleTransform)Field(view,"grow");
  Check(Math.Abs(grow.ScaleX-1)<1e-6&&Math.Abs(grow.ScaleY-1)<1e-6,string.Format("The open big player fills the whole window (scale {0:0.0000} x {1:0.0000}), no dark line at its edges",grow.ScaleX,grow.ScaleY));
  Check(longestStill<100,"The big player's colors keep moving while it opens (longest still "+longestStill.ToString("0")+" ms)");
  Console.WriteLine(string.Format("Big player open: longest UI gap {0:0.0} ms at {1:0} ms; background longest still {2:0} ms",worstGap,worstAt,longestStill));
  shell.Close();
 }
 // How busy the window's own thread is while the app sits still: the time spent in its work items, and how long the longest one takes.
 // Windows moves a dragged window on this same thread, so the busier it is, the fewer moves it can make a second.
 static async Task UiBusy()
 {
  StateStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus-busy-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(StateStore.Folder);
  var shell=new Shell(true){WindowStartupLocation=WindowStartupLocation.CenterScreen,Width=1180,Height=760,ShowActivated=false};shell.Show();
  await Task.Delay(2000);
  var hooks=shell.Dispatcher.Hooks;var watch=System.Diagnostics.Stopwatch.StartNew();double busy=0,longest=0;int count=0;
  var starts=new System.Collections.Generic.Dictionary<System.Windows.Threading.DispatcherOperation,double>();
  System.Windows.Threading.DispatcherHookEventHandler started=(s,e)=>{starts[e.Operation]=watch.Elapsed.TotalMilliseconds;};
  System.Windows.Threading.DispatcherHookEventHandler completed=(s,e)=>{double t;if(starts.TryGetValue(e.Operation,out t)){double d=watch.Elapsed.TotalMilliseconds-t;busy+=d;longest=Math.Max(longest,d);count++;starts.Remove(e.Operation);}};
  Func<string,Task> measure=async name=>{busy=0;longest=0;count=0;hooks.OperationStarted+=started;hooks.OperationCompleted+=completed;double a=watch.Elapsed.TotalMilliseconds;await Task.Delay(3000);hooks.OperationStarted-=started;hooks.OperationCompleted-=completed;double span=watch.Elapsed.TotalMilliseconds-a;
   Console.WriteLine(string.Format("{0,-30} thread busy {1,5:0.0}%  {2,5} items/s  longest {3,5:0.0} ms",name,busy*100/span,count*1000/span,longest));};
  await measure("idle, no media");
  shell.SetMediaAvailable(true);var bar=(PlayerBar)Field(shell,"playerBar");
  bar.Core.SetTrack(new MediaTrack{Title="Focus track",Artist="Focus artist",Source="Fixture",Playing=true,CanPause=true,CanPlay=true,CanNext=true,CanPrevious=true,CanSeek=true,Duration=200,Position=60});
  await Task.Delay(800);await measure("media, bar closed");
  ((Button)Field(shell,"playerArrow")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(1000);
  await measure("media, bar open");
  shell.Close();
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int cx,int cy,uint flags);
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern int GetWindowRgnBox(IntPtr window,out RECT box);
 struct RECT{public int Left,Top,Right,Bottom;}
 // What one step of dragging costs: Windows moves a dragged window with one SetWindowPos per mouse move, on the window's own thread.
 // Timed for Lucent's window and for plain windows, so the extra cost (if any) shows.
 static async Task MoveCost()
 {
  Application.Current.ShutdownMode=ShutdownMode.OnExplicitShutdown;
  StateStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus-move-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(StateStore.Folder);
  Func<Window,string,Task> time=async(window,name)=>
  {
   window.WindowStartupLocation=WindowStartupLocation.Manual;window.Left=100;window.Top=100;window.Width=1180;window.Height=760;window.ShowActivated=false;window.Show();
   await Task.Delay(1500);
   var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;RECT box;int region=GetWindowRgnBox(handle,out box);
   var watch=new System.Diagnostics.Stopwatch();double worst=0;const int steps=400;
   for(int i=0;i<steps;i++)
   {
    long a=System.Diagnostics.Stopwatch.GetTimestamp();
    SetWindowPos(handle,IntPtr.Zero,100+(i%80),100+(i%40),0,0,0x0001|0x0004|0x0010); // no size, no z-order, no activate
    double ms=(System.Diagnostics.Stopwatch.GetTimestamp()-a)*1000.0/System.Diagnostics.Stopwatch.Frequency;watch.Start();worst=Math.Max(worst,ms);watch.Stop();
    if(i%20==0)await Task.Delay(1);
   }
   var all=new System.Collections.Generic.List<double>();
   for(int i=0;i<steps;i++){long a=System.Diagnostics.Stopwatch.GetTimestamp();SetWindowPos(handle,IntPtr.Zero,100+(i%80),100+(i%40),0,0,0x0001|0x0004|0x0010);all.Add((System.Diagnostics.Stopwatch.GetTimestamp()-a)*1000.0/System.Diagnostics.Stopwatch.Frequency);}
   all.Sort();
   Console.WriteLine(string.Format("{0,-34} median {1,6:0.000} ms  90% {2,6:0.000} ms  worst {3,6:0.0} ms  region {4}",name,all[steps/2],all[steps*9/10],all.Max(),region==1?"none":region==2?"simple":region==3?"complex":"error"));
   window.Close();await Task.Delay(300);
  };
  await time(new Window{Content=new Grid{Background=Brushes.Black}},"plain WPF window");
  var chromed=new Window{Content=new Grid{Background=Brushes.Black}};
  System.Windows.Shell.WindowChrome.SetWindowChrome(chromed,new System.Windows.Shell.WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(5),CornerRadius=new CornerRadius(0),GlassFrameThickness=new Thickness(0)});
  await time(chromed,"plain window + Lucent's chrome");
  await time(new Shell(true),"Lucent (test mode)");
  await time(new Shell(false),"Lucent (real)");
  Application.Current.Shutdown();
 }
 // The players' background behind a black and white cover (hard shapes, like a photocopied collage), drawn at window size and saved twice:
 // as it is, and with its dark tones stretched so any steps or lines in the gradients are easy to see.
 static async Task PlayerBackground(string name,int detail)
 {
  const int C=600;var cover=new DrawingVisual();var rng=new Random(7);
  using(var dc=cover.RenderOpen())
  {
   dc.DrawRectangle(Brushes.White,null,new Rect(0,0,C,C));
   for(int i=0;i<14;i++){var g=new StreamGeometry();using(var s=g.Open()){double cx=rng.Next(C),cy=rng.Next(C),r=40+rng.Next(140);s.BeginFigure(new Point(cx+r,cy),true,true);for(int k=1;k<9;k++){double a=k*Math.PI*2/9,rr=r*(.5+rng.NextDouble());s.LineTo(new Point(cx+rr*Math.Cos(a),cy+rr*Math.Sin(a)),true,false);}}dc.DrawGeometry(Brushes.Black,null,g);}
   for(int i=0;i<40;i++)dc.DrawLine(new Pen(Brushes.Black,2),new Point(rng.Next(C),rng.Next(C)),new Point(rng.Next(C),rng.Next(C)));
  }
  BitmapSource coverBitmap;
  string songCover=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus","song-cover.png");
  if(File.Exists(songCover)){var loaded=new BitmapImage();loaded.BeginInit();loaded.CacheOption=BitmapCacheOption.OnLoad;loaded.UriSource=new Uri(songCover);loaded.EndInit();loaded.Freeze();coverBitmap=loaded;}
  else{var drawn=new RenderTargetBitmap(C,C,96,96,PixelFormats.Pbgra32);drawn.Render(cover);drawn.Freeze();coverBitmap=drawn;}
  var backdrop=FlowingBackdrop.ForPlayers();backdrop.Speed=0;backdrop.Detail=detail;
  var window=new Window{Width=1458,Height=765,Content=backdrop,WindowStyle=WindowStyle.None,ShowActivated=false,Left=-20000,Top=0};window.Show();
  await Task.Delay(300);backdrop.SetCover(coverBitmap);await Until(()=>backdrop.Ready,5000);await Task.Delay(900);
  int w=(int)backdrop.ActualWidth,h=(int)backdrop.ActualHeight;var shot=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);shot.Render(backdrop);
  var px=new byte[w*h*4];shot.CopyPixels(px,w*4,0);
  string output=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus");Directory.CreateDirectory(output);
  Action<byte[],string> save=(data,file)=>{var e=new PngBitmapEncoder();e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,data,w*4)));using(var f=File.Create(Path.Combine(output,file)))e.Save(f);};
  save(px,"player-bg-"+name+".png");
  var stretched=(byte[])px.Clone();int lo=255,hi=0;
  for(int i=0;i<px.Length;i+=4){int v=px[i+1];if(v<lo)lo=v;if(v>hi)hi=v;}
  int top=Math.Min(hi,lo+48);
  for(int i=0;i<px.Length;i+=4)for(int c=0;c<3;c++)stretched[i+c]=(byte)Math.Max(0,Math.Min(255,(px[i+c]-lo)*255/Math.Max(1,top-lo)));
  save(stretched,"player-bg-"+name+"-stretched.png");
  // How many places a row steps by one level and then stays flat for a while: the visible lines.
  int edges=0;for(int y=0;y<h;y+=4){int run=0,last=-1;for(int x=0;x<w;x++){int v=px[(y*w+x)*4+1];if(v==last)run++;else{if(run>=12&&last>=0&&Math.Abs(v-last)==1)edges++;run=0;last=v;}}}
  Console.WriteLine(string.Format("{0}: levels {1}-{2}, flat steps (contour lines) {3}",name,lo,hi,edges));
  // The same background with the cover where the big player shows it, as a preview of the player.
  var preview=new DrawingVisual();
  using(var dc=preview.RenderOpen())
  {
   dc.DrawImage(shot,new Rect(0,0,w,h));
   double side=370,left=(w-side)/2,topEdge=87;
   dc.PushOpacity(.35);dc.DrawRoundedRectangle(Brushes.Black,null,new Rect(left+4,topEdge+10,side,side),12,12);dc.Pop();
   dc.PushClip(new RectangleGeometry(new Rect(left,topEdge,side,side),12,12));dc.DrawImage(coverBitmap,new Rect(left,topEdge,side,side));dc.Pop();
  }
  var previewShot=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);previewShot.Render(preview);
  var pe=new PngBitmapEncoder();pe.Frames.Add(BitmapFrame.Create(previewShot));using(var f=File.Create(Path.Combine(output,"player-bg-"+name+"-preview.png")))pe.Save(f);
  window.Close();
 }
 // Turning lyrics on in the big player: how long the click itself takes, how long the lyrics take to be built when they arrive, and the longest
 // gaps between frames while the player slides over and the lyrics appear.
 // The real path when lyrics were fetched ahead: the lyrics are built in the same moment as the click, then the player slides over.
 // Notes the frames for a second, and the gaps between them, three times (the first time includes things done once).
 // The game session on the real PC, without a game: the power plan set to Balanced, a session started (it should switch to the fastest plan and
 // free memory) and ended (Balanced again), then the plan the user had put back.
 static async Task SessionLive()
 {
  StateStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","session-live-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(StateStore.Folder);
  Guid original=PowerPlans.Active();var plans=PowerPlans.List();
  Console.WriteLine("power plan now: "+PowerPlans.NameOf(original)+"; plans: "+string.Join(", ",plans.Select(p=>p.Name).ToArray()));
  var fastest=PowerPlans.Fastest(plans);Console.WriteLine("fastest: "+(fastest==null?"none":fastest.Name));
  try
  {
   Check(PowerPlans.SetActive(PowerPlans.Balanced)&&PowerPlans.Active()==PowerPlans.Balanced,"Switched to Balanced for the test");
   var shell=new Shell(true){WindowStartupLocation=WindowStartupLocation.Manual,Left=-20000,Top=0,Width=900,Height=600,ShowActivated=false};shell.Show();await Task.Delay(500);
   var prepare=typeof(Shell).GetMethod("PrepareSession",Private);var undo=typeof(Shell).GetMethod("UndoSession",Private);
   var state=new GameSessionState{Active=true,Started=DateTime.Now,Game="Test game",Executable=@"C:\Riot Games\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe"};
   var done=new System.Collections.Generic.List<string>();var clock=System.Diagnostics.Stopwatch.StartNew();
   await Task.Run(()=>prepare.Invoke(shell,new object[]{state,true,true,new System.Collections.Generic.List<string>(),new string[0],done,Guid.Empty}));
   Console.WriteLine("session started in "+clock.ElapsedMilliseconds+" ms: "+string.Join(" | ",done.ToArray()));
   Check(fastest!=null&&PowerPlans.Active()==fastest.Id,"The session switched to "+(fastest==null?"?":fastest.Name)+" (now "+PowerPlans.NameOf(PowerPlans.Active())+")");
   Check(state.PowerChanged&&state.PowerBefore==PowerPlans.Balanced.ToString(),"The session kept Balanced to go back to");
   var saved=GameSessionState.Load(StateStore.Folder);Check(saved!=null&&saved.PowerChanged,"The session was saved before its change");
   clock.Restart();string back=(string)await Task.Run(()=>undo.Invoke(shell,new object[]{state,true}));
   Console.WriteLine("session ended in "+clock.ElapsedMilliseconds+" ms: "+back);
   Check(PowerPlans.Active()==PowerPlans.Balanced,"The plan from before (Balanced) came back");
   // a plan picked by hand while playing is kept
   PowerPlans.SetActive(fastest.Id);state.PowerSet=fastest.Id.ToString();PowerPlans.SetActive(PowerPlans.PowerSaver);
   await Task.Run(()=>undo.Invoke(shell,new object[]{state,false}));
   Check(PowerPlans.Active()==PowerPlans.PowerSaver,"A plan picked by hand during the game was kept");
   shell.Close();
  }
  finally{PowerPlans.SetActive(original);Console.WriteLine("power plan put back: "+PowerPlans.NameOf(PowerPlans.Active()));}
 }
 // Window stretch on the real screen, with a test window instead of a game: the window is made borderless and narrow (full height, centred), the
 // stretch draws frames over the screen, the slider's change follows, and stopping puts the window back exactly as it was.
 static async Task StretchLive(string[] args)
 {
  var screen=System.Windows.Forms.Screen.PrimaryScreen.Bounds;
  var form=new System.Windows.Forms.Form{Text="Lucent stretch test",StartPosition=System.Windows.Forms.FormStartPosition.Manual,Left=screen.Left+100,Top=screen.Top+100,Width=1100,Height=700,BackColor=System.Drawing.Color.FromArgb(30,120,200)};
  var stripes=new System.Windows.Forms.Panel{Dock=System.Windows.Forms.DockStyle.Left,Width=200,BackColor=System.Drawing.Color.Orange};form.Controls.Add(stripes);
  form.Show();form.Activate();await Task.Delay(500);
  var before=form.Bounds;var styleBefore=(long)GetWindowLongPtr(form.Handle,-16);
  var engine=new WindowStretcher();string failed=null;bool ended=false;
  int fixtureFocused=1;
  engine.ForegroundProbe=window=>System.Threading.Volatile.Read(ref fixtureFocused)==1;
  var zoom=new DesktopGpuZoom();string zoomFailed=null;
  zoom.Failed+=m=>zoomFailed=m;
  engine.Failed+=m=>failed=m;engine.Ended+=()=>ended=true;
  try
  {
  zoom.Apply(1.25);
  for(int tries=0;tries<50&&zoom.FramesDrawn==0&&zoomFailed==null;tries++)await Task.Delay(50);
  if(zoom.FramesDrawn==0)throw new Exception(zoomFailed??"Zoom did not present a frame");
  engine.Apply(new StretchRequest{Window=form.Handle,Stretch=4/3.0});
  await Task.Delay(2500);
  var client=form.RectangleToScreen(form.ClientRectangle);long style=(long)GetWindowLongPtr(form.Handle,-16);
  Console.WriteLine("stretched 4:3: client "+client+", borderless "+((style&0x00C00000)==0)+", frames "+engine.FramesDrawn+(failed!=null?", failed: "+failed:""));
  int width=StretchShape.Width(screen.Width,4/3.0);
  bool okShape=Math.Abs(client.Width-width)<=2&&Math.Abs(client.Height-screen.Height)<=2&&Math.Abs(client.Left-(screen.Left+(screen.Width-width)/2))<=2&&(style&0x00C00000)==0;
  long frames=engine.FramesDrawn;
  long pausedZoom=zoom.FramesDrawn;
  double narrower=StretchShape.ForResolution(1280,1024,screen.Width,screen.Height);
  engine.Apply(new StretchRequest{Window=form.Handle,Stretch=narrower});
  await Task.Delay(1500);
  client=form.RectangleToScreen(form.ClientRectangle);
  Console.WriteLine("stretched 5:4: client "+client+", frames "+engine.FramesDrawn);
  bool okFollow=Math.Abs(client.Width-StretchShape.Width(screen.Width,narrower))<=2;
  if(zoom.FramesDrawn!=pausedZoom)throw new Exception("Zoom continued drawing during Stretch");
  System.Threading.Volatile.Write(ref fixtureFocused,0);await Task.Delay(350);
  long pausedStretch=engine.FramesDrawn;
  await Task.Delay(250);
  if(engine.FramesDrawn!=pausedStretch)throw new Exception("Stretch continued drawing away from the test window");
  for(int tries=0;tries<50&&zoom.FramesDrawn==pausedZoom&&zoomFailed==null;tries++)await Task.Delay(50);
  if(zoom.FramesDrawn==pausedZoom||zoomFailed!=null)throw new Exception(zoomFailed??"Zoom did not resume after Stretch lost focus");
  System.Threading.Volatile.Write(ref fixtureFocused,1);
  for(int tries=0;tries<50&&engine.FramesDrawn==pausedStretch&&failed==null;tries++)await Task.Delay(50);
  if(engine.FramesDrawn==pausedStretch)throw new Exception(failed??"Stretch did not redraw when focus returned");
  pausedZoom=zoom.FramesDrawn;
  engine.Dispose();await Task.Delay(800);
  var after=form.Bounds;long styleAfter=(long)GetWindowLongPtr(form.Handle,-16);
  Console.WriteLine("back: "+after+" (was "+before+"), style back "+(styleAfter==styleBefore)+", ended "+ended);
  bool okBack=after==before&&styleAfter==styleBefore&&ended;
  for(int tries=0;tries<50&&zoom.FramesDrawn==pausedZoom&&zoomFailed==null;tries++)await Task.Delay(50);
  if(zoom.FramesDrawn==pausedZoom||zoomFailed!=null)throw new Exception(zoomFailed??"Zoom did not resume after Stretch");
  if(!okShape)throw new Exception("the window did not take the stretch's shape");
  if(frames<5)throw new Exception("the stretch drew no frames");
  if(!okFollow)throw new Exception("the slider's change was not followed");
  if(!okBack)throw new Exception("the window was not put back as it was");
  if(failed!=null)throw new Exception(failed);
  Console.WriteLine("PASS: Zoom hands off to Stretch and resumes after the window size and style are restored.");
  }
  finally{engine.Dispose();zoom.Dispose();form.Close();}
 }
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtrRaw(IntPtr w,int index);
 static long GetWindowLongPtr(IntPtr w,int index){return GetWindowLongPtrRaw(w,index).ToInt64();}
 // No window is shown: a crosshair changed while a game runs is kept, unless that game brings its own.
 static void GameCrosshair()
 {
  var shell=new Shell(true);
  var prefs=(Preferences)Field(shell,"preferences");prefs.ProfileToast=false;
  Action<string,object[]> call=(name,args)=>typeof(Shell).GetMethod(name,Private).Invoke(shell,args);
  var start=prefs.Crosshair.OffsetX;
  var plain=new GameProfile {Name="Plain",Executable="plain.exe"};
  call("ApplyDetectedGameProfile",new object[]{plain});
  var edited=prefs.Crosshair.Copy();edited.OffsetX=start+7;prefs.Crosshair=edited;
  call("ApplyDetectedGameProfile",new object[]{null});
  Check(prefs.Crosshair.OffsetX==start+7,"A crosshair changed during a game without its own is kept");
  var own=prefs.Crosshair.Copy();own.OffsetX=start+20;
  var game=new GameProfile {Name="Own",Executable="own.exe",UseCrosshair=true,CrosshairOn=false,Crosshair=own};
  call("ApplyDetectedGameProfile",new object[]{game});
  Check(prefs.Crosshair.OffsetX==start+20,"The game's own crosshair is used");
  call("ApplyDetectedGameProfile",new object[]{null});
  Check(prefs.Crosshair.OffsetX==start+7,"The crosshair from before a game with its own comes back");
 }
 static async Task ProfileDisplayLive()
 {
  var main=DisplayService.GetDisplays().First(d=>d.IsPrimary);
  var initial=DisplayService.GetCurrentMode(main.DeviceName);
  var choices=DisplayService.GetModes(main.DeviceName)
      .Where(m=>m.BitsPerPixel==initial.BitsPerPixel&&m.Frequency==initial.Frequency&&m.Width>=1280&&m.Height>=720&&
                (m.Width!=initial.Width||m.Height!=initial.Height))
      .OrderBy(m=>Math.Abs((long)m.Width*m.Height-(long)initial.Width*initial.Height)).Take(2).ToArray();
  if(choices.Length<2)throw new Exception("Two alternate supported monitor modes are needed for the live check.");
  Func<DisplayMode,bool> matches=expected=>{
   var now=DisplayService.GetCurrentMode(main.DeviceName);
   return now!=null&&now.Width==expected.Width&&now.Height==expected.Height&&now.Frequency==expected.Frequency;
  };
  StateStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","profile-display-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(StateStore.Folder);
  var shell=new Shell(true);
  var prefs=(Preferences)Field(shell,"preferences");
  prefs.ProfileToast=false;
  var game=new GameProfile {Name="Display fixture",Executable="fixture.exe",UseResolution=true,
      ResolutionWidth=choices[0].Width,ResolutionHeight=choices[0].Height,RestoreDisplayOnAltTab=true};
  Action<string,object[]> call=(name,args)=>typeof(Shell).GetMethod(name,Private).Invoke(shell,args);
  Action<bool> focus=foreground=>{
   call("ObserveProfileDisplayFocus",new object[]{foreground});
   call("ObserveProfileDisplayFocus",new object[]{foreground});
  };
  try
  {
   shell.TestMode=false;
   call("ApplyGameExtras",new object[]{game});
   ((System.Windows.Threading.DispatcherTimer)Field(shell,"profileDisplayTimer")).Stop();
   Check(matches(initial),"Game display change waits for focus");
   focus(true);await Task.Delay(250);
   Check(matches(choices[0]),"Focus applies the saved game resolution");
   focus(false);await Task.Delay(250);
   Check(matches(initial),"Focus loss restores the previous resolution");
   focus(true);await Task.Delay(250);
   Check(matches(choices[0]),"Focus return reapplies the saved game resolution");
   call("RestoreAfterGame",new object[0]);
   Check(matches(initial),"Quitting restores the prior resolution");
   game.RestoreDisplayOnAltTab=false;
   call("ApplyGameExtras",new object[]{game});
   Check(matches(choices[0]),"Game resolution without the Alt+Tab option applies immediately");
   typeof(Shell).GetField("lastAutoProfile",Private).SetValue(shell,game.Executable);
   call("ApplyDetectedGameProfile",new object[]{null});
   Check(matches(initial),"Game exit restores the original mode even with Alt+Tab restore off");
   call("ApplyGameExtras",new object[]{game});
   var now=DisplayService.GetCurrentMode(main.DeviceName);
   var change=DisplayService.Apply(choices[1],now,false,false);
   Check(change.IsSuccess&&matches(choices[1]),"Manual resolution change was applied");
   call("RestoreAfterGame",new object[0]);
   Check(matches(choices[1]),"Quitting preserves the manually changed mode");
  }
  finally
  {
   try
   {
    if(!matches(initial))
    {
     var now=DisplayService.GetCurrentMode(main.DeviceName);
     var restore=DisplayService.Apply(initial,now,false,false);
     if(!restore.IsSuccess)throw new Exception("Could not restore the original mode: "+restore.ErrorMessage);
    }
   }
   finally{shell.TestMode=true;shell.Close();}
  }
  Check(matches(initial),"Live check restored the original monitor mode");
 }

 // A picture of one page of the app (the top of it), to check how it looks without a screenshot of the screen.
 static async Task PageShot(string page)
 {
  StateStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus-page-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(StateStore.Folder);
  var shell=new Shell(true){WindowStartupLocation=WindowStartupLocation.Manual,Left=-20000,Top=0,Width=1280,Height=820,ShowActivated=false};shell.Show();
  await Task.Delay(900);
  if(page=="About"){typeof(Shell).GetMethod("SetSettingsOpen",Private).Invoke(shell,new object[]{true});typeof(Shell).GetMethod("SelectSettingsCategory",Private|BindingFlags.Public).Invoke(shell,new object[]{"About"});await Task.Delay(600);
   Func<DependencyObject,Button> find=null;find=o=>{for(int i=0;i<VisualTreeHelper.GetChildrenCount(o);i++){var c=VisualTreeHelper.GetChild(o,i);var b=c as Button;if(b!=null&&(b.Content as string)=="Download logs")return b;var r=find(c);if(r!=null)return r;}return null;};
   var logs=find((DependencyObject)shell.Content);Check(logs!=null&&logs.ActualWidth>80,"About has a button to download logs");logs.BringIntoView();}
  else if(page=="Settings")typeof(Shell).GetMethod("SetSettingsOpen",Private).Invoke(shell,new object[]{true});
  else typeof(Shell).GetMethod("ShowPage",Private).Invoke(shell,new object[]{page});
  await Task.Delay(1200);
  var root=(FrameworkElement)shell.Content;int w=(int)root.ActualWidth,h=(int)root.ActualHeight;
  var shot=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);shot.Render(root);
  var e=new PngBitmapEncoder();e.Frames.Add(BitmapFrame.Create(shot));
  string output=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus");Directory.CreateDirectory(output);
  using(var f=File.Create(Path.Combine(output,"page-"+page+".png")))e.Save(f);
  Console.WriteLine("saved page-"+page+".png");shell.Close();
 }
 // How long the colors of a new cover take to work out, for each kind of background, one at a time and all at once (as on a song change).
 static async Task ColorsTime()
 {
  string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus","song-cover.png");
  var cover=new BitmapImage();cover.BeginInit();cover.CacheOption=BitmapCacheOption.OnLoad;cover.UriSource=new Uri(path);cover.EndInit();cover.Freeze();
  Func<string,Func<object>,Task> time=async(name,make)=>{await Task.Run(make);var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<3;i++)await Task.Run(make);Console.WriteLine(string.Format("{0,-34} {1,6:0} ms",name,w.Elapsed.TotalMilliseconds/3));};
  await time("players, detail 32 (mini)",()=>FlowingBackdrop.SmoothSet(cover,2,185,0,32));
  await time("players, detail 40 (app, big)",()=>FlowingBackdrop.SmoothSet(cover,2,185,0,40));
  await time("rich (mode 1)",()=>FlowingBackdrop.SmoothSet(cover,1,140,0,32));
  await time("plain (mode 0)",()=>FlowingBackdrop.SmoothSet(cover,0,140,0,32));
  var all=System.Diagnostics.Stopwatch.StartNew();
  await Task.WhenAll(Task.Run(()=>FlowingBackdrop.SmoothSet(cover,2,185,0,40)),Task.Run(()=>FlowingBackdrop.SmoothSet(cover,2,185,0,40)),Task.Run(()=>FlowingBackdrop.SmoothSet(cover,2,185,0,32)),Task.Run(()=>FlowingBackdrop.SmoothSet(cover,0,140,0,32)));
  Console.WriteLine(string.Format("{0,-34} {1,6:0} ms","all at once (song change)",all.Elapsed.TotalMilliseconds));
 }
 static async Task LyricsOnClick()
 {
  StateStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus-click-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(StateStore.Folder);
  var result=await Task.Run(()=>LyricsService.Find("Fukit","Yeat",148));
  if(result==null){Console.WriteLine("no lyrics found (offline?)");return;}
  var shell=new Shell(true){WindowStartupLocation=WindowStartupLocation.CenterScreen,Width=1458,Height=800,ShowActivated=false};shell.Show();
  await Task.Delay(1200);shell.SetMediaAvailable(true);await Task.Delay(300);
  ((PlayerBar)Field(shell,"playerBar")).Core.SetTrack(new MediaTrack{Title="Fukit",Artist="Yeat",Source="Fixture",Playing=true,CanPause=true,CanPlay=true,CanNext=true,CanPrevious=true,CanSeek=true,Duration=148,Position=40});
  var view=(BigPlayerView)Field(shell,"bigPlayerView");
  ((Button)Field(shell,"bigPlayerButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(1500);
  if((bool)Field(view,"lyricsOn")){view.ToggleLyrics();await Task.Delay(800);}
  view.Core.SetTrack(new MediaTrack{Title="Fukit",Artist="Yeat",Source="Fixture",Playing=true,CanPause=true,CanPlay=true,CanNext=true,CanPrevious=true,CanSeek=true,Duration=148,Position=40});await Task.Delay(300);
  var playing=view.Core.Track;Console.WriteLine("big player track: "+(playing==null?"none":playing.Title));
  var prepare=typeof(BigPlayerView).GetMethod("PrepareLyrics",Private);
  if(playing!=null){prepare.Invoke(view,new object[]{playing.Source+"|"+playing.Title+"|"+playing.Artist,result});await Task.Delay(1500);}
  Func<string,Action,Task> part=async(name,act)=>{var w=System.Diagnostics.Stopwatch.StartNew();var ts=new System.Collections.Generic.List<double>();EventHandler tk=(s,e)=>ts.Add(w.Elapsed.TotalMilliseconds);CompositionTarget.Rendering+=tk;act();await Task.Delay(600);CompositionTarget.Rendering-=tk;double g=ts.Count>0?ts[0]:600;for(int i=1;i<ts.Count;i++)g=Math.Max(g,ts[i]-ts[i-1]);Console.WriteLine(string.Format("  part {0,-28} worst wait {1:0} ms",name,g));};
  var column=(FrameworkElement)Field(view,"column");var face=(FrameworkElement)Field(view,"lyricsFace");var lyricsPanel=(FrameworkElement)Field(view,"lyricsView");
  await part("column picture",()=>column.CacheMode=new BitmapCache());column.CacheMode=null;
  await part("button glow",()=>face.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.White,BlurRadius=12,ShadowDepth=0,Opacity=.8});face.Effect=null;
  await part("lyrics shown",()=>{lyricsPanel.Opacity=1;lyricsPanel.Visibility=Visibility.Visible;});lyricsPanel.Opacity=0;lyricsPanel.Visibility=Visibility.Hidden;
  await part("column slide",()=>column.BeginAnimation(FrameworkElement.MarginProperty,new System.Windows.Media.Animation.ThicknessAnimation(new Thickness(100,0,0,0),TimeSpan.FromMilliseconds(320))));column.BeginAnimation(FrameworkElement.MarginProperty,null);
  var hooks=shell.Dispatcher.Hooks;var opStart=new System.Collections.Generic.Dictionary<System.Windows.Threading.DispatcherOperation,double>();var longOps=new System.Collections.Generic.List<string>();var opClock=System.Diagnostics.Stopwatch.StartNew();
  System.Windows.Threading.DispatcherHookEventHandler opBegin=(s,e)=>opStart[e.Operation]=opClock.Elapsed.TotalMilliseconds;
  System.Windows.Threading.DispatcherHookEventHandler opEnd=(s,e)=>{double t;if(!opStart.TryGetValue(e.Operation,out t))return;opStart.Remove(e.Operation);double d=opClock.Elapsed.TotalMilliseconds-t;if(d<20)return;string what="?";try{var f=typeof(System.Windows.Threading.DispatcherOperation).GetField("_method",BindingFlags.Instance|BindingFlags.NonPublic);var m=f==null?null:f.GetValue(e.Operation) as Delegate;if(m!=null)what=m.Method.DeclaringType.Name+"."+m.Method.Name;}catch(Exception){}longOps.Add(string.Format("{0:0}ms took {1:0} ms: {2} ({3})",t,d,what,e.Operation.Priority));};
  for(int round=0;round<3;round++)
  {
   var watch=System.Diagnostics.Stopwatch.StartNew();var times=new System.Collections.Generic.List<double>();
   EventHandler tick=(s,e)=>times.Add(watch.Elapsed.TotalMilliseconds);
   CompositionTarget.Rendering+=tick;
   if(playing!=null){prepare.Invoke(view,new object[]{playing.Source+"|"+playing.Title+"|"+playing.Artist,result});await Task.Delay(1500);}
   watch.Restart();times.Clear();
   longOps.Clear();opClock.Restart();hooks.OperationStarted+=opBegin;hooks.OperationCompleted+=opEnd;
   view.ToggleLyrics();if(playing==null){view.Lyrics.SetLyrics(result);view.Lyrics.Update(40);}
   double click=watch.Elapsed.TotalMilliseconds;
   await Task.Delay(1000);CompositionTarget.Rendering-=tick;hooks.OperationStarted-=opBegin;hooks.OperationCompleted-=opEnd;foreach(var op in longOps)Console.WriteLine("    slow task at "+op);
   double first=times.Count>0?times[0]:-1,worst=0,at=0;for(int i=1;i<times.Count;i++)if(times[i]-times[i-1]>worst){worst=times[i]-times[i-1];at=times[i];}
   Console.WriteLine(string.Format("round {0}: click+build {1:0} ms, first frame at {2:0} ms, {3} frames, longest gap {4:0} ms ending at {5:0} ms",round+1,click,first,times.Count,worst,at));
   view.ToggleLyrics();await Task.Delay(900);
  }
  shell.Close();
 }
 static async Task BigLyrics(bool real)
 {
  StateStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus-lyrics-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(StateStore.Folder);
  var shell=new Shell(!real){WindowStartupLocation=WindowStartupLocation.CenterScreen,Width=1458,Height=800,ShowActivated=false};shell.Show();
  await Task.Delay(1200);shell.SetMediaAvailable(true);await Task.Delay(300);
  var bar=(PlayerBar)Field(shell,"playerBar");
  bar.Core.SetTrack(real?new MediaTrack{Title="Fukit",Artist="Yeat",Source="Fixture",Playing=true,CanPause=true,CanPlay=true,CanNext=true,CanPrevious=true,CanSeek=true,Duration=148,Position=40}:new MediaTrack{Title="Focus track",Artist="Focus artist",Source="Fixture",Playing=true,CanPause=true,CanPlay=true,CanNext=true,CanPrevious=true,CanSeek=true,Duration=200,Position=60});
  var view=(BigPlayerView)Field(shell,"bigPlayerView");
  ((Button)Field(shell,"bigPlayerButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(1500);
  if((bool)Field(view,"lyricsOn")){view.ToggleLyrics();await Task.Delay(800);}
  if(real){LyricsResult known;await Until(()=>LyricsService.TryCached("Fukit","Yeat",out known),6000);Console.WriteLine("lyrics fetched ahead: "+LyricsService.TryCached("Fukit","Yeat",out known));}
  Func<string,int,Task> frames=async(name,ms)=>
  {
   var watch=System.Diagnostics.Stopwatch.StartNew();double last=0,worst=0,worstAt=0;int count=0;
   EventHandler tick=(s,e)=>{double t=watch.Elapsed.TotalMilliseconds;if(count>0&&t-last>worst){worst=t-last;worstAt=t;}last=t;count++;};
   CompositionTarget.Rendering+=tick;await Task.Delay(ms);CompositionTarget.Rendering-=tick;
   Console.WriteLine(string.Format("{0,-30} {1,4} frames, longest gap {2,6:0.0} ms at {3,5:0} ms",name,count,worst,worstAt));
  };
  for(int round=0;round<2;round++)
  {
   var clock=System.Diagnostics.Stopwatch.StartNew();
   view.ToggleLyrics();
   Console.WriteLine(string.Format("round {0}: the click itself took {1:0.0} ms",round+1,clock.Elapsed.TotalMilliseconds));
   await frames("  sliding over",700);
   var lines=string.Join("\n",Enumerable.Range(0,70).Select(k=>"["+(k*3/60).ToString("00")+":"+(k*3%60).ToString("00")+".00] this is lyric line number "+k+" of the song"));
   clock.Restart();
   var setting=frames("  lyrics arriving",900);
   if(!real){view.Lyrics.SetLyrics(LyricsService.Parse(lines,null));view.Lyrics.Update(60);}
   Console.WriteLine(string.Format("  building the lyrics took {0:0.0} ms",clock.Elapsed.TotalMilliseconds));
   await setting;
   view.ToggleLyrics();await Task.Delay(900);
  }
  shell.Close();
 }
 sealed class Frame {public double Ms;public Rect? Clip;public double BarOpacity,ContentOpacity,DockOpacity;}
 // Notes the bar's state every few milliseconds and keeps a picture of the bottom of the window at each step, as one tall sheet.
 // Notes the bar's state at every frame WPF draws (no pictures here: drawing a picture of the window is slow and would itself stall the motion).
 static async Task<System.Collections.Generic.List<Frame>> Record(Shell shell,PlayerBar bar,UIElement content,UIElement dockGlass,StringBuilder log,string name,int ms)
 {
  var frames=new System.Collections.Generic.List<Frame>();
  var watch=System.Diagnostics.Stopwatch.StartNew();
  EventHandler tick=(s,e)=>
  {
   var shape=BarShape(bar) as RectangleGeometry;
   var f=new Frame{Ms=watch.Elapsed.TotalMilliseconds,Clip=shape==null?(Rect?)null:shape.Rect,BarOpacity=bar.Opacity,ContentOpacity=content.Opacity,DockOpacity=dockGlass.Opacity};
   frames.Add(f);
   log.AppendLine(string.Format("{0} {1,6:0.0} ms  clip {2,-28} bar {3:0.00}  content {4:0.00}  pill glass {5:0.00}",name,f.Ms,f.Clip.HasValue?string.Format("{0:0},{1:0} {2:0}x{3:0}",f.Clip.Value.X,f.Clip.Value.Y,f.Clip.Value.Width,f.Clip.Value.Height):"none",f.BarOpacity,f.ContentOpacity,f.DockOpacity));
  };
  CompositionTarget.Rendering+=tick;
  await Task.Delay(ms);
  CompositionTarget.Rendering-=tick;
  double span=frames.Count>1?frames.Last().Ms-frames.First().Ms:0,gap=0;
  for(int i=1;i<frames.Count;i++)gap=Math.Max(gap,frames[i].Ms-frames[i-1].Ms);
  log.AppendLine(string.Format("{0}: {1} frames in {2:0} ms ({3:0} per second), longest gap {4:0.0} ms",name,frames.Count,span,span>0?frames.Count*1000/span:0,gap));
  Console.WriteLine(string.Format("{0}: {1} frames, {2:0} per second, longest gap {3:0.0} ms",name,frames.Count,span>0?frames.Count*1000/span:0,gap));
  return frames;
 }
 // Pictures of the bottom of the window while the bar moves, as one tall sheet (slow to make, so taken on a separate open and close).
 static async Task Pictures(Shell shell,Button arrow,string name,int count,int every)
 {
  var root=(FrameworkElement)shell.Content;int w=(int)root.ActualWidth,h=(int)root.ActualHeight,top=Math.Max(0,h-130);
  var strips=new System.Collections.Generic.List<BitmapSource>();
  arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  var watch=System.Diagnostics.Stopwatch.StartNew();
  for(int i=0;i<count;i++)
  {
   while(watch.ElapsedMilliseconds<i*every)await Task.Delay(5);
   var full=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);full.Render(root);
   strips.Add(new CroppedBitmap(full,new Int32Rect(0,top,w,h-top)));
  }
  int sh=strips[0].PixelHeight;var sheet=new DrawingVisual();
  using(var dc=sheet.RenderOpen()){for(int i=0;i<strips.Count;i++)dc.DrawImage(strips[i],new Rect(0,i*sh,w,sh));}
  var target=new RenderTargetBitmap(w,sh*strips.Count,96,96,PixelFormats.Pbgra32);target.Render(sheet);
  var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(target));
  using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data","focus",name+"-frames.png")))encoder.Save(file);
  await Task.Delay(900);
 }
}
