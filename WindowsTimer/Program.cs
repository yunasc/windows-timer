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
            app.DispatcherUnhandledException+=(_,e)=>{Log(e.Exception);e.Handled=true;};
            var dashboard=new Dashboard();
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

internal sealed class Dashboard : Window
{
    private readonly StateStore store;
    private readonly bool smokeMode;
    private readonly AppState state;
    private readonly TextBlock countdown = new() { FontSize=60, Foreground=Brushes.White, FontWeight=FontWeights.Light };
    private readonly TextBlock status = new() { TextWrapping=TextWrapping.Wrap, Foreground=Brushes.Gainsboro };
    private readonly TextBlock totals = new() { Foreground=Brushes.White, FontSize=16, TextWrapping=TextWrapping.Wrap };
    private readonly TextBlock activityStats = new() { Foreground=Brushes.Gainsboro, TextWrapping=TextWrapping.Wrap };
    private readonly TextBlock activityNow = new() { Foreground=Brushes.Gainsboro };
    private readonly TextBlock gameStats = new() { Foreground=Brushes.Gainsboro, TextWrapping=TextWrapping.Wrap };
    private readonly TextBlock auth = new() { Foreground=Brushes.Gainsboro };
    private readonly ProgressBar progress = new() { Height=9, Minimum=0, Maximum=1 };
    private readonly ComboBox games = new() { MinWidth=280, DisplayMemberPath="Name" };
    private readonly DataGrid history = new() { IsReadOnly=true, AutoGenerateColumns=false, Height=220, CanUserAddRows=false };
    private readonly StackPanel weekBars = new();
    private readonly StackPanel parentPanel = new();
    private readonly TextBox daily=new(), weekly=new(), duration=new();
    private readonly ComboBox mode=new(){ItemsSource=new[]{"Foreground game time","Manual timer"}};
    private readonly ComboBox action=new(){ItemsSource=new[]{"Warn only","Minimize","Close","Force terminate"}};
    private readonly CheckBox sound=new(){Content="Sound"}, pulse=new(){Content="Gentle pulse"}, auto=new(){Content="Auto-start approved games"}, login=new(){Content="Start with Windows"}, autoUpdate=new(){Content="Automatic updates"}, fullEnd=new(){Content="Full-screen end notice"}, trackActivity=new(){Content="Track entertainment"}, enforceLimits=new(){Content="Enforce limits"}, trackYouTube=new(){Content="Track YouTube (estimated)"}, youtubeBudget=new(){Content="YouTube shares budget"};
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

    internal Dashboard(StateStore? testStore=null,bool smoke=false)
    {
        smokeMode=smoke;store=testStore??new StateStore();state=store.Load();
        Title="Windows Timer"; Width=850; Height=820; MinWidth=650; MinHeight=550;
        Background=new SolidColorBrush(Color.FromRgb(25,29,36)); Foreground=Brushes.White;
        FontFamily=new FontFamily("Segoe UI"); FontSize=14;
        var root=new StackPanel{Margin=new Thickness(24)};
        Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        root.Children.Add(Row(new TextBlock{Text="Gaming session",FontSize=26,FontWeight=FontWeights.SemiBold},Button("Parent access",Unlock),auth));
        root.Children.Add(countdown); root.Children.Add(progress); root.Children.Add(status);
        root.Children.Add(Row(games,Button("Start",()=>Start(games.SelectedItem as GameRule)),Button("Finish early",()=>Finish("Finished early")),Button("To tray",Hide)));
        root.Children.Add(Heading("Time budget")); root.Children.Add(totals); root.Children.Add(weekBars); root.Children.Add(gameStats);
        root.Children.Add(Heading("Entertainment activity (including without timer)"));root.Children.Add(activityNow);root.Children.Add(activityStats);
        root.Children.Add(Heading("Recent sessions"));
        foreach(var (label,path) in new[]{("Started","Started"),("Game","Game"),("Played (min)","PlayedMinutes"),("Reason","Reason")})
            history.Columns.Add(new DataGridTextColumn{Header=label,Binding=new System.Windows.Data.Binding(path),Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
        root.Children.Add(history); root.Children.Add(parentPanel);
        parentPanel.Children.Add(Heading("Parent settings"));
        parentPanel.Children.Add(Row(new TextBlock{Text="Daily min"},daily,new TextBlock{Text="Weekly min"},weekly,new TextBlock{Text="Session min"},duration));
        foreach(var t in new[]{daily,weekly,duration}) t.Width=65;
        parentPanel.Children.Add(Row(mode,action,sound,pulse,auto,login,autoUpdate,fullEnd));
        parentPanel.Children.Add(Row(trackActivity,enforceLimits,trackYouTube,youtubeBudget));
        parentPanel.Children.Add(Row(Button("Add custom build folder (statistics)",AddFolder),Button("Manage build folders",ManageFolders)));
        parentPanel.Children.Add(Row(Button("Save settings",SaveSettings),Button("Change PIN",ChangePin),Button("Lock parent access",LockParent)));
        parentPanel.Children.Add(Row(Button("Discover games",Discover),Button("Browse executable",Browse),Button("Remove selected game",RemoveGame)));
        parentPanel.Children.Add(Row(Button("Allow next session",ReleaseHold),Button("Pause / resume",TogglePause),Button("+5 min (within budget)",Extend),Button("Minimize game",()=>GameAction("Minimize")),Button("Close game",()=>GameAction("Close")),Button("Force terminate",()=>GameAction("Force terminate")),Button("Exit app",Exit)));
        parentPanel.Children.Add(Row(Button("Check for updates",()=>CheckUpdates(true)),new TextBlock{Text="Version "+Updater.CurrentVersion.ToString(3)}));
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Open timer",null,(_,_)=>Dispatcher.Invoke(ShowDashboard));
        menu.Items.Add("Exit (parent)",null,(_,_)=>Dispatcher.Invoke(Exit));
        tray.ContextMenuStrip=menu;
        tray.DoubleClick+=(_,_)=>Dispatcher.Invoke(ShowDashboard);
        Closing+=(_,e)=>{if(!allowExit){e.Cancel=true;Hide();}};
        Closed+=(_,_)=>{timer.Stop();SystemEvents.SessionSwitch-=SessionSwitch;overlay.Close();tray.Dispose();};
        SystemEvents.SessionSwitch+=SessionSwitch;
        lastTick=lastSaved=Native.Now();lastWall=DateTimeOffset.UtcNow;
        SyncSettings(); LockParent(); Refresh();
        if(state.Active!=null) status.Text="Restored session. Time while the app was closed was not charged.";
        else status.Text="Select an approved game or wait for auto-start.";
        Loaded+=(_,_)=>{if(string.IsNullOrEmpty(state.Hash)) Unlock();};
        timer.Tick+=(_,_)=>{
            try{Tick();}
            catch(Exception e)
            {
                Program.Log(e);wasCharging=false;overtimeActive=false;previousActivity=null;cachedPid=0;cachedRule=null;
                status.Text="Monitoring error; retrying. See errors.log.";
                overlay.Hide();
            }
        };if(!smokeMode)timer.Start();
    }
    private static TextBlock Heading(string s)=>new(){Text=s,FontSize=20,Foreground=Brushes.White,Margin=new Thickness(0,16,0,6)};
    private static Button Button(string s,Action a){var b=new Button{Content=s,Padding=new Thickness(12,7,12,7)};b.Click+=(_,_)=>a();return b;}
    private static WrapPanel Row(params UIElement[] elements)
    {
        var p=new WrapPanel{Margin=new Thickness(0,8,0,0)};
        foreach(var e in elements){if(e is FrameworkElement f){f.Margin=new Thickness(0,0,8,5);f.VerticalAlignment=VerticalAlignment.Center;}p.Children.Add(e);}return p;
    }
    internal void ShowDashboard(){Show();WindowState=WindowState.Normal;Activate();}
    private bool Save(bool refreshBackup=false)
    {
        try {store.Save(state,refreshBackup);saveFailed=false;lastSaved=Native.Now();return true;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){saveFailed=true;status.Text="Storage failure: "+e.Message+". Session cannot safely continue.";overlay.Hide();return false;}
    }
    private bool Authorized()=>parentUnlocked && Native.Now()<authUntil;
    private void LockParent(){authEpoch++;parentUnlocked=false;parentPanel.Visibility=Visibility.Collapsed;auth.Text="Locked";SyncSettings();}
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
            parentUnlocked=true;authUntil=Native.Now()+TimeSpan.FromMinutes(5);parentPanel.Visibility=Visibility.Visible;auth.Text="Parent unlocked (5 min)";SyncSettings();return true;
        }
        catch(ArgumentException e){status.Text=e.Message;return false;}
        finally{authBusy=false;}
    }
    private string? PromptPin(string title)
    {
        var w=new Window{Title=title,Owner=this,Width=340,Height=160,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};
        var p=new StackPanel{Margin=new Thickness(16)};var box=new PasswordBox{MaxLength=12,FontSize=20};p.Children.Add(box);
        var b=new Button{Content="Continue",IsDefault=true,Margin=new Thickness(0,10,0,0)};b.Click+=(_,_)=>w.DialogResult=true;p.Children.Add(b);w.Content=p;w.Loaded+=(_,_)=>box.Focus();
        return w.ShowDialog()==true?box.Password:null;
    }
    private string? PromptText(string title,string initial="")
    {
        var w=new Window{Title=title,Owner=this,Width=550,Height=160,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var p=new StackPanel{Margin=new Thickness(16)};var box=new TextBox{Text=initial};p.Children.Add(box);
        var b=new Button{Content="Continue",IsDefault=true,Margin=new Thickness(0,10,0,0)};b.Click+=(_,_)=>w.DialogResult=true;p.Children.Add(b);w.Content=p;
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
        mode.SelectedItem=state.Mode;action.SelectedItem=state.Action;sound.IsChecked=state.Sound;pulse.IsChecked=state.Pulse;auto.IsChecked=state.AutoStart;login.IsChecked=state.LaunchAtLogin;autoUpdate.IsChecked=state.AutoUpdate;fullEnd.IsChecked=state.FullScreenEnd;trackActivity.IsChecked=state.TrackActivity;enforceLimits.IsChecked=state.EnforceLimits;trackYouTube.IsChecked=state.TrackYouTube;youtubeBudget.IsChecked=state.YouTubeBudget;
        var selected=games.SelectedItem as GameRule;games.ItemsSource=state.Games.ToArray();games.SelectedItem=selected??state.Games.FirstOrDefault();
        if(games.SelectedIndex<0&&state.Games.Count>0)games.SelectedIndex=0;
    }
    private void SaveSettings()
    {
        if(!Authorized())return;
        if(!int.TryParse(daily.Text,out int d)||!int.TryParse(weekly.Text,out int w)||!int.TryParse(duration.Text,out int s)||d<1||d>1440||w<1||w>10080||s<1||s>720){status.Text="Invalid limits.";return;}
        if((string)action.SelectedItem=="Force terminate"&&MessageBox.Show(this,"Force termination can lose progress. Enable?","Windows Timer",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        if(!Authorized())return;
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
        status.Text="Scanning installed shortcuts, registry and running windows...";
        GameRule[] candidates;
        try{candidates=await Task.Run(()=>GameDiscovery.Running().Concat(GameDiscovery.Installed()).DistinctBy(x=>(x.Path.ToUpperInvariant(),x.JavaArgument,x.AppId)).OrderBy(x=>x.Name).ToArray());}
        catch(Exception ex){status.Text="Discovery failed: "+ex.Message;return;}
        if(!Authorized())return;
        var w=new Window{Title="Game candidates — verify actual game, not launcher",Owner=this,Width=780,Height=520,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var p=new DockPanel{Margin=new Thickness(12)};
        var list=new ListBox{ItemsSource=candidates.Select(x=>x.Name+"  |  "+(x.AppId??x.Path)+(x.JavaArgument==null?"":"  |  "+x.JavaArgument)).ToArray()};
        var b=new Button{Content="Approve selected candidate",Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(b,Dock.Bottom);p.Children.Add(b);p.Children.Add(list);w.Content=p;b.Click+=(_,_)=>{if(list.SelectedIndex>=0)w.DialogResult=true;};
        if(w.ShowDialog()==true&&Authorized())Approve(candidates[list.SelectedIndex]);
    }
    private void Browse(){if(!Authorized())return;var d=new OpenFileDialog{Filter="Executable (*.exe)|*.exe"};if(d.ShowDialog(this)==true&&Authorized())Approve(new(GameDiscovery.DisplayName(d.FileName,""),d.FileName));}
    private void Approve(GameRule candidate)
    {
        var name=PromptText("Display name",candidate.Name);if(string.IsNullOrWhiteSpace(name)||!Authorized())return;
        string? marker=null;
        if(candidate.AppId==null&&GameDiscovery.IsJava(candidate.Path))
        {
            marker=PromptText("Java: exact unique main class or JAR argument (no tokens)",candidate.JavaArgument??"");
            if(string.IsNullOrWhiteSpace(marker)||!Authorized())return;
            if(marker.StartsWith("-")||marker.Length<5||!(marker.EndsWith(".jar",StringComparison.OrdinalIgnoreCase)||marker.Contains('.'))){status.Text="Choose a distinctive class name or JAR argument.";return;}
        }
        state.Games.Add(new(name,candidate.Path,marker,candidate.AppId));cachedPid=0;Save();SyncSettings();
    }
    private void RemoveGame(){if(!Authorized()||games.SelectedItem is not GameRule g)return;if(state.Active?.Game==g){status.Text="Finish active session first.";return;}state.Games.Remove(g);cachedPid=0;Save();SyncSettings();}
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
        var w=new Window{Title="Custom game build folders — select to remove",Owner=this,Width=650,Height=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new DockPanel{Margin=new Thickness(12)};
        var list=new ListBox{ItemsSource=state.ActivityFolders.Select(x=>x.Name+" | "+x.Path).ToArray()};
        var button=new Button{Content="Remove selected",Margin=new Thickness(0,8,0,0)};
        DockPanel.SetDock(button,Dock.Bottom);panel.Children.Add(button);panel.Children.Add(list);w.Content=panel;
        button.Click+=(_,_)=>{if(list.SelectedIndex>=0)w.DialogResult=true;};
        if(w.ShowDialog()==true&&Authorized()){state.ActivityFolders.RemoveAt(list.SelectedIndex);Save();}
    }
    private static DateOnly Today()=>DateOnly.FromDateTime(DateTime.Now);
    private void Start(GameRule? g)
    {
        if(saveFailed||string.IsNullOrEmpty(state.Hash)||state.Active!=null||!state.EnforceLimits)return;
        if(g==null&&(state.Mode!="Manual timer"||state.Action!="Warn only")){status.Text="Choose an approved game.";return;}
        if(g!=null&&!state.Games.Contains(g)&&!(g==ActivityTracker.VideoRule&&state.YouTubeBudget))return;
        if(!state.MayStart(Today())){status.Text=state.Held(Today())?"Session finished. Ask a parent to allow the next session.":"Daily or weekly budget exhausted.";return;}
        double seconds=Math.Min(state.SessionMinutes*60,state.Left(Today()));
        if(seconds<=0){status.Text="Daily or weekly budget exhausted.";return;}
        state.Active=new(){Started=DateTimeOffset.Now,Game=g,BudgetSeconds=seconds,Mode=state.Mode,Action=state.Action};
        lastTick=Native.Now();lastWall=DateTimeOffset.UtcNow;wasCharging=false;transient="";endUntil=TimeSpan.Zero;
        if(!Save())return;Refresh();status.Text="Session started.";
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
            minecraftJava=args?.Any(x=>x=="net.minecraft.client.main.Main"||x=="net.fabricmc.loader.impl.launch.knot.KnotClient"||x=="net.fabricmc.loader.launch.knot.KnotClient")==true;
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
        activityNow.Text=activity==null?"No entertainment in foreground":activity.Category+" · "+activity.Name;
        if(activityDirty&&now-lastSaved>=TimeSpan.FromSeconds(10)){if(Save())activityDirty=false;RefreshBudget();}
        if(state.AutoUpdate&&activity==null&&state.Active==null&&!checkingUpdate&&now>=nextUpdateCheck)CheckUpdates(false);
        if(!state.EnforceLimits){overlay.Hide();wasCharging=false;overtimeActive=false;return;}
        if(fg==null&&state.YouTubeBudget&&activity?.Category=="Video")fg=ActivityTracker.VideoRule;
        if(fg!=previousForeground){suppressedUntilLeave=false;blockedGame=null;blockedWindow=IntPtr.Zero;overtimeActive=false;previousForeground=fg;}
        var day=Today();
        if(state.Active==null)
        {
            bool overtime=fg!=null&&(state.Left(day)<=0||state.Held(day)||suppressedUntilLeave);
            if(overtime&&fg!=null)
            {
                if(overtimeActive&&delta<=2)state.Record(day,fg.Name,delta,true);
                overtimeActive=true;
                bool changed=blockedGame!=fg||blockedDay!=day||blockedWindow!=hwnd;
                if(changed)
                {
                    blockedGame=fg;blockedDay=day;blockedWindow=hwnd;
                    Notify("Gaming time used up.");
                }
                string blockedAction=state.Held(day)?state.SessionHoldAction??state.Action:state.Action;
                if((changed||now-lastBlockAttempt>=TimeSpan.FromSeconds(5))&&blockedAction!="Warn only"&&fg!=ActivityTracker.VideoRule)
                {
                    lastBlockAttempt=now;
                    status.Text=GameDiscovery.ActForeground(fg,blockedAction,hwnd);
                }
                if(now-lastSaved>=TimeSpan.FromSeconds(2)){Save();RefreshBudget();}
                if(Native.GetForegroundWindow()==hwnd)
                    overlay.Render(Native.ScreenFor(hwnd),"Gaming time is up\nAsk a parent for another session",true,true,false,now,state.FullScreenEnd&&blockedAction!="Warn only");
                else overlay.Hide();
                return;
            }
            overtimeActive=false;
            if(endUntil>now&&fg!=null){overlay.Render(Native.ScreenFor(hwnd),"Session finished. Thanks for playing!",false,false,false,now,state.FullScreenEnd);return;}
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
        countdown.Text=Format(left);progress.Value=Math.Clamp(a.UsedSeconds/a.BudgetSeconds,0,1);tray.Text="Windows Timer · "+countdown.Text;
        if(left<=0.001)
        {
            var g=fg??a.Game;var policy=a.Action;state.Hold(day,policy);Finish("Expired: "+policy);
            Notify("Time is up. Thanks for playing.");
            if(fg!=null&&state.FullScreenEnd)overlay.Render(Native.ScreenFor(hwnd),"Time is up. Thanks for playing!",false,false,false,now,true);
            if(fg!=null&&fg!=ActivityTracker.VideoRule&&policy!="Warn only"){lastBlockAttempt=now;status.Text=GameDiscovery.ActForeground(fg,policy,hwnd);}
            endUntil=now+TimeSpan.FromSeconds(5);blockedGame=g;blockedDay=day;blockedWindow=hwnd;return;
        }
        string warning=SessionRules.Crossed(before,left,a.BudgetSeconds) switch
        {
            Warning.TenSeconds=>"Time is almost up",Warning.OneMinute=>"Save your progress",Warning.FiveMinutes=>"Finish your match",
            Warning.TenMinutes=>"Plan your last match",Warning.Half=>"Half of your session remains",_=>""
        };
        if(warning!=""){Notify(warning);transient=warning;transientUntil=now+TimeSpan.FromSeconds(5);}
        status.Text=a.Paused?"Paused by parent":charging?"Counting play time · "+gameName:"Waiting for an approved game";
        var stage=SessionRules.Stage(left);bool edge=stage!=OverlayStage.None;
        if(charging&&(edge||now<transientUntil))overlay.Render(Native.ScreenFor(hwnd),edge?Format(left)+(left<=60?" · Save progress":" · Finish your match"):transient,edge,stage is OverlayStage.Red or OverlayStage.Final,state.Pulse&&stage==OverlayStage.Final,now);
        else overlay.Hide();
        if(now-lastSaved>=TimeSpan.FromSeconds(2)){Save();RefreshBudget();}
    }
    internal void RunSessionSmoke(GameRule rule,IntPtr gameWindow,IntPtr unrelatedWindow,Action<bool,string> check)
    {
        if(!smokeMode)throw new InvalidOperationException("Smoke mode required.");
        try
        {
            Show();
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
        }
        finally{allowExit=true;Close();}
    }
    private void SessionSwitch(object sender,SessionSwitchEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(()=>{
            if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionLogoff or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect){locked=true;wasCharging=false;previousActivity=null;LockParent();overlay.Hide();Save();}
            else if(e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect){locked=false;wasCharging=false;lastTick=Native.Now();lastWall=DateTimeOffset.UtcNow;}
        }));
    }
    private void Notify(string msg){if(state.Sound)System.Media.SystemSounds.Asterisk.Play();tray.ShowBalloonTip(3000,"Windows Timer",msg,Forms.ToolTipIcon.Info);}
    private void Finish(string reason)
    {
        if(state.Active is not {} a)return;
        if(reason=="Finished early"&&state.EnforceLimits)state.Hold(Today(),a.Action);
        state.History.Add(new(a.Started,DateTimeOffset.Now,a.GamesPlayed.Count==0?a.Game?.Name??"Manual":string.Join(" + ",a.GamesPlayed),a.Mode,a.BudgetSeconds/60,a.UsedSeconds/60,reason));
        state.Active=null;wasCharging=false;suppressedUntilLeave=true;overlay.Hide();Save();Refresh();status.Text=reason;
    }
    private void ReleaseHold(){if(!Authorized())return;state.ReleaseHold();suppressedUntilLeave=false;blockedGame=null;endUntil=TimeSpan.Zero;overlay.Hide();Save();Refresh();status.Text=state.Left(Today())>0?"Next session allowed.":"Daily or weekly budget exhausted.";}
    private void Extend(){if(!Authorized()||state.Active is not {} a)return;double extra=Math.Min(300,Math.Max(0,state.Left(Today())-(a.BudgetSeconds-a.UsedSeconds)));a.BudgetSeconds+=extra;Save();status.Text=extra>0?"Extra time added within budget.":"No additional budget.";}
    private void TogglePause(){if(!Authorized()||state.Active is not {} a)return;a.Paused=!a.Paused;wasCharging=false;lastTick=Native.Now();Save();}
    private async void GameAction(string what)
    {
        if(!Authorized())return;
        var g=state.Active?.Game??games.SelectedItem as GameRule;if(g==null)return;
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
        var a=state.Active;countdown.Text=a==null?"—":Format(Math.Min(a.BudgetSeconds-a.UsedSeconds,state.Left(Today())));history.ItemsSource=state.History.OrderByDescending(x=>x.Started).Take(100).ToArray();RefreshBudget();
    }
    private void RefreshBudget()
    {
        var today=Today();var week=AppState.Monday(today);
        var dayStats=state.ActivityBetween(today,today);
        var weekStats=state.ActivityBetween(week,today);
        activityStats.Text="Today: "+Format(dayStats.Values.Sum())+"  |  This week: "+Format(weekStats.Values.Sum())+"\n"+
            string.Join("\n",weekStats.OrderByDescending(x=>x.Value).Select(x=>x.Key+"  ·  "+Format(x.Value)));
        RefreshBudgetCore();
    }
    private void RefreshBudgetCore()
    {
        var day=Today();double used=state.BudgetUsed(day),week=state.WeekUsed(day);
        totals.Text=$"Today  {Format(used)} / {state.DailyMinutes} min   •   Week  {Format(week)} / {state.WeeklyMinutes} min   •   Available  {Format(state.Left(day))}   •   Overtime today  {Format(state.OvertimeDays.GetValueOrDefault(AppState.Key(day)))}";
        weekBars.Children.Clear();
        for(int i=0;i<7;i++){var date=AppState.Monday(day).AddDays(i);var value=state.BudgetUsed(date);weekBars.Children.Add(Row(new TextBlock{Text=date.ToString("ddd"),Width=42},new ProgressBar{Width=240,Height=9,Maximum=Math.Max(1,state.DailyMinutes*60),Value=Math.Min(value,state.DailyMinutes*60)},new TextBlock{Text=Format(value),Foreground=Brushes.Gainsboro}));}
        gameStats.Text="All-time by game: "+string.Join("   ·   ",state.PerGame.OrderByDescending(x=>x.Value).Take(8).Select(x=>x.Key+" "+Format(x.Value)));
    }
    private static string Format(double sec){var n=(long)Math.Ceiling(Math.Max(0,sec));return $"{n/60:00}:{n%60:00}";}
}
