using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

partial class Assistant {
    readonly Halo ring=new Halo(false), meter=new Halo(true);
    internal readonly Window mini;
    Signal signal;
    T Small<T>(string name) where T:class {return (T)mini.FindName(name);}

    void InitViews() {
        Ui<Grid>("Orbit").Children.Add(ring);
        Small<Grid>("Meter").Children.Add(meter);
        Btn("Minimize").Click+=delegate {window.WindowState=WindowState.Minimized;};
        Btn("ExitApp").Click+=delegate {window.Close();};
        Btn("Float").Click+=delegate { FloatWindow(); };
        Ui<Grid>("TitleBar").MouseLeftButtonDown+=(s,e)=>{
            if(e.ClickCount==2)
                window.WindowState=window.WindowState==WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
            else if(e.LeftButton==MouseButtonState.Pressed) window.DragMove();
        };
        window.StateChanged+=delegate {ring.Schedule();};
        window.Closed+=delegate {mini.Close();};
        Small<Border>("Grip").MouseLeftButtonDown+=(s,e)=>{
            if(e.ClickCount==2) Expand();
            else if(e.LeftButton==MouseButtonState.Pressed) mini.DragMove();
        };
        Small<Button>("Expand").Click+=delegate {Expand();};
        Small<Button>("MiniMic").Click+=delegate {if(Busy) Stop(); else ToggleMic();};
        Small<Button>("MiniWake").Click+=delegate {if(!Busy && chat) RunChat(true,null);};
        mini.PreviewKeyDown+=(s,e)=>{ if(e.Key==Key.Escape) { Stop();e.Handled=true; } };
        mini.Closing+=(s,e)=>{ if(mini.IsVisible && window.IsLoaded) {e.Cancel=true; Expand();} };
        mini.SizeChanged+=delegate {if(mini.IsVisible) FitMini();};
    }

    void FloatWindow() {
        if (!mini.IsLoaded) {
            var origin=window.PointToScreen(new Point(Math.Max(0,window.ActualWidth-mini.Width),12));
            var p=PresentationSource.FromVisual(window).CompositionTarget.TransformFromDevice.Transform(origin);
            mini.Left=p.X;
            mini.Top=p.Y;
        }
        mini.Show();
        FitMini();
        window.Hide();
    }
    void FitMini() {
        var source=PresentationSource.FromVisual(mini);
        if(source==null) return;
        var screen=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(mini).Handle).WorkingArea;
        var m=source.CompositionTarget.TransformFromDevice;
        var bounds=Rect.Transform(new Rect(screen.Left,screen.Top,screen.Width,screen.Height),m);
        mini.Left=Math.Max(bounds.Left,Math.Min(mini.Left,bounds.Right-mini.Width));
        mini.Top=Math.Max(bounds.Top,Math.Min(mini.Top,bounds.Bottom-mini.ActualHeight));
    }
    void Expand() {
        if(!window.IsVisible) window.Show();
        if(window.WindowState==WindowState.Minimized) window.WindowState=WindowState.Normal;
        mini.Hide();
        window.Activate();
    }
    void Subtitle(string text) {
        Small<TextBlock>("Subtitle").Text=text.Replace('\n',' ').Trim();
        Small<Border>("SubPanel").Visibility=String.IsNullOrWhiteSpace(text)?Visibility.Collapsed:Visibility.Visible;
    }
    void DrawWave(int amount) {
        ring.Pulse(amount/75.0);
        meter.Pulse(amount/75.0);
    }
    void DisplaySignal(Signal value) {
        signal=value;
        ring.Set(value);
        meter.Set(value);
        Brush accent=mint;
        string phase;
        switch(value) {
            case Signal.Standby: phase="STANDBY";break;
            case Signal.Listening: phase="LISTENING";break;
            case Signal.Processing: phase="THINKING";accent=peach;break;
            case Signal.Task: phase="CODEX";accent=ColorOf("#C2A7FF");break;
            case Signal.Speaking: phase="SPEAKING";accent=ColorOf("#65F6CD");break;
            case Signal.Error: phase="CHECK";accent=peach;break;
            default: phase=chat?"IDLE":"READY";break;
        }
        Label("Phase").Text=phase;
        UpdateLiveStatus();
        Label("Phase").Foreground=accent;
        Ui<Ellipse>("Light").Fill=value==Signal.Off ? muted : accent;
        Small<TextBlock>("MiniState").Text=Label("State").Text;
        Small<TextBlock>("MiniBrand").Text=live!=null?(ControlOn?"LIVE + 键鼠":"LIVE"):chat?"J A R V I S":agent?"C O D E X":"电脑口令";
        Small<TextBlock>("MiniBrand").Foreground=accent;
        var button=Small<Button>("MiniMic");
        button.Content=Busy ? (object)new Rectangle { Width=11,Height=11,RadiusX=2,RadiusY=2,Fill=peach } : "\uE720";
        button.ToolTip=Busy?"停止并关闭收音":"说一句话";
        button.Foreground=Busy?peach:mint;
        Btn("VoiceKey").Visibility=Busy ? Visibility.Hidden : Visibility.Visible;
        input.Margin=Label("Placeholder").Margin=new Thickness(Busy?0:36,0,0,0);
        Btn("VoiceKey").ToolTip=Btn("Mic").ToolTip=button.ToolTip;
        Btn("VoiceKey").Foreground=button.Foreground;
        Small<Button>("MiniWake").Visibility=chat && !Busy ? Visibility.Visible : Visibility.Collapsed;
        if (value==Signal.Standby || (!chat && value==Signal.Listening)) Subtitle("");
    }
}
