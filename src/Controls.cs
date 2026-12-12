using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace LidGlass
{
    internal sealed partial class Desktop
    {
        // Store the final base value and release animation clocks on completion, even
        // if the user changes direction before the previous movement has finished.
        void Ease(DependencyObject obj,DependencyProperty dp,double to,int ms,double? from=null)
        {
            var target=(IAnimatable)obj;
            double start=from??(double)obj.GetValue(dp);
            target.BeginAnimation(dp,null);
            obj.SetValue(dp,to);
            if(!animate || ms==0 || Math.Abs(start-to)<.001) return;
            var a=new DoubleAnimation(start,to,TimeSpan.FromMilliseconds(ms));
            a.EasingFunction=new CubicEase {EasingMode=EasingMode.EaseOut};
            a.FillBehavior=FillBehavior.Stop;
            target.BeginAnimation(dp,a,HandoffBehavior.SnapshotAndReplace);
        }
        void Scale(ScaleTransform t,double x,double y,int duration,double? fromX=null,double? fromY=null)
        {
            Ease(t,ScaleTransform.ScaleXProperty,x,duration,fromX);
            Ease(t,ScaleTransform.ScaleYProperty,y,duration,fromY);
        }
        void MoveThumb(double progress,bool ease)
        {
            var transforms=(TransformGroup)Get<Border>("Thumb").RenderTransform;
            Ease(transforms.Children[1],TranslateTransform.XProperty,18*progress,ease?240:0);
            Ease(Get<Border>("TrackOn"),UIElement.OpacityProperty,progress,ease?195:0);

        }
        void Press(bool value)
        {
            var group=(TransformGroup)Get<Border>("Thumb").RenderTransform;
            Scale((ScaleTransform)group.Children[0],value?1.135:1,value?1.06:1,150);
        }
        void SetupMaster()
        {
            master.ToolTip="点击或左右拖动开关，也可按空格键";
            master.MouseEnter+=delegate { Scale((ScaleTransform)Get<Grid>("KnobGroup").RenderTransform,1.04,1.04,150); };
            master.MouseLeave+=delegate { Scale((ScaleTransform)Get<Grid>("KnobGroup").RenderTransform,1,1,160); };
            master.PreviewMouseLeftButtonDown+=(o,e)=>
            {
                if(busy || leaving) return;
                e.Handled=true; master.Focus();
                if(!master.CaptureMouse()) return;
                dragStart=e.GetPosition(master).X;
                startAt=run.Enabled?1:0;
                dragDistance=0;dragging=true;Press(true);
            };
            master.PreviewMouseMove+=(o,e)=>
            {
                if(!dragging) return;
                dragDistance=e.GetPosition(master).X-dragStart;
                if(Math.Abs(dragDistance)>2) MoveThumb(Math.Max(0,Math.Min(1,startAt+dragDistance/18)),false);
            };
            master.PreviewMouseLeftButtonUp+=(o,e)=>
            {
                if(!dragging) return;
                Point end=e.GetPosition(master);
                e.Handled=true;dragging=false;master.ReleaseMouseCapture();Press(false);
                if(end.Y < -26 || end.Y>72 || end.X < -75 || end.X>126)
                { MoveThumb(run.Enabled?1:0,true);return; }
                bool target=Math.Abs(dragDistance)<5?!run.Enabled:startAt+dragDistance/18>=.5;
                if(target!=run.Enabled) Toggle(); else MoveThumb(target?1:0,true);
            };
            master.LostMouseCapture+=delegate
            {
                if(!dragging) return;
                dragging=false;Press(false);MoveThumb(run.Enabled?1:0,true);
            };
            RoutedEventHandler changed=delegate
            {
                if(!editing && master.IsChecked!=run.Enabled && !busy) Toggle();
            };
            master.Checked+=changed;master.Unchecked+=changed;
        }
        bool loadingPrefs;
        void SetupPrefs()
        {
            ButtonClick("Appearance",ChangeTheme);
            ButtonClick("Settings",()=>OpenSheet(true));
            ButtonClick("BatteryLink",()=>OpenSheet(true));
            ButtonClick("Done",()=>OpenSheet(false));
            ButtonClick("Exit",Quit);

            CheckBox startup=Get<CheckBox>("Startup"), protect=Get<CheckBox>("Protect");
            RoutedEventHandler launchChanged=delegate
            {
                if(loadingPrefs) return;
                try { Preferences.Startup=startup.IsChecked==true; }
                catch(Exception ex) { Notify("启动选项未能保存。"+ex.Message,false); }
                SyncPrefs(false);
            };
            startup.Checked+=launchChanged; startup.Unchecked+=launchChanged;
            RoutedEventHandler powerChanged=delegate { if(!loadingPrefs) SetLimit(protect.IsChecked==true?lastLimit:0); };
            protect.Checked+=powerChanged; protect.Unchecked+=powerChanged;
            var panel=Get<StackPanel>("Segments");
            for(int i=0;i<panel.Children.Count;i++)
            {
                int percent=10+i*5;
                ((Button)panel.Children[i]).Click+=delegate { SetLimit(percent); };
            }
        }
        void SetLimit(int n)
        {
            try
            {
                if(run.Enabled && run.Power.Status().Below(n))
                    throw new InvalidOperationException("当前电量已达到这个保护值，请先接通电源或关闭合盖开关。");
                Preferences.Threshold=n;
                limit=n;if(n>0) lastLimit=n;
                UpdateRows();
            }
            catch(Exception ex) { Notify(ex.Message,false); }
            SyncPrefs(true);
        }
        void SyncPrefs(bool slide)
        {
            loadingPrefs=true;
            try
            {
                Get<CheckBox>("Startup").IsChecked=Preferences.Startup;
                Get<CheckBox>("Protect").IsChecked=limit>0;
            }
            finally { loadingPrefs=false; }
            Grid picker=Get<Grid>("LevelPicker");
            picker.IsEnabled=limit>0;
            picker.Opacity=limit>0?1:.4;
            Ease(Get<Border>("Selection").RenderTransform,TranslateTransform.XProperty,(lastLimit-10)*11.6,slide?220:0);
            Get<TextBlock>("Explain").Text=limit>0?
                "开启合盖运行后，电池降至 "+limit+"% 时自动休眠。":
                "电池电量不足时，沿用 Windows 的保护设置。";
            Get<Button>("Exit").Content=run.Enabled || run.NeedsRepair?"恢复并退出":"退出助手";
        }
        void OpenSheet(bool open)
        {
            Dismiss();
            Grid scene=Get<Grid>("Scene");
            if(open) SyncPrefs(false);
            overlay.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            scene.Visibility=open?Visibility.Collapsed:Visibility.Visible;
            Grid page=open?overlay:scene;
            Ease(page,UIElement.OpacityProperty,1,160,.15);
            Ease(page.RenderTransform,TranslateTransform.XProperty,0,245,open?20:-20);
            Keyboard.ClearFocus();
        }
        void SetupTray()
        {
            tray.Icon=gray;
            tray.Text="合盖助手";
            tray.MouseClick+=(o,e)=>
            {
                if(e.Button==Forms.MouseButtons.Left) Show();
                else if(e.Button==Forms.MouseButtons.Right) OpenMenu();
            };
            tray.BalloonTipClicked+=delegate { Show(); };
            tray.Visible=true;
            menu.Deactivated+=delegate { if(menu.IsVisible) menu.Hide(); };
            menu.PreviewKeyDown+=(o,e)=>{ if(e.Key==Key.Escape) menu.Hide(); };
            Pop<Button>("Quick").Click+=delegate { menu.Hide();Toggle(); };
            Pop<Button>("Prefs").Click+=delegate { Show();OpenSheet(true); };
            Pop<Button>("Open").Click+=delegate { Show(); };
            Pop<Button>("Quit").Click+=delegate { menu.Hide();Quit(); };
        }
        void OpenMenu()
        {
            if(busy || leaving) return;
            bool on=run.Enabled;
            Pop<TextBlock>("QuickStatus").Text=run.NeedsRepair?"点按重试恢复":on?"已开启":"已关闭";
            Pop<TextBlock>("QuitText").Text=on || run.NeedsRepair?"恢复设置并退出":"退出助手";
            Pop<Border>("QuickTrack").Background=Ink(on?"Accent":"Track");
            Pop<Border>("QuickDot").HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left;
            var pos=Forms.Cursor.Position;
            var area=Forms.Screen.FromPoint(pos).WorkingArea;
            var hwnd=new System.Windows.Interop.WindowInteropHelper(menu).EnsureHandle();
            var source=System.Windows.Interop.HwndSource.FromHwnd(hwnd);
            var m=source.CompositionTarget.TransformFromDevice;
            double w=menu.Width,h=menu.Height;
            menu.Left=Math.Min(area.Right*m.M11-w-6,Math.Max(area.Left*m.M11+6,pos.X*m.M11-w/2));
            menu.Top=Math.Min(area.Bottom*m.M22-h-6,Math.Max(area.Top*m.M22+6,pos.Y*m.M22-h-8));
            if(!menu.IsVisible) menu.Show();
            Glass(menu,23);menu.Activate();
        }
    }
}
