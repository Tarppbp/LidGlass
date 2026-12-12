using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace LidGlass
{
    internal sealed partial class Desktop : IDisposable
    {
        readonly Window win=Files.Window("Home"), menu=Files.Window("Menu");
        readonly Session run;
        readonly DispatcherTimer poll=new DispatcherTimer(), clock=new DispatcherTimer(), timeout=new DispatcherTimer();
        readonly CheckBox master;
        readonly Grid overlay;
        readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();
        readonly System.Drawing.Icon gray=Files.Icon("gray"),green=Files.Icon("green");
        bool editing,busy,leaving,dragging,wasOn,repair;
        int limit=Preferences.Threshold, lastLimit=15;
        double dragStart,startAt,dragDistance;
        readonly bool animate=SystemParameters.ClientAreaAnimation;
        T Get<T>(string name) where T:class { return (T)win.FindName(name); }
        T Pop<T>(string name) where T:class { return (T)menu.FindName(name); }
        void ButtonClick(string name,Action action) { Get<Button>(name).Click+=delegate { action(); }; }
        static Brush ColorOf(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }
        public Desktop(Session session)
        {
            run=session;
            master=Get<CheckBox>("Master"); overlay=Get<Grid>("Overlay");
            win.Icon=Files.Image("app");
            Application.Current.MainWindow=win;
            PrepareGlass();
            if(limit>0) lastLimit=limit;
            SetupWindow();
            SetupMaster();
            SetupPrefs();
            SetupTray();
            timeout.Interval=TimeSpan.FromSeconds(7);
            timeout.Tick+=delegate { Dismiss(); };
            clock.Interval=TimeSpan.FromSeconds(1);
            clock.Tick+=delegate { if(win.IsVisible && run.Enabled) ShowElapsed(); };
            poll.Interval=TimeSpan.FromSeconds(5);
            poll.Tick+=delegate { CheckPower(); };
            poll.Start();
            Refresh(false);
        }
        void SetupWindow()
        {
            win.Closing+=(sender,e)=>{ if(!leaving && !Application.Current.Dispatcher.HasShutdownStarted) { e.Cancel=true; Hide(); } };
            win.Activated+=delegate { if(!busy) CheckPower(); };
            win.PreviewKeyDown+=(sender,e)=>
            {
                if(e.Key==Key.Escape)
                {
                    e.Handled=true;
                    if(Get<Border>("Message").IsVisible) Dismiss();
                    else if(overlay.IsVisible) OpenSheet(false);
                    else Hide();
                }
                if(e.Key==Key.OemComma && Keyboard.Modifiers==ModifierKeys.Control) { e.Handled=true;OpenSheet(!overlay.IsVisible); }
                if(!overlay.IsVisible && e.Key==Key.Space && !(Keyboard.FocusedElement is Button) && !(Keyboard.FocusedElement is CheckBox))
                {
                    e.Handled=true; if(!e.IsRepeat) Toggle();
                }
            };
            Get<Grid>("Scene").MouseLeftButtonDown+=(sender,e)=>
            {
                if(e.Handled || e.ButtonState!=MouseButtonState.Pressed || master.IsMouseOver) return;
                try { win.DragMove(); } catch(InvalidOperationException) { }
            };
            ButtonClick("ToTray",Hide);
            ButtonClick("Pin",delegate
            {
                win.Topmost=!win.Topmost;
                Get<Button>("Pin").Content=win.Topmost?"取消置顶":"窗口置顶";
            });
            ButtonClick("Dismiss",Dismiss);
            ButtonClick("Repair",Toggle);
        }
        public void Show()
        {
            if(leaving) return;
            if(menu.IsVisible) menu.Hide();
            if(!win.IsVisible) win.Show();
            win.WindowState=WindowState.Normal;
            win.Activate();
            Keyboard.ClearFocus();
            if(!busy) CheckPower();
        }
        void Hide()
        {
            if(overlay.IsVisible) OpenSheet(false);
            Dismiss();
            Keyboard.ClearFocus();
            win.Hide();
            clock.Stop();
        }
        public void Notify(string text,bool attention)
        {
            if(!win.IsVisible && !attention)
            {
                tray.ShowBalloonTip(4500,"合盖助手",text,Forms.ToolTipIcon.Info);
                return;
            }
            if(attention && (!win.IsVisible || win.WindowState==WindowState.Minimized)) Show();
            Get<TextBlock>("MessageText").Text=text;
            var note=Get<Border>("Message");
            note.Visibility=Visibility.Visible;
            Ease(note,UIElement.OpacityProperty,1,160,0);
            timeout.Stop();
            if(!run.NeedsRepair) timeout.Start();
        }
        void Dismiss() { timeout.Stop();Get<Border>("Message").Visibility=Visibility.Collapsed; }
        void Quit()
        {
            if(busy) return;
            try { if(run.Enabled || run.NeedsRepair) run.Stop(); }
            catch(Exception ex)
            {
                OpenSheet(false);Refresh(true);Notify("尚未恢复电源设置。"+ex.Message,true);return;
            }
            leaving=true;tray.Visible=false;
            Application.Current.Shutdown();
        }
        public void RestoreForShutdown()
        {
            try { if(run.Enabled || run.NeedsRepair) run.Stop(); } catch { /* watchdog and logon recovery */ }
        }
        public void Dispose()
        {
            leaving=true;poll.Stop();timeout.Stop();clock.Stop();
            tray.Visible=false;tray.Dispose();gray.Dispose();green.Dispose();
        }
        void CheckPower()
        {
            if(busy || leaving || (!run.Enabled && !win.IsVisible)) return;
            busy=true;
            try
            {
                if(run.Enabled && !run.Unchanged())
                {
                    run.Stop();
                    Refresh(true);Notify("检测到电源设置有变，已关闭助手并保留新设置。",false);return;
                }
                if(run.Enabled && run.Protect(limit))
                {
                    Refresh(true);Notify("已触发低电量保护，合盖助手已关闭。",false);return;
                }
                if(win.IsVisible) UpdateRows();
                if(run.Enabled && win.IsVisible) { ShowElapsed();clock.Start(); }
            }
            catch(Exception ex)
            {
                try { if(run.Enabled) run.Stop(); } catch { }
                Refresh(true);Notify(ex.Message,true);
            }
            finally { busy=false; }
        }
        static string Lid(uint code)
        {
            return code==0?"继续运行":code==1?"进入睡眠":code==2?"进入休眠":code==3?"关机":"未知";
        }
        void UpdateRows()
        {
            Charge b=run.Power.Status();
            Get<TextBlock>("AcLabel").Text="接通电源";
            Get<TextBlock>("DcLabel").Text="使用电池";
            Get<UIElement>("AcDot").Visibility=b.Source==1?Visibility.Visible:Visibility.Collapsed;
            Get<UIElement>("DcDot").Visibility=b.Source==0?Visibility.Visible:Visibility.Collapsed;
            Get<TextBlock>("Level").Text=b.Level<0?"":b.Level+"%";
            Get<FrameworkElement>("Cell").Width=b.Level<0?0:13.0*b.Level/100.0;
            try
            {
                Guid plan=run.Power.Active();
                Get<TextBlock>("AcState").Text=Lid(run.Power.Read(plan,0));
                Get<TextBlock>("DcState").Text=Lid(run.Power.Read(plan,1));
            }
            catch
            {
                Get<TextBlock>("AcState").Text=Get<TextBlock>("DcState").Text="无法读取";
            }
            Get<TextBlock>("BatteryHint").Text=limit>0?"低电量保护  "+limit+"%":"系统电量保护";
        }
        void ShowElapsed()
        {
            TimeSpan d=DateTime.UtcNow-run.Since;
            if(d.TotalSeconds<0) d=TimeSpan.Zero;
            Get<TextBlock>("Status").Text=String.Format("已开启  ·  {0:00}:{1:00}:{2:00}",(int)d.TotalHours,d.Minutes,d.Seconds);
        }
        void Toggle()
        {
            if(busy || leaving) return;
            busy=true;
            string error=null;
            try
            {
                Dismiss();
                if(run.Enabled || run.NeedsRepair) run.Stop();
                else run.Start(limit);
            }
            catch(Exception e) { error=e.Message; }
            finally
            {
                busy=false;Refresh(true);
                if(error!=null) Notify(error,true);
            }
        }
        void Refresh(bool motion)
        {
            if(dragging) { dragging=false;master.ReleaseMouseCapture();Press(false); }
            bool on=run.Enabled;
            bool changed=on!=wasOn || repair!=run.NeedsRepair;
            wasOn=on;repair=run.NeedsRepair;
            editing=true;
            try { master.IsChecked=on; }
            finally { editing=false; }
            master.Visibility=repair?Visibility.Collapsed:Visibility.Visible;
            Get<UIElement>("Repair").Visibility=repair?Visibility.Visible:Visibility.Collapsed;
            Get<TextBlock>("Headline").Text=repair?"需要恢复设置":"合盖继续运行";
            var line=Get<TextBlock>("Status");
            if(on)
            {
                line.Foreground=Ink("Secondary"); ShowElapsed(); if(win.IsVisible) clock.Start();
            }
            else
            {
                clock.Stop();
                line.Foreground=Ink(repair?"Alert":"Secondary");
                line.Text=repair?"电源设置恢复未完成":"已关闭  ·  跟随系统";
            }
            UpdateRows();
            tray.Icon=on?green:gray;
            tray.Text=repair?"合盖助手 · 恢复未完成":(on?"合盖助手 · 已开启":"合盖助手 · 已关闭")+"\n左键显示窗口，右键快捷操作";
            AutomationProperties.SetHelpText(master,on?"已开启，插电和使用电池时均可合盖运行。":"已关闭，跟随 Windows 电源设置。");
            MoveThumb(on?1:0,motion);
            if(changed || !motion)
            {
                int ms=motion?240:0;
                Ease(Get<UIElement>("ActiveDisc"),UIElement.OpacityProperty,on?1:0,ms);
                Ease(Get<UIElement>("Moon"),UIElement.OpacityProperty,on?0:1,ms);
                Ease(Get<UIElement>("Wave"),UIElement.OpacityProperty,on?1:0,ms);
                Get<System.Windows.Shapes.Path>("Case").Stroke=on?Brushes.White:Ink("Primary");
                if(motion)
                {
                    var scale=(ScaleTransform)Get<Grid>("Mark").RenderTransform;
                    Scale(scale,1,1,290,.89,.89);
                }
            }
        }
    }
}
