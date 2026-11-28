namespace WindowsTimer.Core;

public enum Warning { None, Half, TenMinutes, FiveMinutes, OneMinute, TenSeconds, Expired }
public enum OverlayStage { None, Orange, Red, Final, Finished }
public static class SessionRules
{
    public static double EffectiveRemaining(double budget,double used,double dailyWeeklyLeft) =>
        Math.Max(0,Math.Min(budget-used,dailyWeeklyLeft));
    public static OverlayStage Stage(double seconds) =>
        seconds<=0?OverlayStage.Finished:seconds<=10?OverlayStage.Final:seconds<=60?OverlayStage.Red:seconds<=300?OverlayStage.Orange:OverlayStage.None;
    public static Warning Crossed(double before,double after,double budget)
    {
        if(after<=0)return Warning.Expired;
        if(before>10&&after<=10)return Warning.TenSeconds;
        if(before>60&&after<=60)return Warning.OneMinute;
        if(before>300&&after<=300)return Warning.FiveMinutes;
        if(before>600&&after<=600)return Warning.TenMinutes;
        return before>budget/2&&after<=budget/2?Warning.Half:Warning.None;
    }
    public static bool ChargeSample(bool previous,bool current,double seconds,bool manual) =>
        previous&&current&&double.IsFinite(seconds)&&seconds>0&&(manual||seconds<=2);
    public static bool CanApplyUpdate(bool activeSession,bool entertainment,bool locked) =>
        !activeSession&&!entertainment&&!locked;
}
