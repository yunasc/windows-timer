using System;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Forms;

namespace WindowsTimer;

internal static class WindowsSmoke
{
    internal static int Run(string log)
    {
        var lines=new System.Collections.Generic.List<string>();
        string temp=Path.Combine(Path.GetTempPath(),"WindowsTimer-smoke-"+Guid.NewGuid().ToString("N"));
        void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);lines.Add("PASS "+label);}
        try
        {
            Directory.CreateDirectory(temp);
            var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var store=new StateStore(Path.Combine(temp,"state.json"));
            var state=new AppState();var day=DateOnly.FromDateTime(DateTime.Today);
            state.SetPin("123456");state.Hold(day,"Close");state.RecordActivity(day,"Games","Test game",15);
            state.Active=new(){BudgetSeconds=60,UsedSeconds=42};
            store.Save(state);var loaded=store.Load();
            Check(loaded.Held(day)&&loaded.Active?.UsedSeconds==42&&loaded.ActivityBetween(day,day).Count==1,"real state file round trip");
            var bin=Path.Combine(temp,"sample.bin");File.WriteAllText(bin,"sample");
            var hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(bin)));
            Check(Updater.Verify(bin,hash),"update hash accepts exact bytes");
            File.AppendAllText(bin,"modified");
            Check(!Updater.Verify(bin,hash),"update hash rejects modified bytes");
            var first=Native.Now();System.Threading.Thread.Sleep(30);
            Check(Native.Now()>first,"Windows monotonic clock");
            var overlay=new Overlay();
            try
            {
                var screen=Screen.PrimaryScreen??throw new InvalidOperationException("No screen on runner");
                overlay.Render(screen,"5 minutes",true,false,false,Native.Now());
                Check(overlay.Handle!=IntPtr.Zero&&overlay.IsVisible,"native WPF overlay shown");
                int style=Native.GetWindowLong(overlay.Handle,-20);
                Check((style&0x20)!=0&&(style&0x08000000)!=0,"overlay click-through and no-activate styles");
                overlay.Render(screen,"Time is up",false,false,false,Native.Now(),true);
                Check(overlay.IsFullScreenNotice&&overlay.IsVisible,"full-screen completion notice");
                overlay.Hide();Check(!overlay.IsVisible,"overlay can hide");
            }
            finally{overlay.Close();app.Shutdown();}
            lines.Add("NOTE: synthetic desktop smoke; real focus, exclusive fullscreen, game termination and update restart require interactive test.");
            return 0;
        }
        catch(Exception ex){lines.Add("FAIL "+ex);return 1;}
        finally{try{Directory.Delete(temp,true);}catch{}File.WriteAllLines(log,lines);}
    }
}
