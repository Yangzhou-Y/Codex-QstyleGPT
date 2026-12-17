using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Mist {
 partial class Companion {
    const long LookIntervalMs=10*60*1000;
    const int ChangeMs=1740;
    const int TripleClickMs=800;
    readonly Random lookRandom=new Random();
    long previousClick=-1,lastClick=-1;
    readonly Stopwatch lookClock=new Stopwatch(),changeClock=new Stopwatch();
    bool firstIsStar=true,starred;
    Grid classic,stardust;
    Viewbox effects;
    StarSweep sweep;
    RadialGradientBrush reveal,retire;

    void PrepareLooks() {
        classic=Find<Grid>("Classic");
        stardust=Find<Grid>("Stardust");
        effects=Find<Viewbox>("ChangeEffects");
        effects.Child=sweep=new StarSweep();
        reveal=StarSweep.Mask(true);
        retire=StarSweep.Mask(false);
    }
    // Elapsed time avoids clock changes and skips missed transitions when hidden.
    void UpdateLook(long ms) {
        bool target=(ms/LookIntervalMs%2==0)==firstIsStar;
        if(starred!=target) ChangeLook(target,visualRoot.IsVisible);
    }
    void ResetClicks() {
        previousClick=lastClick=-1;
    }
    void PortraitClick(long ms,int roll) {
        if(!changeClock.IsRunning) {
            // Keep a rolling window of three releases.
            bool triple=previousClick>=0 && ms-previousClick<=TripleClickMs;
            previousClick=lastClick;
            lastClick=ms;
            if(triple || roll<2) SwitchLook();
            if(triple) return;
        }
        PetClick();
    }
    void SwitchLook() {
        if(changeClock.IsRunning) return;
        firstIsStar=!starred;
        lookClock.Restart();
        UpdateLook(0);
    }
    void ChangeLook(bool target,bool animate) {
        ResetClicks();
        if(changeClock.IsRunning) FinishChange();
        starred=target;
        if(!animate) { FinishChange();return; }
        var next=starred?stardust:classic;
        var old=starred?classic:stardust;
        next.OpacityMask=reveal;
        old.OpacityMask=retire;
        next.Visibility=effects.Visibility=Visibility.Visible;
        changeClock.Restart();
        DrawChange(0);
        CompositionTarget.Rendering+=ChangeFrame;
    }
    void ChangeFrame(object sender,EventArgs args) { DrawChange(changeClock.ElapsedMilliseconds); }
    void DrawChange(long ms) {
        if(ms>=ChangeMs) { FinishChange();return; }
        double t=ms/(double)ChangeMs;
        double radius=StarSweep.Radius(t);
        // A small overlap keeps opaque areas solid through the feathered edge.
        reveal.GradientStops[0].Offset=(radius-3)/150;
        reveal.GradientStops[1].Offset=(radius+8)/150;
        retire.GradientStops[0].Offset=(radius-8)/150;
        retire.GradientStops[1].Offset=(radius+3)/150;
        sweep.Frame(t,starred,radius);
    }
    void FinishChange() {
        CompositionTarget.Rendering-=ChangeFrame;
        changeClock.Reset();
        effects.Visibility=Visibility.Collapsed;
        classic.Visibility=starred?Visibility.Collapsed:Visibility.Visible;
        stardust.Visibility=starred?Visibility.Visible:Visibility.Collapsed;
        classic.OpacityMask=stardust.OpacityMask=null;
    }

    // The brooch is the origin for both the mask and the moving crest of light.
    // Every coordinate uses the same 150-unit square as the articulated wings.
    static readonly Color StarMint=Color.FromRgb(134,255,205);
    sealed class StarSweep : FrameworkElement {
        const double X=75.3,Y=96;
        static readonly Point center=new Point(X,Y);
        static readonly Point unit=new Point(X/150,Y/150);
        static readonly Geometry star=Geometry.Parse(
            "M0,-1 C.11,-.22 .19,-.13 .83,0 C.19,.13 .11,.22 0,1 C-.11,.22 -.19,.13 -.83,0 C-.19,-.13 -.11,-.22 0,-1Z");
        static readonly Color mint=StarMint, lilac=Color.FromRgb(203,167,255);
        readonly RadialGradientBrush crest=new RadialGradientBrush();
        readonly RadialGradientBrush glow=new RadialGradientBrush(Colors.White,Colors.Transparent);
        double time,radius;
        bool toStars;
        public StarSweep() {
            Width=Height=150;
            var edge=new RadialGradientBrush {
                MappingMode=BrushMappingMode.Absolute,Center=new Point(75,75),
                GradientOrigin=new Point(75,75),RadiusX=82,RadiusY=82
            };
            edge.GradientStops.Add(new GradientStop(Colors.Black,.76));
            edge.GradientStops.Add(new GradientStop(Colors.Transparent,1));
            OpacityMask=edge;
            foreach(var c in new[]{Colors.Transparent,mint,Colors.White,mint,Colors.Transparent})
                crest.GradientStops.Add(new GradientStop(c,0));
            glow.GradientStops.Add(new GradientStop(mint,.28));
        }
        internal static RadialGradientBrush Mask(bool inside) {
            return new RadialGradientBrush(inside?Colors.Black:Colors.Transparent,
                inside?Colors.Transparent:Colors.Black){Center=unit,GradientOrigin=unit,RadiusX=1,RadiusY=1};
        }
        static double Clamp(double v) {return Math.Max(0,Math.Min(1,v));}
        static double Ease(double v) {v=Clamp(v);return v*v*(3-2*v);}
        public static double Radius(double t) {return -9+140*Ease((t-.11)/.74);}
        public void Frame(double t,bool stars,double r) {
            time=t;toStars=stars;radius=r;
            InvalidateVisual();
        }
        void Glint(DrawingContext dc,double x,double y,double size,double alpha,double angle) {
            if(size<=0 || alpha<=0) return;
            dc.PushOpacity(Clamp(alpha));
            dc.DrawEllipse(glow,null,new Point(x,y),size*1.6,size*1.6);
            var m=Matrix.Identity;
            m.Scale(size,size);m.Rotate(angle);m.Translate(x,y);
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawGeometry(Brushes.White,null,star);
            dc.Pop();dc.Pop();
        }
        protected override void OnRender(DrawingContext dc) {
            double t=time;
            Color color=toStars?mint:lilac;
            glow.GradientStops[2].Color=color;
            // A small orbit tightens around the star before the wave travels out.
            double charge=Math.Sin(Math.PI*Clamp(t/.46));
            if(charge>0) {
                double a=(1-Ease(t/.35))*21+6,phase=t*17;
                dc.PushTransform(new RotateTransform(-24,X,Y));
                dc.PushOpacity(charge*.86);
                dc.DrawEllipse(null,new Pen(Brushes.White,1),center,a,a*.36);
                Glint(dc,X+Math.Cos(phase)*a,Y+Math.Sin(phase)*a*.36,3.8,1,0);
                dc.Pop();dc.Pop();
                Glint(dc,X,Y,charge*14,charge*1.2,32*(1-charge));
            }
            if(radius>0 && radius<113) {
                double outer=radius+11;
                var stops=crest.GradientStops;
                stops[1].Color=stops[3].Color=color;
                stops[0].Offset=(radius-13)/outer;
                stops[1].Offset=(radius-3)/outer;
                stops[2].Offset=radius/outer;
                stops[3].Offset=(radius+2)/outer;
                stops[4].Offset=1;
                dc.PushOpacity(.7*Ease(radius/18)*(1-Ease((radius-82)/31)));
                dc.DrawEllipse(crest,null,center,outer,outer);
                dc.Pop();
            }
            // Stagger small trailing stars along the arc, leaving the eyes clear.
            for(int i=0;i<17;i++) {
                double angle=i*2.39996+.17;
                double d=31+(i*19%53);
                double birth=.25+d*.0034;
                double age=(t-birth)/(.26+.04*(i%3));
                if(age<=0 || age>=1) continue;
                double x=X+Math.Cos(angle)*(d+age*10);
                double y=Y+Math.Sin(angle)*(d+age*7)-age*13;
                double face=Math.Max(Math.Abs(y-63)/13,Math.Abs(x-74)/29);
                double pulse=Math.Sin(Math.PI*age)*Ease((face-.84)/.38);
                Glint(dc,x,y,pulse*(3+i%4),pulse,age*36-18);
            }
            // Leave a last light on the top of the curl.
            double tail=Math.Sin(Math.PI*Clamp((t-.68)/.32));
            Glint(dc,95+6*t,23-12*t,tail*6,tail,28*t);
        }
    }
 }
}
