// For a borderless WPF window, WindowStyle=None, ResizeMode=NoResize,
// AllowsTransparency=True, Background=Transparent. The visible Border must
// occupy the full window; an outer shadow margin is clipped by the region.
// Example: w.ContentRendered += delegate { Acrylic.Apply(w,24,0x56FFF8F5u); };
// For a resizable window, repeat on SizeChanged / DPI changes after layout.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace LidGlass
{
    internal static class Acrylic
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Policy { public int State,Flags; public uint Tint; public int Id; }
        [StructLayout(LayoutKind.Sequential)]
        struct Data { public int Attribute; public IntPtr Ptr; public int Size; }
        [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(IntPtr hwnd,ref Data d);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hwnd,IntPtr rgn,bool redraw);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x,int y,int w,int h,int rx,int ry);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);

        // AccentPolicy is not a public WPF contract. Keep an opaque/frosted fallback.
        // abgr stores alpha, blue, green, red. No screen capture is involved here.
        public static bool Apply(Window w,double radius,uint abgr)
        {
            IntPtr h=new WindowInteropHelper(w).Handle;
            if(h==IntPtr.Zero || SystemParameters.HighContrast || w.WindowState==WindowState.Minimized) return false;
            var source=HwndSource.FromHwnd(h);
            if(source==null || source.CompositionTarget==null) return false;
            var scale=source.CompositionTarget.TransformToDevice;
            int width=(int)Math.Round(w.ActualWidth*scale.M11),height=(int)Math.Round(w.ActualHeight*scale.M22);
            if(width<2 || height<2) return false;
            int dx=(int)Math.Round(radius*2*scale.M11),dy=(int)Math.Round(radius*2*scale.M22);
            IntPtr rgn=CreateRoundRectRgn(0,0,width+1,height+1,dx,dy);
            if(rgn==IntPtr.Zero) return false;
            if(SetWindowRgn(h,rgn,true)==0){DeleteObject(rgn);return false;}
            // On success Win32 owns the region. Do not release it here.
            Policy policy=new Policy{State=4,Flags=20,Tint=abgr};
            Data data=new Data{Attribute=19,Size=Marshal.SizeOf(typeof(Policy))};
            data.Ptr=Marshal.AllocHGlobal(data.Size);
            try {
                Marshal.StructureToPtr(policy,data.Ptr,false);
                return SetWindowCompositionAttribute(h,ref data);
            }
            catch(EntryPointNotFoundException) {return false;}
            finally {Marshal.FreeHGlobal(data.Ptr);}
        }
    }
}
