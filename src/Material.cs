using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace LidGlass
{
    internal sealed partial class Desktop
    {
        const string ThemePath=@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        static readonly string ThemeFile=Path.Combine(Preferences.Dir,"appearance.txt");
        bool dark;
        Brush Ink(string key) { return (Brush)win.Resources[key]; }
        void Paint(string name,string light,string night)
        {
            Brush b=ColorOf(dark?night:light);
            b.Freeze();
            win.Resources[name]=b;
            menu.Resources[name]=b;
        }
        static bool Personalization(string key)
        {
            using(RegistryKey p=Registry.CurrentUser.OpenSubKey(ThemePath))
                return p==null || Convert.ToInt32(p.GetValue(key,1))!=0;
        }
        void PrepareGlass()
        {
            dark=!Personalization("AppsUseLightTheme");
            try
            {
                string theme=File.ReadAllText(ThemeFile);
                if(theme=="Dark" || theme=="Light") dark=theme=="Dark";
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
            Palette();
            new Shadow(win,28);
            new Shadow(menu,23);
            win.ContentRendered+=delegate { Glass(win,28); };
            menu.ContentRendered+=delegate { Glass(menu,23); };
        }
        void ChangeTheme()
        {
            try
            {
                Directory.CreateDirectory(Preferences.Dir);
                File.WriteAllText(ThemeFile,dark?"Light":"Dark");
                dark=!dark;
                Palette();
                Glass(win,28);
                Refresh(false);
            }
            catch(Exception e) { Notify(e.Message,false); }
        }
        void Palette()
        {
            Paint("Primary","#19191D","#FAFAFC");
            Paint("Secondary","#52545E","#CDCFD6");
            Paint("Accent","#047BFF","#1988FF");
            Paint("Surface","#F6F6F9","#29292E");
            Paint("Edge","#C4FFFFFF","#55FFFFFF");
            Paint("Rim","#C9FFFFFF","#31FFFFFF");
            Paint("IconGlass","#B8FFFFFF","#38FFFFFF");
            Paint("TileFill","#73FFFFFF","#1FFFFFFF");
            Paint("Hover","#1C868691","#20FFFFFF");
            Paint("Slot","#15696A73","#31000000");
            Paint("Track","#51888892","#59D3D5DA");
            Paint("Pill","#FCFCFE","#72737A");
            Paint("Rule","#22616165","#27FFFFFF");
            Paint("Alert","#D0262B","#FF726A");
            Paint("Tool","#80FFFFFF","#26FFFFFF");
            Get<Button>("Appearance").ToolTip=dark?"切换到浅色":"切换到深色";
        }
        void Glass(Window w,int radius)
        {
            bool enabled=Personalization("EnableTransparency") && !SystemParameters.HighContrast;
            bool success=enabled && Acrylic.Apply(w,radius,dark?0x97222020u:0x65E5E3E2u);
            w.Resources["Surface"]=success?ColorOf(dark?"#4923272C":"#42F7F7F9"):ColorOf(dark?"#29292E":"#EBECF0");
        }
    }
}
