using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ResolutionSwitcher;

namespace Lucent
{
    // A fixed, versioned list of portable values. Never deserialize paths, launch commands,
    // lists of apps to close, or settings outside the selected profile.
    internal static class ProfileCode
    {
        const string Prefix="LCP1-";
        static readonly Encoding Utf8=new UTF8Encoding(false,true);
        public static string Encode(GameProfile p)
        {
            var l=p.Look;
            using(var data=new MemoryStream())
            using(var w=new BinaryWriter(data,Utf8))
            {
                w.Write(p.Name??"Profile");
                foreach(double n in new[]{l.Saturation,l.Red,l.Dim,l.DarkStrength,l.BlackLevel,l.Zoom,l.ZoomSharpness,
                    0,l.RadarSensitivity,l.RadarOpacity,l.VisionStrength})w.Write((float)n);
                foreach(string s in new[]{l.Vision,l.DarkColor,"Off",l.RadarSize,l.RadarPlace,l.ZoomSharp})w.Write(s);
                w.Write(l.DarkEnabled);w.Write(l.RadarOn);
                w.Write(p.UseResolution);w.Write(p.ResolutionWidth);w.Write(p.ResolutionHeight);w.Write(p.RefreshHz);
                w.Write(p.UseStretch);w.Write(p.Stretch);
                w.Write(p.UseMusicVolume);w.Write(p.MusicVolume);w.Write(p.UseDiscordVolume);w.Write(p.DiscordVolume);
                w.Write(p.BoostMode);w.Write(p.FastPower);w.Write(p.FreeMemory);
                bool shape=p.UseCrosshair&&p.Crosshair!=null&&string.IsNullOrEmpty(p.Crosshair.Image);
                w.Write(shape?CrosshairCode.Encode(p.Crosshair):"");w.Write(shape&&p.CrosshairOn);
                if(p.InheritVibrance)w.Write(true);
                w.Flush();
                using(var hash=System.Security.Cryptography.SHA256.Create())w.Write(hash.ComputeHash(data.ToArray()),0,8);
                return Prefix+Convert.ToBase64String(data.ToArray());
            }
        }
        public static GameProfile Decode(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>4096)return null;
            text=text.Trim();
            if(!text.StartsWith(Prefix,StringComparison.Ordinal))return null;
            try
            {
                var bytes=Convert.FromBase64String(text.Substring(Prefix.Length));
                int end=bytes.Length-8;
                if(end<64)return null;
                using(var hash=System.Security.Cryptography.SHA256.Create())
                    if(!hash.ComputeHash(bytes,0,end).Take(8).SequenceEqual(bytes.Skip(end)))return null;
                using(var r=new BinaryReader(new MemoryStream(bytes,0,end),Utf8))
                {
                    var p=new GameProfile {Name=r.ReadString().Trim(),Executable="",Launch=""};
                    if(p.Name.Length==0||p.Name.Length>256)return null;
                    System.Xml.XmlConvert.VerifyXmlChars(p.Name);
                    var l=p.Look;
                    l.Saturation=r.ReadSingle();l.Red=r.ReadSingle();l.Dim=r.ReadSingle();l.DarkStrength=r.ReadSingle();
                    l.BlackLevel=r.ReadSingle();l.Zoom=r.ReadSingle();l.ZoomSharpness=r.ReadSingle();r.ReadSingle(); // Reserved legacy strength slot.
                    l.RadarSensitivity=r.ReadSingle();l.RadarOpacity=r.ReadSingle();l.VisionStrength=r.ReadSingle();
                    l.Vision=r.ReadString();l.DarkColor=r.ReadString();r.ReadString(); // Reserved legacy swatch slot.
                    l.RadarSize=r.ReadString();l.RadarPlace=r.ReadString();l.ZoomSharp=r.ReadString();
                    if(!new[]{"Green","Amber","Cyan","White"}.Contains(l.DarkColor))l.DarkColor="Green";
                    l.DarkEnabled=r.ReadBoolean();l.RadarOn=r.ReadBoolean();
                    p.UseResolution=r.ReadBoolean();p.ResolutionWidth=r.ReadInt32();p.ResolutionHeight=r.ReadInt32();p.RefreshHz=r.ReadInt32();
                    p.UseStretch=r.ReadBoolean();p.Stretch=r.ReadDouble();
                    p.UseMusicVolume=r.ReadBoolean();p.MusicVolume=r.ReadInt32();p.UseDiscordVolume=r.ReadBoolean();p.DiscordVolume=r.ReadInt32();
                    p.BoostMode=r.ReadString();p.FastPower=r.ReadBoolean();p.FreeMemory=r.ReadBoolean();
                    var code=r.ReadString();p.CrosshairOn=r.ReadBoolean();
                    if(code.Length!=0)
                    {
                        p.Crosshair=CrosshairCode.Decode(code);
                        if(p.Crosshair==null)return null;
                        System.Xml.XmlConvert.VerifyXmlChars(p.Crosshair.Name);
                        p.UseCrosshair=true;
                    }
                    if(r.BaseStream.Position+1==end)p.InheritVibrance=r.ReadBoolean();
                    if(r.BaseStream.Position!=end)return null;
                    var prefs=new Preferences();prefs.Profiles.Add(p);StateStore.Normalize(prefs);
                    return p;
                }
            }
            catch(Exception){return null;}
        }
    }

    internal sealed partial class Shell
    {
        ComboBox shareSource;
        GameProfile[] shareOptions;
        void RefreshShareOptions()
        {
            if(shareSource==null)return;
            var previous=shareSource.SelectedItem as string;
            shareOptions=preferences.Profiles.ToArray();
            shareSource.ItemsSource=new[]{"Desktop"}.Concat(shareOptions.Select(p=>p.Name)).ToArray();
            shareSource.SelectedItem=previous??activeProfile;
            if(shareSource.SelectedIndex<0)shareSource.SelectedIndex=0;
        }
        static ComboBox ProfilePicker(string title)
        {
            var box=new ComboBox {MinHeight=36,FontSize=13,FontWeight=FontWeights.SemiBold,
                ItemTemplate=Design.TextTemplate(null),Margin=new Thickness(0,4,8,6)};
            System.Windows.Automation.AutomationProperties.SetName(box,title);
            return box;
        }
        static string ProfileSummary(GameProfile p)
        {
            var parts=LookChanges(p.Look,!p.InheritVibrance);
            if(p.UseResolution)parts.Add(p.ResolutionWidth+" × "+p.ResolutionHeight);
            if(p.RefreshHz>0)parts.Add(p.RefreshHz+" Hz");
            if(p.UseStretch)parts.Add("Stretch "+p.Stretch.ToString("0.##")+"×");
            if(p.UseCrosshair)parts.Add(p.CrosshairOn?"Crosshair on":"Crosshair off");
            if(p.UseMusicVolume)parts.Add("Music "+p.MusicVolume+"%");
            if(p.UseDiscordVolume)parts.Add("Discord "+p.DiscordVolume+"%");
            if(p.BoostMode=="Off")parts.Add("Boost off");
            if(p.BoostMode=="Custom"){if(p.FastPower)parts.Add("Fast power plan");if(p.FreeMemory)parts.Add("Free memory");}
            return parts.Count==0?"Neutral colors":string.Join("  ·  ",parts.ToArray());
        }
        Action<bool> ShowTransfer;
        Action HideTransfer;
        FrameworkElement SharingCard()
        {
            var card=new StackPanel {Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,14)};
            var exportRow=new DockPanel();
            var importRow=new DockPanel();
            card.Children.Add(exportRow);card.Children.Add(importRow);
            shareSource=ProfilePicker("Profile to share");
            var code=new TextBox {MaxLength=4096,MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,4,8,6),ToolTip="Paste a Lucent profile code"};
            System.Windows.Automation.AutomationProperties.SetName(code,"Profile code");
            var input=new Grid();
            var hint=Text("Paste a profile code",13);
            hint.Foreground=Muted;hint.VerticalAlignment=VerticalAlignment.Center;hint.Margin=new Thickness(26,0,0,0);hint.IsHitTestVisible=false;
            input.Children.Add(code);input.Children.Add(hint);
            var preview=Explain("");
            preview.Visibility=Visibility.Collapsed;
            var target=ProfilePicker("Save imported profile to");
            var accept=Action("Save profile",()=>{});
            var confirm=new DockPanel {Visibility=Visibility.Collapsed};
            GameProfile[] games=null;
            GameProfile incoming=null;
            Func<GameProfile> selected=()=>{
                int index=shareSource.SelectedIndex;
                if(index<0||index>shareOptions.Length)return null;
                return index==0?new GameProfile{Name="Desktop",Look=preferences.Desktop}:shareOptions[index-1];
            };
            var saveFile=Action("Save file",()=>{
                var profile=selected();if(profile==null)return;
                var dialog=new Microsoft.Win32.SaveFileDialog {Filter="Lucent settings|*.lucent",DefaultExt=".lucent",FileName="Game settings"};
                if(dialog.ShowDialog(this)!=true)return;
                File.WriteAllText(dialog.FileName,ProfileCode.Encode(profile),Encoding.UTF8);
                SetStatus("Exported "+profile.Name);
            });
            var copy=Action("Copy code",()=>
            {
                var profile=selected();if(profile==null)return;
                var value=ProfileCode.Encode(profile);
                try{Clipboard.SetText(value);SetStatus("Copied the code for "+profile.Name);}
                catch(System.Runtime.InteropServices.ExternalException){importRow.Visibility=Visibility.Visible;code.Text=value;code.SelectAll();code.Focus();SetStatus("Press Ctrl+C to copy the selected code");}
            });
            code.TextChanged+=(s,e)=>{
                hint.Visibility=code.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                incoming=null;confirm.Visibility=preview.Visibility=Visibility.Collapsed;preview.Text="";
            };
            var review=Action("Preview",()=>
            {
                preview.Visibility=Visibility.Visible;incoming=ProfileCode.Decode(code.Text);
                if(incoming==null){preview.Text="Paste a complete LCP1- profile code.";return;}
                preview.Text=incoming.Name+"   ·   "+ProfileSummary(incoming);
                games=preferences.Profiles.Where(p=>!string.IsNullOrEmpty(p.Executable)).ToArray();
                target.ItemsSource=new[]{"New saved profile"}.Concat(games.Select(p=>"Replace settings for "+p.Name)).ToArray();
                target.SelectedIndex=editingGame==null?0:Array.IndexOf(games,editingGame)+1;confirm.Visibility=Visibility.Visible;
            });
            target.SelectionChanged+=(s,e)=>accept.Content=target.SelectedIndex>0?"Replace settings":"Save profile";
            accept.Click+=(s,e)=>
            {
                if(incoming==null||target.SelectedIndex<0)return;
                var p=incoming;
                if(target.SelectedIndex==0)
                {
                    int n=2;string name=p.Name;
                    while(p.Name=="Desktop"||preferences.Profiles.Any(x=>x.Name==p.Name))p.Name=name+" ("+(n++)+")";
                    preferences.Profiles.Add(p);
                }
                else
                {
                    var old=games[target.SelectedIndex-1];int i=preferences.Profiles.IndexOf(old);
                    if(i<0){preview.Text="The profile list changed. Preview the code again.";return;}
                    p.Name=old.Name;p.Executable=old.Executable;p.Launch=old.Launch;
                    p.RestoreDisplayOnAltTab=old.RestoreDisplayOnAltTab;
                    preferences.Profiles[i]=p;
                    if(editingGame==old)editingGame=p;
                }
                HideTransfer();SaveSoon();RefreshProfiles();shareSource.SelectedItem=p.Name;
                SetStatus("Saved "+p.Name+". Game settings apply on the next launch.");
            };
            var openFile=Action("Open file",()=>{
                var dialog=new Microsoft.Win32.OpenFileDialog {Filter="Lucent settings|*.lucent|Profile code|*.txt"};
                if(dialog.ShowDialog(this)!=true)return;
                code.Clear();
                if(new FileInfo(dialog.FileName).Length>8192){SetStatus("This file is too large for Lucent settings.");return;}
                code.Text=File.ReadAllText(dialog.FileName).Trim();
                review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            foreach(var button in new[]{copy,saveFile,review,openFile,accept})
            {
                button.Padding=new Thickness(12,6,12,6);button.MinHeight=36;
                DockPanel.SetDock(button,Dock.Right);
            }
            exportRow.Children.Add(saveFile);exportRow.Children.Add(copy);exportRow.Children.Add(shareSource);
            importRow.Children.Add(openFile);importRow.Children.Add(review);importRow.Children.Add(input);
            confirm.Children.Add(accept);confirm.Children.Add(target);
            card.Children.Add(preview);card.Children.Add(confirm);
            HideTransfer=()=>{
                code.Clear();incoming=null;
                card.Visibility=preview.Visibility=confirm.Visibility=Visibility.Collapsed;
            };
            ShowTransfer=importing=>{
                var row=importing?importRow:exportRow;
                bool hide=card.Visibility==Visibility.Visible&&row.Visibility==Visibility.Visible;
                HideTransfer();if(hide)return;
                if(editingGame!=null)shareSource.SelectedItem=editingGame.Name;
                exportRow.Visibility=importing?Visibility.Collapsed:Visibility.Visible;
                importRow.Visibility=importing?Visibility.Visible:Visibility.Collapsed;
                card.Visibility=Visibility.Visible;
                if(importing)code.Focus();
            };
            return card;
        }

        // Each section shares the same label column, control height and switch alignment.
        StackPanel ProfileGroup(Grid layout,int row,int column,string icon,string title)
        {
            var body=new StackPanel();
            var header=new StackPanel {Orientation=Orientation.Horizontal,Height=32,Margin=new Thickness(0,0,0,5)};
            var mark=Design.Icon(icon,17);mark.Margin=new Thickness(0,0,9,0);
            header.Children.Add(mark);
            header.Children.Add(new SmoothText {Text=title,FontSize=15,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
            body.Children.Add(header);
            var card=new Border {CornerRadius=new CornerRadius(12),Padding=new Thickness(16,10,16,10),
                Background=new SolidColorBrush(Color.FromArgb(46,0,0,0)),Child=body,
                Margin=new Thickness(column==0?0:5,row==0?0:10,column==0?5:0,0)};
            Grid.SetRow(card,row);Grid.SetColumn(card,column);layout.Children.Add(card);
            return body;
        }
        void ProfileField(Panel group,string title,FrameworkElement field)
        {
            var row=new DockPanel {Height=46};
            row.Children.Add(new SmoothText {Text=title,FontSize=13,FontWeight=FontWeights.Medium,
                Foreground=Muted,VerticalAlignment=VerticalAlignment.Center,Width=114});
            field.VerticalAlignment=VerticalAlignment.Center;field.HorizontalAlignment=HorizontalAlignment.Stretch;
            field.Margin=new Thickness(0);
            row.Children.Add(field);group.Children.Add(row);
        }
        CheckBox ProfileSwitch(Panel group,string title,bool enabled,Action<bool> changed)
        {
            var check=new CheckBox {Content=title,IsChecked=enabled,Height=46,Margin=new Thickness(0),
                Style=(Style)Resources["ToggleStyle"],FontSize=13};
            System.Windows.Automation.AutomationProperties.SetName(check,title);
            check.Click+=(s,e)=>{changed(check.IsChecked==true);SaveSoon();};
            group.Children.Add(check);
            return check;
        }
        void ProfileSlider(Panel panel,string title,bool enabled,double value,double low,double high,Action<bool> toggle,Action<double> change)
        {
            var row=new Grid {Height=46};
            var label=new SmoothText {FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(0,2,46,0),HorizontalAlignment=HorizontalAlignment.Right};
            var slider=new Slider {Minimum=low,Maximum=high,Value=value,Height=32,Margin=new Thickness(114,0,96,0),
                TickFrequency=1,
                IsSnapToTickEnabled=true,IsMoveToPointEnabled=true};
            System.Windows.Automation.AutomationProperties.SetName(slider,title);
            Action<bool> show=on=>{
                slider.IsEnabled=on;slider.Opacity=on?1:.25;
                label.Text=on?slider.Value+"%":"Off";label.Foreground=on?Brushes.White:Muted;
            };
            ProfileSwitch(row,title,enabled,on=>{toggle(on);show(on);});
            slider.ValueChanged+=(s,e)=>{change(slider.Value);show(true);SaveSoon();};
            row.Children.Add(slider);row.Children.Add(label);
            label.IsHitTestVisible=false;
            panel.Children.Add(row);show(enabled);

        }
        FrameworkElement GameSettingsPanel(GameProfile p)
        {
            var layout=new Grid {Margin=new Thickness(0,14,2,2)};
            for(int i=0;i<2;i++)
            {
                layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
                layout.ColumnDefinitions.Add(new ColumnDefinition());
            }
            var display=ProfileGroup(layout,0,0,"Monitor","Display");
            var session=ProfileGroup(layout,0,1,"Game Boost","Game session");
            var audio=ProfileGroup(layout,1,0,"Music","Audio");
            var crosshair=ProfileGroup(layout,1,1,"Crosshair","Crosshair");
            ProfileDisplay(display,p);
            var boost=ProfilePicker("Game session for "+p.Name);
            boost.ItemsSource=new[]{"Follow Boost settings","Off","On"};
            boost.SelectedIndex=p.BoostMode=="Off"?1:p.BoostMode=="Custom"?2:0;
            boost.ToolTip="On runs the options below and leaves your apps open.";
            ProfileField(session,"Boost",boost);
            var power=ProfileSwitch(session,"Fastest power plan",p.FastPower,v=>p.FastPower=v);
            var ram=ProfileSwitch(session,"Free memory at launch",p.FreeMemory,v=>p.FreeMemory=v);
            Action reflectBoost=()=>{
                bool custom=p.BoostMode=="Custom",inherit=p.BoostMode=="Default"&&preferences.SessionOn;
                power.Content=inherit&&preferences.SessionPlan!=Guid.Empty?"Use Boost power plan":"Fastest power plan";
                power.IsEnabled=ram.IsEnabled=custom;
                power.Opacity=ram.Opacity=custom?1:.45;
                power.IsChecked=custom?p.FastPower:inherit&&preferences.SessionPower;
                ram.IsChecked=custom?p.FreeMemory:inherit&&preferences.SessionCleanRam;
            };
            boost.SelectionChanged+=(s,e)=>{
                p.BoostMode=boost.SelectedIndex==1?"Off":boost.SelectedIndex==2?"Custom":"Default";
                reflectBoost();UpdateSessionWatch();SaveSoon();
            };
            reflectBoost();
            ProfileSlider(audio,"Music volume",p.UseMusicVolume,p.MusicVolume,0,100,v=>p.UseMusicVolume=v,n=>p.MusicVolume=(int)n);
            ProfileSlider(audio,"Discord volume",p.UseDiscordVolume,p.DiscordVolume,0,100,v=>p.UseDiscordVolume=v,n=>p.DiscordVolume=(int)n);
            var visibility=ProfilePicker("Crosshair for "+p.Name);
            visibility.ItemsSource=new[]{"Keep current","Show","Hide"};
            visibility.SelectedIndex=!p.UseCrosshair?0:p.CrosshairOn?1:2;
            ProfileField(crosshair,"Visibility",visibility);
            var picture=PixelPicture();
            var face=new Border {Width=36,Height=36,CornerRadius=new CornerRadius(9),Background=new SolidColorBrush(Color.FromArgb(70,0,0,0)),
                Child=picture,Margin=new Thickness(0,0,8,0)};
            Action preview=()=>{
                var spec=(p.Crosshair??CrosshairLook).Copy();spec.OffsetX=spec.OffsetY=0;
                ShowCrosshairPicture(picture,spec,30);
            };
            Action applyCrosshair=()=>{
                if(gameRestore==null||lastAutoProfile!=p.Executable)return;
                if(p.UseCrosshair&&p.Crosshair!=null)UseGameCrosshair(gameRestore,p);
                else if(gameRestore.Crosshair!=null)
                {
                    var before=gameRestore.Crosshair;gameRestore.Crosshair=null;
                    SetCrosshair(before,gameRestore.CrosshairWasOn);
                }
            };
            visibility.SelectionChanged+=(s,e)=>{
                p.UseCrosshair=visibility.SelectedIndex!=0;p.CrosshairOn=visibility.SelectedIndex==1;
                if(p.UseCrosshair&&p.Crosshair==null){p.Crosshair=CrosshairLook.Copy();preview();}
                applyCrosshair();
                SaveSoon();
            };
            var designs=ProfilePicker("Crosshair design for "+p.Name);
            designs.Margin=new Thickness(0);
            var choices=preferences.SavedCrosshairs.Concat(CrosshairGallery.Looks).ToList();
            var labels=new List<string>{"Use current"};
            labels.AddRange(choices.Select((x,i)=>(i<preferences.SavedCrosshairs.Count?"Saved · ":"")+x.Name));
            var original=p.Crosshair==null?null:p.Crosshair.Copy();
            if(original!=null)labels.Add("Game · "+original.Name);
            designs.ItemsSource=labels;
            designs.SelectedIndex=original==null?0:labels.Count-1;
            designs.SelectionChanged+=(s,e)=>{
                int index=designs.SelectedIndex;
                if(index<0)return;
                var selected=index==0?CrosshairLook:index<=choices.Count?choices[index-1]:original;
                p.Crosshair=selected.Copy();
                if(visibility.SelectedIndex==1)applyCrosshair();
                else visibility.SelectedIndex=1;
                preview();SaveSoon();
            };
            var tools=new DockPanel();tools.Children.Add(face);tools.Children.Add(designs);
            ProfileField(crosshair,"Design",tools);preview();
            return layout;
        }
        void ProfileDisplay(StackPanel display,GameProfile p)
        {
            var primary=TestMode?null:DisplayService.GetDisplays().FirstOrDefault(d=>d.IsPrimary);
            var now=primary==null?null:DisplayService.GetCurrentMode(primary.DeviceName);
            var modes=now==null?new List<DisplayMode>():DisplayService.GetModes(primary.DeviceName)
                .Where(m=>m.BitsPerPixel==now.BitsPerPixel).ToList();
            Func<int,int,string> format=(w,h)=>w+" × "+h;
            var sizes=modes.OrderByDescending(m=>m.Width*m.Height).Select(m=>format(m.Width,m.Height)).Distinct().ToList();
            var size=ProfilePicker("Resolution for "+p.Name);
            var rate=ProfilePicker("Refresh rate for "+p.Name);
            string chosen=p.ResolutionWidth>0?format(p.ResolutionWidth,p.ResolutionHeight):now==null?null:format(now.Width,now.Height);
            if(chosen!=null&&!sizes.Contains(chosen))sizes.Insert(0,chosen);
            sizes.Insert(0,now==null?"Keep current":"Keep current ("+format(now.Width,now.Height)+")");
            size.ItemsSource=sizes;size.SelectedIndex=p.UseResolution&&chosen!=null?sizes.IndexOf(chosen):0;
            bool filling=false;
            var rates=new List<int>();
            Action updateRates=()=>
            {
                filling=true;
                var dim=p.UseResolution?size.SelectedItem as string:now==null?null:format(now.Width,now.Height);
                rates=modes.Where(m=>format(m.Width,m.Height)==dim&&m.Frequency>1).Select(m=>m.Frequency).Distinct().OrderByDescending(n=>n).ToList();
                var labels=rates.Select(n=>n+" Hz").ToList();
                if(p.RefreshHz>0&&!rates.Contains(p.RefreshHz)){rates.Add(p.RefreshHz);labels.Add(p.RefreshHz+" Hz (unavailable)");}
                rates.Insert(0,0);
                labels.Insert(0,now==null||now.Frequency<=1?"Keep current Hz":"Keep current Hz ("+now.Frequency+" Hz)");
                rate.ItemsSource=labels;rate.SelectedIndex=rates.IndexOf(p.RefreshHz);filling=false;
            };
            Action keepSize=()=>
            {
                p.UseResolution=size.SelectedIndex>0;
                var m=modes.FirstOrDefault(x=>format(x.Width,x.Height)==size.SelectedItem as string);
                if(m!=null){p.ResolutionWidth=m.Width;p.ResolutionHeight=m.Height;}
                updateRates();SaveSoon();
            };
            size.SelectionChanged+=(s,e)=>keepSize();
            rate.SelectionChanged+=(s,e)=>{if(!filling&&rate.SelectedIndex>=0){p.RefreshHz=rates[rate.SelectedIndex];SaveSoon();}};
            updateRates();
            var resolutionOptions=new StackPanel();
            ProfileField(resolutionOptions,"Resolution",size);
            var restoreOnBlur=ProfileSwitch(resolutionOptions,"Restore display on Alt+Tab",p.RestoreDisplayOnAltTab,
                enabled=>p.RestoreDisplayOnAltTab=enabled);
            restoreOnBlur.ToolTip="Lucent restores your resolution and refresh rate when the game closes. Turn this on to also restore them while you’re switched away.";
            Action updateRestoreAvailability=()=>restoreOnBlur.IsEnabled=p.UseResolution||p.RefreshHz>0;
            size.SelectionChanged+=(s,e)=>updateRestoreAvailability();
            rate.SelectionChanged+=(s,e)=>{if(!filling)updateRestoreAvailability();};
            updateRestoreAvailability();
            display.Children.Add(resolutionOptions);
            ProfileField(display,"Refresh rate",rate);
            var vibranceValue=new SmoothText {VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Right,
                FontFamily=Design.Font,FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,
                MinWidth=44,Margin=new Thickness(10,0,0,0)};
            var vibrance=new Slider {Minimum=Look.MinimumVibrance,Maximum=Look.MaximumVibrance,
                Value=p.InheritVibrance?current.Saturation:p.Look.Saturation,TickFrequency=1,IsSnapToTickEnabled=true,Height=32};
            System.Windows.Automation.AutomationProperties.SetName(vibrance,"Vibrance for "+p.Name);
            bool syncing=false;
            Func<bool> running=()=>lastAutoProfile==p.Executable&&activeProfile==p.Name;
            var reset=Action("Reset",()=>{
                p.InheritVibrance=true;
                double inherited=running()&&lookBeforeGame!=null?lookBeforeGame.Saturation:current.Saturation;
                syncing=true;vibrance.Value=inherited;syncing=false;
                if(running())PanelSetVibrance(inherited);
                SaveSoon();
            });
            reset.Margin=new Thickness(8,0,0,0);reset.Padding=new Thickness(6,0,6,0);
            reset.MinHeight=0;reset.Height=28;reset.Width=56;reset.FontSize=12;
            reset.HorizontalContentAlignment=HorizontalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(reset,"Use current vibrance for "+p.Name);
            Action showVibrance=()=>{
                vibranceValue.Text=vibrance.Value.ToString("0")+"%";
                reset.Content=p.InheritVibrance?"Auto":"Reset";
                reset.IsEnabled=!p.InheritVibrance;
            };
            reset.Click+=(s,e)=>showVibrance();
            showVibrance();
            vibrance.ValueChanged+=(s,e)=>{
                if(syncing)return;
                p.InheritVibrance=false;
                p.Look.Saturation=vibrance.Value;
                showVibrance();
                if(running())PanelSetVibrance(vibrance.Value);
                SaveSoon();
            };
            var vibranceRow=new DockPanel();
            DockPanel.SetDock(reset,Dock.Right);vibranceRow.Children.Add(reset);
            DockPanel.SetDock(vibranceValue,Dock.Right);
            vibranceRow.Children.Add(vibranceValue);vibranceRow.Children.Add(vibrance);
            ProfileField(display,"Vibrance",vibranceRow);
            var stretchRow=new Grid {Height=46};
            var custom=new StretchDimensions("Stretch width in pixels") {Margin=new Thickness(114,0,48,0),VerticalAlignment=VerticalAlignment.Center};
            var widthBox=custom.WidthInput;
            Action<bool> enableStretch=on=>{custom.IsEnabled=on;custom.Opacity=on?1:.4;};
            var stretchSwitch=ProfileSwitch(stretchRow,"Window stretch",p.UseStretch,on=>{p.UseStretch=on;enableStretch(on);});
            stretchSwitch.Content=new SmoothText {Text="Window stretch",FontFamily=Design.Font,FontSize=13,
                FontWeight=FontWeights.Medium,VerticalAlignment=VerticalAlignment.Center};
            stretchRow.Children.Add(custom);display.Children.Add(stretchRow);
            enableStretch(p.UseStretch);
            int screenWidth=0;
            bool updatingWidth=false;
            Action refreshStretch=()=>{
                var bounds=System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                screenWidth=p.UseResolution?p.ResolutionWidth:now!=null?now.Width:bounds.Width;
                custom.HeightLabel.Text="× "+(p.UseResolution?p.ResolutionHeight:now!=null?now.Height:bounds.Height);
                updatingWidth=true;
                widthBox.Text=StretchShape.Width(screenWidth,p.Stretch).ToString();
                custom.WidthLabel.Foreground=Brushes.White;
                updatingWidth=false;
            };
            widthBox.TextChanged+=(s,e)=>{
                if(updatingWidth)return;
                int pixels;
                if(!int.TryParse(widthBox.Text,out pixels)||pixels<=0||pixels%2!=0||pixels>screenWidth||pixels<screenWidth/1.8)
                {custom.WidthLabel.Foreground=Muted;return;}
                custom.WidthLabel.Foreground=Brushes.White;
                p.Stretch=screenWidth/(double)pixels;
                SaveSoon();
            };
            widthBox.GotKeyboardFocus+=(s,e)=>widthBox.SelectAll();
            widthBox.PreviewMouseLeftButtonDown+=(s,e)=>{if(!widthBox.IsKeyboardFocusWithin){e.Handled=true;widthBox.Focus();}};
            widthBox.LostKeyboardFocus+=(s,e)=>refreshStretch();
            widthBox.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter){refreshStretch();widthBox.SelectAll();e.Handled=true;}};
            refreshStretch();
            size.SelectionChanged+=(s,e)=>refreshStretch();
        }

        readonly List<SavedVolume> gameVolumes=new List<SavedVolume>();
        void SetGameVolume(string source,int percent)
        {
            if(TestMode||string.IsNullOrEmpty(source))return;
            var saved=AppVolume.Remember(source,percent/100f);
            if(saved.Levels.Count==0)return;
            gameVolumes.Add(saved);
            SaveGameRecovery();
            AppVolume.ApplyTemporary(saved);
        }
        void RestoreVolumes()
        {
            foreach(var saved in gameVolumes)AppVolume.Restore(saved);
            gameVolumes.Clear();
        }
    }
}
