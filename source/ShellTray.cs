using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Forms=System.Windows.Forms;

namespace Lucent
{
    // One line of the tray menu. A separator has no title.
    internal sealed class TrayEntry
    {
        public string Title,Detail;
        public Action Run;
        public bool Danger,Separator;
        public static TrayEntry Line(string title,Action run,string detail=null,bool danger=false){return new TrayEntry {Title=title,Run=run,Detail=detail,Danger=danger};}
        public static TrayEntry Divider(){return new TrayEntry {Separator=true};}
    }

    // Text-only shortcuts. Live controls belong in the Quick Panel.
    internal sealed class TrayPopup:Window
    {
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr window);
        readonly List<Border> rows=new List<Border>();
        readonly List<TrayEntry> lines=new List<TrayEntry>();
        readonly Border card;
        int hot=-1;
        bool chosen;
        internal Border Card {get{return card;}}
        internal IList<TrayEntry> Lines {get{return lines;}}
        internal int Hot {get{return hot;}}
        internal bool Chosen {get{return chosen;}}

        public TrayPopup(IEnumerable<TrayEntry> entries)
        {
            WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=false;Topmost=true;
            ResizeMode=ResizeMode.NoResize;SizeToContent=SizeToContent.WidthAndHeight;ShowActivated=true;
            Foreground=Brushes.White;FontFamily=Design.Font;FontSize=14;FontWeight=FontWeights.Medium;UseLayoutRounding=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
            var list=new StackPanel {MinWidth=194};
            foreach(var entry in entries)
            {
                if(entry.Separator){list.Children.Add(Rule());continue;}
                lines.Add(entry);
                var row=Row(entry,lines.Count-1);
                rows.Add(row);
                list.Children.Add(row);
            }
            card=new Border {Background=new SolidColorBrush(Color.FromArgb(217,21,21,24)),CornerRadius=new CornerRadius(9),Padding=new Thickness(5),Child=list,
                RenderTransform=new TranslateTransform(0,8)};
            // The shadow is its own plain shape behind the card and is kept as a picture, so lighting a row never makes the window
            // redraw a blurred shadow (that is what made the menu lag when the pointer moved quickly over it).
            var shadow=new Border {BorderBrush=Brushes.Black,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),CacheMode=new BitmapCache(),
                RenderTransform=card.RenderTransform,Effect=new DropShadowEffect {BlurRadius=14,ShadowDepth=3,Opacity=.35,Color=Colors.Black}};
            // Leave the middle of the shadow empty so the desktop shows through.
            shadow.Opacity=.45;
            var stack=new Grid();stack.Children.Add(shadow);stack.Children.Add(card);
            // Room around the card for its shadow, which a transparent window can show.
            Content=new Border {Padding=new Thickness(14,14,14,14),Child=stack};
            Opacity=0;
            Deactivated+=(s,e)=>Dismiss();
            PreviewKeyDown+=OnKey;
            Loaded+=(s,e)=>
            {
                Design.Animate(this,OpacityProperty,0,1,130);
                ((TranslateTransform)card.RenderTransform).BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(8,0,TimeSpan.FromMilliseconds(170)){EasingFunction=new CubicEase {EasingMode=EasingMode.EaseOut}});
                Activate();Focus();
            };
        }
        static Border Rule()
        {
            return new Border {Height=1,Background=new SolidColorBrush(Color.FromArgb(34,255,255,255)),Margin=new Thickness(7,4,7,4)};
        }
        Border Row(TrayEntry entry,int index)
        {
            var dock=new DockPanel();
            var ink=entry.Danger?new SolidColorBrush(Color.FromRgb(255,128,128)):Brushes.White;
            if(!string.IsNullOrEmpty(entry.Detail))
            {
                var detail=new TextBlock {Text=entry.Detail,FontSize=12,Foreground=new SolidColorBrush(Color.FromRgb(160,160,166)),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
                DockPanel.SetDock(detail,Dock.Right);dock.Children.Add(detail);
            }
            dock.Children.Add(new TextBlock {Text=entry.Title,FontSize=13,FontWeight=FontWeights.Medium,Foreground=ink,VerticalAlignment=VerticalAlignment.Center});
            var row=new Border {CornerRadius=new CornerRadius(5),Padding=new Thickness(12,0,12,0),Height=28,Background=new SolidColorBrush(Color.FromArgb(0,255,255,255)),Cursor=Cursors.Hand,Child=dock,Tag=entry.Title};
            System.Windows.Automation.AutomationProperties.SetName(row,entry.Title);
            row.MouseEnter+=(s,e)=>Highlight(index);
            row.MouseLeftButtonUp+=(s,e)=>Choose(index);
            return row;
        }
        // One row is lit at a time, whether the pointer or the arrow keys put it there.
        internal void Highlight(int index)
        {
            int before=hot;
            hot=index;
            // Only the row that lost the light and the row that gained it change; the rest are left alone.
            if(before!=hot)Light(before,false);
            Light(hot,true);
        }
        void Light(int index,bool on)
        {
            if(index<0||index>=rows.Count)return;
            byte alpha=(byte)(on?(lines[index].Danger?34:22):0);
            var brush=(SolidColorBrush)rows[index].Background;
            brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(Color.FromArgb(alpha,255,lines[index].Danger?(byte)110:(byte)255,lines[index].Danger?(byte)110:(byte)255),TimeSpan.FromMilliseconds(60)));
        }
        internal void Choose(int index)
        {
            if(chosen||index<0||index>=lines.Count)return;
            chosen=true;
            var run=lines[index].Run;
            Close();
            // After the menu is gone, so what it opens is not pulled behind it.
            if(run!=null)Dispatcher.BeginInvoke(new Action(run));
        }
        void Dismiss(){if(!chosen&&IsVisible){chosen=true;Close();}}
        void OnKey(object sender,KeyEventArgs e)
        {
            if(e.Key==Key.Escape){Dismiss();e.Handled=true;}
            else if(e.Key==Key.Down){Highlight(hot<0?0:(hot+1)%rows.Count);e.Handled=true;}
            else if(e.Key==Key.Up){Highlight(hot<=0?rows.Count-1:hot-1);e.Handled=true;}
            else if(e.Key==Key.Enter||e.Key==Key.Space){if(hot>=0)Choose(hot);e.Handled=true;}
        }
        // Where the menu goes: above the pointer when the tray is at the bottom, always fully on the screen.
        internal static System.Drawing.Point Place(System.Drawing.Point pointer,System.Drawing.Size size,System.Drawing.Rectangle work)
        {
            int x=Math.Min(pointer.X,work.Right-size.Width-6);
            x=Math.Max(work.Left+6,x);
            int y=pointer.Y<work.Top?work.Top+6:Math.Min(pointer.Y-size.Height+10,work.Bottom-size.Height-6);
            y=Math.Max(work.Top+6,y);
            return new System.Drawing.Point(x,y);
        }
        // Shows the menu next to the pointer, in pixels of the screen the pointer is on.
        public void ShowAt(System.Drawing.Point pointer)
        {
            Show();
            var handle=new WindowInteropHelper(this).Handle;
            uint dpi=handle==IntPtr.Zero?96:GetDpiForWindow(handle);
            double scale=dpi<=0?1:dpi/96d;
            UpdateLayout();
            var size=new System.Drawing.Size((int)Math.Ceiling(ActualWidth*scale),(int)Math.Ceiling(ActualHeight*scale));
            var work=Forms.Screen.FromPoint(pointer).WorkingArea;
            var at=Place(pointer,size,work);
            SetWindowPos(handle,new IntPtr(-1),at.X,at.Y,0,0,0x0001|0x0010);
        }
    }

    internal sealed partial class Shell
    {
        void SetupTray()
        {
            tray=new Forms.NotifyIcon {Text="Lucent",Icon=new System.Drawing.Icon(Path.Combine(Lucent.Entry.AssetDirectory,"Lucent.ico")),Visible=true};
            tray.MouseUp+=(s,e)=>{if(e.Button==Forms.MouseButtons.Right)ShowTrayMenu();};
            tray.DoubleClick+=(s,e)=>Open(page);
            Microsoft.Win32.SystemEvents.SessionEnding+=OnSessionEnding;
        }
        internal List<TrayEntry> TrayEntries()
        {
            return new List<TrayEntry>
            {
                TrayEntry.Line("Open Lucent",()=>Open("Home")),
                TrayEntry.Line("Quick Panel",ToggleQuickPanel),
                TrayEntry.Divider(),
                TrayEntry.Line("Games",()=>Open("Profiles")),
                TrayEntry.Line("Color",()=>Open("Video")),
                TrayEntry.Line("Display",()=>Open("Resolution")),
                TrayEntry.Line("Crosshair",()=>Open("Crosshair")),
                TrayEntry.Line("Vision",()=>Open("Visual tools")),
                TrayEntry.Line("Boost",()=>Open("Game Boost")),
                TrayEntry.Divider(),
                TrayEntry.Line("Settings",()=>Open("Settings")),
                TrayEntry.Line("Switch resolution",TogglePair,preferences.SwitchKey==0?null:BindText(preferences.SwitchKey)),
                TrayEntry.Divider(),
                TrayEntry.Line("Close Lucent",ExitApp,null,true)
            };
        }
        void ShowTrayMenu()
        {
            if(trayPopup!=null){try{trayPopup.Close();}catch(Exception){}trayPopup=null;}
            var popup=new TrayPopup(TrayEntries());
            trayPopup=popup;
            popup.Closed+=(s,e)=>{if(trayPopup==popup)trayPopup=null;};
            popup.ShowAt(Forms.Cursor.Position);
        }

    }
}
