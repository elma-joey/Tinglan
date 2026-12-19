using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

enum Signal { Off, Standby, Listening, Processing, Speaking, Task, Error }

// A single visual per window. The detailed, stationary instrument is drawn once per palette.
sealed class Halo : FrameworkElement {
    const double Tau = 2*Math.PI;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
    readonly bool mini;
    Signal signal;
    double target, level, lastPulse;
    DrawingGroup dial, rotor;
    Color tint;
    Brush fog, bloom, flare;
    Pen[] filaments;
    Pen light, shadow;
    static readonly Color ice=Color.FromRgb(83,228,255);
    static readonly Color violet=Color.FromRgb(144,108,255);
    static readonly Color gold=Color.FromRgb(255,188,96);
    static readonly Color green=Color.FromRgb(69,255,199);

    public Halo(bool compact) {
        mini=compact;
        IsHitTestVisible=false;
        timer.Tick+=delegate { InvalidateVisual(); };
        IsVisibleChanged+=delegate { Schedule(); };
        Set(Signal.Off);
    }
    public void Set(Signal current) {
        if (dial!=null && signal==current) return;
        signal=current;
        target=level=0;
        tint=current==Signal.Processing ? gold : current==Signal.Task ? violet :
            current==Signal.Speaking ? green : current==Signal.Error ? Colors.Coral : ice;
        light=Stroke(tint,240,1.55);
        shadow=Stroke(tint,38,4.2);
        if (!mini) {
            fog=Glow(tint,49);
            bloom=Glow(tint,170);
            flare=Glow(Colors.White,255);
            dial=Instrument(false);
            rotor=Instrument(true);
            filaments=new Pen[42];
            for(int i=0;i<filaments.Length;i++) {
                double t=i/41.0;
                var ribbon=new LinearGradientBrush();
                ribbon.StartPoint=new Point(.06,.24);
                ribbon.EndPoint=new Point(.94,.72);
                ribbon.GradientStops.Add(new GradientStop(tint,0));
                ribbon.GradientStops.Add(new GradientStop(Color.FromRgb(187,252,255),.28));
                ribbon.GradientStops.Add(new GradientStop(signal==Signal.Processing ? Colors.Orange : Color.FromRgb(108,96,255),.64));
                ribbon.GradientStops.Add(new GradientStop(signal==Signal.Processing ? Colors.Gold : Color.FromRgb(209,150,255),.83));
                ribbon.GradientStops.Add(new GradientStop(tint,1));
                ribbon.Opacity=.39+.53*Math.Pow(Math.Abs(2*t-1),7);
                filaments[i]=new Pen(ribbon,.8);
                filaments[i].Freeze();
            }
        }
        Schedule();
        InvalidateVisual();
    }
    public void Pulse(double amount) {
        target=Math.Max(0,Math.Min(amount,1));
        lastPulse=clock.Elapsed.TotalSeconds;
    }
    public void Schedule() {
        timer.Stop();
        if(!IsVisible || !SystemParameters.ClientAreaAnimation || signal==Signal.Error) return;
        var host=Window.GetWindow(this);
        if(host!=null && host.WindowState==WindowState.Minimized) return;
        if(signal==Signal.Off && mini) return;
        timer.Interval=TimeSpan.FromMilliseconds(signal==Signal.Off ? 110 : signal==Signal.Standby ? 72 : 40);
        timer.Start();
    }
    static Color Mix(Color color,byte alpha) {
        color.A=alpha;
        return color;
    }
    static Pen Stroke(Color color,byte alpha,double width) {
        var pen=new Pen(new SolidColorBrush(Mix(color,alpha)),width);
        pen.Freeze();
        return pen;
    }
    static Brush Glow(Color color,byte alpha) {
        var b=new RadialGradientBrush();
        b.GradientStops.Add(new GradientStop(Mix(color,alpha),0));
        b.GradientStops.Add(new GradientStop(Mix(color,(byte)(alpha*.40)),.42));
        b.GradientStops.Add(new GradientStop(Mix(color,0),1));
        b.Freeze();
        return b;
    }
    static Point Polar(double angle,double r) {return new Point(r*Math.Cos(angle),r*Math.Sin(angle));}
    static void Arc(DrawingContext dc,Pen pen,double r,double start,double length) {
        var path=new StreamGeometry();
        using(var g=path.Open()) {
            g.BeginFigure(Polar(start,r),false,false);
            g.ArcTo(Polar(start+length,r),new Size(r,r),0,length>Math.PI,SweepDirection.Clockwise,true,false);
        }
        path.Freeze();
        dc.DrawGeometry(null,pen,path);
    }
    DrawingGroup Instrument(bool moving) {
        var group=new DrawingGroup();
        using(var dc=group.Open()) {
            Pen faint=Stroke(tint,54,.65), dim=Stroke(tint,129,.8), edge=Stroke(tint,212,1.15);
            Pen warm=Stroke(gold,235,1.8);
            if(!moving) {
                var grid=Stroke(ice,12,.55);
                for(int i=-8;i<=8;i++) {
                    double extent=Math.Sqrt(164*164-i*i*400);
                    dc.DrawLine(grid,new Point(i*20,-extent),new Point(i*20,extent));
                    dc.DrawLine(grid,new Point(-extent,i*20),new Point(extent,i*20));
                }
                var rand=new Random(137);
                for(int i=0;i<420;i++) {
                    Point p=Polar(rand.NextDouble()*Tau,65+110*rand.NextDouble());
                    dc.DrawEllipse(i%11==0?edge.Brush:dim.Brush,null,p,.48,.48);
                }
                dc.DrawEllipse(Glow(tint,50),null,new Point(),170,170);
                foreach(double r in new double[]{65,70,83,86,94,102,127,135,141,147})
                    dc.DrawEllipse(null,r==135?dim:faint,new Point(),r,r);
                for(int i=0;i<180;i++) {
                    double t=i*Tau/180;
                    dc.DrawLine(i%15==0?edge:i%5==0?dim:faint,Polar(t,138),Polar(t,i%15==0?149:i%5==0?144:141));
                }
                for(int i=0;i<96;i++) {
                    double t=i*Tau/96;
                    dc.DrawLine(i%4==0 ? dim:faint,Polar(t,74),Polar(t,77));
                }
                for(int j=0;j<4;j++) {
                    double t=j*Tau/4;
                    Arc(dc,dim,129,t+.04,.92);
                    Arc(dc,Stroke(tint,112,3.1),130,t+.99,.48);
                    Arc(dc,edge,82,t+.04,.5);
                    Arc(dc,faint,80,t+.65,.82);
                    dc.DrawLine(warm,Polar(t,132),Polar(t,140));
                }
                foreach(int s in new int[]{-1,1}) {
                    dc.DrawLine(dim,new Point(144*s,0),new Point(199*s,0));
                    dc.DrawLine(edge,new Point(145*s,0),new Point(162*s,0));
                    for(int k=-3;k<=3;k++)
                        dc.DrawLine(k==0?edge:dim,new Point(170*s,k*4),new Point((178-Math.Abs(k))*s,k*4));
                    dc.DrawEllipse(warm.Brush,null,new Point(193*s,0),1.4,1.4);
                }
                var glass=new RadialGradientBrush(Color.FromRgb(10,27,49),Color.FromRgb(3,13,33));
                glass.GradientOrigin=new Point(.28,.22);
                dc.DrawEllipse(glass,dim,new Point(),64,64);
                dc.DrawEllipse(Glow(violet,125),null,new Point(26,13),38,44);
                dc.DrawEllipse(Glow(tint,110),null,new Point(-24,-14),40,49);
                dc.DrawEllipse(Glow(tint,100),null,new Point(0,0),64,64);
                Arc(dc,Stroke(Colors.Azure,110,.95),63,3.7,1.42);
                Arc(dc,Stroke(violet,145,1.3),63,.12,1.18);
            } else {
                for(int j=0;j<3;j++) {
                    double t=j*Tau/3;
                    Arc(dc,Stroke(tint,66,4.4),120,t,.85);
                    Arc(dc,edge,121,t,.85);
                    Arc(dc,warm,120,t+.87,.059);
                    Arc(dc,dim,123,t+1.12,.73);
                    Arc(dc,Stroke(tint,85,2.1),90,t+.16,1.36);
                    Arc(dc,edge,91,t+.22,.64);
                    Point eye=Polar(t,121);
                    dc.DrawEllipse(bloom,null,eye,10,10);
                    dc.DrawEllipse(Brushes.White,null,eye,1.65,1.65);
                }
            }
        }
        group.Freeze();
        return group;
    }

    // Project rotating, rippled meridians with a perspective divide; fold brightens at the rim.
    void Core(DrawingContext dc,double time) {
        double twist=time*.42;
        double size=1+.022*Math.Sin(time*1.9)+level*.09;
        dc.PushTransform(new ScaleTransform(size,size));
        dc.DrawEllipse(fog,null,new Point(),81,81);
        for(int i=0;i<filaments.Length;i++) {
            double u=(double)i/(filaments.Length-1), k=u*Tau;
            var line=new StreamGeometry();
            using(var g=line.Open()) {
                for(int n=0;n<=96;n++) {
                    double a=Tau*n/96, r=48+6*Math.Sin(3*a+k+twist)+3*Math.Cos(5*a-2*k-twist);
                    double x=r*Math.Cos(a), y=r*Math.Sin(a), tilt=1.08*Math.Sin(k*.5+twist*.45);
                    double z=y*Math.Sin(tilt)+5*Math.Sin(a*2+k+time*.7);
                    double depth=204/(230-z);
                    double b=.64*Math.Sin(twist+.8)+.72*u-.72;
                    double v=y*Math.Cos(tilt)+13*Math.Sin(a*2+k+twist);
                    var p=new Point((x*Math.Cos(b)-v*Math.Sin(b))*depth,(v*Math.Cos(b)+x*Math.Sin(b))*depth);
                    if(n==0) g.BeginFigure(p,false,false); else g.LineTo(p,true,false);
                }
            }
            line.Freeze();
            dc.DrawGeometry(null,filaments[i],line);
        }
        dc.DrawEllipse(bloom,null,new Point(),27,27);
        dc.DrawEllipse(bloom,null,new Point(),15,15);
        dc.DrawEllipse(flare,null,new Point(),8,8);
        dc.DrawEllipse(bloom,null,new Point(),92,1.65);
        dc.DrawEllipse(flare,null,new Point(),29,.85);
        dc.Pop();
    }

    protected override void OnRender(DrawingContext dc) {
        double w=ActualWidth,h=ActualHeight;
        if(w<2 || h<2) return;
        double now=clock.Elapsed.TotalSeconds;
        if(now-lastPulse>.19) target=0;
        level+=(target-level)*(target>level?.72:.28);
        double t=SystemParameters.ClientAreaAnimation ? now : 0;
        bool sound=signal==Signal.Listening || signal==Signal.Speaking;
        bool work=signal==Signal.Processing || signal==Signal.Task;
        if(mini) {
            int count=19;
            for(int i=0;i<count;i++) {
                double x=(i+.5)*w/count, f=Math.Sin(i*Math.PI/(count-1));
                double a=sound ? .12+level : work ? .65 : signal==Signal.Standby ? .32 : .22;
                double d=1.4+f*a*h*.42*(.28+.72*Math.Abs(Math.Cos(1.94*i-(signal==Signal.Off?0:5*t))));
                dc.DrawLine(light,new Point(x,h*.5-d),new Point(x,h*.5+d));
            }
            return;
        }
        var scale=Math.Min(h/322.0,w/415.0);
        dc.PushTransform(new TranslateTransform(w/2,h/2));
        dc.PushTransform(new ScaleTransform(scale,scale));
        dc.DrawDrawing(dial);
        dc.PushTransform(new RotateTransform(t*(work?52:signal==Signal.Off?2.2:9)));
        dc.DrawDrawing(rotor);
        dc.Pop();
        for(int i=0;i<192;i++) {
            double a=Tau*i/192, f=Math.Abs(Math.Cos(a));
            double envelope=work ? Math.Pow(Math.Abs(Math.Sin(a-t*1.4)),6) :
                .18+.82*Math.Pow(f,3);
            double amp=sound ? 3+level*20 : work ? 17 : signal==Signal.Standby ? 10 : 7;
            double r=99+envelope*amp*(.26+.74*Math.Abs(Math.Sin(a*19+t*2)*Math.Cos(a*31-t)));
            dc.DrawLine(shadow,Polar(a,97),Polar(a,r+2));
            dc.DrawLine(light,Polar(a,97),Polar(a,r));
        }
        Core(dc,t*(signal==Signal.Off?.42:work?1.9:1));
        dc.Pop();
        dc.Pop();
    }
}
