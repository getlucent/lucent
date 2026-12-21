using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using TextBlock=Lucent.SmoothText;
using System.Windows.Media;
using System.Windows.Threading;

namespace Lucent
{
    // Quick looks share the same color matrix as the display.
    internal sealed partial class Shell
    {
        sealed class ColorPreset
        {
            public string Name,Detail;
            public double Vibrance,Red,Dim;
        }
        static readonly ColorPreset[] ColorPresets=
        {
            new ColorPreset {Name="Neutral",Detail="No changes",Vibrance=100,Red=0,Dim=0},
            new ColorPreset {Name="Vivid",Detail="Richer colors",Vibrance=170,Red=0,Dim=0},
            new ColorPreset {Name="Warm evening",Detail="Softer, warmer light",Vibrance=105,Red=32,Dim=0},
            new ColorPreset {Name="Night",Detail="Dim and warm",Vibrance=100,Red=62,Dim=35},
            new ColorPreset {Name="Reading",Detail="Easy on the eyes",Vibrance=100,Red=45,Dim=12}
        };
        TextBlock colorLookName;
        readonly List<Button> colorButtons=new List<Button>();
        FrameworkElement PresetsCard()
        {
            var card=new StackPanel();
            var title=Text("Quick looks",19,true);
            title.Margin=new Thickness(0,0,0,10);
            card.Children.Add(title);
            var chips=new System.Windows.Controls.Primitives.UniformGrid {Rows=1};
            colorButtons.Clear();
            foreach(var preset in ColorPresets)
            {
                var chosen=preset;
                var chip=Action("",()=>ApplyColorPreset(chosen));
                chip.Tag=chosen.Name;chip.Padding=new Thickness(2,0,2,0);chip.Height=44;chip.Margin=new Thickness(4,0,4,0);
                chip.HorizontalAlignment=HorizontalAlignment.Stretch;chip.HorizontalContentAlignment=HorizontalAlignment.Center;
                System.Windows.Automation.AutomationProperties.SetName(chip,chosen.Name);
                System.Windows.Automation.AutomationProperties.SetHelpText(chip,chosen.Detail);
                chip.VerticalContentAlignment=VerticalAlignment.Center;
                var label=Text(chosen.Name,13,true);
                label.Margin=new Thickness(0);label.TextAlignment=TextAlignment.Center;
                chip.Content=label;
                colorButtons.Add(chip);chips.Children.Add(chip);
            }
            card.Children.Add(chips);
            RefreshColorPresets();
            var panel=SettingsSurface(card);panel.Margin=new Thickness(0,0,0,14);return panel;
        }
        void RefreshColorPresets()
        {
            string active="Custom";
            for(int i=0;i<colorButtons.Count;i++)
            {
                var preset=ColorPresets[i];var button=colorButtons[i];
                bool selected=Math.Abs(current.Saturation-preset.Vibrance)<.01&&Math.Abs(current.Red-preset.Red)<.01&&Math.Abs(current.Dim-preset.Dim)<.01;
                if(selected)active=preset.Name;
                button.Background=selected?Brushes.White:optionSurface;
                ((TextBlock)button.Content).Foreground=selected?Brushes.Black:Brushes.White;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button,selected?"Selected":"");
            }
            if(colorLookName!=null)colorLookName.Text=comparing?"Original":active;
        }
        // Moving the sliders is what applies a look, so a preset goes through them like the user would.
        void ApplyColorPreset(ColorPreset preset)
        {
            Slider slider;
            if(sliders.TryGetValue("Vibrance",out slider))slider.Value=preset.Vibrance;
            if(sliders.TryGetValue("Red Filter",out slider))slider.Value=preset.Red;
            if(sliders.TryGetValue("Screen Dim",out slider))slider.Value=preset.Dim;
            SetStatus(preset.Name+" look applied");
        }
    }

    // A soft two-note chime for reminders that should be noticed. It plays the app''s own sound, quietly, and never anything the PC is doing.
    internal static class NoticeChime
    {
        static readonly System.IO.MemoryStream stream=Create();
        static readonly System.Media.SoundPlayer player=new System.Media.SoundPlayer(stream);
        internal static void Play(){try{player.Play();}catch(Exception){}}
        static System.IO.MemoryStream Create()
        {
            const int rate=44100,count=rate*7/10;
            var data=new System.IO.MemoryStream();var w=new System.IO.BinaryWriter(data);
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));w.Write(36+count*2);w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));w.Write(count*2);
            for(int i=0;i<count;i++)
            {
                double t=i/(double)rate;
                double tone=Note(t,659.25,.5)+.9*Note(t-.16,987.77,.55)+.35*Note(t-.16,1975.5,.3);
                w.Write((short)(tone*3300));
            }
            data.Position=0;return data;
        }
        static double Note(double time,double frequency,double duration)
        {
            if(time<0||time>=duration)return 0;
            double envelope=Math.Min(1,time/.01)*Math.Pow(1-time/duration,2.2);
            return envelope*Math.Sin(2*Math.PI*frequency*time);
        }
    }}
