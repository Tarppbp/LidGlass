using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LidGlass
{
    // Render the production XAML and controls off-screen. A mock adapter supplies
    // the lid settings. There is no desktop capture or power policy write.
    internal sealed partial class Desktop
    {
        static int PreviewMain()
        {
            var application=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            var machine=new PowerTests.Machine();
            var state=new Session(machine,machine);
            using(var panel=new Desktop(state))
            {
                panel.tray.Visible=false;
                panel.poll.Stop();
                panel.limit=panel.lastLimit=15;
                var root=panel.Get<Grid>("Root");
                panel.win.Content=null;
                root.Resources=panel.win.Resources;
                panel.win.Resources=new ResourceDictionary();
                var scene=new Grid { Width=444,Height=328 };
                string water=@"<Grid xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" ClipToBounds=""True"">
    <Grid.Background><LinearGradientBrush StartPoint=""0,0"" EndPoint="".92,1""><GradientStop Color=""#CAE7F7""/><GradientStop Offset="".7"" Color=""#72A1DB""/><GradientStop Offset=""1"" Color=""#4587BF""/></LinearGradientBrush></Grid.Background>
    <Canvas>
      <Ellipse Canvas.Left=""-100"" Canvas.Top=""-120"" Width=""540"" Height=""470"">
        <Ellipse.Fill><RadialGradientBrush><GradientStop Color=""#D5E8FF""/><GradientStop Color=""#00CBCDFF"" Offset=""1""/></RadialGradientBrush></Ellipse.Fill>
      </Ellipse>
      <Path Data=""M -10 35 C 135 55 180 356 511 211 L 550 380 L -10 375 Z"" Stroke=""#AFFBFFFF"" StrokeThickness=""1.5"">
        <Path.Fill><LinearGradientBrush StartPoint="".4,0"" EndPoint="".1,.9""><GradientStop Color=""#9FD9E5""/><GradientStop Offset="".38"" Color=""#8CB0E9""/><GradientStop Offset=""1"" Color=""#C6DFFA""/></LinearGradientBrush></Path.Fill>
      </Path>
      <Path Data=""M -5 257 C 183 404 263 42 467 57 L 500 360 L -5 361 Z"" Stroke=""#A0FCFEFF"" StrokeThickness=""1.1"">
        <Path.Fill><LinearGradientBrush StartPoint="".3,.7"" EndPoint="".98,1""><GradientStop Color=""#A1BDD8FF""/><GradientStop Offset="".8"" Color=""#7EEAE9FF""/><GradientStop Offset=""1"" Color=""#7793C9DD""/></LinearGradientBrush></Path.Fill>
      </Path>
    </Canvas>
  </Grid>
";
                scene.Children.Add((Grid)XamlReader.Parse(water));
                var shadow=new Border { Width=352,Height=238,CornerRadius=new CornerRadius(28),Background=Brushes.Black,
                    Effect=new DropShadowEffect { BlurRadius=30,ShadowDepth=6,Direction=270,Color=Color.FromRgb(15,18,32),Opacity=.24 }};
                var crop=new Grid();
                crop.Clip=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(new Rect(0,0,444,328)),
                    new RectangleGeometry(new Rect(45.5,44.5,353,239),28,28));
                crop.Children.Add(shadow);scene.Children.Add(crop);
                var frost=new Grid { Width=352,Height=238,Clip=new RectangleGeometry(new Rect(0,0,352,238),28,28) };
                var background=(Grid)XamlReader.Parse(water);
                background.Margin=new Thickness(-46,-45,-46,-45);
                background.Effect=new BlurEffect { Radius=55 };
                frost.Children.Add(background);
                scene.Children.Add(frost);
                scene.Children.Add(root);
                panel.win.Resources=root.Resources;
                foreach(bool night in new[]{false,true})
                {
                    panel.dark=night;
                    panel.Palette();
                    root.SetValue(System.Windows.Documents.TextElement.ForegroundProperty,panel.Ink("Primary"));
                    root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,panel.win.FontFamily);
                    TextOptions.SetTextRenderingMode(root,TextRenderingMode.Grayscale);
                    root.Resources["Surface"]=ColorOf(night?"#B3202024":"#A3F4F4F6");
                    panel.Refresh(false);
                    SaveView(scene,night?"深色":"浅色");
                    state.Start(15);
                    panel.Refresh(false);
                    SaveView(scene,night?"深色开启":"浅色开启");
                    state.Stop();panel.Refresh(false);
                    if(!night)
                    {
                        panel.OpenSheet(true);SaveView(scene,"设置");panel.OpenSheet(false);
                    }
                }
            }
            return 0;
        }
        static void SaveView(Grid scene,string file)
        {
            scene.Measure(new Size(scene.Width,scene.Height));
            scene.Arrange(new Rect(0,0,scene.Width,scene.Height));
            scene.UpdateLayout();
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(400)};
            timer.Tick+=delegate { timer.Stop();frame.Continue=false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
            scene.UpdateLayout();
            var render=new RenderTargetBitmap((int)scene.Width*2,(int)scene.Height*2,192,192,PixelFormats.Pbgra32);
            render.Render(scene);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(render));
            Directory.CreateDirectory("预览");
            using(var f=File.Create(Path.Combine("预览",file+".png"))) encoder.Save(f);
        }
        [STAThread]
        public static int Main()
        {
            try { return PreviewMain(); }
            catch(Exception e) { Console.Error.WriteLine(e.ToString()); return 1; }
        }
    }
}
