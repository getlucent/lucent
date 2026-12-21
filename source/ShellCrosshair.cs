using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ResolutionSwitcher;

namespace Lucent
{
    // The Crosshair page: ready-made styles, a builder for your own, a library of saved looks and shareable codes.
    internal sealed partial class Shell
    {
        readonly List<Action> crosshairViews=new List<Action>(),crosshairSync=new List<Action>();
        bool crosshairSyncing;
        Image crosshairPreview;
        WrapPanel savedCrosshairs;
        readonly List<KeyValuePair<Border,string>> savedTiles=new List<KeyValuePair<Border,string>>();
        CrosshairSettings CrosshairLook {get{return preferences.Crosshair;}}

        FrameworkElement CrosshairPage()
        {
            crosshairViews.Clear();crosshairSync.Clear();savedTiles.Clear();
            // Building the controls reads values back into them; none of that is a change by the user.
            crosshairSyncing=true;
            var page=new StackPanel {Margin=new Thickness(0,16,0,5)};
            var preview=new StackPanel();
            preview.Children.Add(CrosshairPreviewCard());
            preview.Children.Add(CrosshairPresetsCard());
            var editor=ToolSections(
                new[]{"Shape","Appearance","Saved","Codes"},
                new[]{CrosshairShapeCard(),CrosshairLookCard(),CrosshairLibrary(),CrosshairCodes()});
            page.Children.Add(ResponsiveColumns(preview,editor));
            crosshairSyncing=false;
            RefreshCrosshairViews();
            return page;
        }
        void RefreshCrosshairViews(){foreach(var view in crosshairViews.ToArray())view();}
        // Every change updates the previews, is saved, and reaches the crosshair on screen at once.
        void CrosshairChanged(bool custom)
        {
            if(crosshairSyncing)return;
            if(custom)CrosshairLook.Name="Custom";
            RefreshCrosshairViews();
            SaveSoon();
            if(crosshair!=null)ConfigureCrosshair();
        }
        // After a style, a saved look or an import replaces the settings, every control shows the new values.
        void SyncCrosshairControls()
        {
            crosshairSyncing=true;
            try{foreach(var sync in crosshairSync.ToArray())sync();}
            finally{crosshairSyncing=false;}
        }
        CheckBox crosshairSwitch;
        FrameworkElement CrosshairPreviewCard()
        {
            var card=new StackPanel();
            crosshairSwitch=Toggle("Crosshair",crosshair!=null,on=>{
                if(on!=(crosshair!=null))ToggleCrosshair();
                crosshairSwitch.IsChecked=crosshair!=null;
            });
            crosshairSwitch.ContentTemplate=VisionTitle("Crosshair");
            crosshairSwitch.Margin=new Thickness(0,0,0,14);
            card.Children.Add(crosshairSwitch);
            var stage=new Grid {Height=232,Background=new SolidColorBrush(Color.FromRgb(22,22,24)),ClipToBounds=true};
            stage.SizeChanged+=(s,e)=>stage.Clip=new RectangleGeometry(new Rect(stage.RenderSize),14,14);
            crosshairPreview=PixelPicture();
            stage.Children.Add(crosshairPreview);
            bool original=false;
            Button size=null;
            Action fit=()=>{
                var spec=CrosshairLook;
                int side=crosshairPreview.Source==null?1:((BitmapSource)crosshairPreview.Source).PixelWidth;
                int zoom=original?1:Math.Max(1,Math.Min(4,132/side));
                double pixels=Math.Min(176,side*zoom);
                crosshairPreview.Width=crosshairPreview.Height=pixels;
                crosshairPreview.Opacity=spec.Opacity/100d;
                double travel=(stage.Height-pixels)/2;
                crosshairPreview.RenderTransform=new TranslateTransform(spec.OffsetX,Math.Max(-travel,Math.Min(travel,spec.OffsetY)));
                size.Content=pixels<side?"Fit":zoom+"\u00d7";
                size.Visibility=side<=66?Visibility.Visible:Visibility.Collapsed;
            };
            size=Action("",()=>{original=!original;fit();});
            size.HorizontalAlignment=HorizontalAlignment.Right;size.VerticalAlignment=VerticalAlignment.Bottom;
            size.Background=new SolidColorBrush(Color.FromArgb(180,10,10,14));
            size.Margin=new Thickness(12);size.Padding=new Thickness(10,0,10,0);size.Height=30;size.MinHeight=0;
            size.FontSize=13;Design.SetStill(size,true);
            System.Windows.Automation.AutomationProperties.SetName(size,"Toggle preview magnification");
            stage.Children.Add(size);card.Children.Add(stage);
            card.Children.Add(CrosshairMonitorChoices());
            crosshairViews.Add(()=>{
                var spec=CrosshairLook;
                crosshairPreview.Source=RenderCrosshairPreview(spec,CrosshairRenderer.Extent(spec)*2+1);
                fit();
            });
            return CrosshairPanel(card);
        }
        FrameworkElement CrosshairPanel(FrameworkElement body)
        {
            return SettingsSurface(body,20);
        }
        Image PixelPicture()
        {
            var picture=new Image {HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            RenderOptions.SetBitmapScalingMode(picture,BitmapScalingMode.NearestNeighbor);
            return picture;
        }
        // A small picture of a look in a dark box, drawn without moving it off center.
        void ShowCrosshairPicture(Image picture,CrosshairSettings spec,int box)
        {
            int side=CrosshairRenderer.Extent(spec)*2+1;
            var drawn=RenderCrosshairPreview(spec,side);
            var source=drawn as BitmapSource;
            if(source==null){picture.Source=drawn;int z=Math.Max(1,Math.Min(3,box/side));picture.Width=picture.Height=side*z;return;}
            // Cut to the pixels that are drawn, so the picture is centered on what you see. Drawn around its aiming pixel, a shape an even number of
            // pixels wide (a 4 pixel dot) sat half a pixel off, and enlarged three times that showed.
            try
            {
                var pixels=new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0);
                int w=pixels.PixelWidth,h=pixels.PixelHeight;var data=new byte[w*h*4];pixels.CopyPixels(data,w*4,0);
                int left=w,top=h,right=-1,bottom=-1;
                for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(data[(y*w+x)*4+3]>0){if(x<left)left=x;if(x>right)right=x;if(y<top)top=y;if(y>bottom)bottom=y;}
                if(right>=left&&bottom>=top){var cut=new CroppedBitmap(pixels,new Int32Rect(left,top,right-left+1,bottom-top+1));cut.Freeze();source=cut;}
            }
            catch(Exception){}
            int zoom=Math.Max(1,Math.Min(3,box/Math.Max(source.PixelWidth,source.PixelHeight)));
            picture.Source=source;
            picture.Width=source.PixelWidth*zoom;picture.Height=source.PixelHeight*zoom;
        }
        // The side of the dark box around a picture: about this size, a pixel more where needed so the room on each side is a whole number of pixels.
        static double EvenSide(double about,double picture){return ((int)Math.Round(about-picture))%2==0?about:about+1;}
        // Ready-made looks to try with one click, and a picture (PNG) of your own as the crosshair.
        readonly List<KeyValuePair<Border,string>> presetTiles=new List<KeyValuePair<Border,string>>();
        FrameworkElement CrosshairPresetsCard()
        {
            presetTiles.Clear();
            var card=new StackPanel();
            var heading=new DockPanel();
            var import=Action("Import PNG",ImportCrosshairPicture);
            import.Height=34;import.MinHeight=0;import.Padding=new Thickness(12,0,12,0);import.Margin=new Thickness(0);import.FontSize=13;
            DockPanel.SetDock(import,Dock.Right);heading.Children.Add(import);
            var title=Text("Presets",20,true);title.Margin=new Thickness(0);title.VerticalAlignment=VerticalAlignment.Center;
            heading.Children.Add(title);card.Children.Add(heading);
            // Even columns that fill the card: all six in a row when they fit, otherwise three or two to a row, so none is left alone at the end.
            var tiles=new System.Windows.Controls.Primitives.UniformGrid {Margin=new Thickness(-3,8,-3,-6),Columns=6};
            tiles.SizeChanged+=(s,e)=>{int count=Math.Max(1,tiles.Children.Count);int fit=Math.Max(1,(int)(e.NewSize.Width/78));int columns=fit>=count?count:fit>=3?3:2;if(tiles.Columns!=columns)tiles.Columns=columns;};
            foreach(var style in CrosshairGallery.Looks)
            {
                var look=style;
                var picture=PixelPicture();ShowCrosshairPicture(picture,look,44);
                var box=new Border {Width=EvenSide(52,picture.Width),Height=EvenSide(52,picture.Height),CornerRadius=new CornerRadius(9),Background=new SolidColorBrush(Color.FromArgb(80,0,0,0)),Child=picture,HorizontalAlignment=HorizontalAlignment.Center};
                var content=new StackPanel();content.Children.Add(box);
                content.Children.Add(new TextBlock {Text=look.Name,FontSize=11,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=72,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,6,0,0)});
                var pick=Action("",()=>
                {
                    // The style replaces the shape and colors; where you moved the crosshair to stays.
                    var next=look.Copy();next.OffsetX=CrosshairLook.OffsetX;next.OffsetY=CrosshairLook.OffsetY;next.Opacity=CrosshairLook.Opacity;
                    preferences.Crosshair=next;SyncCrosshairControls();CrosshairChanged(false);
                    SetStatus("Trying "+look.Name);
                });
                pick.Content=content;pick.Style=(Style)Resources["PlainAction"];pick.Padding=new Thickness(6,8,6,6);pick.Margin=new Thickness(0);
                // The whole tile is the button, with the crosshair and its name in the middle.
                pick.HorizontalAlignment=HorizontalAlignment.Stretch;pick.HorizontalContentAlignment=HorizontalAlignment.Center;content.HorizontalAlignment=HorizontalAlignment.Center;
                pick.Tag=look.Name;System.Windows.Automation.AutomationProperties.SetName(pick,"Try "+look.Name);
                var tile=new Border {Margin=new Thickness(3,0,3,6),CornerRadius=new CornerRadius(10),Background=optionSurface,Child=pick};
                presetTiles.Add(new KeyValuePair<Border,string>(tile,look.Name));
                tiles.Children.Add(tile);
            }
            card.Children.Add(tiles);
            // A picture of your own: a PNG becomes the crosshair, drawn pixel for pixel at the size you pick.
            var pictureRow=new WrapPanel {Margin=new Thickness(0,6,0,0)};
            // The picture's overall size, any step from a quarter to four times its own pixels.
            var sizes=CrosshairSlider("Size",25,400,()=>CrosshairLook.ImageScale,v=>CrosshairLook.ImageScale=v,"%");
            var remove=Action("Remove picture",()=>{CrosshairLook.Image="";CrosshairLook.Name="Custom";CrosshairChanged(false);SetStatus("Back to the drawn crosshair");});
            pictureRow.Children.Add(remove);
            card.Children.Add(pictureRow);
            var sizeLabel=Text("Picture",12,true);sizeLabel.Foreground=Muted;sizeLabel.Margin=new Thickness(0,8,0,0);
            card.Children.Add(sizeLabel);card.Children.Add(sizes);
            crosshairViews.Add(()=>
            {
                bool hasPicture=CrosshairLook.HasImage;
                foreach(var tile in presetTiles)tile.Key.Background=!hasPicture&&tile.Value==CrosshairLook.Name?selectionSurface:optionSurface;
                pictureRow.Visibility=remove.Visibility=sizes.Visibility=sizeLabel.Visibility=hasPicture?Visibility.Visible:Visibility.Collapsed;
            });
            var presets=CrosshairPanel(card);presets.Margin=new Thickness(0,14,0,0);return presets;
        }
        void ImportCrosshairPicture()
        {
            if(TestMode)return;
            var open=new Microsoft.Win32.OpenFileDialog {Filter="PNG picture|*.png",Title="Choose a crosshair picture"};
            if(open.ShowDialog()!=true)return;
            try
            {
                int w,h;
                using(var probe=new System.Drawing.Bitmap(open.FileName)){w=probe.Width;h=probe.Height;}
                if(w>512||h>512){Message("Pick a picture up to 512 × 512 pixels. Crosshair pictures are usually small, like 64 × 64.");return;}
                // A copy is kept in Lucent's folder, so the crosshair keeps working if the original file moves.
                string folder=Path.Combine(StateStore.Folder,"crosshairs");Directory.CreateDirectory(folder);
                byte[] bytes=File.ReadAllBytes(open.FileName);
                string name;using(var sha=System.Security.Cryptography.SHA1.Create())name=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").Substring(0,16).ToLowerInvariant()+".png";
                string target=Path.Combine(folder,name);
                if(!File.Exists(target))File.WriteAllBytes(target,bytes);
                CrosshairLook.Image=target;CrosshairLook.ImageScale=100;
                string title=Path.GetFileNameWithoutExtension(open.FileName);CrosshairLook.Name=title.Length>24?title.Substring(0,24):title;
                CrosshairChanged(false);
                SetStatus("Your picture is the crosshair now");
            }
            catch(Exception){Message("That picture could not be read. Use a PNG file.");}
        }
        FrameworkElement CrosshairLibrary()
        {
            var card=new StackPanel();
            card.Children.Add(Text("Saved crosshairs",20,true));
            var save=new DockPanel {Margin=new Thickness(0,6,0,6)};
            var nameBox=new TextBox {MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,4,10,4),MaxLength=24,ToolTip="Name this look"};
            System.Windows.Automation.AutomationProperties.SetName(nameBox,"Crosshair name");
            var saveButton=Action("Save current",()=>
            {
                string name=nameBox.Text.Trim();
                if(name.Length==0)name="My crosshair "+(preferences.SavedCrosshairs.Count+1);
                var copy=CrosshairLook.Copy();
                copy.Name=name;copy.Clamp();
                int at=preferences.SavedCrosshairs.FindIndex(x=>x.Name==copy.Name);
                if(at>=0)preferences.SavedCrosshairs[at]=copy;
                else
                {
                    if(preferences.SavedCrosshairs.Count>=24){SetStatus("You can keep up to 24 crosshairs. Delete one first.");return;}
                    preferences.SavedCrosshairs.Add(copy);
                }
                CrosshairLook.Name=copy.Name;
                nameBox.Text="";
                SaveSoon();
                RebuildSavedCrosshairs();
                RefreshCrosshairViews();
                SetStatus("Saved "+copy.Name);
            });
            DockPanel.SetDock(saveButton,Dock.Right);
            save.Children.Add(saveButton);
            save.Children.Add(nameBox);
            card.Children.Add(save);
            savedCrosshairs=new WrapPanel();
            card.Children.Add(savedCrosshairs);
            RebuildSavedCrosshairs();
            crosshairViews.Add(()=>
            {
                foreach(var tile in savedTiles)tile.Key.Background=tile.Value==CrosshairLook.Name?selectionSurface:optionSurface;
            });
            return CrosshairPanel(card);
        }
        // Copying and pasting a crosshair as a short code, at the bottom of the page.
        FrameworkElement CrosshairCodes()
        {
            var card=new StackPanel();
            card.Children.Add(Text("Share a crosshair",20,true));
            var hint=Text("Copy your code or paste one to import it.",13);
            hint.Foreground=Muted;
            card.Children.Add(hint);
            var share=new UniformGrid {Rows=1,Margin=new Thickness(0,8,-7,0)};
            var codeBox=new TextBox {MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,4,10,4),ToolTip="Paste a crosshair code here, or copy yours"};
            System.Windows.Automation.AutomationProperties.SetName(codeBox,"Crosshair code");
            var copyButton=Action("Copy my code",()=>
            {
                if(CrosshairLook.HasImage){SetStatus("A picture crosshair cannot be shared as a code. Send the PNG instead.");return;}
                string code=CrosshairCode.Encode(CrosshairLook);
                codeBox.Text=code;
                if(TestMode)return;
                try{Clipboard.SetText(code);SetStatus("Crosshair code copied");}
                catch(System.Runtime.InteropServices.ExternalException){SetStatus("The clipboard is busy. The code is in the box.");}
            });
            var importButton=Action("Import",()=>
            {
                var imported=CrosshairCode.Decode(codeBox.Text);
                if(imported==null){SetStatus("That is not a crosshair code.");return;}
                preferences.Crosshair=imported;
                codeBox.Text="";
                SyncCrosshairControls();
                CrosshairChanged(false);
                SetStatus("Imported "+imported.Name);
            });
            copyButton.HorizontalAlignment=importButton.HorizontalAlignment=HorizontalAlignment.Stretch;
            copyButton.HorizontalContentAlignment=importButton.HorizontalContentAlignment=HorizontalAlignment.Center;
            codeBox.Margin=new Thickness(0,12,0,0);card.Children.Add(codeBox);
            share.Children.Add(copyButton);
            share.Children.Add(importButton);
            card.Children.Add(share);
            return CrosshairPanel(card);
        }
        void RebuildSavedCrosshairs()
        {
            savedCrosshairs.Children.Clear();savedTiles.Clear();
            if(preferences.SavedCrosshairs.Count==0)
            {
                var empty=Text("Nothing saved yet. Build a look, name it, and press Save current.",12);
                empty.Foreground=Muted;
                savedCrosshairs.Children.Add(empty);
                return;
            }
            foreach(var saved in preferences.SavedCrosshairs.ToArray())
            {
                var item=saved;
                var picture=PixelPicture();
                var shown=item.Copy();shown.OffsetX=shown.OffsetY=0;
                ShowCrosshairPicture(picture,shown,56);
                var box=new Border {Width=EvenSide(64,picture.Width),Height=EvenSide(64,picture.Height),CornerRadius=new CornerRadius(9),Background=new SolidColorBrush(Color.FromArgb(80,0,0,0)),Child=picture,HorizontalAlignment=HorizontalAlignment.Center};
                var caption=new TextBlock {Text=item.Name,FontSize=12,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,7,0,2)};
                var delete=Action("Delete",()=>
                {
                    preferences.SavedCrosshairs.Remove(item);
                    SaveSoon();
                    RebuildSavedCrosshairs();
                });
                delete.Style=(Style)Resources["TextAction"];delete.FontSize=11;delete.MinHeight=0;delete.Padding=new Thickness(4,2,4,0);delete.Margin=new Thickness(0);
                delete.HorizontalAlignment=HorizontalAlignment.Center;
                System.Windows.Automation.AutomationProperties.SetName(delete,"Delete "+item.Name);
                var content=new StackPanel();
                content.Children.Add(box);content.Children.Add(caption);content.Children.Add(delete);
                var tile=new Border {Width=116,CornerRadius=new CornerRadius(12),Padding=new Thickness(8,10,8,8),Margin=new Thickness(0,0,8,8),Cursor=Cursors.Hand,Tag=item.Name,Child=content,Background=item.Name==CrosshairLook.Name?selectionSurface:optionSurface};
                tile.MouseLeftButtonUp+=(s,e)=>
                {
                    preferences.Crosshair=item.Copy();
                    SyncCrosshairControls();
                    CrosshairChanged(false);
                };
                savedTiles.Add(new KeyValuePair<Border,string>(tile,item.Name));
                savedCrosshairs.Children.Add(tile);
            }
        }
        // One setting as a labeled slider that follows the look and changes it.
        FrameworkElement CrosshairSlider(string label,int min,int max,Func<int> get,Action<int> set,string suffix)
        {
            var row=new Grid {Margin=new Thickness(0,4,0,4)};
            row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(104)});
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(54)});
            var caption=new TextBlock {Text=label,FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
            var slider=new Slider {Minimum=min,Maximum=max,Value=get(),SmallChange=1,LargeChange=Math.Max(1,(max-min)/10),TickFrequency=1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Height=34,Margin=new Thickness(6,0,10,0),VerticalAlignment=VerticalAlignment.Center};
            var number=new TextBlock {Text=get()+suffix,FontSize=13,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(slider,"Crosshair "+label.ToLowerInvariant());
            slider.ValueChanged+=(s,e)=>
            {
                if(crosshairSyncing)return;
                int value=(int)Math.Round(slider.Value);
                number.Text=value+suffix;
                if(value==get())return;
                set(value);
                CrosshairChanged(true);
            };
            crosshairSync.Add(()=>{slider.Value=get();number.Text=get()+suffix;});
            row.Children.Add(caption);
            Grid.SetColumn(slider,1);row.Children.Add(slider);
            Grid.SetColumn(number,2);row.Children.Add(number);
            return row;
        }
        CheckBox CrosshairToggle(string label,Func<bool> get,Action<bool> set)
        {
            var box=Toggle(label,get(),value=>{set(value);CrosshairChanged(true);});
            box.Margin=new Thickness(0,8,0,6);
            crosshairSync.Add(()=>box.IsChecked=get());
            return box;
        }
        Button ArmChip(string label,Func<bool> get,Action<bool> set)
        {
            var chip=Action("",()=>{set(!get());CrosshairChanged(true);});
            SetupVisionOption(chip,label,get());
            System.Windows.Automation.AutomationProperties.SetName(chip,label+" arm");
            Action paint=()=>StyleVisionChoice(chip,get());
            chip.Click+=(s,e)=>paint();
            crosshairSync.Add(paint);
            paint();
            return chip;
        }
        static void SetSliderCaption(FrameworkElement row,string text)
        {
            var grid=row as Grid;if(grid==null)return;
            foreach(var child in grid.Children)if(child is TextBlock&&Grid.GetColumn((UIElement)child)==0){((TextBlock)child).Text=text;return;}
        }
        // A chain-link button: linked, the crosshair is the same along X and Y; broken, X and Y are set apart.
        Button CrosshairLinkChip()
        {
            var icon=new System.Windows.Shapes.Path {Stroke=Brushes.White,StrokeThickness=2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Width=16,Height=16,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center};
            var label=new TextBlock {FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
            var content=new StackPanel {Orientation=Orientation.Horizontal};content.Children.Add(icon);content.Children.Add(label);
            Button chip=null;
            chip=Action("",()=>
            {
                // Unlinking starts Y where it is now, so nothing moves until a Y slider is used.
                if(CrosshairLook.Linked){CrosshairLook.LengthY=CrosshairLook.Length;CrosshairLook.GapY=CrosshairLook.Gap;}
                CrosshairLook.Linked=!CrosshairLook.Linked;
                SyncCrosshairControls();
                CrosshairChanged(true);
            });
            chip.Content=content;chip.Padding=new Thickness(12,8,12,8);chip.Margin=new Thickness(0,0,0,8);
            System.Windows.Automation.AutomationProperties.SetName(chip,"Link X and Y");
            Action paint=()=>
            {
                bool linked=CrosshairLook.Linked;
                // Two links joined, or pulled apart.
                icon.Data=Geometry.Parse(linked?"M9.5,14.5 L14.5,9.5 M11,6.5 L13,4.5 A3.5,3.5 0 0 1 19.5,11 L17.5,13 M13,17.5 L11,19.5 A3.5,3.5 0 0 1 4.5,13 L6.5,11"
                                                :"M11,6.5 L13,4.5 A3.5,3.5 0 0 1 19.5,11 L17.5,13 M13,17.5 L11,19.5 A3.5,3.5 0 0 1 4.5,13 L6.5,11 M4,4 L7,7 M20,20 L17,17");
                label.Text=linked?"X and Y linked":"X and Y separate";
                chip.ToolTip=linked?"The arms are the same along X and Y. Click to set X and Y apart.":"Left and right (X) and top and bottom (Y) have their own length and gap. Click to link them.";
                chip.Background=linked?optionSurface:selectionSurface;
            };
            crosshairSync.Add(paint);paint();
            return chip;
        }
        readonly List<Action> fillEditorSync=new List<Action>();
        Button QuickColorButton()
        {
            var label=Text("",13,true);label.Margin=new Thickness(0);label.VerticalAlignment=VerticalAlignment.Center;
            var swatch=new Border {Width=14,Height=14,CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,8,0)};
            var arrow=new System.Windows.Shapes.Path {Data=Geometry.Parse("M1,1 L6,6 11,1"),Width=12,Height=7,
                Stroke=Brushes.White,StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,
                StrokeEndLineCap=PenLineCap.Round,Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center,
                RenderTransformOrigin=new Point(.5,.5)};
            var row=new StackPanel {Orientation=Orientation.Horizontal};
            row.Children.Add(swatch);row.Children.Add(label);row.Children.Add(arrow);
            var menu=new Popup {Placement=PlacementMode.Custom,CustomPopupPlacementCallback=CenteredBelow,
                StaysOpen=false,AllowsTransparency=true};
            var anchor=Action("",()=>menu.IsOpen=!menu.IsOpen);
            anchor.Content=row;anchor.Height=34;anchor.MinHeight=0;anchor.Margin=new Thickness(0);
            anchor.Padding=new Thickness(12,0,12,0);anchor.Cursor=Cursors.Hand;anchor.Background=optionSurface;
            anchor.HorizontalContentAlignment=HorizontalAlignment.Center;anchor.VerticalContentAlignment=VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(anchor,"Edit crosshair color");
            menu.PlacementTarget=anchor;anchor.Tag=menu;
            var pane=new StackPanel {Width=440};
            var header=new DockPanel {Margin=new Thickness(0,0,0,10)};
            var close=Action("",()=>{menu.IsOpen=false;anchor.Focus();});
            close.Content=Design.ChromeIcon("Close",14);close.Width=close.Height=28;close.MinHeight=close.MinWidth=0;
            close.Padding=close.Margin=new Thickness(0);close.Background=Brushes.Transparent;
            close.HorizontalContentAlignment=HorizontalAlignment.Center;close.VerticalContentAlignment=VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(close,"Close color picker");
            DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
            var title=Text("Crosshair color",17,true);title.Margin=new Thickness(0);title.VerticalAlignment=VerticalAlignment.Center;
            header.Children.Add(title);pane.Children.Add(header);
            var sync=new List<Action>();
            pane.Children.Add(BuildColorEditor(()=>ParseColor(CrosshairLook.FillColor,Colors.White),
                value=>CrosshairLook.FillColor=CrosshairColors.Format(ToDrawing(value)),
                ()=>{foreach(var update in fillEditorSync)update();CrosshairChanged(true);},sync));
            menu.Child=new Border {CornerRadius=new CornerRadius(15),Background=new SolidColorBrush(Color.FromRgb(26,26,29)),
                Padding=new Thickness(16),Child=pane};
            KeyboardNavigation.SetTabNavigation(pane,KeyboardNavigationMode.Cycle);
            pane.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){menu.IsOpen=false;anchor.Focus();e.Handled=true;}};
            menu.Opened+=(s,e)=>{
                foreach(var update in sync)update();
                arrow.RenderTransform=new ScaleTransform(1,-1);anchor.Background=selectionSurface;close.Focus();
            };
            menu.Closed+=(s,e)=>{arrow.RenderTransform=Transform.Identity;anchor.Background=optionSurface;};
            anchor.IsVisibleChanged+=(s,e)=>{if(!anchor.IsVisible)menu.IsOpen=false;};
            crosshairViews.Add(()=>{
                if(label.Text==CrosshairLook.FillColor)return;
                label.Text=CrosshairLook.FillColor;swatch.Background=new SolidColorBrush(ParseColor(label.Text,Colors.White));
            });
            return anchor;
        }

        FrameworkElement CrosshairShapeCard()
        {
            var card=new StackPanel();
            var heading=new DockPanel {Margin=new Thickness(0,0,0,14)};
            var link=CrosshairLinkChip();link.Margin=new Thickness(0);DockPanel.SetDock(link,Dock.Right);heading.Children.Add(link);
            var title=Text("Arms",20,true);title.Margin=new Thickness(0);title.VerticalAlignment=VerticalAlignment.Center;
            heading.Children.Add(title);card.Children.Add(heading);
            var arms=new UniformGrid {Rows=1,Margin=new Thickness(0,0,-6,12)};
            arms.Children.Add(ArmChip("Top",()=>CrosshairLook.Top,v=>CrosshairLook.Top=v));
            arms.Children.Add(ArmChip("Right",()=>CrosshairLook.Right,v=>CrosshairLook.Right=v));
            arms.Children.Add(ArmChip("Bottom",()=>CrosshairLook.Bottom,v=>CrosshairLook.Bottom=v));
            arms.Children.Add(ArmChip("Left",()=>CrosshairLook.Left,v=>CrosshairLook.Left=v));
            card.Children.Add(arms);
            // The link: on, one length and gap for all four arms; off, the left and right arms (X) and the top and bottom arms (Y) each have their own.

            var lengthX=CrosshairSlider("Arm length",0,40,()=>CrosshairLook.Length,v=>CrosshairLook.Length=v,"");
            var lengthY=CrosshairSlider("Length Y",0,40,()=>CrosshairLook.LengthY,v=>CrosshairLook.LengthY=v,"");
            var gapX=CrosshairSlider("Gap",0,30,()=>CrosshairLook.Gap,v=>CrosshairLook.Gap=v,"");
            var gapY=CrosshairSlider("Gap Y",0,30,()=>CrosshairLook.GapY,v=>CrosshairLook.GapY=v,"");
            card.Children.Add(lengthX);card.Children.Add(lengthY);
            card.Children.Add(CrosshairSlider("Thickness",1,10,()=>CrosshairLook.Thickness,v=>CrosshairLook.Thickness=v,""));
            card.Children.Add(gapX);card.Children.Add(gapY);
            Action showAxes=()=>
            {
                bool split=!CrosshairLook.Linked;
                lengthY.Visibility=gapY.Visibility=split?Visibility.Visible:Visibility.Collapsed;
                SetSliderCaption(lengthX,split?"Length X":"Arm length");SetSliderCaption(gapX,split?"Gap X":"Gap");
            };
            crosshairSync.Add(showAxes);showAxes();
            card.Children.Add(CrosshairSlider("Turn",0,45,()=>CrosshairLook.Rotation,v=>CrosshairLook.Rotation=v,"°"));
            var dot=CrosshairToggle("Center dot",()=>CrosshairLook.Dot,v=>CrosshairLook.Dot=v);
            dot.ContentTemplate=VisionTitle("Center dot",17);dot.Margin=new Thickness(0,16,0,6);
            card.Children.Add(dot);
            var details=new StackPanel();
            details.Children.Add(CrosshairSlider("Dot size",1,12,()=>CrosshairLook.DotSize,v=>CrosshairLook.DotSize=v,""));
            details.Children.Add(CrosshairToggle("Square dot",()=>CrosshairLook.SquareDot,v=>CrosshairLook.SquareDot=v));
            card.Children.Add(details);
            Action showDot=()=>details.Visibility=CrosshairLook.Dot?Visibility.Visible:Visibility.Collapsed;
            dot.Click+=(s,e)=>showDot();crosshairSync.Add(showDot);showDot();
            var palette=new StackPanel {Margin=new Thickness(0,12,0,0)};
            var line=new DockPanel();
            var hex=QuickColorButton();
            DockPanel.SetDock(hex,Dock.Right);line.Children.Add(hex);var quickTitle=Text("Quick colors",17,true);quickTitle.Margin=new Thickness(0);quickTitle.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(quickTitle);
            palette.Children.Add(line);
            var colors=new UniformGrid {Rows=1,Margin=new Thickness(-4,8,-4,0)};
            string[] names={"White","Cyan","Green","Yellow","Orange","Red","Pink","Purple"};
            string[] values={"#FFFFFF","#00FFFF","#00FF00","#FFFF00","#FF902E","#FF364A","#FF59C7","#AF86FF"};
            var rings=new List<Border>();
            for(int i=0;i<values.Length;i++)
            {
                string value=values[i];
                var pick=Action("",()=>{
                    CrosshairLook.FillColor=value;SyncCrosshairControls();CrosshairChanged(true);
                });
                var fill=new Border {Width=24,Height=24,CornerRadius=new CornerRadius(12),Background=new SolidColorBrush(ParseColor(value,Colors.White))};
                var ring=new Border {Width=34,Height=34,CornerRadius=new CornerRadius(17),BorderThickness=new Thickness(2),Child=fill};
                rings.Add(ring);pick.Content=ring;pick.Style=(Style)Resources["PlainAction"];pick.Margin=pick.Padding=new Thickness(0);
                pick.HorizontalAlignment=HorizontalAlignment.Stretch;pick.HorizontalContentAlignment=HorizontalAlignment.Center;
                System.Windows.Automation.AutomationProperties.SetName(pick,names[i]+" fill");
                colors.Children.Add(pick);
            }
            palette.Children.Add(colors);card.Children.Add(palette);
            crosshairViews.Add(()=>{
                palette.Visibility=CrosshairLook.HasImage?Visibility.Collapsed:Visibility.Visible;
                for(int i=0;i<rings.Count;i++)
                    rings[i].BorderBrush=string.Equals(values[i],CrosshairLook.FillColor,StringComparison.OrdinalIgnoreCase)?Brushes.White:Brushes.Transparent;
            });
            return CrosshairPanel(card);
        }
        FrameworkElement CrosshairLookCard()
        {
            var card=new StackPanel();
            card.Children.Add(Text("Position and visibility",20,true));
            card.Children.Add(CrosshairSlider("Opacity",20,100,()=>CrosshairLook.Opacity,v=>CrosshairLook.Opacity=v,"%"));
            card.Children.Add(CrosshairSlider("Offset X",-80,80,()=>CrosshairLook.OffsetX,v=>CrosshairLook.OffsetX=v,""));
            card.Children.Add(CrosshairSlider("Offset Y",-80,80,()=>CrosshairLook.OffsetY,v=>CrosshairLook.OffsetY=v,""));
            var color=Text("Color",17,true);
            color.Margin=new Thickness(0,14,0,4);
            card.Children.Add(color);
            fillEditorSync.Clear();
            card.Children.Add(BuildColorEditor(()=>ParseColor(CrosshairLook.FillColor,Colors.White),value=>CrosshairLook.FillColor=CrosshairColors.Format(ToDrawing(value)),()=>CrosshairChanged(true),fillEditorSync));
            crosshairSync.AddRange(fillEditorSync);
            var outlineBody=new StackPanel {Margin=new Thickness(0,12,0,0)};
            var outlineEditor=BuildColorEditor(()=>ParseColor(CrosshairLook.OutlineColor,Colors.Black),value=>CrosshairLook.OutlineColor=CrosshairColors.Format(ToDrawing(value)),()=>CrosshairChanged(true),crosshairSync);
            var outlineToggle=Toggle("Show outline",CrosshairLook.Outline,value=>
            {
                CrosshairLook.Outline=value;
                outlineEditor.Visibility=value?Visibility.Visible:Visibility.Collapsed;
                CrosshairChanged(true);
            });
            crosshairSync.Add(()=>{outlineToggle.IsChecked=CrosshairLook.Outline;outlineEditor.Visibility=CrosshairLook.Outline?Visibility.Visible:Visibility.Collapsed;});
            outlineEditor.Visibility=CrosshairLook.Outline?Visibility.Visible:Visibility.Collapsed;
            outlineBody.Children.Add(outlineToggle);
            outlineBody.Children.Add(CrosshairSlider("Outline width",1,3,()=>CrosshairLook.OutlineThickness,v=>CrosshairLook.OutlineThickness=v,""));
            outlineBody.Children.Add(outlineEditor);
            card.Children.Add(new Expander {Header="Outline",Content=outlineBody,Margin=new Thickness(0,16,0,4),Foreground=Brushes.White,FontSize=16,Style=(Style)Resources["InlineExpander"]});
            return CrosshairPanel(card);
        }

        FrameworkElement BuildColorEditor(Func<Color> getColor,Action<Color> setColor,Action changed,List<Action> sync=null)
        {
            var host=new StackPanel();
            var layout=new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(255)});
            host.Children.Add(layout);
            var field=new CrosshairColorField {Margin=new Thickness(0,0,24,0)};
            layout.Children.Add(field);
            var inputs=new StackPanel();Grid.SetColumn(inputs,1);layout.Children.Add(inputs);
            var sample=new Border {Height=24,CornerRadius=new CornerRadius(6),Margin=new Thickness(0,0,0,8)};
            inputs.Children.Add(sample);
            var channels=new UniformGrid {Columns=3};inputs.Children.Add(channels);
            var boxes=new List<TextBox>();
            foreach(string channel in new[]{"R","G","B"})
            {
                var column=new StackPanel {Margin=new Thickness(0,0,6,0)};column.Children.Add(Text(channel,11));
                var box=new TextBox {MaxLength=3,Padding=new Thickness(8),FontSize=14};
                System.Windows.Automation.AutomationProperties.SetName(box,"Crosshair "+channel);
                column.Children.Add(box);channels.Children.Add(column);boxes.Add(box);
            }
            var hex=new TextBox {MaxLength=7,Margin=new Thickness(0,8,6,0),Padding=new Thickness(8),FontSize=14};
            System.Windows.Automation.AutomationProperties.SetName(hex,"Crosshair hex color");inputs.Children.Add(hex);
            bool syncing=false;
            Action<Color,bool> applyColor=(color,fromField)=>
            {
                syncing=true;
                bool modified=getColor()!=color;
                if(modified)setColor(color);
                boxes[0].Text=color.R.ToString();
                boxes[1].Text=color.G.ToString();
                boxes[2].Text=color.B.ToString();
                hex.Text="#"+color.R.ToString("X2")+color.G.ToString("X2")+color.B.ToString("X2");
                foreach(var box in boxes)box.BorderBrush=new SolidColorBrush(Color.FromRgb(68,68,68));
                hex.BorderBrush=new SolidColorBrush(Color.FromRgb(68,68,68));
                sample.Background=new SolidColorBrush(color);if(!fromField)field.SetColor(color);
                syncing=false;if(modified)changed();
            };
            field.Changed+=color=>applyColor(color,true);
            Action commitRgb=()=>
            {
                byte r,g,b;
                if(byte.TryParse(boxes[0].Text,out r)&&byte.TryParse(boxes[1].Text,out g)&&byte.TryParse(boxes[2].Text,out b))applyColor(Color.FromRgb(r,g,b),false);
                else applyColor(getColor(),false);
            };
            foreach(var box in boxes)
            {
                box.LostKeyboardFocus+=(sender,args)=>{if(!syncing)commitRgb();};
                box.KeyDown+=(sender,args)=>{if(args.Key==Key.Enter){commitRgb();args.Handled=true;}};
            }
            Action commitHex=()=>
            {
                string value=hex.Text.Trim().TrimStart('#');int rgb;
                if(value.Length==6&&int.TryParse(value,System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out rgb))
                    applyColor(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb),false);
                else applyColor(getColor(),false);
            };
            hex.LostKeyboardFocus+=(sender,args)=>{if(!syncing)commitHex();};
            hex.KeyDown+=(sender,args)=>{if(args.Key==Key.Enter){commitHex();args.Handled=true;}};
            var swatches=new WrapPanel {Margin=new Thickness(0,10,0,0)};host.Children.Add(swatches);
            foreach(var color in new[]{Colors.White,Colors.Black,Colors.Lime,Colors.Cyan,Colors.Yellow,Colors.Magenta,Colors.Red})
            {
                Color chosen=color;var swatch=Action("",()=>applyColor(chosen,false));
                swatch.Content=new Border {Width=22,Height=22,CornerRadius=new CornerRadius(11),Background=new SolidColorBrush(chosen)};
                swatch.Padding=new Thickness(7);swatch.ToolTip=chosen.ToString();
                System.Windows.Automation.AutomationProperties.SetName(swatch,"Crosshair color "+chosen.ToString());
                swatches.Children.Add(swatch);
            }
            if(sync!=null)sync.Add(()=>applyColor(getColor(),false));
            applyColor(getColor(),false);return host;
        }
        // The look drawn at its own size in its own bitmap, ready to enlarge without smoothing.
        static ImageSource RenderCrosshairPreview(CrosshairSettings spec,int side)
        {
            using(var bitmap=new System.Drawing.Bitmap(side,side))
            using(var graphics=System.Drawing.Graphics.FromImage(bitmap))
            using(var stream=new MemoryStream())
            {
                graphics.Clear(System.Drawing.Color.Transparent);
                var centered=spec.Copy();
                centered.OffsetX=centered.OffsetY=0;
                CrosshairRenderer.Draw(graphics,new System.Drawing.Rectangle(0,0,side,side),centered);
                bitmap.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
                stream.Position=0;
                var frame=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                frame.Freeze();
                return frame;
            }
        }
        static Color ParseColor(string value,Color fallback)
        {
            var parsed=CrosshairColors.Parse(value,System.Drawing.Color.FromArgb(fallback.R,fallback.G,fallback.B));
            return Color.FromRgb(parsed.R,parsed.G,parsed.B);
        }
        static System.Drawing.Color ToDrawing(Color color){return System.Drawing.Color.FromArgb(color.R,color.G,color.B);}
        void ConfigureCrosshair(){crosshair.Configure(CrosshairLook);}
        // With more than one display, a choice of which one the crosshair is drawn on.
        readonly List<Button> crosshairMonitorButtons=new List<Button>();
        FrameworkElement CrosshairMonitorChoices()
        {
            var box=new StackPanel {Margin=new Thickness(0,14,0,0)};
            crosshairMonitorButtons.Clear();
            var screens=System.Windows.Forms.Screen.AllScreens;
            if(screens.Length<2){box.Visibility=Visibility.Collapsed;return box;}
            box.Children.Add(Step("Show the crosshair on"));
            var row=new WrapPanel();
            for(int i=0;i<screens.Length;i++)
            {
                var screen=screens[i];string device=screen.DeviceName;
                // "Display 1", "Display 2", each with a small monitor icon.
                var icon=Design.Icon("Monitor",16);icon.Margin=new Thickness(0,0,9,0);icon.VerticalAlignment=VerticalAlignment.Center;
                var label=new TextBlock {Text="Display "+(i+1),FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
                var content=new StackPanel {Orientation=Orientation.Horizontal};content.Children.Add(icon);content.Children.Add(label);
                var chip=Action("",()=>ChooseCrosshairMonitor(device));
                chip.Content=content;chip.ToolTip=screen.Bounds.Width+" \u00D7 "+screen.Bounds.Height+(screen.Primary?" (main display)":"");
                chip.Tag=device;chip.Padding=new Thickness(14,8,18,8);chip.FontSize=13;chip.MinHeight=0;chip.Margin=new Thickness(0,0,6,6);
                System.Windows.Automation.AutomationProperties.SetName(chip,"Crosshair on display "+(i+1));
                crosshairMonitorButtons.Add(chip);row.Children.Add(chip);
            }
            box.Children.Add(row);
            ShowCrosshairMonitor();
            return box;
        }
        // The saved display, or the main one when none is saved or it is not connected.
        string ChosenCrosshairMonitor()
        {
            var screens=System.Windows.Forms.Screen.AllScreens;
            foreach(var screen in screens)if(string.Equals(screen.DeviceName,preferences.CrosshairMonitor,StringComparison.OrdinalIgnoreCase))return screen.DeviceName;
            foreach(var screen in screens)if(screen.Primary)return screen.DeviceName;
            return "";
        }
        void ShowCrosshairMonitor(){string chosen=ChosenCrosshairMonitor();foreach(var chip in crosshairMonitorButtons)chip.SetResourceReference(Control.BackgroundProperty,Equals(chip.Tag,chosen)?"AdaptiveSelectionBrush":"AdaptiveControlBrush");}
        internal void ChooseCrosshairMonitor(string device)
        {
            preferences.CrosshairMonitor=device;
            SaveSoon();
            if(crosshair!=null)crosshair.SetMonitor(device);
            ShowCrosshairMonitor();
            SetStatus("Crosshair moved to that display");
        }
        void ToggleCrosshair()
        {
            if(TestMode)return;
            if(crosshair==null){crosshair=new CrosshairOverlay();crosshair.SetMonitor(preferences.CrosshairMonitor);ConfigureCrosshair();crosshair.Show();Count(c=>c.CrosshairUses++);SetStatus("Crosshair on");}
            else{crosshair.Dispose();crosshair=null;SetStatus("Crosshair off");}
#if SNAPSHOT_EXE && !LUCENT_STABLE
            VisionTiming.Crosshair=crosshair!=null;
#endif
            if(crosshairSwitch!=null)crosshairSwitch.IsChecked=crosshair!=null;
            UpdateHome();
        }
    }
}
