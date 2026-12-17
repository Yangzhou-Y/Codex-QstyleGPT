using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Mist {
 partial class Companion {
    Grid badge,eyes;
    Gauge weekly,fiveHour;
    readonly TranslateTransform gaze=new TranslateTransform();
    readonly ScaleTransform lids=new ScaleTransform();
    Storyboard cloudLoop,cloudFade;
    bool cloudStarted,showWeek,showFive;
    const double HoldSeconds=1.6,RevealSeconds=3.2;
    const double LabelFadeStart=RevealSeconds+1.6,LabelSwap=LabelFadeStart+.4,LabelReady=LabelSwap+.4;
    // In the 60-unit cloud, center the visible glyphs of all three lines after the lift.
    const double AmountLift=9.25;
    Gauge FirstGauge { get { return !showWeek && showFive?fiveHour:weekly; } }
    double CloudCycle { get { return showWeek && showFive?30:20; } }

    void PrepareCloud() {
        badge=Find<Grid>("QuotaCloud");
        eyes=Find<Grid>("Eyes");
        var pose=new TransformGroup();
        pose.Children.Add(lids);
        pose.Children.Add(gaze);
        eyes.RenderTransform=pose;
        var meters=Find<Grid>("Meters");
        var template=(DataTemplate)window.FindResource("Gauge");
        weekly=new Gauge(meters,template,false);
        fiveHour=new Gauge(meters,template,true);
        badge.IsVisibleChanged+=delegate {
            if(badge.IsVisible) {
                if(cloudStarted) (cloudFade??cloudLoop).Resume(badge);
                else { cloudLoop.Begin(badge,true);cloudStarted=true; }
            } else if(cloudStarted) (cloudFade??cloudLoop).Pause(badge);
        };
    }
    void UpdateCloud(Meter week,Meter five) {
        bool weekTimed=weekly.HasCountdown,fiveTimed=fiveHour.HasCountdown;
        weekly.Update(week,busy);
        fiveHour.Update(five,false);
        // A new value or deadline does not change the tracks of an existing countdown.
        if(cloudLoop!=null && showWeek==(week!=null) && showFive==(five!=null) &&
            weekTimed==weekly.HasCountdown && fiveTimed==fiveHour.HasCountdown) return;
        if(cloudFade!=null) { cloudFade.Remove(badge);cloudFade=null; }
        if(cloudStarted) cloudLoop.Remove(badge);
        showWeek=week!=null;
        showFive=five!=null;
        // The weekly layer also carries the centered loading and unavailable marks.
        weekly.Layer.Visibility=FirstGauge==weekly?Visibility.Visible:Visibility.Collapsed;
        fiveHour.Layer.Visibility=showFive?Visibility.Visible:Visibility.Collapsed;
        weekly.Layer.Opacity=FirstGauge==weekly?1:0;
        fiveHour.Layer.Opacity=FirstGauge==fiveHour?1:0;
        BuildCloudLoop();
        cloudStarted=badge.IsVisible;
        if(cloudStarted) cloudLoop.Begin(badge,true);
    }
    // Both the eyes and the number scale around their center before translating.
    static PropertyPath Motion(int index,DependencyProperty property) {
        return new PropertyPath("(0).(1)["+index+"].(2)",UIElement.RenderTransformProperty,
            TransformGroup.ChildrenProperty,property);
    }
    DoubleAnimationUsingKeyFrames AddTrack(UIElement target,PropertyPath path,double shift,params double[] keys) {
        var track=new DoubleAnimationUsingKeyFrames {
            Duration=TimeSpan.FromSeconds(CloudCycle),RepeatBehavior=RepeatBehavior.Forever
        };
        for(int i=0;i<keys.Length;i+=2) {
            var time=KeyTime.FromTimeSpan(TimeSpan.FromSeconds(i==0?0:keys[i]+shift));
            track.KeyFrames.Add(new SplineDoubleKeyFrame(keys[i+1],time,new KeySpline(.35,0,.25,1)));
        }
        Storyboard.SetTarget(track,target);
        Storyboard.SetTargetProperty(track,path);
        cloudLoop.Children.Add(track);
        return track;
    }
    void AddReveal(Gauge gauge,double start,double hiddenAt) {
        // Reset the pose only once the whole layer is invisible, before the next fade-in.
        var reset=KeyTime.FromTimeSpan(TimeSpan.FromSeconds(hiddenAt));
        foreach(var property in new[]{ScaleTransform.ScaleXProperty,ScaleTransform.ScaleYProperty}) {
            AddTrack(gauge.Amount,Motion(0,property),start,
                0,Gauge.CenterScale, HoldSeconds,Gauge.CenterScale, RevealSeconds,1)
                .KeyFrames.Add(new DiscreteDoubleKeyFrame(Gauge.CenterScale,reset));
        }
        AddTrack(gauge.Amount,Motion(1,TranslateTransform.YProperty),start,
            0,0, HoldSeconds,0, RevealSeconds,-AmountLift)
            .KeyFrames.Add(new DiscreteDoubleKeyFrame(0,reset));
        AddTrack(gauge.Details,new PropertyPath(UIElement.OpacityProperty),start,
            0,0, 2.4,0, RevealSeconds,1)
            .KeyFrames.Add(new DiscreteDoubleKeyFrame(0,reset));
        if(!gauge.HasCountdown) return;
        // The two captions share one row. Replace them at zero opacity, leaving the clock still.
        AddTrack(gauge.Period,new PropertyPath(UIElement.OpacityProperty),start,
            0,1, LabelFadeStart,1, LabelSwap,0)
            .KeyFrames.Add(new DiscreteDoubleKeyFrame(1,reset));
        AddTrack(gauge.ResetLabel,new PropertyPath(UIElement.OpacityProperty),start,
            0,0, LabelSwap,0, LabelReady,1)
            .KeyFrames.Add(new DiscreteDoubleKeyFrame(0,reset));
    }
    void BuildCloudLoop() {
        cloudLoop=new Storyboard {RepeatBehavior=RepeatBehavior.Forever};
        double shift=CloudCycle-20;
        if(showWeek || showFive) AddReveal(FirstGauge,0,10);
        if(showWeek && showFive) AddReveal(fiveHour,10.4,20.16);
        // Fade the old digits all the way out before drawing the next percentage.
        AddTrack(FirstGauge.Layer,new PropertyPath(UIElement.OpacityProperty),0,
            0,1, 9.6,1, 10,0, CloudCycle-.56,0, CloudCycle,1);
        if(showWeek && showFive)
            AddTrack(fiveHour.Layer,new PropertyPath(UIElement.OpacityProperty),0,
                0,0, 10,0, 10.4,1, 19.6,1, 20.16,0, 30,0);
        AddTrack(eyes,new PropertyPath(UIElement.OpacityProperty),shift,
            0,0, 9.94,0, 10.5,1, 19.1,1, 19.66,0, 20,0);
        // Keep blinks and saccades short during the longer ten-second gaze interval.
        AddTrack(eyes,Motion(1,TranslateTransform.XProperty),shift,
            0,0, 10.56,0, 10.81,5.6, 11.48,5.1, 11.76,1.8, 12.21,1.65, 12.49,-5.7,
            13.27,-5.3, 13.62,-2.4, 14.1,-2.3, 14.36,3.6, 14.75,3.4, 15.05,0,
            15.23,0, 15.51,-4.8, 16.12,-4.6, 16.43,-1, 16.87,-1.1, 17.15,5.8,
            17.8,5.5, 18.09,2.1, 18.61,1.8, 19.05,0, 20,0);
        AddTrack(eyes,Motion(1,TranslateTransform.YProperty),shift,
            0,0, 10.56,0, 10.8,1.9, 11.48,1.7, 11.75,-4.6, 12.21,-4.3, 12.52,-2.2,
            13.28,-2, 13.57,4, 14.1,3.75, 14.38,1.3, 14.75,1.1, 15.05,0,
            15.23,0, 15.51,2.7, 16.12,2.5, 16.43,4.1, 16.87,3.9, 17.15,-.4,
            17.8,-.5, 18.09,-4.3, 18.61,-4.1, 19.05,0, 20,0);
        AddTrack(eyes,Motion(0,ScaleTransform.ScaleYProperty),shift,
            0,1, 11.48,1, 11.555,.08, 11.68,1, 14.64,1, 14.71,.08, 14.84,1,
            16.08,1, 16.15,.08, 16.28,1, 17.84,1, 17.92,.08, 18.04,1, 20,1);
        Timeline.SetDesiredFrameRate(cloudLoop,30);
    }

    // Tapping an amount extends its own slot. During gaze reveal the first usable amount.
    void RevealQuota() {
        if(!cloudStarted || cloudFade!=null) return;
        bool second=showWeek && showFive && fiveHour.Layer.Opacity>0;
        var gauge=second?fiveHour:FirstGauge;
        var active=gauge.Layer;
        double slot=second?10.4:0;
        // Preserve an ongoing lift or the expanded reading when a visible amount is tapped.
        double elapsed=cloudLoop.GetCurrentTime(badge).GetValueOrDefault().TotalSeconds%CloudCycle-slot;
        double settled=gauge.HasCountdown && elapsed>=LabelFadeStart?LabelReady:RevealSeconds;
        double offset=active.Opacity>0 && elapsed>HoldSeconds && elapsed<10?
            Math.Min(elapsed,settled):0;
        var start=TimeSpan.FromSeconds(slot+offset);
        if(active.Opacity==1 && eyes.Opacity==0) {
            cloudLoop.SeekAlignedToLastTick(badge,start,TimeSeekOrigin.BeginTime);
            return;
        }
        cloudLoop.Pause(badge);
        var fade=new Storyboard();
        AddFade(fade,eyes,0,0,230);
        AddFade(fade,active,1,120*eyes.Opacity,280);
        fade.Completed+=delegate {
            if(cloudFade!=fade) return;
            // WPF assigns the new clock's origin on the next tick.
            cloudLoop.Begin(badge,true);
            if(start!=TimeSpan.Zero) cloudLoop.Seek(badge,start,TimeSeekOrigin.BeginTime);
            fade.Remove(badge);
            cloudFade=null;
            if(!badge.IsVisible) cloudLoop.Pause(badge);
        };
        cloudFade=fade;
        fade.Begin(badge,true);
    }
    static void AddFade(Storyboard fade,Grid layer,double target,double delay,double duration) {
        var track=new DoubleAnimationUsingKeyFrames();
        track.KeyFrames.Add(new LinearDoubleKeyFrame(layer.Opacity,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
        track.KeyFrames.Add(new SplineDoubleKeyFrame(target,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay+duration)),
            new KeySpline(.35,0,.25,1)));
        Storyboard.SetTarget(track,layer);
        Storyboard.SetTargetProperty(track,new PropertyPath(UIElement.OpacityProperty));
        fade.Children.Add(track);
    }
 }
}
