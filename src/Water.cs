using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Mist {
 partial class Companion {
    const double WaveSeconds=3.6;
    static readonly Color WeeklyLilac=Color.FromRgb(190,172,250);
    sealed class Wave {
        internal readonly Path Shape;
        readonly double length, amplitude;
        readonly TranslateTransform offset=new TranslateTransform();
        internal readonly DoubleAnimation motion;
        internal Wave(Path shape,double period,double height,bool reverse) {
            Shape=shape;
            length=period;
            amplitude=height;
            Shape.RenderTransform=offset;
            motion=new DoubleAnimation(reverse?-period:0,reverse?0:-period,
                TimeSpan.FromSeconds(WaveSeconds)) { RepeatBehavior=RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(motion,25);
            motion.Freeze();
        }
        internal void Level(Rect bounds,double line,double strength) {
            // Extend the path by a whole wavelength so it loops without a seam.
            double width=bounds.Right+length+3;
            double depth=bounds.Bottom-line+4;
            var surface=new StreamGeometry();
            using(var c=surface.Open()) {
                c.BeginFigure(new Point(-2,depth),true,true);
                for(int i=-2;i<=Math.Ceiling(width);i++)
                    c.LineTo(new Point(i,amplitude*strength*Math.Sin(2*Math.PI*i/length)),true,true);
                c.LineTo(new Point(width,depth),true,true);
            }
            surface.Freeze();
            Shape.Data=surface;
            offset.Y=line;
        }
        internal void Animate(bool run) {
            offset.BeginAnimation(TranslateTransform.XProperty,run?motion:null);
        }
    }
    sealed class Gauge {
        internal readonly Grid Layer;
        internal const double CenterScale=1.25;
        internal readonly Viewbox Amount;
        internal readonly TextBlock Value,Period,ResetLabel,ResetTime;
        internal readonly StackPanel Details;
        internal readonly Canvas Water;
        readonly bool shortPeriod;
        DateTime? resetUtc;
        internal bool HasCountdown { get { return resetUtc.HasValue; } }
        long? displayedMinutes;
        internal Gauge(Grid meters,DataTemplate template,bool fiveHour) {
            shortPeriod=fiveHour;
            Layer=(Grid)template.LoadContent();
            meters.Children.Add(Layer);
            Amount=(Viewbox)Layer.FindName("Amount");
            var pose=new TransformGroup();
            pose.Children.Add(new ScaleTransform(CenterScale,CenterScale));
            pose.Children.Add(new TranslateTransform());
            Amount.RenderTransform=pose;
            Value=(TextBlock)Layer.FindName("Value");
            Details=(StackPanel)Layer.FindName("Details");
            Period=(TextBlock)Layer.FindName("Period");
            ResetTime=(TextBlock)Layer.FindName("ResetTime");
            ResetLabel=(TextBlock)Layer.FindName("ResetLabel");
            Period.Text=fiveHour?"5hours":"weekly";
            ResetLabel.Foreground=Period.Foreground=ResetTime.Foreground=Ink(fiveHour?"#14513E":"#382559");
            Water=(Canvas)Layer.FindName("Water");
            NearWave=new Wave((Path)Layer.FindName("NearWave"),54,2.1,false);
            FarWave=new Wave((Path)Layer.FindName("FarWave"),76,1.6,true);
            // Both surfaces move against one constant fill. Only the silhouette changes.
            var fill=new SolidColorBrush(fiveHour?StarMint:WeeklyLilac);
            fill.Freeze();
            NearWave.Shape.Fill=FarWave.Shape.Fill=fill;
            Layer.IsVisibleChanged+=delegate { SyncWaves(); };
        }
        internal void Update(Meter meter,bool loading) {
            Value.Text=meter!=null?meter.Percent:loading?"···":"—";
            Value.Foreground=Ink(shortPeriod?"#14513E":meter!=null && meter.Remaining<=15?"#AA2D55":"#382559");
            Details.Visibility=meter!=null?Visibility.Visible:Visibility.Collapsed;
            resetUtc=meter==null || !meter.Reset.HasValue?(DateTime?)null:meter.Reset.Value.ToUniversalTime();
            if(resetUtc.HasValue) UpdateCountdown(DateTime.UtcNow);
            else {
                displayedMinutes=null;
                ResetTime.Text=meter==null?"":"—";
            }
            SetWater(meter);
        }
        internal void UpdateCountdown(DateTime utcNow) {
            if(!resetUtc.HasValue) return;
            // Use the deadline rather than counting ticks, including after sleep or a hidden window.
            var left=resetUtc.Value-utcNow;
            long minutes=left.Ticks<=0?-1:left.Ticks/TimeSpan.TicksPerMinute;
            if(minutes==displayedMinutes) return;
            displayedMinutes=minutes;
            if(minutes<0) ResetTime.Text="—";
            else if(minutes==0) ResetTime.Text="<1m";
            else ResetTime.Text=left.Days>0?
                string.Format(CultureInfo.InvariantCulture,"{0}d {1}h",left.Days,left.Hours):
                string.Format(CultureInfo.InvariantCulture,"{0}h {1}m",left.Hours,left.Minutes);
        }
        internal readonly Wave NearWave,FarWave;
        double waterPercent=-1;
        internal bool WavesRunning;
        void SyncWaves() {
            bool run=Layer.IsVisible && waterPercent>0 && waterPercent<100;
            if(run==WavesRunning) return;
            WavesRunning=run;
            NearWave.Animate(run);
            FarWave.Animate(run);
        }
        void SetWater(Meter meter) {
            double percent=meter==null?0:Math.Max(0,Math.Min(100,meter.Remaining));
            if(percent==waterPercent) return;
            waterPercent=percent;
            Water.Visibility=percent>0?Visibility.Visible:Visibility.Collapsed;
            if(percent>0) {
                Rect bounds=Water.Clip.Bounds;
                double line=bounds.Bottom-bounds.Height*percent/100;
                // Taper crests near the limits. At full capacity the surface sits above the clip.
                double strength=Math.Min(1,Math.Min(percent,100-percent)/7);
                if(percent==100) line=bounds.Top-2;
                NearWave.Level(bounds,line,strength);
                FarWave.Level(bounds,line-1.1*strength,strength);
            }
            SyncWaves();
        }
    }
 }
}
