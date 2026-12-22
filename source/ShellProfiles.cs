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
    // Game profiles: the Profiles page, saved looks and automatic switching.
    internal sealed partial class Shell
    {
        Button profileBack;
        LiquidGlass floatingGameBack;
        void AddFloatingGameBack()
        {
            var button=Action("",BackToGames);
            button.Content=new System.Windows.Shapes.Path {
                Data=Geometry.Parse("M 8,1 L 1,8 8,15 M 1,8 L 17,8"),Stroke=Brushes.White,
                StrokeThickness=1.8,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                StrokeLineJoin=PenLineJoin.Round,Width=18,Height=16};
            button.Margin=button.Padding=new Thickness(0);button.MinHeight=button.MinWidth=0;
            button.HorizontalAlignment=HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment=HorizontalAlignment.Center;button.VerticalContentAlignment=VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(button,"Back to games");
            floatingGameBack=new LiquidGlass(12){Content=button,Width=36,Height=36,Visibility=Visibility.Collapsed,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,PageTop,0,0)};
            floatingGameBack.SetSources(ambientBackdrop,flowHost,pageHost);
            floatingGameBack.BlurOn=GlassOn;
            pageArea.Children.Add(floatingGameBack);
        }
        void UpdateGameBack()
        {
            if(floatingGameBack==null)return;
            bool show=page=="Profiles"&&profileBack!=null&&profileBack.IsVisible&&contentScroll!=null&&
                contentScroll.IsAncestorOf(profileBack)&&profileBack.TranslatePoint(new Point(0,profileBack.ActualHeight),contentScroll).Y<=PageTop;
            floatingGameBack.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        }
        FrameworkElement ProfilesPage()
        {
            var rootView=new StackPanel {Margin=new Thickness(0,16,0,5)};
            gameView=GameLibraryCard();
            rootView.Children.Add(gameView);
            var stack=profileView=new StackPanel {Visibility=Visibility.Collapsed};
            rootView.Children.Add(stack);
            var header=new DockPanel {LastChildFill=false,Margin=new Thickness(0,0,0,10)};
            profileBack=Action("Back to games",BackToGames);
            profileBack.IsVisibleChanged+=(s,e)=>UpdateGameBack();
            header.Children.Add(profileBack);
            var export=Action("Export",()=>ShowTransfer(false));
            var import=Action("Import",()=>ShowTransfer(true));
            DockPanel.SetDock(export,Dock.Right);DockPanel.SetDock(import,Dock.Right);
            header.Children.Add(export);header.Children.Add(import);
            stack.Children.Add(header);
            stack.Children.Add(SharingCard());
            var looks=Section("Game settings","");
            profilesList=new StackPanel();
            looks.Children.Add(profilesList);
            // Saving the current settings as a new profile: one slim row under the list. The box shows a hint until you type a name.
            var saveRow=new DockPanel {Margin=new Thickness(0,4,0,0)};
            var nameBox=new TextBox {MinHeight=34,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0),MaxLength=24,ToolTip="Name the new profile (optional)"};
            System.Windows.Automation.AutomationProperties.SetName(nameBox,"Profile name");
            var nameHint=new TextBlock {Text="Name a new profile",FontSize=13,Foreground=Muted,IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(26,0,0,0)};   // where the typed text starts
            nameBox.GotKeyboardFocus+=(s,e)=>nameHint.Text="Name a new profile";
            nameBox.TextChanged+=(s,e)=>nameHint.Visibility=nameBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            var nameField=new Grid();nameField.Children.Add(nameBox);nameField.Children.Add(nameHint);
            var saveButton=Action("+  Save current settings",()=>{
                string name=SaveCurrentAsProfile(nameBox.Text);
                nameBox.Clear();
                nameHint.Text="Saved "+name;
                ScrollToProfile(name,false);
            });
            saveButton.Padding=new Thickness(14,7,14,7);saveButton.MinHeight=34;saveButton.Margin=new Thickness(0);
            DockPanel.SetDock(saveButton,Dock.Right);
            saveRow.Children.Add(saveButton);saveRow.Children.Add(nameField);
            looks.Children.Add(saveRow);
            stack.Children.Add(looks);
            looks.Children.Add(Toggle("Show a notice when game settings are applied",preferences.ProfileToast,v=>{preferences.ProfileToast=v;SaveSoon();}));
            RefreshProfiles();
            return rootView;
        }
        TextBlock Explain(string text)
        {
            var line=Text(text,13);
            line.Foreground=Muted;line.TextWrapping=TextWrapping.Wrap;line.Margin=new Thickness(0,8,0,0);
            return line;
        }
        // The games found on this PC, each a tile with its icon. Picking one gives it its own look, which then appears under Your looks.
        List<LibraryGame> libraryGames=new List<LibraryGame>();
        // Keep covers stable while filtering. Extra rows extend the page scroll area.
        internal sealed class GameGrid:Panel
        {
            const double Gap=14,TileWidth=212;
            int columns;
            double rowHeight;
            protected override Size MeasureOverride(Size available)
            {
                int count=InternalChildren.Count;
                if(count==0)return new Size();
                double width=double.IsInfinity(available.Width)?count*(TileWidth+Gap)-Gap:available.Width;
                columns=Math.Max(1,(int)Math.Floor((width+Gap)/(TileWidth+Gap)));
                int rows=(count+columns-1)/columns;
                double tile=Math.Min(TileWidth,width);
                rowHeight=Math.Round(tile*1.36);
                foreach(UIElement item in InternalChildren)item.Measure(new Size(tile,rowHeight));
                return new Size(width,rows*(rowHeight+Gap)-Gap);
            }
            protected override Size ArrangeOverride(Size size)
            {
                if(columns==0)return size;
                double tile=Math.Min(TileWidth,size.Width);
                for(int start=0;start<InternalChildren.Count;start+=columns)
                {
                    int n=Math.Min(columns,InternalChildren.Count-start);
                    double left=(size.Width+Gap-n*(tile+Gap))/2;
                    double y=(start/columns)*(rowHeight+Gap);
                    for(int i=0;i<n;i++)
                        InternalChildren[start+i].Arrange(new Rect(left+i*(tile+Gap),y,tile,rowHeight));
                }
                return size;
            }
        }
        GameGrid libraryPanel;
        TextBlock libraryNote;FrameworkElement libraryNoteRow;Action updateGameEmpty;
        bool libraryScanned,libraryScanning;
        StackPanel gameView,profileView;
        TextBox gameSearch;
        Button favoriteFilter;
        bool onlyFavorites;
        int gameSort;
        readonly HashSet<string> gameSources=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Button filterButton;
        readonly string[] sortNames={"Alphabetical A to Z","Alphabetical Z to A","Launcher","Recently played","Time played"};
        IEnumerable<LibraryGame> LibraryEntries()
        {
            var known=new HashSet<string>();
            foreach(var game in libraryGames)
                if(known.Add(GameKey(game.Executable)))yield return game;
            foreach(var p in preferences.Profiles)
                if(!string.IsNullOrEmpty(p.Executable)&&known.Add(GameKey(p.Executable)))
                    yield return new LibraryGame {Name=p.Name,Executable=p.Executable,Launch=p.Launch,Store="Local"};
        }
        static string GameSource(LibraryGame game){return string.IsNullOrWhiteSpace(game.Store)?"Local":game.Store;}
        IEnumerable<PlayDay> GameHistory(LibraryGame game,IEnumerable<PlayDay> days)
        {
            var profile=ProfileFor(game);
            return days.Where(d=>!string.IsNullOrEmpty(d.Executable)?
                string.Equals(d.Executable,game.Executable,StringComparison.OrdinalIgnoreCase):
                string.Equals(d.Game,game.Name,StringComparison.OrdinalIgnoreCase)||profile!=null&&string.Equals(d.Game,profile.Name,StringComparison.OrdinalIgnoreCase));
        }
        static CustomPopupPlacement[] CenteredBelow(Size size,Size anchor,Point offset)
        {
            double left=(anchor.Width-size.Width)/2;
            return new[]{
                new CustomPopupPlacement(new Point(left,anchor.Height+6),PopupPrimaryAxis.Horizontal),
                new CustomPopupPlacement(new Point(left,-size.Height-6),PopupPrimaryAxis.Horizontal)
            };
        }
        void ShowGameFilters()
        {
            var rows=new StackPanel();
            var pane=new StackPanel {Width=248};
            var popup=new Popup {PlacementTarget=filterButton,Placement=PlacementMode.Custom,AllowsTransparency=true,StaysOpen=false,
                CustomPopupPlacementCallback=CenteredBelow,
                Child=new Border {CornerRadius=new CornerRadius(14),Background=new SolidColorBrush(Color.FromRgb(26,26,29)),Padding=new Thickness(9),Child=pane}};
            var header=new DockPanel {Margin=new Thickness(8,2,0,6)};
            var close=Action("",()=>{popup.IsOpen=false;filterButton.Focus();});
            close.Content=Design.ChromeIcon("Close",14);
            System.Windows.Automation.AutomationProperties.SetName(close,"Close filters");
            var choices=new List<ToggleButton>();
            var clear=Action("Clear",()=>{
                gameSources.Clear();gameSort=0;
                foreach(var choice in choices)choice.IsChecked=choice==choices[0];
                ShowLibrary();
            });
            foreach(var b in new[]{close,clear})
            {
                b.Padding=new Thickness(7,6,7,6);b.MinHeight=b.MinWidth=0;b.Margin=new Thickness(0);b.FontSize=12;
                b.Foreground=Brushes.White;b.Background=Brushes.Transparent;DockPanel.SetDock(b,Dock.Right);header.Children.Add(b);
            }
            close.Width=28;close.Height=30;close.Padding=new Thickness(0);
            close.HorizontalContentAlignment=HorizontalAlignment.Center;close.VerticalAlignment=VerticalAlignment.Center;
            var heading=Text("Filter and sort",15,true);heading.Margin=new Thickness(0);heading.Foreground=Brushes.White;heading.VerticalAlignment=VerticalAlignment.Center;
            header.Children.Add(heading);pane.Children.Add(header);
            pane.Children.Add(new LucentScroller {MaxHeight=Math.Min(430,SystemParameters.WorkArea.Height*.6),HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=rows});
            var template=(ControlTemplate)XamlReader.Parse(@"
                <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ToggleButton'>
                  <Border x:Name='Row' Background='Transparent' CornerRadius='8' Height='36' Padding='10,0'>
                    <DockPanel VerticalAlignment='Center'>
                      <Grid Width='16' Height='16' Margin='0,0,10,0' VerticalAlignment='Center'>
                        <Border x:Name='Mark' CornerRadius='8' BorderThickness='1' BorderBrush='#70FFFFFF'/>
                        <Ellipse x:Name='Dot' Fill='White' Width='8' Height='8' Visibility='Collapsed'/>
                        <Path x:Name='Tick' Stroke='#18181B' StrokeThickness='1.8' StrokeLineJoin='Round' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Data='M3.5,8 L6.5,11 12.5,5' Visibility='Collapsed'/>
                      </Grid>
                      <ContentPresenter VerticalAlignment='Center'/>
                    </DockPanel>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property='Tag' Value='Source'><Setter TargetName='Mark' Property='CornerRadius' Value='4'/></Trigger>
                    <Trigger Property='IsChecked' Value='True'><Setter TargetName='Mark' Property='BorderBrush' Value='White'/><Setter TargetName='Dot' Property='Visibility' Value='Visible'/></Trigger>
                    <MultiTrigger><MultiTrigger.Conditions><Condition Property='Tag' Value='Source'/><Condition Property='IsChecked' Value='True'/></MultiTrigger.Conditions>
                      <Setter TargetName='Mark' Property='Background' Value='White'/><Setter TargetName='Dot' Property='Visibility' Value='Collapsed'/><Setter TargetName='Tick' Property='Visibility' Value='Visible'/>
                    </MultiTrigger>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Row' Property='Background' Value='#15FFFFFF'/></Trigger>
                    <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Row' Property='Background' Value='#18FFFFFF'/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>");
            Action<string> section=label=>{
                var text=Text(label,12,true);text.Foreground=Muted;text.Margin=new Thickness(10,9,0,4);rows.Children.Add(text);
            };
            Action<ToggleButton,string> add=(choice,label)=>{
                var caption=Text(label,13);caption.Margin=new Thickness(0);caption.VerticalAlignment=VerticalAlignment.Center;caption.Foreground=Brushes.White;
                choice.Template=template;choice.Content=caption;choice.Cursor=Cursors.Hand;
                System.Windows.Automation.AutomationProperties.SetName(choice,label);
                Design.SetStill(choice,true);choices.Add(choice);rows.Children.Add(choice);
            };
            section("Sort by");
            for(int i=0;i<sortNames.Length;i++)
            {
                int index=i;
                var radio=new RadioButton {IsChecked=gameSort==index};
                radio.Checked+=(s,e)=>{gameSort=index;ShowLibrary();};
                add(radio,sortNames[i]);
            }
            var sources=LibraryEntries().Where(g=>!preferences.HiddenGames.Contains(GameKey(g.Executable))).Select(GameSource)
                .Concat(gameSources).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x).ToList();
            if(sources.Count>0)section("Source");
            foreach(string source in sources)
            {
                var choice=new CheckBox {IsChecked=gameSources.Contains(source),Tag="Source"};
                choice.Click+=(s,e)=>{if(choice.IsChecked==true)gameSources.Add(source);else gameSources.Remove(source);ShowLibrary();};
                add(choice,source);
            }
            pane.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){popup.IsOpen=false;filterButton.Focus();e.Handled=true;}};
            KeyboardNavigation.SetTabNavigation(pane,KeyboardNavigationMode.Cycle);
            popup.IsOpen=true;choices[gameSort].Focus();
        }

        double libraryOffset;
        GameProfile editingGame;
        readonly Dictionary<string,FrameworkElement> gameTiles=new Dictionary<string,FrameworkElement>();
        void OpenProfiles(LibraryGame game,bool jumpToGame=true)
        {
            if(game!=null&&ProfileFor(game)==null)AddLibraryGame(game);
            HideTransfer();
            editingGame=game==null?null:ProfileFor(game);
            expandedProfileName=editingGame==null?null:editingGame.Name;
            libraryOffset=contentScroll.VerticalOffset;
            gameView.Visibility=Visibility.Collapsed;
            profileView.Visibility=Visibility.Visible;
            RefreshProfiles();
            if(editingGame!=null)
            {
                shareSource.SelectedItem=editingGame.Name;
                if(jumpToGame)ScrollToProfile(editingGame.Name);
                else contentScroll.ScrollToTop();
            }
            else contentScroll.ScrollToTop();
        }
        void ScrollToProfile(string name,bool alignTop=true)
        {
            var scroll=contentScroll;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                if(scroll!=contentScroll||!profileView.IsVisible)return;
                var row=profilesList.Children.OfType<Border>().FirstOrDefault(card=>Equals(card.Tag,name));
                if(row==null||!row.IsVisible)return;
                if(!alignTop)
                {
                    row.BringIntoView();
                    return;
                }
                double top=row.TranslatePoint(new Point(),scroll).Y+scroll.VerticalOffset;
                scroll.ScrollToVerticalOffset(Math.Max(0,top-12));
            }));
        }
        void BackToGames()
        {
            editingGame=null;
            CloseProfileSettings();
            profileView.Visibility=Visibility.Collapsed;
            gameView.Visibility=Visibility.Visible;
            ShowLibrary();
            contentScroll.ScrollToVerticalOffset(libraryOffset);
        }
        StackPanel GameLibraryCard()
        {
            var card=new StackPanel();
            var bar=new WrapPanel {Margin=new Thickness(0,0,0,16)};
            var search=new Grid {Width=210,Margin=new Thickness(0,4,12,4)};
            search.Children.Add(new Border {Background=optionSurface,CornerRadius=new CornerRadius(8)});
            gameSearch=new TextBox {VerticalContentAlignment=VerticalAlignment.Center,FontSize=13,FontWeight=FontWeights.Medium,
                Background=Brushes.Transparent,Padding=new Thickness(0),Margin=new Thickness(12,0,10,0),MinHeight=0};
            var hint=Text("Search games",13);hint.Foreground=Muted;hint.VerticalAlignment=VerticalAlignment.Center;
            hint.FontWeight=FontWeights.Medium;hint.IsHitTestVisible=false;hint.Margin=new Thickness(14,0,0,0);
            search.Children.Add(gameSearch);search.Children.Add(hint);
            System.Windows.Automation.AutomationProperties.SetName(gameSearch,"Search games");
            gameSearch.TextChanged+=(s,e)=>{hint.Visibility=gameSearch.Text.Length==0?Visibility.Visible:Visibility.Collapsed;ShowLibrary();};
            bar.Children.Add(search);
            favoriteFilter=Action("Favorites",()=>{
                onlyFavorites=!onlyFavorites;favoriteFilter.Content=onlyFavorites?"All games":"Favorites";ShowLibrary();
            });
            Design.SetStill(favoriteFilter,true);
            bar.Children.Add(favoriteFilter);
            filterButton=Action("",ShowGameFilters);
            var filterContent=new StackPanel {Orientation=Orientation.Horizontal};
            filterContent.Children.Add(new System.Windows.Shapes.Path {Data=Geometry.Parse("M0,1 L14,1 M3,6 L11,6 M6,11 L8,11"),Stroke=Brushes.White,StrokeThickness=1.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Margin=new Thickness(0,0,9,0),VerticalAlignment=VerticalAlignment.Center});
            filterButton.Padding=new Thickness(13,0,13,0);
            filterContent.Children.Add(new TextBlock {Text="Filter and sort",FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.White});
            filterButton.Content=filterContent;
            System.Windows.Automation.AutomationProperties.SetName(filterButton,"Filter and sort");
            bar.Children.Add(filterButton);
            bar.Children.Add(Action("+  Add game",AddGame));
            bar.Children.Add(Action("Game settings",()=>OpenProfiles(null)));
            Button more=null;
            more=Action("...",()=>LibraryMenu(more,add=>{
                add("Scan again",()=>ScanGames(true));
                if(preferences.HiddenGames.Count>0)add("Restore hidden games",()=>{preferences.HiddenGames.Clear();SaveSoon();ShowLibrary();});
            }));
            System.Windows.Automation.AutomationProperties.SetName(more,"Library options");
            more.Content=MoreDots();more.Padding=new Thickness(12,0,12,0);
            more.HorizontalContentAlignment=HorizontalAlignment.Center;
            Design.SetStill(more,true);
            bar.Children.Add(more);
            foreach(FrameworkElement element in bar.Children){element.Height=38;element.MinHeight=0;}
            card.Children.Add(bar);
            var empty=new StackPanel {VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            var emptyIcon=new Grid {Height=32,Margin=new Thickness(0,0,0,14),Opacity=.76};
            emptyIcon.Children.Add(Design.Icon("Heart",30));
            emptyIcon.Children.Add(Design.Icon("Search",28));
            empty.Children.Add(emptyIcon);
            libraryNote=Text("",19,true);libraryNote.HorizontalAlignment=HorizontalAlignment.Center;
            empty.Children.Add(libraryNote);
            var detail=Text("",13);detail.Foreground=Muted;detail.Margin=new Thickness(0,6,0,0);
            detail.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(detail);
            libraryNoteRow=new Border {Child=empty};
            Action fitEmpty=()=>{
                var viewer=pageSlots.ContainsKey("Profiles")?pageSlots["Profiles"]:null;
                if(viewer!=null)libraryNoteRow.Height=Math.Max(170,viewer.ViewportHeight-bar.ActualHeight-PageTop-pageInset-56);
            };
            libraryNoteRow.IsVisibleChanged+=(s,e)=>{if(libraryNoteRow.IsVisible)fitEmpty();};
            card.Loaded+=(s,e)=>{
                ScrollViewer viewer;
                if(!pageSlots.TryGetValue("Profiles",out viewer)||libraryNoteRow.Tag!=null)return;
                libraryNoteRow.Tag=viewer;
                viewer.ScrollChanged+=(sender,args)=>{if(args.ViewportHeightChange!=0&&libraryNoteRow.IsVisible)fitEmpty();};
                bar.SizeChanged+=(sender,args)=>fitEmpty();fitEmpty();
            };
            updateGameEmpty=()=>{
                bool waiting=libraryScanning||!libraryScanned;
                if(!waiting&&gameSources.Count>0)
                {
                    emptyIcon.Children[0].Visibility=Visibility.Collapsed;emptyIcon.Children[1].Visibility=Visibility.Visible;
                    libraryNote.Text="No matching games";detail.Text="Try another source or clear your filters.";return;
                }
                bool favorites=onlyFavorites&&string.IsNullOrWhiteSpace(gameSearch.Text);
                emptyIcon.Children[0].Visibility=favorites?Visibility.Visible:Visibility.Collapsed;
                emptyIcon.Children[1].Visibility=favorites?Visibility.Collapsed:Visibility.Visible;
                libraryNote.Text=waiting?"Looking for games...":favorites?"No favorites yet":gameSearch.Text.Trim().Length>0?"No games found":"Your library is empty";
                detail.Text=waiting?"":favorites?"Select the heart on a game to see it here.":gameSearch.Text.Trim().Length>0?"Try another title or clear your search.":"Add a game or scan again to get started.";
            };
            card.Children.Add(libraryNoteRow);
            libraryPanel=new GameGrid {Margin=new Thickness(0,0,0,12)};
            card.Children.Add(libraryPanel);
            return card;
        }
        void LibraryMenu(Button anchor,Action<Action<string,Action>> populate,LibraryGame game=null,Action<bool> menuState=null)
        {
            var rows=new StackPanel();
            var popup=new Popup {PlacementTarget=anchor,Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true,VerticalOffset=4,
                Child=new Border {Child=rows,CornerRadius=new CornerRadius(14),Padding=new Thickness(5),Background=new SolidColorBrush(Color.FromRgb(26,26,29))}};
            if(game!=null)
            {
                double minutes=GameHistory(game,preferences.PlayTotals).Sum(d=>d.Minutes);
                var title=Text(game.Name,14,true);title.Foreground=Brushes.White;title.MaxWidth=230;title.TextTrimming=TextTrimming.CharacterEllipsis;
                title.Margin=new Thickness(12,9,12,2);rows.Children.Add(title);
                var stats=new DockPanel {Margin=new Thickness(12,6,12,10)};
                var duration=new TextBlock {Text=minutes<=0?"0 min":PlayLength(minutes),FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(18,0,0,0)};
                DockPanel.SetDock(duration,Dock.Right);stats.Children.Add(duration);
                stats.Children.Add(new System.Windows.Shapes.Path {Data=Geometry.Parse("M7,1 A6,6 0 1 1 6.99,1 M7,3.8 L7,7.2 9.5,8.7"),Stroke=Muted,StrokeThickness=1.3,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)});
                stats.Children.Add(new TextBlock {Text="Playtime",Foreground=Muted,FontSize=13,VerticalAlignment=VerticalAlignment.Center});
                System.Windows.Automation.AutomationProperties.SetName(stats,"Playtime with Lucent: "+duration.Text);
                stats.ToolTip="Time played while Lucent was running";
                rows.Children.Add(stats);
                rows.Children.Add(new Border {Height=1,Background=optionSurface,Margin=new Thickness(10,0,10,4)});
            }
            populate((label,run)=>{
                var item=Action(label,()=>{popup.IsOpen=false;run();});item.Foreground=Brushes.White;
                item.HorizontalAlignment=HorizontalAlignment.Stretch;item.HorizontalContentAlignment=HorizontalAlignment.Left;
                item.Background=Brushes.Transparent;item.Margin=new Thickness(0);item.MinWidth=176;
                rows.Children.Add(item);
            });
            rows.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){popup.IsOpen=false;anchor.Focus();e.Handled=true;}};
            KeyboardNavigation.SetTabNavigation(rows,KeyboardNavigationMode.Cycle);
            if(menuState!=null)
            {
                popup.Opened+=(s,e)=>menuState(true);
                popup.Closed+=(s,e)=>menuState(false);
            }
            popup.IsOpen=true;rows.Children.OfType<Button>().First().Focus();
        }
        // Only for the pictures of the app (tests): lets a test-mode window show the games' own icons, which it leaves out otherwise.
        internal static bool ShowGameIcons;
        void ScanGames(bool force)
        {
            if(TestMode||libraryScanning||(libraryScanned&&!force))return;
            libraryScanning=true;
            if(libraryNote!=null)libraryNote.Text="Looking for your games\u2026";
            Task.Run(()=>GameLibrary.Scan()).ContinueWith(task=>Dispatcher.BeginInvoke(new Action(()=>
            {
                libraryScanning=false;libraryScanned=true;gameTiles.Clear();tilePlay.Clear();
                libraryGames=task.Status==TaskStatus.RanToCompletion?task.Result:new List<LibraryGame>();
                ShowLibrary();
            })));
        }
        internal void SetLibrary(List<LibraryGame> games){gameTiles.Clear();tilePlay.Clear();libraryGames=games;libraryScanned=true;ShowLibrary();}
        GameProfile ProfileFor(LibraryGame game){return preferences.Profiles.FirstOrDefault(p=>string.Equals(p.Executable,game.Executable,StringComparison.OrdinalIgnoreCase));}
        void ShowLibrary()
        {
            if(libraryPanel==null)return;
            var games=LibraryEntries().ToList();
            var known=new HashSet<string>(games.Select(g=>GameKey(g.Executable)));
            filterButton.Background=gameSources.Count>0||gameSort!=0?selectionSurface:optionSurface;
            filterButton.ToolTip=sortNames[gameSort]+(gameSources.Count==0?"":"  ·  "+string.Join(", ",gameSources));
            var visible=games.Where(g=>!preferences.HiddenGames.Contains(GameKey(g.Executable))&&
                (gameSources.Count==0||gameSources.Contains(GameSource(g)))&&
                (!onlyFavorites||preferences.FavoriteGames.Contains(GameKey(g.Executable)))&&
                g.Name.IndexOf(gameSearch.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0);
            IOrderedEnumerable<LibraryGame> ordered;
            switch(gameSort)
            {
                case 1:ordered=visible.OrderByDescending(g=>g.Name);break;
                case 2:ordered=visible.OrderBy(GameSource).ThenBy(g=>g.Name);break;
                case 3:ordered=visible.OrderByDescending(g=>GameHistory(g,preferences.Playtime).Select(d=>d.Date).OrderByDescending(date=>date,StringComparer.Ordinal).FirstOrDefault(),StringComparer.Ordinal).ThenBy(g=>g.Name);break;
                case 4:ordered=visible.OrderByDescending(g=>GameHistory(g,preferences.PlayTotals).Sum(d=>d.Minutes)).ThenBy(g=>g.Name);break;
                default:ordered=visible.OrderBy(g=>g.Name);break;
            }
            foreach(string stale in gameTiles.Keys.Where(k=>!known.Contains(k)).ToList())
            {
                gameTiles.Remove(stale);
                tilePlay.RemoveAll(p=>GameKey(p.Executable)==stale);
            }
            var children=libraryPanel.Children;
            int index=0;
            foreach(var game in ordered)
            {
                string key=GameKey(game.Executable);
                FrameworkElement tile;
                if(!gameTiles.TryGetValue(key,out tile))gameTiles[key]=tile=LibraryTile(game);
                if(index>=children.Count||children[index]!=tile)
                {
                    if(children.Contains(tile))children.Remove(tile);
                    children.Insert(index,tile);
                }
                index++;
            }
            if(index<children.Count)children.RemoveRange(index,children.Count-index);
            if(index==0)updateGameEmpty();
            libraryNoteRow.Visibility=index==0?Visibility.Visible:Visibility.Collapsed;
        }
        static readonly SemaphoreSlim coverSlots=new SemaphoreSlim(3);
        static BitmapImage OnlinePoster(string title)
        {
            if(string.IsNullOrWhiteSpace(title)||title.Length>150||title.IndexOfAny(new[]{'\\','/','|'})>=0)return null;
            // Keep paths and launcher commands local. Only the displayed game name is used.
            string slug=title.Trim().Replace("\u2122","").Replace("\u00ae","").Trim();
            if(slug.Length==0)return null;
            if(string.Equals(slug,"VALORANT",StringComparison.OrdinalIgnoreCase))slug="516575";
            string folder=Path.Combine(StateStore.Folder,"GameCovers");
            string key;
            using(var sha=System.Security.Cryptography.SHA256.Create())
                key=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(slug))).Replace("-","");
            string path=Path.Combine(folder,key+".cover");
            if(File.Exists(path))
            {
                try{using(var cached=File.OpenRead(path))return DecodePoster(cached);}
                catch(IOException){}
                catch(FileFormatException){}
                catch(NotSupportedException){}
            }
            System.Net.ServicePointManager.SecurityProtocol|=System.Net.SecurityProtocolType.Tls12;
            var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://static-cdn.jtvnw.net/ttv-boxart/"+Uri.EscapeDataString(slug)+"-600x800.jpg");
            req.Timeout=req.ReadWriteTimeout=5000;
            req.AllowAutoRedirect=false; // Missing titles redirect to the generic 404_boxart image.
            using(var response=(System.Net.HttpWebResponse)req.GetResponse())
            using(var data=new MemoryStream())
            {
                const int limit=3*1024*1024;
                if(response.StatusCode!=System.Net.HttpStatusCode.OK||response.ContentLength>limit||
                    !(response.ContentType.StartsWith("image/jpeg",StringComparison.OrdinalIgnoreCase)||
                      response.ContentType.StartsWith("image/png",StringComparison.OrdinalIgnoreCase)))return null;
                using(var stream=response.GetResponseStream())
                {
                    var bytes=new byte[16384];int count;
                    while((count=stream.Read(bytes,0,bytes.Length))>0)
                    {
                        if(data.Length+count>limit)return null;
                        data.Write(bytes,0,count);
                    }
                }
                data.Position=0;
                var poster=DecodePoster(data);
                try
                {
                    Directory.CreateDirectory(folder);
                    using(var cached=File.Create(path))data.WriteTo(cached);
                }
                catch(IOException){}
                catch(UnauthorizedAccessException){}
                return poster;
            }
        }
        static BitmapImage DecodePoster(Stream stream)
        {
            var image=new BitmapImage();image.BeginInit();image.StreamSource=stream;
            image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=400;image.EndInit();image.Freeze();return image;
        }
        static BitmapImage ReadPoster(string custom,string launch,string title)
        {
            coverSlots.Wait();
            try
            {
                string local=LocalPoster(launch);
                foreach(var path in new[]{custom,local})
                {
                    if(!File.Exists(path))continue;
                    try{using(var stream=File.OpenRead(path))return DecodePoster(stream);}
                    catch(Exception){/* A broken custom image should not hide working store art. */}
                }
                return OnlinePoster(title);
            }
            catch(Exception){return null;}
            finally{coverSlots.Release();}
        }
        static string LocalPoster(string launch)
        {
            try
            {
                string path=null;
                const string prefix="steam://rungameid/";
                long id;
                if(string.IsNullOrEmpty(path)&&launch!=null&&launch.StartsWith(prefix)&&long.TryParse(launch.Substring(prefix.Length),out id))
                {
                    string root=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;
                    if(root==null)return null;
                    string cache=Path.Combine(root,"appcache","librarycache"),dir=Path.Combine(cache,id.ToString());
                    path=Path.Combine(cache,id+"_library_600x900.jpg");
                    if(!File.Exists(path)&&Directory.Exists(dir))
                        path=Directory.EnumerateFiles(dir,"library_*.*",SearchOption.AllDirectories)
                            .FirstOrDefault(f=>Path.GetFileNameWithoutExtension(f)=="library_600x900"||Path.GetFileNameWithoutExtension(f)=="library_capsule");
                }
                return path;
            }
            catch(Exception){return null;}
        }
        static FrameworkElement MoreDots()
        {
            var dots=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            for(int i=0;i<3;i++)dots.Children.Add(new System.Windows.Shapes.Ellipse {Width=3,Height=3,Fill=Brushes.White,Margin=new Thickness(1.5,0,1.5,0)});
            return dots;
        }
        FrameworkElement LibraryTile(LibraryGame game)
        {
            string key=GameKey(game.Executable);
            var card=new Border {CornerRadius=new CornerRadius(12),Background=new SolidColorBrush(Color.FromRgb(32,32,36)),Tag=game.Name};
            var surface=new Grid();card.Child=surface;
            var fallback=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10)};
            var picture=new Image {Width=50,Height=50,Source=game.Picture};
            var mark=Design.Icon("Profiles",32);
            mark.Visibility=game.Picture==null?Visibility.Visible:Visibility.Collapsed;
            picture.Visibility=game.Picture==null?Visibility.Collapsed:Visibility.Visible;
            fallback.Children.Add(mark);fallback.Children.Add(picture);
            fallback.Children.Add(new TextBlock {Text=game.Name,FontSize=14,FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,MaxHeight=56,Margin=new Thickness(0,10,0,0)});
            surface.Children.Add(fallback);
            int revision=0;
            Action load=async ()=>{
                int request=++revision;
                var entry=preferences.GameCovers.FirstOrDefault(x=>x!=null&&x.StartsWith(key+"|",StringComparison.Ordinal));
                var image=await Task.Run(()=>ReadPoster(entry==null?null:entry.Substring(key.Length+1),game.Launch,TestMode?null:game.Name));
                if(request!=revision)return;
                if(image!=null)
                {
                    card.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill};
                    fallback.Visibility=Visibility.Collapsed;
                }
                else
                {
                    if(entry!=null)SetStatus("Artwork unavailable for "+game.Name);
                    if(game.Picture==null&&(!TestMode||ShowGameIcons))GameLibrary.LoadIcon(game.Executable,Dispatcher,source=>{
                        picture.Source=source;mark.Visibility=Visibility.Collapsed;picture.Visibility=Visibility.Visible;});
                }
            };
            card.Loaded+=(s,e)=>{if(revision==0)load();};
            var shade=new Border {Background=new SolidColorBrush(Color.FromArgb(86,0,0,0)),CornerRadius=card.CornerRadius,Opacity=0,IsHitTestVisible=false};
            surface.Children.Add(shade);
            var top=new Grid {VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(9),Opacity=0};
            surface.Children.Add(top);
            Button heart=null,menu=null;
            Action refresh=()=>heart.Content=preferences.FavoriteGames.Contains(key)?"\u2665":"\u2661";
            heart=Action("",()=>{if(!preferences.FavoriteGames.Remove(key))preferences.FavoriteGames.Add(key);refresh();SaveSoon();if(onlyFavorites)ShowLibrary();});
            refresh();
            bool menuOpen=false;
            Action reveal=null;
            menu=Action("...",()=>LibraryMenu(menu,add=>{
                add("Game settings",()=>OpenProfiles(game));
                add("Use color profile",()=>{if(ProfileFor(game)==null)AddLibraryGame(game);var p=ProfileFor(game);LoadLook(p.ResolveLook(current.Saturation),p.Name);});
                add("Import",()=>{OpenProfiles(game,false);ShowTransfer(true);});
                add("Export",()=>{OpenProfiles(game,false);ShowTransfer(false);});
                add("Change artwork",()=>{
                    var picker=new Microsoft.Win32.OpenFileDialog {Filter="Artwork|*.png;*.jpg;*.jpeg;*.bmp"};
                    if(picker.ShowDialog()!=true)return;
                    preferences.GameCovers.RemoveAll(x=>x!=null&&x.StartsWith(key+"|",StringComparison.Ordinal));
                    preferences.GameCovers.Add(key+"|"+picker.FileName);SaveSoon();load();
                });
                add("Open file location",()=>{if(File.Exists(game.Executable))Process.Start("explorer.exe","/select,\""+game.Executable+"\"");else SetStatus("Game file unavailable");});
                add("Hide from library",()=>{preferences.HiddenGames.Add(key);SaveSoon();ShowLibrary();});
            },game,open=>{menuOpen=open;reveal();}));
            foreach(var b in new[]{heart,menu})
            {
                b.Width=b.Height=34;b.MinWidth=b.MinHeight=0;b.Padding=b.Margin=new Thickness(0);
                b.FontSize=18;b.Background=new SolidColorBrush(Color.FromArgb(205,24,24,28));
                top.Children.Add(b);
            }
            menu.Content=MoreDots();menu.HorizontalContentAlignment=HorizontalAlignment.Center;
            Design.SetStill(heart,true);Design.SetStill(menu,true);
            menu.HorizontalAlignment=HorizontalAlignment.Right;
            System.Windows.Automation.AutomationProperties.SetName(heart,"Favorite "+game.Name);
            System.Windows.Automation.AutomationProperties.SetName(menu,"Manage "+game.Name);
            var play=Action("Play",()=>PlayGame(game.Launch,game.Executable,game.Name));
            play.Margin=new Thickness(10);play.VerticalAlignment=VerticalAlignment.Bottom;play.HorizontalAlignment=HorizontalAlignment.Stretch;
            play.HorizontalContentAlignment=HorizontalAlignment.Center;play.Padding=new Thickness(0,8,0,8);
            System.Windows.Automation.AutomationProperties.SetName(play,"Play "+game.Name);
            surface.Children.Add(play);
            bool keyboardFocus=false;
            reveal=()=>{
                bool shown=menuOpen||card.IsMouseOver||(keyboardFocus&&card.IsKeyboardFocusWithin);
                foreach(var el in new UIElement[]{shade,top,play})
                {
                    bool show=shown||(el==play&&(string)play.Content!="Play");
                    if(el!=shade)el.IsHitTestVisible=show;
                    el.BeginAnimation(OpacityProperty,new DoubleAnimation(show?1:0,TimeSpan.FromMilliseconds(preferences.Motion?100:0)));
                }
            };
            card.PreviewMouseDown+=(s,e)=>keyboardFocus=false;
            card.GotKeyboardFocus+=(s,e)=>{
                keyboardFocus=InputManager.Current.MostRecentInputDevice is KeyboardDevice;
                reveal();
            };
            card.PreviewKeyDown+=(s,e)=>{keyboardFocus=true;reveal();};
            card.MouseEnter+=(s,e)=>reveal();
            card.MouseLeave+=(s,e)=>reveal();
            card.IsKeyboardFocusWithinChanged+=(s,e)=>reveal();
            var state=new PlayButton {Button=play,Executable=game.Executable,Refresh=reveal};
            tilePlay.Add(state);ShowPlayState(state);reveal();
            return card;
        }
        internal string lastLaunch;
        // Starts a game the way its launcher would. Lucent never closes or changes a game that is running.
        void PlayGame(string launch,string executable,string name)
        {
            if(runningGames.Contains(GameKey(executable)))return;
            if(TestMode){lastLaunch=string.IsNullOrEmpty(launch)?executable:launch;SetStatus("Starting "+name);MarkStarting(executable);return;}
            string problem=GameLibrary.Start(launch,executable);
            SetStatus(problem??"Starting "+name+"\u2026");
            if(problem==null)MarkStarting(executable);
        }
        // The library button shows Play, Starting, or Running.
        sealed class PlayButton{public Button Button;public string Executable;public Action Refresh;}
        readonly List<PlayButton> tilePlay=new List<PlayButton>();
        readonly Dictionary<string,DateTime> startingUntil=new Dictionary<string,DateTime>();
        HashSet<string> runningGames=new HashSet<string>();
        // Tests replace this so no process is looked at.
        internal Func<string,bool> IsGameRunning=IsRunning;
        static readonly SolidColorBrush PlayGreen=new SolidColorBrush(Color.FromRgb(36,138,76));
        static string GameKey(string executable){return (executable??"").ToLowerInvariant();}
        void MarkStarting(string executable)
        {
            Count(c=>c.GamesStarted++);
            startingUntil[GameKey(executable)]=DateTime.UtcNow.AddSeconds(25);
            ShowPlayStates();
        }
        void ShowPlayStates(){foreach(var entry in tilePlay.ToArray())ShowPlayState(entry);}
        void ShowPlayState(PlayButton entry)
        {
            string key=GameKey(entry.Executable);DateTime until;
            bool running=runningGames.Contains(key),starting=!running&&startingUntil.TryGetValue(key,out until)&&DateTime.UtcNow<until;
            var button=entry.Button;var before=button.Content;
            string label=running?"Running":starting?"Starting\u2026":"Play";
            if(Equals(before,label)&&button.Tag!=null)return;
            button.Tag=entry.Executable;
            button.Content=label;
            if(running)
            {
                button.Background=new SolidColorBrush(Color.FromArgb(188,37,37,39));
                button.Foreground=Muted;
                button.BorderBrush=new SolidColorBrush(Color.FromArgb(30,255,255,255));
                button.BorderThickness=new Thickness(1);
                button.Cursor=Cursors.Arrow;
            }
            else if(starting)
            {
                button.Background=PlayGreen;button.Foreground=Brushes.White;
            }
            else
            {
                button.Background=new SolidColorBrush(Color.FromArgb(230,25,25,28));
                button.ClearValue(Button.ForegroundProperty);
            }
            if(!running)
            {
                button.ClearValue(Button.BorderBrushProperty);
                button.ClearValue(Button.BorderThicknessProperty);
                button.ClearValue(Button.CursorProperty);
            }
            if(entry.Refresh!=null&&!Equals(before,button.Content))entry.Refresh();
        }
        // Looks at which of the listed games are running, off the UI thread, and updates the buttons.
        internal async Task RefreshPlayStates()
        {
            if(closing)return;
            var games=tilePlay.Select(p=>p.Executable).Where(e=>!string.IsNullOrEmpty(e)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if(games.Count==0)return;
            var check=IsGameRunning;
            var found=await Task.Run(()=>{
                if(check!=IsRunning)return games.Where(e=>check(e)).Select(GameKey).ToList();
                // One process snapshot per poll, independent of library size.
                var candidates=games.ToLookup(e=>Path.GetFileNameWithoutExtension(e),StringComparer.OrdinalIgnoreCase);
                var result=new List<string>();
                foreach(var process in Process.GetProcesses())
                using(process)
                {
                    try
                    {
                        string name=process.ProcessName;
                        if(!candidates.Contains(name))continue;
                        string path=ProcessIdentity.ImagePath(process.Id);
                        foreach(var exe in candidates[name])
                            if(path==null||string.Equals(path,exe,StringComparison.OrdinalIgnoreCase))result.Add(GameKey(exe));
                    }
                    catch(InvalidOperationException){}
                    catch(System.ComponentModel.Win32Exception){}
                }
                return result;
            });
            if(closing)return;
            runningGames=new HashSet<string>(found);
            foreach(string key in found)startingUntil.Remove(key);
            ShowPlayStates();
        }
        void AddLibraryGame(LibraryGame game)
        {
            if(ProfileFor(game)!=null){SetStatus(game.Name+" already has its own look. Change it under Your looks.");return;}
            string name=game.Name;int copy=2;
            while(name=="Desktop"||preferences.Profiles.Any(p=>p.Name==name))name=game.Name+" ("+copy++ +")";
            preferences.Profiles.Add(new GameProfile {Name=name,Executable=game.Executable,Launch=game.Launch??"",Look=current.Copy(),InheritVibrance=true});
            SaveSoon();
            RefreshProfiles();
            SetStatus(name+" added to Game settings");
        }
        // Keeps the settings in use now as a profile that is not tied to a game (no program file, so it never switches by itself).
        // A name that is already a saved profile of this kind updates it; any other clash gets a number.
        internal string SaveCurrentAsProfile(string text)
        {
            string name=(text??"").Trim();
            if(name.Length==0)name="My profile "+(preferences.Profiles.Count(p=>string.IsNullOrEmpty(p.Executable))+1);
            var same=preferences.Profiles.FirstOrDefault(p=>string.IsNullOrEmpty(p.Executable)&&p.Name==name);
            if(same!=null)
            {
                same.Look=current.Copy();
                int index=preferences.Profiles.IndexOf(same);
                profilesList.Children[index]=ProfileRow(name,SavedLookLine(same),same);
                SaveSoon();
                return name;
            }
            string unique=name;
            int copy=2;
            while(unique=="Desktop"||preferences.Profiles.Any(p=>p.Name==unique))
                unique=name+" ("+(copy++)+")";
            var saved=new GameProfile {Name=unique,Executable="",Look=current.Copy()};
            preferences.Profiles.Add(saved);
            // Insert above Add game profile. Keep the existing editors and their layout alive.
            profilesList.Children.Insert(profilesList.Children.Count-1,ProfileRow(unique,SavedLookLine(saved),saved));
            RefreshShareOptions();
            SaveSoon();
            return unique;
        }
        void AddGame()
        {
            var open=new Microsoft.Win32.OpenFileDialog {Filter="Game executable|*.exe",Title="Choose game executable"};
            if(open.ShowDialog()!=true)return;
            preferences.HiddenGames.Remove(GameKey(open.FileName));onlyFavorites=false;gameSources.Clear();favoriteFilter.Content="Favorites";gameSearch.Clear();SaveSoon();ShowLibrary();
            AddLibraryGame(new LibraryGame {Name=StretchTarget.CleanName(Path.GetFileNameWithoutExtension(open.FileName)),Executable=open.FileName});
        }
        static string SavedLookLine(GameProfile profile)
        {
            bool savedLook=string.IsNullOrEmpty(profile.Executable);
            var changes=LookChanges(profile.Look,includeVibrance:savedLook);
            return changes.Count==0&&savedLook?"Neutral colors":string.Join("  ·  ",changes.Take(3).ToArray());
        }
        void RefreshProfiles()
        {
            if(profilesList==null)return;
            RefreshShareOptions();if(IsLoaded)UpdateSessionWatch();
            closeExpandedProfile=null;
            if(!preferences.Profiles.Any(p=>p.Name==expandedProfileName&&!string.IsNullOrEmpty(p.Executable)))
                expandedProfileName=null;
            profilesList.Children.Clear();
            if(editingGame!=null&&!preferences.Profiles.Contains(editingGame))editingGame=null;
            foreach(var saved in preferences.Profiles.ToArray())profilesList.Children.Add(ProfileRow(saved.Name,SavedLookLine(saved),saved));
            // Always last in the list: a button to add a game's profile (another one below each one added).
            {
                // A slot the shape of a profile row, with a plus.
                var slot=new Grid {Margin=new Thickness(0,0,0,8),MinHeight=64};
                var edge=new Border {CornerRadius=new CornerRadius(14),BorderBrush=new SolidColorBrush(Color.FromArgb(46,255,255,255)),BorderThickness=new Thickness(1),Background=new SolidColorBrush(Color.FromArgb(0,255,255,255))};
                slot.Children.Add(edge);
                var line=new DockPanel {Margin=new Thickness(14,12,14,12)};
                var plus=new Grid {Width=40,Height=40,Margin=new Thickness(0,0,14,0),VerticalAlignment=VerticalAlignment.Center};
                plus.Children.Add(new System.Windows.Shapes.Ellipse {Fill=new SolidColorBrush(Color.FromArgb(18,255,255,255))});
                var mark=new System.Windows.Shapes.Path {Data=Geometry.Parse("M12,6 L12,18 M6,12 L18,12"),Stroke=new SolidColorBrush(Color.FromArgb(200,255,255,255)),StrokeThickness=1.8,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Width=16,Height=16,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                plus.Children.Add(mark);
                DockPanel.SetDock(plus,Dock.Left);line.Children.Add(plus);
                var words=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                words.Children.Add(new TextBlock {Text="Add game profile",FontSize=14,FontWeight=FontWeights.SemiBold});
                line.Children.Add(words);
                slot.Children.Add(line);
                // The whole slot is a button: it lights under the pointer and opens the list of your games.
                // (the light is on the rounded edge's own background, so its corners stay round)
                slot.Cursor=System.Windows.Input.Cursors.Hand;
                slot.MouseEnter+=(s,e)=>((SolidColorBrush)edge.Background).Color=Color.FromArgb(14,255,255,255);
                slot.MouseLeave+=(s,e)=>((SolidColorBrush)edge.Background).Color=Color.FromArgb(0,255,255,255);
                slot.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;PickGameForProfile(slot);};
                System.Windows.Automation.AutomationProperties.SetName(slot,"Add a game profile");
                profilesList.Children.Add(slot);
            }
            ShowLibrary();
        }
        // A list under the empty slot: your games without a profile, with their icons. Picking one gives it a profile (as Add profile on its tile does);
        // "Another game" opens the file picker for anything else.
        void PickGameForProfile(FrameworkElement under)
        {
            if(!libraryScanned)ScanGames(false);
            var rows=new StackPanel {Margin=new Thickness(6)};
            var popup=new System.Windows.Controls.Primitives.Popup {PlacementTarget=under,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true,PopupAnimation=System.Windows.Controls.Primitives.PopupAnimation.Fade,VerticalOffset=6};
            Func<FrameworkElement,string,Action,Border> row=(face,title,run)=>
            {
                var dock=new DockPanel();
                face.Margin=new Thickness(0,0,12,0);face.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(face,Dock.Left);dock.Children.Add(face);
                dock.Children.Add(new TextBlock {Text=title,FontSize=14,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
                var item=new Border {CornerRadius=new CornerRadius(10),Padding=new Thickness(10,8,10,8),Background=new SolidColorBrush(Color.FromArgb(0,255,255,255)),Cursor=System.Windows.Input.Cursors.Hand,Child=dock};
                item.MouseEnter+=(s,e)=>((SolidColorBrush)item.Background).Color=Color.FromArgb(24,255,255,255);
                item.MouseLeave+=(s,e)=>((SolidColorBrush)item.Background).Color=Color.FromArgb(0,255,255,255);
                item.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;popup.IsOpen=false;run();};
                System.Windows.Automation.AutomationProperties.SetName(item,title);
                return item;
            };
            var games=libraryGames.Where(g=>ProfileFor(g)==null).ToList();
            if(games.Count==0)
                rows.Children.Add(new TextBlock {Text=libraryScanning?"Looking for your games…":"No games found on this PC.",FontSize=13,Foreground=Muted,Margin=new Thickness(10,8,10,8)});
            foreach(var game in games)
            {
                var chosen=game;
                var icon=new Image {Width=28,Height=28};RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
                var face=new Grid {Width=28,Height=28};var mark=Design.Icon("Profiles",18);face.Children.Add(mark);face.Children.Add(icon);
                if(!TestMode||ShowGameIcons)GameLibrary.LoadIcon(chosen.Executable,Dispatcher,source=>{icon.Source=source;mark.Visibility=Visibility.Collapsed;});
                rows.Children.Add(row(face,chosen.Name,()=>AddLibraryGame(chosen)));
            }
            var other=Design.Icon("Search",18);
            rows.Children.Add(row(new Grid {Width=28,Height=28,Children={other}},"Another game…",AddGame));
            var card=new Border {Background=new SolidColorBrush(Color.FromRgb(26,26,29)),CornerRadius=new CornerRadius(14),
                Width=Math.Max(260,Math.Min(420,under.ActualWidth)),Child=new LucentScroller {MaxHeight=340,Content=rows},
                Effect=new System.Windows.Media.Effects.DropShadowEffect {BlurRadius=24,ShadowDepth=6,Opacity=.5,Color=Colors.Black}};
            popup.Child=new Border {Padding=new Thickness(0,0,16,16),Child=card};
            popup.IsOpen=true;
        }
        // One look: who it is for, whether it is the one in use, and the few things you can do with it.
        FrameworkElement ProfileRow(string name,string detail,GameProfile profile)
        {
            bool active=activeProfile==name;
            bool isGame=profile!=null&&!string.IsNullOrEmpty(profile.Executable);
            var row=new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            var header=new DockPanel {LastChildFill=true};
            var icon=Design.Icon(profile==null?"Monitor":"Profiles",20);
            icon.HorizontalAlignment=HorizontalAlignment.Center;
            icon.VerticalAlignment=VerticalAlignment.Center;
            // A game shows its own icon once it has been read from the program's file.
            var iconFace=new Grid();
            iconFace.Children.Add(icon);
            if(profile!=null&&!TestMode&&!string.IsNullOrEmpty(profile.Executable))
            {
                var gameIcon=new Image {Width=28,Height=28,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                RenderOptions.SetBitmapScalingMode(gameIcon,BitmapScalingMode.HighQuality);
                iconFace.Children.Add(gameIcon);
                GameLibrary.LoadIcon(profile.Executable,Dispatcher,source=>{gameIcon.Source=source;icon.Visibility=Visibility.Collapsed;});
            }
            var iconTile=new Border {Width=40,Height=40,CornerRadius=new CornerRadius(12),Background=new SolidColorBrush(Color.FromArgb((byte)(active?46:22),255,255,255)),Margin=new Thickness(0,0,14,0),VerticalAlignment=VerticalAlignment.Center,Child=iconFace};
            DockPanel.SetDock(iconTile,Dock.Left);header.Children.Add(iconTile);
            var title=new TextBlock {Text=isGame?StretchTarget.CleanName(name):name,FontSize=15,FontWeight=FontWeights.SemiBold,
                TextTrimming=TextTrimming.CharacterEllipsis,CenterInkVertically=isGame};
            Panel labels;
            if(isGame)
            {
                title.VerticalAlignment=VerticalAlignment.Center;
                labels=new Grid {MinHeight=string.IsNullOrEmpty(detail)?0:48};
            }
            else labels=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            labels.Margin=new Thickness(0,0,12,0);
            labels.Children.Add(title);
            if(!string.IsNullOrEmpty(detail))
            {
                var sub=new TextBlock {Text=detail,FontSize=12,Foreground=Muted,TextTrimming=TextTrimming.CharacterEllipsis};
                if(profile!=null)sub.ToolTip=profile.Executable;
                if(isGame)sub.VerticalAlignment=VerticalAlignment.Bottom;
                labels.Children.Add(sub);
            }
            var actions=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(actions,1);
            row.Children.Add(actions);
            if(active)
                // Centered on the row whatever else sits beside it; stretching it to the height of the buttons left its text at the top.
                actions.Children.Add(new Border {CornerRadius=new CornerRadius(9),Background=Brushes.White,Padding=new Thickness(12,0,12,0),Height=30,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center,Child=new TextBlock {Text="In use",FontSize=12,FontWeight=FontWeights.Bold,Foreground=Brushes.Black,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}});
            if(profile!=null)
            {
                var remove=Action("",()=>
                {
                    preferences.Profiles.Remove(profile);
                    SaveSoon();
                    if(activeProfile==profile.Name)LoadLook(preferences.Desktop,"Desktop");
                    else RefreshProfiles();
                });
                remove.Style=(Style)Resources["TrashAction"];
                remove.Content=Design.Icon("Trash",16);
                remove.Width=36;remove.Height=32;remove.MinHeight=0;remove.Padding=new Thickness(0);remove.Margin=new Thickness(0);
                remove.HorizontalContentAlignment=HorizontalAlignment.Center;
                remove.ToolTip="Remove "+profile.Name;
                System.Windows.Automation.AutomationProperties.SetName(remove,"Remove "+profile.Name);
                actions.Children.Add(remove);
            }
            UIElement body=row;
            if(isGame)
            {
                var sections=new StackPanel();sections.Children.Add(row);body=sections;
                var arrow=Design.Icon("Chevron",12);
                arrow.Margin=new Thickness(0,0,12,0);arrow.VerticalAlignment=VerticalAlignment.Center;
                arrow.RenderTransformOrigin=new Point(.5,.5);
                DockPanel.SetDock(arrow,Dock.Right);header.Children.Add(arrow);
                header.Children.Add(labels);
                Action open=null;
                var toggle=Action("",()=>
                {
                    bool expand=expandedProfileName!=name;
                    CloseProfileSettings();
                    if(expand)open();
                });
                toggle.Content=header;toggle.Background=Brushes.Transparent;
                toggle.HorizontalAlignment=HorizontalAlignment.Stretch;toggle.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                toggle.Padding=new Thickness(4,0,0,0);toggle.Margin=new Thickness(-4,0,8,0);
                Design.SetStill(toggle,true);
                var collapsed=new RotateTransform(-90);
                var expanded=new RotateTransform(90);
                Action<bool> updateArrow=isOpen=>
                {
                    arrow.RenderTransform=isOpen?expanded:collapsed;
                    System.Windows.Automation.AutomationProperties.SetHelpText(toggle,isOpen?"Collapse settings":"Expand settings");
                };
                System.Windows.Automation.AutomationProperties.SetName(toggle,"Game settings for "+name);
                row.Children.Add(toggle);updateArrow(false);
                open=()=>
                {
                    var panel=GameSettingsPanel(profile);
                    sections.Children.Add(panel);
                    expandedProfileName=name;updateArrow(true);
                    closeExpandedProfile=()=>{sections.Children.Remove(panel);updateArrow(false);};
                    if(toggle.IsKeyboardFocusWithin)
                        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>toggle.BringIntoView()));
                };
                if(expandedProfileName==name)open();
            }
            else {header.Children.Add(labels);row.Children.Add(header);}
            return new Border {Background=active?selectionSurface:optionSurface,CornerRadius=new CornerRadius(14),Padding=new Thickness(14,12,14,12),Margin=new Thickness(0,0,0,8),Child=body,Tag=name};
        }
        string expandedProfileName;
        Action closeExpandedProfile;
        void CloseProfileSettings()
        {
            if(closeExpandedProfile!=null)closeExpandedProfile();
            closeExpandedProfile=null;expandedProfileName=null;
        }
        // The parts of a look that are not neutral, in words: "Vibrance 150%", "Night Vision 60%, Smart shadows".
        internal static List<string> LookChanges(Look look,bool includeVibrance=true)
        {
            var list=new List<string>();
            Func<double,string> pct=v=>Math.Round(v).ToString(System.Globalization.CultureInfo.InvariantCulture)+"%";
            if(includeVibrance&&look.Saturation>Look.MinimumVibrance+.5)list.Add("Vibrance "+pct(look.Saturation));
            if(look.Red>.5)list.Add("Red filter "+pct(look.Red));
            if(look.Dim>.5)list.Add("Screen dim "+pct(look.Dim));
            string vision=StateStore.CanonicalVision(look.Vision);
            if(vision!="Normal")list.Add(vision+(look.VisionStrength<99.5?" "+pct(look.VisionStrength):""));
            if(look.DarkEnabled)list.Add("Night Vision "+pct(look.DarkStrength)+(look.DarkColor!="Green"?", "+look.DarkColor:""));
            if(look.RadarOn)list.Add("Sound radar");
            return list;
        }
        string lastAutoProfile;
        string profileBeforeGame;
        Look lookBeforeGame;
        // Auto-switch only reacts when a game starts or exits, so a profile picked by hand stays put in between.
        async void PollProfiles()
        {
            if(profilePolling)return;
            profilePolling=true;
            try
            {
                var profiles=preferences.Profiles.ToArray();
                var match=await Task.Run(()=>FindRunningProfile(profiles));
                if(closing||(match!=null&&!preferences.Profiles.Contains(match)))return;
                if(!gameRecoveryChecked){gameRecoveryChecked=true;RecoverGameChanges(match);}
                ApplyDetectedGameProfile(match);
            }
            finally{profilePolling=false;}
        }
        void ApplyDetectedGameProfile(GameProfile match)
        {
            string running=match==null?null:match.Executable;
            if(running==lastAutoProfile)return;
            if(lastAutoProfile==null)
            {
                profileBeforeGame=activeProfile;
                lookBeforeGame=current.Copy();
            }
            lastAutoProfile=running;
            RestoreAfterGame();
            if(match!=null)
            {
                LoadLook(match.ResolveLook(lookBeforeGame.Saturation),match.Name);
                ApplyGameExtras(match);
                return;
            }
            if(lookBeforeGame!=null)
            {
                bool known=profileBeforeGame=="Desktop"||preferences.Profiles.Any(p=>p.Name==profileBeforeGame);
                LoadLook(known?lookBeforeGame:preferences.Desktop,known?profileBeforeGame:"Desktop");
            }
            profileBeforeGame=null;
            lookBeforeGame=null;
        }
        // ---- What a game's profile changes beyond the look, and how it is put back.
        // Kept while the game runs: the main display's mode before the switch, and, when the game has a crosshair of its own, the one before it.
        sealed class GameRestore
        {
            public string Device,Executable;
            public int Width,Height,Hz,SetWidth,SetHeight,SetHz;
            public bool DisplayApplied;
            public bool? ForegroundSample,HandledForeground;
            public CrosshairSettings Crosshair;
            public bool CrosshairWasOn;
        }
        GameRestore gameRestore,pendingDisplayRestore;
        DispatcherTimer profileDisplayTimer;
        bool gameRecoveryChecked;
        // A display mode found still applied after Lucent was cut off while its game kept running.
        GameRecovery keptDisplay;
        void SaveGameRecovery()
        {
            if(TestMode)return;
            var display=gameRestore!=null&&gameRestore.Device!=null?gameRestore:pendingDisplayRestore;
            var state=new GameRecovery();
            if(display!=null&&display.Device!=null)
            {
                state.Executable=display.Executable;state.Device=display.Device;
                state.Width=display.Width;state.Height=display.Height;state.Hz=display.Hz;
                state.SetWidth=display.SetWidth;state.SetHeight=display.SetHeight;state.SetHz=display.SetHz;
            }
            else if(keptDisplay!=null)
            {
                state.Executable=keptDisplay.Executable;state.Device=keptDisplay.Device;
                state.Width=keptDisplay.Width;state.Height=keptDisplay.Height;state.Hz=keptDisplay.Hz;
                state.SetWidth=keptDisplay.SetWidth;state.SetHeight=keptDisplay.SetHeight;state.SetHz=keptDisplay.SetHz;
            }
            state.Volumes.AddRange(gameVolumes);
            GameRecovery.Store(StateStore.Folder,state);
        }
        // Lucent was cut off during a game last time: put back what it had changed, or carry on when that game is still running.
        void RecoverGameChanges(GameProfile running)
        {
            var left=GameRecovery.Load(StateStore.Folder);if(left==null)return;
            foreach(var saved in left.Volumes)AppVolume.Restore(saved);
            left.Volumes.Clear();
            var now=left.HasDisplay?DisplayService.GetCurrentMode(left.Device):null;
            if(now==null||!left.Owns(now.Width,now.Height,now.Frequency)){GameRecovery.Store(StateStore.Folder,null);return;}
            GameRecovery.Store(StateStore.Folder,left);
            if(left.StillWanted(running)){keptDisplay=left;return;}
            var restore=new GameRestore {Executable=left.Executable,Device=left.Device,Width=left.Width,Height=left.Height,Hz=left.Hz,
                SetWidth=left.SetWidth,SetHeight=left.SetHeight,SetHz=left.SetHz,DisplayApplied=true};
            if(SetProfileDisplayMode(restore,false,true)){SaveGameRecovery();SetStatus("Your display is back to how it was before the game.");}
            else if(restore.Device!=null)RetryDisplayRestore(restore);
        }
        void UseGameCrosshair(GameRestore restore,GameProfile game)
        {
            if(restore.Crosshair==null){restore.Crosshair=preferences.Crosshair.Copy();restore.CrosshairWasOn=crosshair!=null;}
            SetCrosshair(game.Crosshair.Copy(),game.CrosshairOn);
        }
        void ApplyGameExtras(GameProfile game)
        {
            var restore=gameRestore=new GameRestore();var applied=new List<string>();
            if(!TestMode)
            {
                if(game.UseMusicVolume&&PanelTrack!=null&&AppVolume.Key(PanelTrack.Source)!="discord")
                    SetGameVolume(PanelTrack.Source,game.MusicVolume);
                if(game.UseDiscordVolume)SetGameVolume("Discord.exe",game.DiscordVolume);
            }
            if((game.UseResolution||game.RefreshHz>0)&&!TestMode)
            {
                var primary=DisplayService.GetDisplays().FirstOrDefault(d=>d.IsPrimary);
                var before=primary==null?null:DisplayService.GetCurrentMode(primary.DeviceName);
                var kept=keptDisplay;keptDisplay=null;
                if(before!=null&&kept!=null&&kept.Device==primary.DeviceName&&kept.Owns(before.Width,before.Height,before.Frequency)&&kept.StillWanted(game))
                {
                    restore.Device=kept.Device;restore.Executable=game.Executable;restore.DisplayApplied=true;
                    restore.Width=kept.Width;restore.Height=kept.Height;restore.Hz=kept.Hz;
                    restore.SetWidth=kept.SetWidth;restore.SetHeight=kept.SetHeight;restore.SetHz=kept.SetHz;
                    SaveGameRecovery();
                    if(game.RestoreDisplayOnAltTab)WatchProfileDisplayFocus();
                }
                else if(before!=null)
                {
                    int w=game.UseResolution?game.ResolutionWidth:before.Width,h=game.UseResolution?game.ResolutionHeight:before.Height;
                    int hz=game.RefreshHz>0?game.RefreshHz:before.Frequency;
                    if(before.Width!=w||before.Height!=h||before.Frequency!=hz)
                    {
                        restore.Device=primary.DeviceName;restore.Width=before.Width;restore.Height=before.Height;restore.Hz=before.Frequency;
                        restore.SetWidth=w;restore.SetHeight=h;restore.SetHz=hz;
                        restore.Executable=game.Executable;
                        SaveGameRecovery();
                        if(game.RestoreDisplayOnAltTab)WatchProfileDisplayFocus();
                        else if(SetProfileDisplayMode(restore,true))applied.Add(w+" × "+h+" at "+hz+" Hz");
                    }
                }
            }
            if(game.UseStretch&&!TestMode)BeginProfileStretch(game);
            if(game.UseCrosshair&&game.Crosshair!=null)
            {
                UseGameCrosshair(restore,game);
                applied.Add(game.CrosshairOn?"crosshair":"crosshair off");
            }
            if(current.DarkEnabled)applied.Add("Night Vision");
            if(!game.InheritVibrance&&current.Saturation>Look.MinimumVibrance+.5)applied.Add("vibrance "+Math.Round(current.Saturation)+"%");
            if(preferences.ProfileToast&&!TestMode)GameToast.Show("Applied: "+game.Name+" profile",string.Join("  ·  ",applied.ToArray()),game.Executable);
        }
        void WatchProfileDisplayFocus()
        {
            if(profileDisplayTimer==null)
            {
                profileDisplayTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(225)};
                profileDisplayTimer.Tick+=(s,e)=>UpdateProfileDisplayFocus();
            }
            profileDisplayTimer.Start();
        }
        bool SetProfileDisplayMode(GameRestore restore,bool apply,bool quiet=false)
        {
            var now=DisplayService.GetCurrentMode(restore.Device);
            if(now==null)return false;
            bool ownsMode=restore.DisplayApplied
                ?now.Width==restore.SetWidth&&now.Height==restore.SetHeight&&now.Frequency==restore.SetHz
                :now.Width==restore.Width&&now.Height==restore.Height&&now.Frequency==restore.Hz;
            if(!ownsMode)
            {
                // A manual or external change takes precedence for the rest of the session.
                restore.Device=null;
                if(profileDisplayTimer!=null)profileDisplayTimer.Stop();
                return false;
            }
            int width=apply?restore.SetWidth:restore.Width;
            int height=apply?restore.SetHeight:restore.Height;
            int hz=apply?restore.SetHz:restore.Hz;
            string error=SetModeQuietly(restore.Device,width,height,hz);
            if(error!=null){if(!quiet)SetStatus((apply?"Could not apply the game display mode: ":"Could not restore the display: ")+error);return false;}
            restore.DisplayApplied=apply;
            return true;
        }
        void UpdateProfileDisplayFocus()
        {
            var restore=gameRestore;
            if(closing||restore==null||restore.Device==null)return;
            uint pid=StretchTargets.ForegroundProcessId();
            if(pid==0){restore.ForegroundSample=null;return;}
            var path=StretchTargets.ProgramPath(pid);
            ObserveProfileDisplayFocus(string.Equals(path,restore.Executable,StringComparison.OrdinalIgnoreCase));
        }
        void ObserveProfileDisplayFocus(bool foreground)
        {
            var restore=gameRestore;
            if(closing||restore==null||restore.Device==null)return;
            // Wait for two matching samples so transient Alt+Tab windows cannot switch the mode.
            if(restore.ForegroundSample!=foreground){restore.ForegroundSample=foreground;return;}
            if(restore.HandledForeground==foreground)return;
            restore.HandledForeground=foreground;
            if(restore.DisplayApplied!=foreground)SetProfileDisplayMode(restore,foreground);
        }
        // Puts back what the last game's profile changed. The resolution goes back only if it is still the one the profile set (you may have changed it since).
        async void RetryDisplayRestore(GameRestore restore)
        {
            // Some games release the display after their process exits. Each retry
            // checks that the current mode is still the one Lucent applied.
            pendingDisplayRestore=restore;
            foreach(int delay in new[]{250,750,1500})
            {
                await Task.Delay(delay);
                if(closing||pendingDisplayRestore!=restore)return;
                if(SetProfileDisplayMode(restore,false,true)||restore.Device==null)break;
            }
            pendingDisplayRestore=null;
            // The recovery file stays after a failure, so the next start tries again.
            if(restore.DisplayApplied&&restore.Device!=null)
                SetStatus("Could not restore the previous display mode. Check Display settings.");
            else SaveGameRecovery();
        }
        void RestoreAfterGame()
        {
            if(profileDisplayTimer!=null)profileDisplayTimer.Stop();
            EndProfileStretch();RestoreVolumes();
            // Cancel pending callbacks before a new profile takes ownership or Lucent exits.
            var pending=pendingDisplayRestore;pendingDisplayRestore=null;
            bool stuck=false;
            if(pending!=null&&!TestMode)stuck=!SetProfileDisplayMode(pending,false)&&pending.Device!=null;
            var restore=gameRestore;gameRestore=null;
            if(restore!=null&&restore.Device!=null&&restore.DisplayApplied&&!TestMode)
            {
                bool retry=!closing&&lastAutoProfile==null;
                if(!SetProfileDisplayMode(restore,false,retry)&&restore.Device!=null)
                {
                    stuck=true;
                    if(retry)RetryDisplayRestore(restore);
                }
            }
            if(!stuck&&gameRecoveryChecked)SaveGameRecovery();
            if(restore==null)return;
            if(restore.Crosshair!=null&&closing)preferences.Crosshair=restore.Crosshair;
            else if(restore.Crosshair!=null)SetCrosshair(restore.Crosshair,restore.CrosshairWasOn);
        }
        // A display size on one display, keeping its color depth, with no questions (it is put back later). Returns why it failed, or null.
        string SetModeQuietly(string device,int width,int height,int hz)
        {
            var before=DisplayService.GetCurrentMode(device);if(before==null)return "the display is not available";
            var target=DisplayService.GetModes(device).FirstOrDefault(m=>m.Width==width&&m.Height==height&&m.Frequency==hz&&m.BitsPerPixel==before.BitsPerPixel);
            if(target==null)return width+" × "+height+" is not available at "+hz+" Hz";
            using(var gate=new Mutex(false,LegacyNames.CustomTrialMutex))
            {
                bool owns=false;
                try
                {
                    try{owns=gate.WaitOne(0);}catch(AbandonedMutexException){owns=true;}
                    if(!owns)return "another display test is active";
                    var result=DisplayService.Apply(target,before,false,false);
                    if(!result.IsSuccess)return result.ErrorMessage;
                    Count(c=>c.ResolutionSwitches++);
                    RefreshDisplayViews();
                    return null;
                }
                finally{if(owns)gate.ReleaseMutex();}
            }
        }
        // Replaces the crosshair everywhere (the page's controls, the overlay) and shows or hides it.
        void SetCrosshair(CrosshairSettings spec,bool on)
        {
            preferences.Crosshair=spec;
            SyncCrosshairControls();RefreshCrosshairViews();
            if(crosshair!=null)ConfigureCrosshair();
            if(on!=(crosshair!=null))ToggleCrosshair();
        }
        // Closing the app while a game runs: the crosshair kept for the desktop is the one saved, not the game's.
        void RestoreCrosshairBeforeSaving()
        {
            if(gameRestore!=null&&gameRestore.Crosshair!=null)preferences.Crosshair=gameRestore.Crosshair;
        }
        internal static GameProfile FindRunningProfile(IEnumerable<GameProfile> profiles)
        {
            // A saved profile that is not tied to a game has no program and never matches.
            return profiles.FirstOrDefault(profile=>!string.IsNullOrEmpty(profile.Executable)&&IsRunning(profile.Executable));
        }
        static bool IsRunning(string executable)
        {
            Process[] processes;
            try{processes=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));}
            catch(ArgumentException){return false;}
            try
            {
                // Never read a game's modules: anti-cheat blocks it, and it would touch the protected process.
                // The image path needs only limited rights. If even that is denied, the name match stands.
                return processes.Any(process=>
                {
                    string path=ProcessIdentity.ImagePath(process.Id);
                    return path==null||string.Equals(path,executable,StringComparison.OrdinalIgnoreCase);
                });
            }
            finally{foreach(var process in processes)process.Dispose();}
        }
        void LoadLook(Look value,string name)
        {
            if(name!="Desktop"&&name!=activeProfile)Count(c=>c.ProfileSwitches++);
            current=value.Copy();
            activeProfile=name;
            building=true;
            foreach(var entry in sliders)
            {
                entry.Value.Value=LookValue(entry.Key);
            }
            building=false;
            darkBoostToggle.IsChecked=current.DarkEnabled;
            if(radarToggle!=null)radarToggle.IsChecked=current.RadarOn;
            UpdateLookChoices();
            applyLook=true;
            UpdateEffects();
            RefreshProfiles();
            UpdateHome();
            SetStatus("Loaded "+name+" profile");
        }
        readonly List<Button> visionChoices=new List<Button>(),darkColorChoices=new List<Button>();
        // The strength of the color blindness aid shows only while one of the aids is chosen.
        StackPanel visionStrengthBox;
        void UpdateLookChoices()
        {
            UpdateColorMode();RefreshColorPresets();
            RefreshVisionSample();
            foreach(var chip in darkColorChoices)StyleVisionChoice(chip,Equals(chip.Tag,current.DarkColor));
            foreach(var chip in radarSizeChoices)StyleVisionChoice(chip,Equals(chip.Tag,current.RadarSize));
            foreach(var chip in radarPlaceChoices)StyleVisionChoice(chip,Equals(chip.Tag,current.RadarPlace));
        }
        double LookValue(string key)
        {
            switch(key)
            {
                case "Vibrance":return current.Saturation;
                case "Red Filter":return current.Red;
                case "Screen Dim":return current.Dim;
                case "Strength":return current.DarkStrength;
                case "Vision strength":return current.VisionStrength;
                case "Black level":return current.BlackLevel;
                case "Zoom level":return current.Zoom;
                case "Radar sensitivity":return current.RadarSensitivity;
                case "Radar opacity":return current.RadarOpacity;
                default:return 0;
            }
        }
    }
}
