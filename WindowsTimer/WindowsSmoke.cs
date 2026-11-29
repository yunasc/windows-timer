using System;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Forms;

namespace WindowsTimer;

internal static class WindowsSmoke
{
    internal static void RunSyntheticGame(){var app=new System.Windows.Application();app.Run(new Window{Title="Windows Timer synthetic game",Width=320,Height=200,Content=new System.Windows.Controls.TextBlock{Text="Test game"}});}
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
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
            finally{overlay.Close();}
            var gamePath=Path.Combine(temp,"SyntheticGame.exe");var unrelatedPath=Path.Combine(temp,"UnrelatedGame.exe");
            File.Copy(Environment.ProcessPath!,gamePath);File.Copy(Environment.ProcessPath!,unrelatedPath);
            Process Start(string path)
            {
                var info=new ProcessStartInfo(path){UseShellExecute=false};info.ArgumentList.Add("--synthetic-game");
                return Process.Start(info)??throw new InvalidOperationException("Failed to start synthetic process");
            }
            IntPtr WaitWindow(Process p)
            {
                var timeout=Stopwatch.StartNew();
                while(timeout.Elapsed<TimeSpan.FromSeconds(15))
                {p.Refresh();if(p.HasExited)break;if(p.MainWindowHandle!=IntPtr.Zero)return p.MainWindowHandle;System.Threading.Thread.Sleep(100);}
                throw new InvalidOperationException("Synthetic game window not created.");
            }
            using var game=Start(gamePath);using var unrelated=Start(unrelatedPath);
            try
            {
                var gameWindow=WaitWindow(game);var unrelatedWindow=WaitWindow(unrelated);
                var rule=new GameRule("Synthetic game",gamePath);
                Check(string.Equals(Native.Identity(game.Id)?.Path,gamePath,StringComparison.OrdinalIgnoreCase),"limited access native image path");
                Check(GameDiscovery.Matches(rule,game)&&!GameDiscovery.Matches(rule,unrelated),"exact process identity");
                Check(GameDiscovery.ActForeground(rule,"Close",unrelatedWindow).StartsWith("Action failed")&&!unrelated.HasExited,"foreground action rejects unrelated window");
                var sessionStore=new StateStore(Path.Combine(temp,"session.json"));
                var sessionState=new AppState{AutoStart=false,AutoUpdate=false,Sound=false,CalmMode=false,SessionMinutes=1,DailyMinutes=90,Action="Warn only"};
                sessionState.SetPin("123456");sessionState.Games.Add(rule);sessionStore.Save(sessionState);
                new Dashboard(sessionStore,true).RunSessionSmoke(rule,gameWindow,unrelatedWindow,Check,Path.Combine(Path.GetDirectoryName(Path.GetFullPath(log))!,"ui-preview"));
                var calmStore=new StateStore(Path.Combine(temp,"calm.json"));
                var calmState=new AppState{AutoStart=false,AutoUpdate=false,SessionMinutes=1,DailyMinutes=90};calmState.SetPin("123456");calmState.Games.Add(rule);calmStore.Save(calmState);
                new Dashboard(calmStore,true).RunCalmSmoke(rule,gameWindow,unrelatedWindow,Check);
                new Dashboard(calmStore,true).RunCalmRestartSmoke(gameWindow,Check);
                GameDiscovery.Act(rule,"Minimize");
                Check(System.Threading.SpinWait.SpinUntil(()=>IsIconic(gameWindow),5000),"real game window minimized");
                GameDiscovery.Act(rule,"Close");
                Check(game.WaitForExit(5000)&&!unrelated.HasExited,"graceful close leaves unrelated process alive");
                using var second=Start(gamePath);
                try{WaitWindow(second);GameDiscovery.Act(rule,"Force terminate");Check(second.WaitForExit(5000)&&!unrelated.HasExited,"force terminate leaves unrelated process alive");}
                finally{if(!second.HasExited){second.Kill();second.WaitForExit();}}
                var restartStore=new StateStore(Path.Combine(temp,"restart.json"));
                var restartState=new AppState{AutoStart=false,AutoUpdate=false,Sound=false,SessionMinutes=1,DailyMinutes=90,Action="Warn only"};
                restartState.SetPin("123456");restartState.Games.Add(rule);
                restartState.Active=new(){Started=DateTimeOffset.Now,Game=rule,BudgetSeconds=60,UsedSeconds=10,Mode="Foreground game time",Action="Warn only"};
                restartStore.Save(restartState);
                Process? running=Start(gamePath);
                try
                {
                    var window=WaitWindow(running);
                    new Dashboard(restartStore,true).RunRestartSmoke(window,()=>{running!.Kill();running.WaitForExit();running.Dispose();running=Start(gamePath);return WaitWindow(running);},Check);
                }
                finally{if(running is {HasExited:false}){running.Kill();running.WaitForExit();}running?.Dispose();}
            }
            finally{foreach(var child in new[]{game,unrelated})if(!child.HasExited){child.Kill();child.WaitForExit();}}
            var updateDir=Path.Combine(temp,"updates");Directory.CreateDirectory(updateDir);
            foreach(var name in new[]{"update-helper-old.exe","WindowsTimer-0.0.1.exe","WindowsTimer-0.0.2.exe.part","keep.txt"})File.WriteAllText(Path.Combine(updateDir,name),"test");
            Updater.Cleanup(updateDir);
            Check(Directory.GetFiles(updateDir).Length==1&&File.Exists(Path.Combine(updateDir,"keep.txt")),"update cleanup preserves unrelated files");
            var oldPath=Path.Combine(temp,"old.bin");var newPath=Path.Combine(temp,"new.bin");
            File.WriteAllText(oldPath,"previous");File.WriteAllText(newPath,"next");
            var nextHash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(newPath)));
            Updater.ReplaceVerified(oldPath,newPath,nextHash);
            Check(File.ReadAllText(oldPath)=="next"&&File.ReadAllText(oldPath+".backup")=="previous","verified replacement keeps backup");
            app.Shutdown();
            lines.Add("NOTE: synthetic Windows smoke with injected time and focus samples; real keyboard Alt-Tab, exclusive fullscreen and end-to-end update restart require interactive test.");
            return 0;
        }
        catch(Exception ex){lines.Add("FAIL "+ex);return 1;}
        finally{try{Directory.Delete(temp,true);}catch{}File.WriteAllLines(log,lines);}
    }
}
