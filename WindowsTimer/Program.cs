using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WindowsTimer.Core;
using Forms = System.Windows.Forms;

namespace WindowsTimer;

internal static class Program
{
    [STAThread] public static void Main(string[] args)
    {
        if(args.Length==2&&args[0]=="--smoke-test"){Environment.ExitCode=WindowsSmoke.Run(args[1]);return;}
        if(args.Length==1&&args[0]=="--synthetic-game"){WindowsSmoke.RunSyntheticGame();return;}
        if(Updater.TryApply(args))return;
        using var mutex = new System.Threading.Mutex(true, @"Local\WindowsTimer", out bool first);
        using var activate=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,@"Local\WindowsTimer.Activate");
        if(!first){activate.Set();return;}
        try
        {
            Updater.Cleanup();
            var app=new Application();
            Dashboard? dashboard=null;
            app.DispatcherUnhandledException+=(_,e)=>{Log(e.Exception);e.Handled=true;dashboard?.ShowProblem("Something went wrong, but Windows Timer kept running. Details are in errors.log.");};
            dashboard=new Dashboard();
            var registration=System.Threading.ThreadPool.RegisterWaitForSingleObject(activate,(_,_)=>{
                if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(dashboard.ShowDashboard));
            },null,System.Threading.Timeout.Infinite,false);
            try{app.Run(dashboard);}finally{registration.Unregister(null);}
        }
        catch(Exception e){Log(e);MessageBox.Show("Windows Timer cannot start: "+e.Message);}
    }
    internal static void Log(Exception e)
    {
        try
        {
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowsTimer");
            Directory.CreateDirectory(dir);var file=Path.Combine(dir,"errors.log");
            if(File.Exists(file)&&new FileInfo(file).Length>1_000_000)File.Move(file,file+".old",true);
            File.AppendAllText(file,DateTimeOffset.Now.ToString("O")+" "+e+Environment.NewLine);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){} 
    }
}

internal sealed partial class Dashboard : Window
{
    private readonly StateStore store;
    private readonly bool smokeMode;
    private readonly AppState state;
    private readonly TextBlock countdown = new() { FontSize=68, Foreground=Ink, FontWeight=FontWeights.SemiBold };
    private readonly TextBlock status = new() { TextWrapping=TextWrapping.Wrap, Foreground=Muted };
    private readonly TextBlock activityNow = new() { Foreground=Muted };
    private readonly TextBlock auth = new() { Foreground=Muted };
    private readonly ProgressBar progress = new() { Height=9, Minimum=0, Maximum=1 };
    private readonly ComboBox games = new() { MinWidth=180, DisplayMemberPath="Name" };
    private readonly ComboBox length = new();
    private static readonly int[] Lengths={15,30,45,60,90,120,180};
    private readonly DataGrid history = new() { IsReadOnly=true, AutoGenerateColumns=false, Height=220, CanUserAddRows=false };
    private readonly StackPanel weekBars = new();
    private readonly StackPanel parentPanel = new();
    private readonly TextBox daily=new(), weekly=new(), duration=new();
    private readonly CheckBox calm=new(){Content="Calm mode (recommended)" };
    private readonly ComboBox finishing=new(){ItemsSource=new[]{0,3,5,10,15}};
    private readonly ComboBox mode=new(){ItemsSource=new[]{"Foreground game time","Manual timer"}};
    private readonly ComboBox action=new(){ItemsSource=new[]{"Warn only","Minimize","Close","Force terminate"}};
    private readonly CheckBox sound=new(){Content="Play a sound with each reminder"}, pulse=new(){Content="Gently pulse the last 10 seconds"}, auto=new(){Content="Start a session by itself when an approved game opens"}, login=new(){Content="Start Windows Timer when Windows starts"}, autoUpdate=new(){Content="Install updates automatically"}, fullEnd=new(){Content="Dim the game screen when time is up"}, trackActivity=new(){Content="Keep activity statistics"}, enforceLimits=new(){Content="Turn on time limits"}, trackYouTube=new(){Content="Include YouTube (estimated)"}, youtubeBudget=new(){Content="YouTube uses the same play time"};
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(250)};
    private readonly Overlay overlay=new();
    private readonly Forms.NotifyIcon tray=new(){Icon=System.Drawing.SystemIcons.Application,Text="Windows Timer",Visible=true};
    private TimeSpan lastTick, lastSaved, authUntil, transientUntil, endUntil;
    private DateTimeOffset lastWall;
    private string transient="";
    private bool locked, wasCharging, allowExit, saveFailed, parentUnlocked;
    private int cachedPid;
    private GameRule? cachedRule;
    private TimeSpan cacheUntil;
    private GameRule? previousForeground, blockedGame;
    private DateOnly? blockedDay;
    private IntPtr blockedWindow;
    private TimeSpan lastBudgetRefresh;
    private bool overtimeActive;
    private bool authBusy;
    private int authEpoch;
    private bool checkingUpdate;
    private TimeSpan nextUpdateCheck;
    private bool suppressedUntilLeave;
    private TimeSpan lastBlockAttempt;
    private Activity? previousActivity;
    private string? activityPath, activityAppId;
    private bool minecraftJava;
    private bool activityDirty;
    private ActivityFolder[] steamFolders=Array.Empty<ActivityFolder>();
    private bool scanningSteam;
    private TimeSpan nextSteamScan;
    private int tickFailures;
    private TimeSpan lastTickFailure, lastTickLog;
    private string? lastTickError;
    private DateOnly? calmNoticeDay;
    private TimeSpan peekUntil;
    private string peekText="";
    private System.Windows.Interop.HwndSource? hotkeySource;
    private bool peekRegistered,finishRegistered;
    private const int PeekKey=0x5A01,FinishKey=0x5A02;

    internal Dashboard(StateStore? testStore=null,bool smoke=false)
    {
        smokeMode=smoke;store=testStore??new StateStore();state=store.Load();
        BuildView();
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Open timer",null,(_,_)=>Dispatcher.Invoke(ShowDashboard));
        menu.Items.Add("Check remaining time",null,(_,_)=>Dispatcher.Invoke(CheckRemaining));
        menu.Items.Add("Finish session",null,(_,_)=>Dispatcher.Invoke(FinishVoluntarily));
        menu.Items.Add("Exit (parent)",null,(_,_)=>Dispatcher.Invoke(Exit));
        tray.ContextMenuStrip=menu;
        tray.DoubleClick+=(_,_)=>Dispatcher.Invoke(ShowDashboard);
        Closing+=(_,e)=>{if(!allowExit){e.Cancel=true;Hide();}};
        SourceInitialized+=(_,_)=>{if(!smokeMode)RegisterSessionHotkeys();};
        Closing+=(_,_)=>{if(allowExit)UnregisterSessionHotkeys();};
        Closed+=(_,_)=>{timer.Stop();SystemEvents.SessionSwitch-=SessionSwitch;overlay.Close();tray.Dispose();};
        SystemEvents.SessionSwitch+=SessionSwitch;
        lastTick=lastSaved=Native.Now();lastWall=DateTimeOffset.UtcNow;
        SyncSettings(); LockParent(); Refresh();
        if(state.Active!=null) status.Text="Picked up the session where it stopped. Time while Windows Timer was closed wasn't counted.";
        else status.Text="Monitoring is running.";
        Loaded+=(_,_)=>{if(string.IsNullOrEmpty(state.Hash)) Unlock();};
        timer.Tick+=(_,_)=>{
            try
            {
                Tick();
                // Report recovery only after a quiet spell, so an error that repeats every tick does not flicker.
                if(tickFailures>0&&Native.Now()-lastTickFailure>TimeSpan.FromSeconds(10)){tickFailures=0;lastTickError=null;status.Text="Monitoring is running again.";}
            }
            catch(Exception e)
            {
                var now=Native.Now();tickFailures++;lastTickFailure=now;
                // The same error repeats four times a second; log it once a minute so errors.log keeps older entries.
                var key=e.GetType().FullName+": "+e.Message;
                if(key!=lastTickError||now-lastTickLog>=TimeSpan.FromMinutes(1)){Program.Log(e);lastTickError=key;lastTickLog=now;}
                wasCharging=false;overtimeActive=false;previousActivity=null;cachedPid=0;cachedRule=null;
                if(tickFailures==1)ShowProblem("Monitoring hit an error and keeps retrying. Details are in errors.log.");
                overlay.Hide();
            }
        };if(!smokeMode)timer.Start();
    }
    internal void ShowDashboard(){Show();WindowState=WindowState.Normal;Activate();}
    private void RegisterSessionHotkeys()
    {
        hotkeySource=System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        if(hotkeySource==null)return;
        hotkeySource.AddHook(SessionHotkey);
        const uint CtrlAltNoRepeat=0x4003;
        peekRegistered=Native.RegisterHotKey(hotkeySource.Handle,PeekKey,CtrlAltNoRepeat,0x54);
        finishRegistered=Native.RegisterHotKey(hotkeySource.Handle,FinishKey,CtrlAltNoRepeat,0x46);
        UpdateShortcutHint();
    }
    private void UnregisterSessionHotkeys()
    {
        if(hotkeySource==null)return;
        if(peekRegistered)Native.UnregisterHotKey(hotkeySource.Handle,PeekKey);
        if(finishRegistered)Native.UnregisterHotKey(hotkeySource.Handle,FinishKey);
        hotkeySource.RemoveHook(SessionHotkey);hotkeySource=null;
    }
    private IntPtr SessionHotkey(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)
    {
        if(msg!=0x0312)return IntPtr.Zero;
        if(wp.ToInt32()==PeekKey){handled=true;Dispatcher.BeginInvoke(new Action(CheckRemaining));}
        else if(wp.ToInt32()==FinishKey){handled=true;Dispatcher.BeginInvoke(new Action(FinishVoluntarily));}
        return IntPtr.Zero;
    }
    private void CheckRemaining()
    {
        if(locked)return;
        if(state.Active is not {} a){ShowDashboard();ShowPage(0);return;}
        var now=Native.Now();var hwnd=Native.GetForegroundWindow();
        SetPeek(a,now);
        if(!saveFailed&&(a.Mode=="Manual timer"||MatchForeground(hwnd,now)!=null||(state.YouTubeBudget&&ActivityTracker.Classify(activityPath??"",Native.Title(hwnd),activityAppId,null,state.ActivityFolders.Concat(steamFolders),true,minecraftJava)?.Category=="Video")))
            overlay.Render(Native.ScreenFor(hwnd),peekText,false,false,false,now,quiet:true);
        else {ShowDashboard();ShowPage(0);}
    }
    private void SetPeek(ActiveSession a,TimeSpan now)
    {
        var left=SessionRules.EffectiveRemaining(a.BudgetSeconds,a.UsedSeconds,state.Left(Today()));
        peekText=(a.FinishingStarted?"Finishing time: ":"Time left: ")+Format(left)+(a.Paused?" (paused)":"");
        peekUntil=now+TimeSpan.FromSeconds(4);
    }
    private void FinishVoluntarily()
    {
        if(locked||saveFailed||state.Active==null)return;
        Finish("Finished early");
        if(!saveFailed)status.Text="Session finished. Nice work managing your play time.";
    }
    private string NextPlayText(DateOnly day)
    {
        if(state.Left(day)>0)return "Another session is possible today with a parent's PIN.";
        for(int i=1;i<=7;i++){var next=day.AddDays(i);if(state.Left(next)>0)return i==1?"More play time tomorrow.":"More play time on "+next.ToString("dddd")+".";
        }
        return "Ask a parent about the next play time.";
    }
    private bool Save(bool refreshBackup=false)
    {
        try {store.Save(state,refreshBackup);if(saveFailed)status.Text="Saving works again.";saveFailed=false;lastSaved=Native.Now();return true;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){saveFailed=true;ShowProblem("Can't save progress: "+e.Message+" The session can't safely continue until saving works again.");overlay.Hide();return false;}
    }
    private bool Authorized()=>parentUnlocked && Native.Now()<authUntil;
    private void LockParent(){authEpoch++;parentUnlocked=false;UpdateParentView();SyncSettings();}
    private async void Unlock()=>await UnlockAsync();
    private async Task<bool> UnlockAsync()
    {
        if(Authorized())return true;
        if(authBusy||locked)return false;
        if(DateTimeOffset.UtcNow<state.RetryAfter){status.Text="Too many attempts. Try again after "+state.RetryAfter.ToLocalTime().ToString("T");return false;}
        authBusy=true;int epoch=authEpoch;
        try
        {
            bool setup=string.IsNullOrEmpty(state.Hash);
            var pin=PromptPin(setup?"Create parent PIN":"Enter parent PIN");if(pin==null)return false;
            if(setup)
            {
                if(pin!=PromptPin("Repeat parent PIN")){status.Text="PINs do not match.";return false;}
                var candidate=new AppState();
                await Task.Run(()=>candidate.SetPin(pin));
                if(locked||epoch!=authEpoch)return false;
                state.Hash=candidate.Hash;state.Salt=candidate.Salt;state.RecordPinAttempt(true,DateTimeOffset.UtcNow);
                if(!Save(true))return false;
            }
            else
            {
                string salt=state.Salt,hash=state.Hash;
                bool ok=await Task.Run(()=>AppState.CheckPin(pin,salt,hash));
                if(state.Hash!=hash||state.Salt!=salt)return false;
                state.RecordPinAttempt(ok,DateTimeOffset.UtcNow);
                if(!Save(true)||!ok){status.Text="Incorrect PIN or storage failure.";return false;}
                if(locked||epoch!=authEpoch)return false;
            }
            parentUnlocked=true;authUntil=Native.Now()+TimeSpan.FromMinutes(5);UpdateParentView();SyncSettings();return true;
        }
        catch(ArgumentException e){status.Text=e.Message;return false;}
        finally{authBusy=false;}
    }
    private string? PromptPin(string title)
    {
        var w=Dialog(title,390,235);
        var p=new StackPanel{Margin=new Thickness(24)};
        p.Children.Add(Note(title.StartsWith("Create")||title.StartsWith("New")?"Choose a PIN with 6–12 digits.":"Enter your parent PIN to continue."));
        var box=new PasswordBox{MaxLength=12,FontSize=20,Margin=new Thickness(0,14,0,0)};p.Children.Add(box);
        p.Children.Add(DialogActions(w,"Continue"));w.Content=p;w.Loaded+=(_,_)=>box.Focus();
        return w.ShowDialog()==true?box.Password:null;
    }
    private string? PromptText(string title,string initial="")
    {
        var w=Dialog(title,580,235);
        var p=new StackPanel{Margin=new Thickness(24)};p.Children.Add(Note(title));
        var box=new TextBox{Text=initial,Margin=new Thickness(0,12,0,0)};p.Children.Add(box);
        p.Children.Add(DialogActions(w,"Continue"));w.Content=p;w.Loaded+=(_,_)=>{box.Focus();box.SelectAll();};
        return w.ShowDialog()==true?box.Text.Trim():null;
    }
    private async void ChangePin()
    {
        if(!Authorized()||authBusy)return;
        authBusy=true;int epoch=authEpoch;
        try
        {
            var pin=PromptPin("New parent PIN");if(pin==null||pin!=PromptPin("Repeat new PIN")||!Authorized())return;
            var candidate=new AppState();await Task.Run(()=>candidate.SetPin(pin));
            if(!Authorized()||locked||epoch!=authEpoch)return;
            state.Hash=candidate.Hash;state.Salt=candidate.Salt;state.RecordPinAttempt(true,DateTimeOffset.UtcNow);Save(true);LockParent();
        }
        catch(ArgumentException e){status.Text=e.Message;}
        finally{authBusy=false;}
    }
    private void SyncSettings()
    {
        daily.Text=state.DailyMinutes.ToString();weekly.Text=state.WeeklyMinutes.ToString();duration.Text=state.SessionMinutes.ToString();
        calm.IsChecked=state.CalmMode;finishing.SelectedItem=state.FinishingMinutes;
        mode.SelectedItem=state.Mode;action.SelectedItem=state.Action;sound.IsChecked=state.Sound;pulse.IsChecked=state.Pulse;auto.IsChecked=state.AutoStart;login.IsChecked=state.LaunchAtLogin;autoUpdate.IsChecked=state.AutoUpdate;fullEnd.IsChecked=state.FullScreenEnd;trackActivity.IsChecked=state.TrackActivity;enforceLimits.IsChecked=state.EnforceLimits;trackYouTube.IsChecked=state.TrackYouTube;youtubeBudget.IsChecked=state.YouTubeBudget;
        var selected=games.SelectedItem as GameRule;games.ItemsSource=state.Games.ToArray();games.SelectedItem=selected??state.Games.FirstOrDefault();
        if(games.SelectedIndex<0&&state.Games.Count>0)games.SelectedIndex=0;
        var selectedParent=approvedGames.SelectedItem as GameRule;approvedGames.ItemsSource=state.Games.ToArray();approvedGames.SelectedItem=selectedParent??games.SelectedItem;
        if(approvedGames.SelectedIndex<0&&state.Games.Count>0)approvedGames.SelectedIndex=0;
        // Session lengths to pick on the Timer page; the usual one from Settings is always offered and preselected.
        var chosen=length.SelectedItem as int?;
        length.ItemsSource=Lengths.Append(state.SessionMinutes).Distinct().Order().ToArray();
        length.SelectedItem=chosen is int c&&((int[])length.ItemsSource).Contains(c)?c:state.SessionMinutes;
        RefreshGameDetails();UpdateSessionView();
    }
    private void SaveSettings()
    {
        if(!Authorized())return;
        if(!int.TryParse(daily.Text,out int d)||!int.TryParse(weekly.Text,out int w)||!int.TryParse(duration.Text,out int s)||d<1||d>1440||w<1||w>10080||s<1||s>720){status.Text="Invalid limits.";return;}
        if((string)action.SelectedItem=="Force terminate"&&MessageBox.Show(this,"Force termination can lose progress. Enable?","Windows Timer",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        if(!Authorized())return;
        state.CalmMode=calm.IsChecked==true;state.FinishingMinutes=finishing.SelectedItem is int fm?fm:5;
        state.DailyMinutes=d;state.WeeklyMinutes=w;state.SessionMinutes=s;state.Mode=(string)mode.SelectedItem;state.Action=(string)action.SelectedItem;
        state.Pulse=pulse.IsChecked==true;state.Sound=sound.IsChecked==true;state.AutoStart=auto.IsChecked==true;state.AutoUpdate=autoUpdate.IsChecked==true;state.FullScreenEnd=fullEnd.IsChecked==true;state.TrackActivity=trackActivity.IsChecked==true;state.EnforceLimits=enforceLimits.IsChecked==true;state.TrackYouTube=trackYouTube.IsChecked==true;state.YouTubeBudget=youtubeBudget.IsChecked==true;
        if(!state.EnforceLimits){state.ReleaseHold();if(state.Active!=null)Finish("Limits disabled by parent");}
        try
        {
            using var k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if(login.IsChecked==true)
            {
                var exe=Environment.ProcessPath ?? throw new InvalidOperationException("Executable path unavailable.");
                if(Path.GetFileName(exe).Equals("dotnet.exe",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Run the published executable to configure startup.");
                k.SetValue("WindowsTimer", "\""+exe+"\"");
            }
            else k.DeleteValue("WindowsTimer",false);
            state.LaunchAtLogin=login.IsChecked==true;
        }
        catch(Exception ex) when(ex is UnauthorizedAccessException or IOException or InvalidOperationException or System.Security.SecurityException)
        { Save();status.Text="Settings saved except Windows startup: "+ex.Message;return; }
        Save();Refresh();status.Text="Settings saved. Active session keeps its original mode and action; budget limits apply immediately.";
    }
    private async void Discover()
    {
        if(!Authorized())return;
        var before=status.Text;status.Text="Looking for games on this PC…";
        GameCandidate[] candidates;
        try{candidates=await Task.Run(GameDiscovery.Candidates);}
        catch(Exception ex){status.Text="Couldn't look for games: "+ex.Message;return;}
        if(!Authorized())return;
        status.Text=before;
        var w=Dialog("Add a game",760,600,true);
        var picker=BuildPicker(candidates,()=>w.DialogResult=true,()=>w.DialogResult=false);
        w.Content=picker.Root;w.Loaded+=(_,_)=>picker.Search.Focus();
        if(w.ShowDialog()==true&&Authorized()&&picker.Selected is {} chosen)Approve(chosen.Rule,picker.Name.Text.Trim());
    }
    private void Browse(){if(!Authorized())return;var d=new OpenFileDialog{Filter="Executable (*.exe)|*.exe"};if(d.ShowDialog(this)==true&&Authorized())Approve(new(GameDiscovery.DisplayName(d.FileName,""),d.FileName));}
    internal static string Identity(GameRule rule)=>MinecraftJava.CoversAnyClient(rule.JavaArgument)
        ?"Minecraft: Java Edition from any launcher (official, TLauncher, Prism, CurseForge and others), with or without mods."
        :(rule.AppId??rule.Path)+(rule.JavaArgument==null?"":"\n"+rule.JavaArgument);
    private bool AlreadyApproved(GameRule candidate)=>state.Games.Any(g=>candidate.JavaArgument==MinecraftJava.AnyClient
        ?MinecraftJava.CoversAnyClient(g.JavaArgument)
        :g.Path.Equals(candidate.Path,StringComparison.OrdinalIgnoreCase)&&g.AppId==candidate.AppId&&g.JavaArgument==candidate.JavaArgument);
    private void Approve(GameRule candidate,string? name=null)
    {
        bool minecraft=candidate.JavaArgument==MinecraftJava.AnyClient;
        if(AlreadyApproved(candidate)){status.Text=candidate.Name+" is already on the list.";return;}
        if(string.IsNullOrWhiteSpace(name))name=PromptText("Name on the timer",candidate.Name);
        if(string.IsNullOrWhiteSpace(name)||!Authorized())return;
        string? marker=minecraft?MinecraftJava.AnyClient:null;
        if(!minecraft&&candidate.AppId==null&&GameDiscovery.IsJava(candidate.Path))
        {
            marker=PromptText("Java: exact unique main class or JAR argument (no tokens)",candidate.JavaArgument??"");
            if(string.IsNullOrWhiteSpace(marker)||!Authorized())return;
            if(marker.StartsWith("-")||marker.Length<5||!(marker.EndsWith(".jar",StringComparison.OrdinalIgnoreCase)||marker.Contains('.'))){status.Text="Choose a distinctive class name or JAR argument.";return;}
        }
        state.Games.Add(new(name,candidate.Path,marker,candidate.AppId));cachedPid=0;Save();SyncSettings();status.Text=name+" added. Its play time now counts.";
    }
    private void RemoveGame(){if(!Authorized()||approvedGames.SelectedItem is not GameRule g)return;if(state.Active?.Game==g){status.Text="Finish active session first.";return;}state.Games.Remove(g);cachedPid=0;Save();SyncSettings();}
    private async void ScanSteam()
    {
        scanningSteam=true;nextSteamScan=Native.Now()+TimeSpan.FromMinutes(15);
        try{steamFolders=(await Task.Run(GameDiscovery.SteamActivityFolders)).ToArray();}
        catch(Exception){/* Optional catalog unavailable; explicit rules still work. */}
        finally{scanningSteam=false;}
    }
    private void AddFolder()
    {
        if(!Authorized())return;
        using var picker=new Forms.FolderBrowserDialog{Description="Choose a dedicated game build folder"};
        if(picker.ShowDialog()!=Forms.DialogResult.OK||!Authorized())return;
        string folder=Path.GetFullPath(picker.SelectedPath);
        if(folder==Path.GetPathRoot(folder)){status.Text="Choose a specific folder, not a drive.";return;}
        var name=PromptText("Group name",Path.GetFileName(folder));
        if(string.IsNullOrWhiteSpace(name)||!Authorized())return;
        state.ActivityFolders.RemoveAll(x=>x.Path.Equals(folder,StringComparison.OrdinalIgnoreCase));
        state.ActivityFolders.Add(new(name,folder));Save();RefreshBudget();
    }
    private void ManageFolders()
    {
        if(!Authorized())return;
        var w=Dialog("Custom game build folders",650,350,true);
        var panel=new DockPanel{Margin=new Thickness(12)};
        var list=new ListBox{ItemsSource=state.ActivityFolders.Select(x=>x.Name+" | "+x.Path).ToArray()};
        var button=new Button{Content="Remove selected",Margin=new Thickness(0,8,0,0)};
        DockPanel.SetDock(button,Dock.Bottom);panel.Children.Add(button);panel.Children.Add(list);w.Content=panel;
        button.Click+=(_,_)=>{if(list.SelectedIndex>=0)w.DialogResult=true;};
        if(w.ShowDialog()==true&&Authorized()){state.ActivityFolders.RemoveAt(list.SelectedIndex);Save();}
    }
    private static DateOnly Today()=>DateOnly.FromDateTime(DateTime.Now);
    private int ChosenMinutes()=>length.SelectedItem is int m?m:state.SessionMinutes;
    // Up to the usual length anyone can start; a longer one, or another one after a finished session, needs the parent.
    private bool NeedsParent(int minutes)=>minutes>state.SessionMinutes||state.Held(Today());
    private async void StartChosen()
    {
        int minutes=ChosenMinutes();
        if(NeedsParent(minutes)&&!await UnlockAsync())return;
        if(state.Held(Today())){if(!Authorized())return;state.ReleaseHold();suppressedUntilLeave=false;blockedGame=null;endUntil=TimeSpan.Zero;overlay.Hide();}
        Start(games.SelectedItem as GameRule,minutes);
    }
    private void Start(GameRule? g,int? minutes=null)
    {
        if(saveFailed||string.IsNullOrEmpty(state.Hash)||state.Active!=null||!state.EnforceLimits)return;
        if(g==null&&(state.Mode!="Manual timer"||state.Action!="Warn only")){status.Text="Choose an approved game.";return;}
        if(g!=null&&!state.Games.Contains(g)&&!(g==ActivityTracker.VideoRule&&state.YouTubeBudget))return;
        if(!state.MayStart(Today())){status.Text=state.Held(Today())?"Session finished. Ask a parent to allow the next session.":"Daily or weekly budget exhausted.";return;}
        double seconds=Math.Min((minutes??state.SessionMinutes)*60,state.Left(Today()));
        if(seconds<=0){status.Text="Daily or weekly budget exhausted.";return;}
        state.Active=new(){Started=DateTimeOffset.Now,Game=g,BudgetSeconds=seconds,Mode=state.Mode,Action=state.Action,CalmMode=state.CalmMode,FinishingReserveSeconds=state.CalmMode?SessionRules.FinishingReserve(seconds,state.FinishingMinutes):0};
        lastTick=Native.Now();lastWall=DateTimeOffset.UtcNow;wasCharging=false;transient="";transientUntil=peekUntil=endUntil=TimeSpan.Zero;calmNoticeDay=null;
        if(!Save(true))return;Refresh();status.Text="Session started for "+Duration(seconds)+".";
    }
    private GameRule? MatchForeground(IntPtr hwnd,TimeSpan now)
    {
        Native.GetWindowThreadProcessId(hwnd,out uint pid);
        if(pid==0){activityPath=null;activityAppId=null;minecraftJava=false;cachedPid=0;return null;}
        if(cachedPid==(int)pid&&now<cacheUntil)return cachedRule;
        cachedPid=(int)pid;cacheUntil=now+TimeSpan.FromSeconds(2);cachedRule=null;activityPath=null;activityAppId=null;minecraftJava=false;
        try
        {
            var identity=Native.Identity((int)pid);
            if(identity==null)return null;
            activityPath=identity.Value.Path;activityAppId=GameDiscovery.AppId((int)pid);
            bool java=GameDiscovery.IsJava(activityPath);
            var args=java?GameDiscovery.CachedArguments((int)pid,identity.Value.Created):null;
            if(java&&args==null)cacheUntil=now+TimeSpan.FromMilliseconds(250);
            cachedRule=state.Games.FirstOrDefault(g=>GameDiscovery.MatchesIdentity(g,activityPath,activityAppId,args));
            minecraftJava=MinecraftJava.IsClient(args);
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){}
        return cachedRule;
    }
    private void Tick(TimeSpan? sampleNow=null,DateTimeOffset? sampleWall=null,IntPtr? sampleWindow=null)
    {
        var now=sampleNow??Native.Now();var wall=sampleWall??DateTimeOffset.UtcNow;double delta=Math.Max(0,(now-lastTick).TotalSeconds);var priorWall=lastWall;lastTick=now;lastWall=wall;
        if(parentUnlocked&&(!Authorized()||locked))LockParent();
        
        if(saveFailed){if(now-lastSaved>TimeSpan.FromSeconds(5)){lastSaved=now;Save();}wasCharging=false;overtimeActive=false;previousActivity=null;return;}
        if(locked||string.IsNullOrEmpty(state.Hash)){wasCharging=false;overtimeActive=false;previousActivity=null;overlay.Hide();return;}
        if(!smokeMode&&!scanningSteam&&now>=nextSteamScan)ScanSteam();
        var hwnd=sampleWindow??Native.GetForegroundWindow();var fg=MatchForeground(hwnd,now);
        var activity=ActivityTracker.Classify(activityPath??"",Native.Title(hwnd),activityAppId,fg,state.ActivityFolders.Concat(steamFolders),state.TrackYouTube||state.YouTubeBudget,minecraftJava);
        if(state.TrackActivity&&activity!=null&&(activity.Category!="Video"||state.TrackYouTube)&&SessionRules.ChargeSample(activity==previousActivity,true,delta,false))
        {
            state.RecordActivity(Today(),activity.Category,activity.Name,delta);activityDirty=true;
        }
        previousActivity=activity;
        activityNow.Text=activity==null?"Right now: no game or video on screen.":"Right now: "+activity.Name+" ("+activity.Category+")";
        if(activityDirty&&now-lastSaved>=TimeSpan.FromSeconds(10)){if(Save())activityDirty=false;RefreshBudget();}
        if(state.AutoUpdate&&activity==null&&state.Active==null&&!checkingUpdate&&now>=nextUpdateCheck)CheckUpdates(false);
        if(!state.EnforceLimits){overlay.Hide();wasCharging=false;overtimeActive=false;UpdateSessionView();return;}
        if(fg==null&&state.YouTubeBudget&&activity?.Category=="Video")fg=ActivityTracker.VideoRule;
        if(fg!=previousForeground){suppressedUntilLeave=false;blockedGame=null;blockedWindow=IntPtr.Zero;overtimeActive=false;previousForeground=fg;}
        var day=Today();
        if(state.Active==null)
        {
            UpdateSessionView();
            bool overtime=fg!=null&&(state.Left(day)<=0||state.Held(day)||suppressedUntilLeave);
            if(overtime&&fg!=null)
            {
                if(overtimeActive&&delta<=2)state.Record(day,fg.Name,delta,true);
                overtimeActive=true;
                bool changed=blockedGame!=fg||blockedDay!=day||blockedWindow!=hwnd;
                if(changed)
                {
                    blockedGame=fg;blockedDay=day;blockedWindow=hwnd;
                    if(!(state.SessionHoldCalm??state.CalmMode))Notify("Gaming time used up.");
                }
                string blockedAction=state.Held(day)?state.SessionHoldAction??state.Action:state.Action;
                if((changed||now-lastBlockAttempt>=TimeSpan.FromSeconds(5))&&blockedAction!="Warn only"&&fg!=ActivityTracker.VideoRule)
                {
                    lastBlockAttempt=now;
                    status.Text=GameDiscovery.ActForeground(fg,blockedAction,hwnd);
                }
                if(now-lastSaved>=TimeSpan.FromSeconds(2)){Save();RefreshBudget();}
                bool calmHold=state.SessionHoldCalm??state.CalmMode;
                if(calmHold&&calmNoticeDay!=day){calmNoticeDay=day;endUntil=now+TimeSpan.FromSeconds(5);}
                if(!calmHold&&changed)endUntil=now+TimeSpan.FromSeconds(5);
                if(now<endUntil&&Native.GetForegroundWindow()==hwnd)
                    overlay.Render(Native.ScreenFor(hwnd),calmHold?"Done for now. "+NextPlayText(day):"Session finished. Ask a parent for another session.",false,false,false,now,!calmHold&&state.FullScreenEnd&&blockedAction!="Warn only",quiet:calmHold);
                else overlay.Hide();
                return;
            }
            overtimeActive=false;
            if(endUntil>now&&fg!=null){bool quiet=state.SessionHoldCalm??state.CalmMode;overlay.Render(Native.ScreenFor(hwnd),"Session finished. Thanks for playing!",false,false,false,now,!quiet&&state.FullScreenEnd,quiet:quiet);return;}
            overlay.Hide();
            if(state.AutoStart&&fg!=null&&!suppressedUntilLeave&&state.MayStart(day))Start(fg);
            else if(now-lastBudgetRefresh>=TimeSpan.FromSeconds(15)){RefreshBudget();lastBudgetRefresh=now;}
            return;
        }
        var a=state.Active;
        // All approved foreground games share one session allowance; switching does not reset it.
        bool charging=!a.Paused&&(a.Mode=="Manual timer"||fg!=null);
        string gameName=fg?.Name??a.Game?.Name??"Manual";
        if(charging&&!a.GamesPlayed.Contains(gameName))a.GamesPlayed.Add(gameName);
        double before=SessionRules.EffectiveRemaining(a.BudgetSeconds,a.UsedSeconds,state.Left(day));
        double previousUsed=a.UsedSeconds;
        if(SessionRules.ChargeSample(wasCharging,charging,delta,a.Mode=="Manual timer"))
        {
            // Exclude long ambiguous gaps in foreground mode; apportion midnight by local date.
            if(delta<=2||a.Mode=="Manual timer")
            {
                double allowed=Math.Min(delta,Math.Max(0,a.BudgetSeconds-a.UsedSeconds));
                var oldDay=DateOnly.FromDateTime(priorWall.LocalDateTime);
                if(oldDay!=day&&wall>priorWall&&(wall-priorWall).TotalSeconds<=delta+2)
                {
                    var midnight=new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue),TimeZoneInfo.Local.GetUtcOffset(day.ToDateTime(TimeOnly.MinValue)));
                    double first=Math.Clamp((midnight-priorWall).TotalSeconds,0,allowed);
                    a.UsedSeconds+=state.Charge(oldDay,gameName,first);
                    a.UsedSeconds+=state.Charge(day,gameName,Math.Min(allowed-first,a.BudgetSeconds-a.UsedSeconds));
                }
                else a.UsedSeconds+=state.Charge(day,gameName,allowed);
            }
        }
        wasCharging=charging;
        double left=SessionRules.EffectiveRemaining(a.BudgetSeconds,a.UsedSeconds,state.Left(day));
        var cue=charging?a.AdvanceCalm(left,a.UsedSeconds-previousUsed):CalmReminder.None;
        if(cue!=CalmReminder.None&&!Save(true))return;
        UpdateSessionView(charging);tray.Text=a.CalmMode?"Windows Timer · Session active":"Windows Timer · "+countdown.Text;
        if(left<=0.001)
        {
            var g=fg??a.Game;var policy=a.Action;state.Hold(day,policy,a.CalmMode);Finish("Expired: "+policy);
            if(!a.CalmMode)Notify("Time is up. Thanks for playing.");
            if(fg!=null&&(a.CalmMode||state.FullScreenEnd))overlay.Render(Native.ScreenFor(hwnd),a.CalmMode?"Done for now. "+NextPlayText(day):"Time is up. Thanks for playing!",false,false,false,now,!a.CalmMode,quiet:a.CalmMode);
            if(a.CalmMode)calmNoticeDay=day;
            if(fg!=null&&fg!=ActivityTracker.VideoRule&&policy!="Warn only"){lastBlockAttempt=now;status.Text=GameDiscovery.ActForeground(fg,policy,hwnd);}
            endUntil=now+TimeSpan.FromSeconds(5);blockedGame=g;blockedDay=day;blockedWindow=hwnd;return;
        }
        if(a.CalmMode)
        {
            if(cue==CalmReminder.Plan){transient="Think about a good place to finish your game.";transientUntil=now+TimeSpan.FromSeconds(5);}
            else if(cue==CalmReminder.Finish){transient="Time to wrap up. Finish your round and save your progress.";transientUntil=now+TimeSpan.FromSeconds(5);}
            if(now<peekUntil&&(charging||a.Paused&&fg!=null))overlay.Render(Native.ScreenFor(hwnd),peekText,false,false,false,now,quiet:true);
            else if(charging&&now<transientUntil)overlay.Render(Native.ScreenFor(hwnd),transient,false,false,false,now,quiet:true);
            else overlay.Hide();
        }
        else
        {
            string warning=SessionRules.Crossed(before,left,a.BudgetSeconds) switch
            {
                Warning.TenSeconds=>"Time is almost up",Warning.OneMinute=>"Save your progress",Warning.FiveMinutes=>"Finish your match",
                Warning.TenMinutes=>"Plan your last match",Warning.Half=>"Half of your session remains",_=>""
            };
            if(warning!=""){Notify(warning);transient=warning;transientUntil=now+TimeSpan.FromSeconds(5);}
            var stage=SessionRules.Stage(left);bool edge=stage!=OverlayStage.None;
            if(now<peekUntil&&(charging||a.Paused&&fg!=null))overlay.Render(Native.ScreenFor(hwnd),peekText,false,false,false,now,quiet:true);
            else if(charging&&now<transientUntil)overlay.Render(Native.ScreenFor(hwnd),transient,edge,stage is OverlayStage.Red or OverlayStage.Final,state.Pulse&&stage==OverlayStage.Final,now);
            else overlay.Hide();
        }
        sessionDetail.Text=a.Paused?"A parent paused this session.":a.FinishingStarted?"Finishing time. Save your progress and finish when you're ready.":charging?"Playing "+gameName+". Play time is counting.":"Time counts only while an approved game is on screen.";
        if(now-lastSaved>=TimeSpan.FromSeconds(2)){Save(a.FinishingStarted);RefreshBudget();}
    }
    internal void RunSessionSmoke(GameRule rule,IntPtr gameWindow,IntPtr unrelatedWindow,Action<bool,string> check,string? previewDirectory=null)
    {
        if(!smokeMode)throw new InvalidOperationException("Smoke mode required.");
        try
        {
            Show();
            RunViewSmoke(check,previewDirectory);
            Start(rule);check(state.Active!=null&&state.Active.BudgetSeconds==60,"dashboard starts actual approved one-minute session");
            var now=lastTick;var wall=lastWall;
            void Sample(IntPtr hwnd,double seconds=1){now+=TimeSpan.FromSeconds(seconds);wall=wall.AddSeconds(seconds);Tick(now,wall,hwnd);}
            Sample(gameWindow);Sample(gameWindow);
            double consumed=state.Active!.UsedSeconds;
            check(consumed==1,"dashboard charges foreground game");
            Sample(unrelatedWindow);Sample(unrelatedWindow);
            check(state.Active!.UsedSeconds==consumed&&!overlay.IsVisible,"dashboard pauses on other application");
            Sample(gameWindow);Sample(gameWindow);
            check(state.Active!.UsedSeconds==consumed+1,"dashboard resumes without reset");
            for(int i=0;i<60&&state.Active!=null;i++)Sample(gameWindow);
            check(state.Active==null&&state.Held(Today())&&state.History.Last().Reason.StartsWith("Expired"),"dashboard actual expiry and persisted hold");
            check(overlay.IsVisible&&overlay.IsFullScreenNotice,"dashboard full-screen notice at zero");
            Sample(unrelatedWindow);
            check(!overlay.IsVisible,"dashboard hides completion notice outside game");
            Sample(gameWindow);Start(rule);
            check(state.Active==null&&state.Held(Today()),"dashboard rejects restart after focus change");
            ReleaseHold();check(state.Held(Today()),"unauthenticated release is ignored");
            parentUnlocked=true;authUntil=Native.Now()+TimeSpan.FromMinutes(5);ReleaseHold();
            check(!state.Held(Today())&&state.MayStart(Today()),"parent can allow next session within budget");
            Start(rule);check(state.Active!=null,"next session starts after parent release");
            Finish("Finished early");check(state.Held(Today()),"early finish cannot reset session limit");
            check(store.Load().Held(Today()),"hold really persisted on disk");
            check(NeedsParent(state.SessionMinutes)&&NeedsParent(30),"another or longer session needs the parent");
            length.SelectedItem=30;check(startButton.IsEnabled&&ChosenMinutes()==30,"parent can pick a length after a finished session");
            StartChosen();
            check(state.Active?.BudgetSeconds==30*60&&!state.Held(Today()),"parent starts a 30 min session from the Timer page");
            Finish("Finished early");
        }
        finally{allowExit=true;Close();}
    }
    internal void RunCalmSmoke(GameRule rule,IntPtr gameWindow,IntPtr unrelatedWindow,Action<bool,string> check)
    {
        try
        {
            Show();Start(rule);var a=state.Active!;
            check(a.CalmMode&&a.FinishingReserveSeconds==20&&a.BudgetSeconds==60,"calm reserve included inside session");
            var now=lastTick;var wall=lastWall;
            void Sample(IntPtr hwnd){now+=TimeSpan.FromSeconds(1);wall=wall.AddSeconds(1);Tick(now,wall,hwnd);}
            Sample(gameWindow);for(int i=0;i<30;i++)Sample(gameWindow);
            check(!overlay.IsVisible,"no continuous countdown in calm game");
            SetPeek(a,now);Sample(gameWindow);string snapshot=overlay.VisibleText;
            check(overlay.IsVisible&&!overlay.HasEdges&&snapshot.StartsWith("Time left:"),"peek is quiet");
            Sample(gameWindow);check(overlay.VisibleText==snapshot,"peek does not tick");
            for(int i=0;i<4;i++)Sample(gameWindow);
            check(!overlay.IsVisible,"peek disappears after four seconds");
            while(a.UsedSeconds<40)Sample(gameWindow);
            check(a.FinishingStarted&&overlay.IsVisible&&!overlay.HasEdges&&!overlay.IsFullScreenNotice,"quiet finishing reminder");
            for(int i=0;i<5;i++)Sample(gameWindow);
            check(a.FinishingUsedSeconds==5&&!overlay.IsVisible,"finishing allowance is charged, no continuous overlay");
            Sample(unrelatedWindow);check(a.FinishingUsedSeconds==5,"reserve pauses outside the game");
            Save(true);
            check(store.Load().Active?.FinishingUsedSeconds==5,"reserve persisted");
        }
        finally{allowExit=true;Close();}
    }
    internal void RunCalmRestartSmoke(IntPtr gameWindow,Action<bool,string> check)
    {
        try
        {
            Show();var a=state.Active!;
            check(a.FinishingStarted&&a.FinishingUsedSeconds==5&&a.BudgetSeconds==60,"reserve and phase survive restart");
            var now=lastTick;var wall=lastWall;
            for(int i=0;i<3;i++){now+=TimeSpan.FromSeconds(1);wall=wall.AddSeconds(1);Tick(now,wall,gameWindow);}
            check(a.FinishingUsedSeconds==7&&!overlay.IsVisible,"restored reserve continues without repeated reminder");
            FinishVoluntarily();
            check(state.Active==null&&state.Held(Today())&&SessionRules.EndKind(state.History.Last().Reason)==SessionEnd.Voluntary&&state.History.Last().FinishingUsedSeconds==7,"self-ended session records reserve and hold");
            parentUnlocked=true;authUntil=Native.Now()+TimeSpan.FromMinutes(5);ReleaseHold();Start(state.Games[0]);
            now=lastTick;wall=lastWall;
            for(int i=0;i<61;i++){now+=TimeSpan.FromSeconds(1);wall=wall.AddSeconds(1);Tick(now,wall,gameWindow);}
            check(state.Active==null&&SessionRules.EndKind(state.History.Last().Reason)==SessionEnd.LimitReached&&state.History.Last().FinishingUsedSeconds==20&&!overlay.HasEdges&&!overlay.IsFullScreenNotice,"expiry records reserve and quiet end");
            check(!SessionRules.EnforcementRequested(state.History.Last().Reason),"warn-only expiry not labeled force close");
        }
        finally{allowExit=true;Close();}
    }
    // A session that was running when Windows Timer closed must keep counting after it starts again,
    // and must keep counting when the game itself is closed and opened again.
    internal void RunRestartSmoke(IntPtr gameWindow,Func<IntPtr> reopenGame,Action<bool,string> check)
    {
        if(!smokeMode)throw new InvalidOperationException("Smoke mode required.");
        try
        {
            Show();
            check(state.Active is {UsedSeconds:10.0,BudgetSeconds:60.0}&&finishButton.Visibility==Visibility.Visible,"restart restores the running session");
            var now=lastTick;var wall=lastWall;
            void Sample(IntPtr hwnd){now+=TimeSpan.FromSeconds(1);wall=wall.AddSeconds(1);Tick(now,wall,hwnd);}
            Sample(gameWindow);Sample(gameWindow);Sample(gameWindow);
            check(state.Active?.UsedSeconds==12&&sessionLabel.Text=="Playing"&&countdown.Text==Format(48),"countdown continues after restart");
            check(store.Load().Active?.UsedSeconds>=11,"continued session is saved");
            var reopened=reopenGame();
            // While the game is closed nothing is on screen, so nothing is charged.
            Sample(IntPtr.Zero);
            check(state.Active?.UsedSeconds==12&&sessionLabel.Text=="Waiting for a game","closed game pauses the countdown");
            Sample(reopened);Sample(reopened);
            check(state.Active?.UsedSeconds==13&&sessionLabel.Text=="Playing","countdown continues after the game is reopened");
        }
        finally{allowExit=true;Close();}
    }
    private void SessionSwitch(object sender,SessionSwitchEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(()=>{
            if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionLogoff or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect){locked=true;wasCharging=false;previousActivity=null;LockParent();overlay.Hide();peekUntil=transientUntil=TimeSpan.Zero;Save(true);}
            else if(e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect){locked=false;wasCharging=false;lastTick=Native.Now();lastWall=DateTimeOffset.UtcNow;}
        }));
    }
    private void Notify(string msg){if(state.Sound)System.Media.SystemSounds.Asterisk.Play();tray.ShowBalloonTip(3000,"Windows Timer",msg,Forms.ToolTipIcon.Info);}
    private void Finish(string reason)
    {
        if(state.Active is not {} a)return;
        if(reason=="Finished early"&&state.EnforceLimits)state.Hold(Today(),a.Action,a.CalmMode);
        state.History.Add(new(a.Started,DateTimeOffset.Now,a.GamesPlayed.Count==0?a.Game?.Name??"Manual":string.Join(" + ",a.GamesPlayed),a.Mode,a.BudgetSeconds/60,a.UsedSeconds/60,reason,a.FinishingReserveSeconds,a.FinishingUsedSeconds));
        state.Active=null;wasCharging=false;suppressedUntilLeave=true;peekUntil=transientUntil=TimeSpan.Zero;tray.Text="Windows Timer";overlay.Hide();Save(true);Refresh();if(!saveFailed)status.Text=reason;
    }
    private void ReleaseHold(){if(!Authorized())return;state.ReleaseHold();suppressedUntilLeave=false;blockedGame=null;endUntil=TimeSpan.Zero;overlay.Hide();Save();Refresh();status.Text=state.Left(Today())>0?"Next session allowed.":"Daily or weekly budget exhausted.";}
    private void Extend(){if(!Authorized()||state.Active is not {} a)return;double extra=Math.Min(300,Math.Max(0,state.Left(Today())-(a.BudgetSeconds-a.UsedSeconds)));a.BudgetSeconds+=extra;Save(true);status.Text=extra>0?"Extra time added within budget.":"No additional budget.";}
    private void TogglePause(){if(!Authorized()||state.Active is not {} a)return;a.Paused=!a.Paused;wasCharging=false;lastTick=Native.Now();Save();}
    private async void GameAction(string what)
    {
        if(!Authorized())return;
        var g=approvedGames.SelectedItem as GameRule;if(g==null)return;
        if(what=="Force terminate"&&MessageBox.Show(this,"Unsaved progress may be lost.","Windows Timer",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        if(Authorized())status.Text=await Task.Run(()=>GameDiscovery.Act(g,what));
    }
    private async void CheckUpdates(bool manual)
    {
        if(checkingUpdate||(manual&&!Authorized())||state.Active!=null||locked||string.IsNullOrEmpty(state.Hash))return;
        checkingUpdate=true;nextUpdateCheck=Native.Now()+TimeSpan.FromHours(6);
        try
        {
            var update=await Updater.DownloadAsync();
            if(update==null){if(manual)status.Text="No newer release.";return;}
            if(SessionRules.CanApplyUpdate(state.Active!=null,previousActivity!=null,locked)&&(manual?Authorized():state.AutoUpdate)&&Save())
            {
                Updater.Apply(update.Value.Path,update.Value.Hash);
                allowExit=true;Close();
            }
            else status.Text="Update staged; it will be checked again when idle.";
        }
        catch(Exception ex){if(manual)status.Text="Update unavailable: "+ex.Message;}
        finally{checkingUpdate=false;}
    }
    private async void Exit(){if(!Authorized()){ShowDashboard();if(!await UnlockAsync())return;}if(!Authorized())return;if(!Save())return;allowExit=true;Close();}
    private void Refresh()
    {
        UpdateSessionView();history.ItemsSource=state.History.OrderByDescending(x=>x.Started).Take(100).ToArray();RefreshBudget();
    }
    private void RefreshBudget()
    {
        var today=Today();var week=AppState.Monday(today);
        var dayStats=state.ActivityBetween(today,today);
        var weekStats=state.ActivityBetween(week,today);
        UpdateActivityView(dayStats,weekStats);
        UpdateBudgetView();
    }
    private static string Format(double sec){var n=(long)Math.Ceiling(Math.Max(0,sec));return n>=3600?$"{n/3600}:{n%3600/60:00}:{n%60:00}":$"{n/60:00}:{n%60:00}";}
}
