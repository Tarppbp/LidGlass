using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("合盖助手")]
[assembly: AssemblyProduct("合盖助手")]
[assembly: AssemblyDescription("控制合上笔记本盖子后的运行状态")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace LidGlass
{
    internal static class Files
    {
        static Stream Resource(string key)
        {
            Stream s=typeof(Files).Assembly.GetManifestResourceStream(key);
            if(s==null) throw new FileNotFoundException("缺少资源 "+key);
            return s;
        }
        public static Window Window(string key)
        {
            using(Stream s=Resource(key+".xaml")) return (Window)XamlReader.Load(s);
        }
        public static BitmapImage Image(string key)
        {
            using(Stream s=Resource(key+".png"))
            {
                BitmapImage b=new BitmapImage();
                b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=s;b.EndInit();
                b.Freeze();return b;
            }
        }
        public static System.Drawing.Icon Icon(string key)
        {
            using(Stream s=Resource(key+".ico"))
            using(var icon=new System.Drawing.Icon(s,32,32)) return (System.Drawing.Icon)icon.Clone();
        }
    }

    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string arg=args.Length>0?args[0]:"";
            try
            {
                if(arg=="--guard") return Recovery.Guard(args);
                using(Mutex gate=new Mutex(false,Preferences.Unique))
                using(EventWaitHandle show=new EventWaitHandle(false,EventResetMode.AutoReset,Preferences.Unique+".Show"))
                {
                    if(!Recovery.Lock(gate,200))
                    {
                        if(arg=="") show.Set();
                        return 0;
                    }
                    try { return Run(arg,show); }
                    finally { gate.ReleaseMutex(); }
                }
            }
            catch(Exception ex)
            {
                if(arg!="--guard") MessageBox.Show("无法启动合盖助手。\n"+ex.GetBaseException().Message,"合盖助手",MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }
        static int Run(string arg,EventWaitHandle show)
        {
            var session=new Session(new WindowsPower(),new Recovery());
            string notice=null;
            try
            {
                bool previous=File.Exists(Recovery.FileName);
                session.Stop();
                if(previous) notice="上次运行意外中断，已恢复原来的电源设置。";
            }
            catch(Exception e) { notice="恢复未完成。"+e.Message; }
            if(arg=="--recover" && !session.NeedsRepair) return 0;
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            using(Desktop ui=new Desktop(session))
            {
                RegisteredWaitHandle listener=ThreadPool.RegisterWaitForSingleObject(show,delegate
                {
                    app.Dispatcher.BeginInvoke((Action)delegate { ui.Show(); });
                },null,Timeout.Infinite,false);
                try
                {
                    app.SessionEnding+=delegate { ui.RestoreForShutdown(); };
                    app.DispatcherUnhandledException+=(o,e)=>
                    {
                        e.Handled=true;
                        ui.RestoreForShutdown();
                        ui.Notify("操作中断，已尝试恢复电源设置。"+e.Exception.Message,true);
                    };
                    if(arg!="--tray" || session.NeedsRepair) ui.Show();
                    if(notice!=null) ui.Notify(notice,session.NeedsRepair);
                    return app.Run();
                }
                finally
                {
                    listener.Unregister(null);
                    ui.RestoreForShutdown();
                }
            }
        }
    }
}
