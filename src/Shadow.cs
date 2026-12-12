using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace LidGlass
{
    // The native glass region clips all WPF effects at the outline. The non-activating
    // halo lives one position below it and contains no input surface or window content.
    internal sealed class Shadow
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr below,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Box rect);
        [StructLayout(LayoutKind.Sequential)]
        struct Box {public int L,T,R,B;}
        readonly Window panel;
        Window halo;
        const int Margin=30;
        public Shadow(Window target,double radius)
        {
            panel=target;
            var w=target.Width+2*Margin;var h=target.Height+2*Margin;
            var outer=new RectangleGeometry(new Rect(0,0,w,h));
            var inner=new RectangleGeometry(new Rect(Margin-.45,Margin-.45,target.Width+.9,target.Height+.9),radius,radius);
            var clip=new CombinedGeometry(GeometryCombineMode.Exclude,outer,inner);
            clip.Freeze();
            var canvas=new Grid {Width=w, Height=h, Clip=clip, IsHitTestVisible=false};
            foreach(var specification in new[] {new[]{30,6,24},new[]{5,1,13}})
            {
                var shade=new Border {Margin=new Thickness(Margin+.75),CornerRadius=new CornerRadius(radius-.75),
                    Background=Brushes.Black, Effect=new DropShadowEffect {BlurRadius=specification[0],
                    ShadowDepth=specification[1],Direction=270,Opacity=specification[2]/100.0,Color=Color.FromRgb(15,18,32)}};
                canvas.Children.Add(shade);
            }
            halo=new Window { AllowsTransparency=true, Background=Brushes.Transparent, Width=w, Height=h, ShowInTaskbar=false,
                ShowActivated=false, Focusable=false, IsHitTestVisible=false, WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
                Content=canvas, WindowStartupLocation=WindowStartupLocation.Manual, Title="" };
            halo.SourceInitialized+=delegate
            {
                var hwnd=new WindowInteropHelper(halo).Handle;
                SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x080000A0); // no activation, tool, transparent
            };
            target.ContentRendered+=delegate { Place(); };
            target.LocationChanged+=delegate { Place(); };
            target.StateChanged+=delegate { Place(); };
            target.Activated+=delegate { Place(); };
            target.IsVisibleChanged+=delegate { Place(); };
            target.Closed+=delegate { if(halo!=null) {halo.Close();halo=null;} };
        }
        void Place()
        {
            if(halo==null || Application.Current==null || Application.Current.Dispatcher.HasShutdownStarted) return;
            if(!panel.IsVisible || panel.WindowState==WindowState.Minimized)
            {
                if(halo.IsVisible) halo.Hide(); return;
            }
            var h=new WindowInteropHelper(panel).Handle;
            var source=HwndSource.FromHwnd(h);
            Box b;
            if(h==IntPtr.Zero || source==null || source.CompositionTarget==null || !GetWindowRect(h,out b)) return;
            var scale=source.CompositionTarget.TransformToDevice;
            int x=b.L-(int)(Margin*scale.M11),y=b.T-(int)(Margin*scale.M22);
            if(!halo.IsVisible)
            {
                halo.Left=x/scale.M11;halo.Top=y/scale.M22;
                halo.Show();
            }
            if(halo.Topmost!=panel.Topmost) halo.Topmost=panel.Topmost;
            SetWindowPos(new WindowInteropHelper(halo).Handle,h,x,y,0,0,0x211);
        }
    }
}
