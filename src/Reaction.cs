using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Diagnostics;

namespace Mist {
 partial class Companion {
    const int FlapMs=900;
    readonly Stopwatch reactionClock=new Stopwatch();
    Wing[] wings;

    void PrepareArt() {
        Find<Image>("Art").Source=LoadPortrait("body.png");
        Find<Image>("StarArt").Source=StarPortrait();
        var canvas=Find<Canvas>("WingCanvas");
        var stars=Find<Canvas>("StarWings");
        wings=new[]{new Wing(canvas,-1),new Wing(canvas,1),new Wing(stars,-1,true),new Wing(stars,1,true)};
        PrepareLooks();
        visualRoot.IsVisibleChanged+=delegate {
            if(!visualRoot.IsVisible) { ResetClicks();CancelReaction();FinishChange(); }
        };
    }
    // The two aligned ink layers bracket the classic outline (15 and 20 vs 17 px).
    // Composite once so the wing animation and shadow still use one frozen portrait.
    static BitmapSource StarPortrait() {
        var baseArt=LoadPortrait("stardust-match.png");
        var bounds=new Rect(0,0,baseArt.PixelWidth,baseArt.PixelHeight);
        var portrait=new DrawingVisual();
        using(var dc=portrait.RenderOpen()) {
            dc.DrawImage(baseArt,bounds);
            dc.PushOpacity(.5);
            dc.DrawImage(LoadPortrait("stardust-calibrated.png"),bounds);
            dc.Pop();
        }
        var image=new RenderTargetBitmap(baseArt.PixelWidth,baseArt.PixelHeight,96,96,PixelFormats.Pbgra32);
        image.Render(portrait);
        image.Freeze();
        return image;
    }
    static BitmapImage LoadPortrait(string name) {
        using(var png=Resource(name)) {
            var image=new BitmapImage();
            image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
            image.StreamSource=png;image.DecodePixelWidth=512;
            image.EndInit();image.Freeze();
            return image;
        }
    }
    void PetClick() {
        CancelReaction();
        reactionClock.Restart();
        CompositionTarget.Rendering+=OnFrame;
    }
    void OnFrame(object sender,EventArgs args) {
        Animate(reactionClock.ElapsedMilliseconds);
    }
    void CancelReaction() {
        if(!reactionClock.IsRunning) return;
        CompositionTarget.Rendering-=OnFrame;
        reactionClock.Reset();
        foreach(var wing in wings) { wing.Draw(0,0);wing.ClearLights(); }
    }
    void Animate(long ms) {
        if(!reactionClock.IsRunning) return;
        if(ms>=FlapMs) { CancelReaction();return; }
        // Three beats. The tips trail the shoulder, and the last stroke settles gently.
        double lift,bend;
        Stroke(ms,out lift,out bend);
        foreach(var wing in wings) {
            if(wing.Stars!=starred && !changeClock.IsRunning) continue;
            wing.Draw(lift,bend);wing.Twinkle(ms);
        }
    }
    static void Stroke(double ms,out double lift,out double bend) {
        double t=ms/FlapMs;
        double phase=t*6*Math.PI;
        double envelope=Math.Min(1,t*24)*Math.Min(1,(1-t)*7)*(1-.26*t);
        lift=envelope*(.43*(1-Math.Cos(phase))+.63*Math.Sin(phase));
        bend=envelope*Math.Cos(phase-.42);
    }

    sealed class Wing {
        readonly int side;
        public readonly bool Stars;
        readonly Path outline,ridge,ribs;
        readonly Path[] lights=new Path[2];
        public Wing(Canvas canvas,int direction,bool stars=false) {
            side=direction;
            Stars=stars;
            outline=Layer(canvas,"#503F4A",2.15);
            outline.Fill=stars?new LinearGradientBrush(Color.FromRgb(218,193,243),Color.FromRgb(246,235,255),85):
                new LinearGradientBrush(Color.FromRgb(253,250,255),Color.FromRgb(217,200,236),90);
            ridge=Layer(canvas,"#FFFCFF",stars?1.7:2.25);
            ribs=Layer(canvas,stars?"#B8A1CE":"#B9A6C9",1.4);
            for(int i=0;i<lights.Length;i++) {
                var light=Layer(canvas,i==0?"#9361CE":"#AF80D4",.7);
                light.Data=Geometry.Parse("M0 -6 Q.8 -.9 4.8 0 Q.8 .9 0 6 Q-.8 .9 -4.8 0 Q-.8 -.9 0 -6Z");
                light.Fill=Ink(i==0?(stars?"#ACFFCF":"#D6B8FF"):"#FFF1BD");
                light.Opacity=0;
                light.RenderTransform=new MatrixTransform();
                lights[i]=light;
            }
            Draw(0,0);
        }
        public void ClearLights() {
            foreach(var light in lights) light.Opacity=0;
        }
        // Sample the tip at emission, so each glint can float free of the downstroke.
        public void Twinkle(long ms) {
            int beat=(int)(ms/300);
            for(int i=0;i<lights.Length;i++) {
                var light=lights[i];
                double birth=beat*300+86+i*58+(side>0?13:0);
                double age=(ms-birth)/(i==0?196:132);
                if(age<=0 || age>=1) {light.Opacity=0;continue;}
                double lift,bend;
                Stroke(birth,out lift,out bend);
                Point tip=Project(lift,bend)(36,15);
                double glow=Math.Sin(Math.PI*age);
                double scale=(i==0?1:.55)*(.35+.65*glow)*(1-beat*.09);
                var transform=Matrix.Identity;
                transform.Scale(scale,scale);
                transform.Rotate(side*(age*35-12));
                transform.Translate(tip.X+side*(i==0?1+4*age:3+3*age),
                    tip.Y-(i==0?3:1)-12*age);
                ((MatrixTransform)light.RenderTransform).Matrix=transform;
                light.Opacity=glow*(i==0?.94:.84);
            }
        }
        static Path Layer(Canvas canvas,string color,double thickness) {
            var path=new Path {Stroke=Ink(color),StrokeThickness=thickness,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
            canvas.Children.Add(path);
            return path;
        }
        // Joint coordinates in a 150 x 150 portrait. Flexible spars share the membrane's edges.
        Func<double,double,Point> Project(double lift,double bend) {
            double baseX=side<0?38:112,baseY=side<0?104:107;
            // The second pair rests over the curls, in front of the tail.
            if(Stars) { baseX=side<0?44:103;baseY=side<0?100:98; }
            double angle=-lift*(Stars ? .78 : .91);
            double sin=Math.Sin(angle),cos=Math.Cos(angle);
            return (u,v)=>{
                double reach=Math.Max(0,u/36.0);
                double flex=reach*reach*bend*5.5;
                double span=u*(1+.09*lift);
                if(Stars) { span*=side<0?1.11:.86;v*=side<0?1.14:.92; }
                return new Point(baseX+side*(span*cos-(v+flex)*sin),baseY+span*sin+(v+flex)*cos);
            };
        }
        public void Draw(double lift,double bend) {
            var p=Project(lift,bend);
            var skin=new StreamGeometry();
            using(var g=skin.Open()) {
                g.BeginFigure(p(Stars?-2:-3,-1),true,!Stars);
                if(Stars) {
                    g.BezierTo(p(1,-.5),p(6,-6),p(2,-10),true,true);
                    g.QuadraticBezierTo(p(10,-10),p(15,-7),true,true);
                } else {
                    g.BezierTo(p(4,-2),p(12,-6),p(8,-12),true,true);
                    g.QuadraticBezierTo(p(9,-14),p(15,-10),true,true);
                }
                g.BezierTo(p(26,-5),p(36,6),p(36,15),true,true);
                g.BezierTo(p(30,8),p(22,5),p(17,13),true,true);
                g.QuadraticBezierTo(p(12,6),p(4,12),true,true);
                if(Stars) {
                    g.BezierTo(p(4,9),p(1,6),p(-2,4),true,true);
                    g.QuadraticBezierTo(p(-5,1.5),p(-2,-1),true,true);
                }
                else g.LineTo(p(-4,7),true,true);
            }
            skin.Freeze();outline.Data=skin;
            var edge=new StreamGeometry();
            using(var g=edge.Open()) {
                g.BeginFigure(p(11,Stars?-7.5:-9),false,false);
                g.QuadraticBezierTo(p(26,-3),p(33,9),true,true);
            }
            edge.Freeze();ridge.Data=edge;
            var bones=new StreamGeometry();
            using(var g=bones.Open()) {
                g.BeginFigure(p(14,-5),false,false);
                g.QuadraticBezierTo(p(17+bend,2),p(16.5,9),true,true);
                g.BeginFigure(p(16,-5.5),false,false);
                g.QuadraticBezierTo(p(22,-3+bend),p(28,5),true,true);
                if(!Stars) {
                    g.BeginFigure(p(12,-3),false,false);
                    g.QuadraticBezierTo(p(10,3),p(5,5),true,true);
                }
            }
            bones.Freeze();ribs.Data=bones;
        }
    }
 }
}
