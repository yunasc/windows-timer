using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using WindowsTimer.Core;

namespace WindowsTimer;

internal sealed partial class Dashboard
{
    private static readonly Brush Ink=Paint("#20252B"), Muted=Paint("#59636E"), Accent=Paint("#245F8D"), Line=Paint("#D6DCE2"), Paper=Paint("#FFFFFF"), Canvas=Paint("#F4F6F8"), WarningInk=Paint("#9A5500"), DangerInk=Paint("#A12424");
    private readonly TextBlock sessionLabel=new(),sessionDetail=new(),dayValue=new(),weekValue=new(),dayUsed=new(),weekUsed=new(),overtimeValue=new(),activityDay=new(),activityWeek=new(),gameDetails=new();
    private readonly ProgressBar dayProgress=new(){Height=5},weekProgress=new(){Height=5};
    private readonly ListBox approvedGames=new(){DisplayMemberPath="Name",MinHeight=140,MaxHeight=280};
    private readonly StackPanel activityRows=new(),gameRows=new(),gamesPanel=new();
    private readonly Border gamesGate=new(),settingsGate=new();
    private readonly Grid pageHost=new();
    private readonly List<Button> navigation=new();
    private readonly List<ScrollViewer> pages=new();
    private readonly List<(TextBlock Day,ProgressBar Bar,TextBlock Value)> weekVisuals=new();
    private Button startButton=null!,finishButton=null!,parentButton=null!;
    private static Brush Paint(string hex){var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;b.Freeze();return b;}
    private static TextBlock Label(string text,double size=14,Brush? color=null,bool bold=false)=>new(){Text=text,FontSize=size,Foreground=color??Ink,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap};
    private static TextBlock Note(string s)=>Label(s,12,Muted);
    private static TextBlock Heading(string s)=>new(){Text=s,FontSize=17,FontWeight=FontWeights.SemiBold,Foreground=Ink,Margin=new Thickness(0,0,0,10)};
    private static Button Button(string s,Action a,bool primary=false)
    {
        var b=new Button{Content=s};
        if(primary)b.SetResourceReference(StyleProperty,"PrimaryButton");
        b.Click+=(_,_)=>a();return b;
    }
    private static WrapPanel Row(params UIElement[] elements)
    {
        var p=new WrapPanel{Margin=new Thickness(0,9,0,0)};
        foreach(var e in elements){if(e is FrameworkElement f){f.Margin=new Thickness(0,0,8,5);f.VerticalAlignment=VerticalAlignment.Center;}p.Children.Add(e);}return p;
    }
    private static StackPanel Stack(params UIElement[] items){var p=new StackPanel();foreach(var item in items)p.Children.Add(item);return p;}
    private static Border Section(UIElement content)=>new(){Child=content,Background=Paper,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(18),Margin=new Thickness(0,0,0,14)};
    private static Grid Pair(UIElement left,UIElement right)
    {
        var g=new Grid();g.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});g.ColumnDefinitions.Add(new(){Width=new GridLength(18)});g.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});g.Children.Add(left);Grid.SetColumn(right,2);g.Children.Add(right);return g;
    }
    private static StackPanel Field(string title,Control control)
    {
        var caption=Label(title,13,Ink,true);caption.Margin=new Thickness(0,0,0,6);control.Margin=new Thickness(0,0,0,4);control.HorizontalAlignment=HorizontalAlignment.Stretch;
        var p=Stack(caption,control);p.Margin=new Thickness(0,0,0,12);return p;
    }
    private static void ValueStyle(TextBlock text,double size=28){text.FontSize=size;text.FontWeight=FontWeights.SemiBold;text.Foreground=Ink;}
    private void BuildView()
    {
        Title="Windows Timer";Width=820;Height=690;MinWidth=720;MinHeight=520;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=Canvas;Foreground=Ink;FontFamily=new FontFamily("Segoe UI");FontSize=14;UseLayoutRounding=true;
        Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/WindowsTimer;component/DesktopTheme.xaml",UriKind.Relative)});
        var shell=new DockPanel{LastChildFill=true};Content=shell;
        var header=new Grid{Margin=new Thickness(24,18,24,16)};
        header.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        header.Children.Add(Stack(Label("Windows Timer",23,Ink,true),Note("Gaming time & activity")));
        parentButton=Button("Parent access",()=>{if(Authorized())LockParent();else Unlock();});
        auth.Foreground=Muted;auth.FontSize=12;auth.VerticalAlignment=VerticalAlignment.Center;
        var parentArea=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};parentArea.Children.Add(auth);parentButton.Margin=new Thickness(12,0,0,0);parentArea.Children.Add(parentButton);Grid.SetColumn(parentArea,1);header.Children.Add(parentArea);
        DockPanel.SetDock(header,Dock.Top);shell.Children.Add(header);
        var tabs=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(24,0,24,0)};
        foreach(var name in new[]{"Timer","Activity","Games","Settings"})
        {
            int index=navigation.Count;var tab=Button(name,()=>ShowPage(index));tab.SetResourceReference(StyleProperty,"TabButton");tab.Margin=new Thickness(0,0,4,0);navigation.Add(tab);tabs.Children.Add(tab);
        }
        var tabBorder=new Border{Child=tabs,Background=Paper,BorderBrush=Line,BorderThickness=new Thickness(0,1,0,1)};
        DockPanel.SetDock(tabBorder,Dock.Top);shell.Children.Add(tabBorder);
        var footer=new Grid{Margin=new Thickness(24,9,24,9)};
        footer.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});footer.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        status.VerticalAlignment=VerticalAlignment.Center;status.FontSize=12;footer.Children.Add(status);
        var hide=Button("Hide to tray",Hide);hide.MinHeight=28;hide.Padding=new Thickness(10,4,10,4);hide.Margin=new Thickness(12,0,0,0);Grid.SetColumn(hide,1);footer.Children.Add(hide);
        var footerBorder=new Border{Child=footer,Background=Paper,BorderBrush=Line,BorderThickness=new Thickness(0,1,0,0)};
        DockPanel.SetDock(footerBorder,Dock.Bottom);shell.Children.Add(footerBorder);shell.Children.Add(pageHost);
        AddPage(BuildTimerPage());AddPage(BuildActivityPage());AddPage(BuildGamesPage());AddPage(BuildSettingsPage());ShowPage(0);
    }
    private void AddPage(UIElement content)
    {
        var scroll=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(24,20,24,8),Visibility=Visibility.Collapsed};
        pages.Add(scroll);pageHost.Children.Add(scroll);
    }
    private void ShowPage(int index)
    {
        for(int i=0;i<pages.Count;i++){pages[i].Visibility=i==index?Visibility.Visible:Visibility.Collapsed;navigation[i].SetResourceReference(StyleProperty,i==index?"ActiveTabButton":"TabButton");}
        UpdateParentView();
    }
    private void UpdateParentView()
    {
        bool open=Authorized();
        auth.Text=open?"Unlocked":"Locked";parentButton.Content=open?"Lock settings":"Parent access";
        parentPanel.Visibility=open?Visibility.Visible:Visibility.Collapsed;gamesPanel.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        gamesGate.Visibility=open?Visibility.Collapsed:Visibility.Visible;settingsGate.Visibility=open?Visibility.Collapsed:Visibility.Visible;
    }
    private UIElement BuildTimerPage()
    {
        sessionLabel.FontSize=12;sessionLabel.FontWeight=FontWeights.SemiBold;sessionLabel.Foreground=Muted;
        sessionDetail.Foreground=Muted;sessionDetail.FontSize=13;sessionDetail.TextWrapping=TextWrapping.Wrap;
        countdown.Margin=new Thickness(0,2,0,0);sessionDetail.Margin=new Thickness(0,0,0,15);
        startButton=Button("Start session",()=>Start(games.SelectedItem as GameRule),true);
        finishButton=Button("Finish early",()=>Finish("Finished early"));
        games.SelectionChanged+=(_,_)=>UpdateSessionView();
        progress.Margin=new Thickness(0,0,0,16);
        var timerBody=Stack(sessionLabel,countdown,sessionDetail,progress,Field("Game",games),Row(startButton,finishButton));
        var today=BudgetColumn("Today",dayValue,dayUsed,dayProgress);var week=BudgetColumn("This week",weekValue,weekUsed,weekProgress);
        overtimeValue.Foreground=Muted;overtimeValue.FontSize=12;overtimeValue.Margin=new Thickness(0,15,0,0);
        return Stack(Section(timerBody),Section(Stack(Heading("Time remaining"),Pair(today,week),overtimeValue)));
    }
    private static UIElement BudgetColumn(string label,TextBlock value,TextBlock used,ProgressBar bar)
    {
        ValueStyle(value,27);used.FontSize=12;used.Foreground=Muted;bar.Margin=new Thickness(0,9,0,6);
        return Stack(Note(label),value,bar,used);
    }
    private UIElement BuildActivityPage()
    {
        ValueStyle(activityDay,24);ValueStyle(activityWeek,24);
        activityNow.TextWrapping=TextWrapping.Wrap;activityNow.Margin=new Thickness(0,10,0,0);
        for(int i=0;i<7;i++)
        {
            var day=Label("",13);var bar=new ProgressBar{Height=7,VerticalAlignment=VerticalAlignment.Center};var value=Label("",12,Muted);value.TextAlignment=TextAlignment.Right;
            var grid=new Grid{Margin=new Thickness(0,0,0,9)};grid.ColumnDefinitions.Add(new(){Width=new GridLength(52)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(70)});grid.Children.Add(day);Grid.SetColumn(bar,1);grid.Children.Add(bar);Grid.SetColumn(value,2);grid.Children.Add(value);weekBars.Children.Add(grid);weekVisuals.Add((day,bar,value));
        }
        foreach(var (label,path,width) in new[]{("Started","Started",1.3),("Game","Game",1.6),("Minutes","PlayedMinutes",0.7),("Result","Reason",1.5)})
        {
            var binding=new Binding(path);if(path=="Started")binding.StringFormat="dd MMM HH:mm";if(path=="PlayedMinutes")binding.StringFormat="F1";
            history.Columns.Add(new DataGridTextColumn{Header=label,Binding=binding,Width=new DataGridLength(width,DataGridLengthUnitType.Star)});
        }
        history.HeadersVisibility=DataGridHeadersVisibility.Column;history.SelectionMode=DataGridSelectionMode.Single;
        return Stack(Section(Stack(Heading("Entertainment"),Pair(Stack(Note("Today"),activityDay),Stack(Note("This week"),activityWeek)),activityNow)),
            Section(Stack(Heading("Activity by app · this week"),activityRows)),
            Section(Stack(Heading("Controlled play time · this week"),weekBars)),
            Section(Stack(Heading("All-time play by game"),gameRows)),
            Section(Stack(Heading("Session history"),history)));
    }
    private UIElement Gate(Border gate,string detail)
    {
        var unlock=Button("Unlock with parent PIN",Unlock,true);unlock.HorizontalAlignment=HorizontalAlignment.Left;unlock.Margin=new Thickness(0,14,0,0);
        gate.Background=Paper;gate.BorderBrush=Line;gate.BorderThickness=new Thickness(1);gate.Padding=new Thickness(22);gate.CornerRadius=new CornerRadius(5);
        gate.Child=Stack(Heading("Parent access required"),Note(detail),unlock);return gate;
    }
    private UIElement BuildGamesPage()
    {
        gamesPanel.Children.Add(Section(Stack(Heading("Approved games"),Note("Only approved games count toward enforced sessions. Add a running or installed game, or browse to its executable."),Row(Button("Find games…",Discover,true),Button("Browse…",Browse)),approvedGames)));
        approvedGames.Margin=new Thickness(0,9,0,0);approvedGames.SelectionChanged+=(_,_)=>RefreshGameDetails();
        gameDetails.Foreground=Muted;gameDetails.FontSize=12;gameDetails.TextWrapping=TextWrapping.Wrap;gameDetails.Margin=new Thickness(0,0,0,8);
        gamesPanel.Children.Add(Section(Stack(Heading("Selected game"),gameDetails,Row(Button("Remove",RemoveGame),Button("Minimize",()=>GameAction("Minimize")),Button("Close",()=>GameAction("Close")),Button("Force terminate",()=>GameAction("Force terminate"))))));
        gamesPanel.Children.Add(Section(Stack(Heading("Custom build folders"),Note("Group development builds under one name for activity statistics."),Row(Button("Add folder…",AddFolder),Button("Manage folders…",ManageFolders)))));
        return Stack(Gate(gamesGate,"Game registration and process controls are protected by the parent PIN."),gamesPanel);
    }
    private UIElement BuildSettingsPage()
    {
        daily.MinWidth=84;weekly.MinWidth=84;duration.MinWidth=84;
        var limitFields=new Grid();for(int i=0;i<3;i++)limitFields.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        var fields=new[]{Field("Daily limit (min)",daily),Field("Weekly limit (min)",weekly),Field("Session limit (min)",duration)};
        for(int i=0;i<3;i++){fields[i].Margin=new Thickness(0,0,i==2?0:12,8);Grid.SetColumn(fields[i],i);limitFields.Children.Add(fields[i]);}
        parentPanel.Children.Add(Row(Button("Save settings",SaveSettings,true),Button("Change PIN…",ChangePin),Button("Lock settings",LockParent)));
        parentPanel.Children.Add(Section(Stack(Heading("Limits"),enforceLimits,limitFields,Field("Count time",mode),Field("When time runs out",action),auto)));
        parentPanel.Children.Add(Section(Stack(Heading("Warnings"),sound,pulse,fullEnd)));
        parentPanel.Children.Add(Section(Stack(Heading("Activity tracking"),trackActivity,trackYouTube,youtubeBudget)));
        parentPanel.Children.Add(Section(Stack(Heading("Current session"),Note("A parent can allow the next session or extend within the remaining daily and weekly budget."),Row(Button("Allow next session",ReleaseHold),Button("Pause / resume",TogglePause),Button("Add 5 min",Extend)))));
        parentPanel.Children.Add(Section(Stack(Heading("Application"),login,autoUpdate,Note("Version "+Updater.CurrentVersion.ToString(3)),Row(Button("Check for updates",()=>CheckUpdates(true)),Button("Exit app",Exit)))));
        return Stack(Gate(settingsGate,"Limits, warnings, startup and update settings are protected."),parentPanel);
    }
    private void RefreshGameDetails()
    {
        if(approvedGames.SelectedItem is GameRule rule)gameDetails.Text=rule.Name+"\n"+(rule.AppId??rule.Path)+(rule.JavaArgument==null?"":"\n"+rule.JavaArgument);
        else gameDetails.Text="No game selected.";
    }
    private void UpdateSessionView(bool? charging=null)
    {
        if(startButton==null)return;
        var a=state.Active;var day=Today();bool held=state.Held(day)||state.Left(day)<=0;
        bool ready=state.EnforceLimits&&!held&&!saveFailed&&!string.IsNullOrEmpty(state.Hash);
        var game=games.SelectedItem as GameRule;
        startButton.IsEnabled=a==null&&ready&&(game!=null||state.Mode=="Manual timer"&&state.Action=="Warn only");
        finishButton.IsEnabled=a!=null;games.IsEnabled=a==null;
        double remaining=a==null?Math.Min(state.SessionMinutes*60,state.Left(day)):SessionRules.EffectiveRemaining(a.BudgetSeconds,a.UsedSeconds,state.Left(day));
        countdown.Text=!state.EnforceLimits?"—":a==null&&held?"00:00":Format(remaining);
        progress.Value=a==null?0:Math.Clamp(a.UsedSeconds/a.BudgetSeconds,0,1);
        countdown.Foreground=a!=null&&remaining<=60?DangerInk:a!=null&&remaining<=300?WarningInk:Ink;
        sessionLabel.Text=!state.EnforceLimits?"TRACKING ONLY":a!=null?(a.Paused?"PAUSED":charging==true?"IN SESSION":"SESSION"):held?"SESSION COMPLETE":"READY";
        if(!state.EnforceLimits)sessionDetail.Text="Limits are disabled. Activity can still be recorded.";
        else if(a!=null)sessionDetail.Text=a.Paused?"Paused by parent":charging==true?"Counting play time":"Waiting for an approved game";
        else if(held)sessionDetail.Text="Ask a parent to allow another session.";
        else if(string.IsNullOrEmpty(state.Hash))sessionDetail.Text="Set up parent access to begin.";
        else if(game==null&&state.Mode!="Manual timer")sessionDetail.Text="A parent needs to add an approved game first.";
        else sessionDetail.Text=state.AutoStart?"Starts automatically when an approved game is active.":"Select a game and start a session.";
    }
    private static void PopulateRows(StackPanel panel,IEnumerable<KeyValuePair<string,double>> data,string empty)
    {
        panel.Children.Clear();var items=data.OrderByDescending(x=>x.Value).Take(30).ToArray();
        if(items.Length==0){panel.Children.Add(Note(empty));return;}
        foreach(var item in items)
        {
            var row=new Grid{Margin=new Thickness(0,4,0,4)};row.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
            var name=Label(item.Key,13);name.Margin=new Thickness(0,0,12,0);row.Children.Add(name);var value=Label(Format(item.Value),13,Muted,true);Grid.SetColumn(value,1);row.Children.Add(value);panel.Children.Add(row);
        }
    }
    private void UpdateActivityView(Dictionary<string,double> day,Dictionary<string,double> week)
    {
        activityDay.Text=Format(day.Values.Sum());activityWeek.Text=Format(week.Values.Sum());
        PopulateRows(activityRows,week,"No entertainment recorded this week.");
    }
    private void UpdateBudgetView()
    {
        var day=Today();double used=state.BudgetUsed(day),week=state.WeekUsed(day);
        double d=state.DailyMinutes*60,w=state.WeeklyMinutes*60;
        dayValue.Text=Format(Math.Max(0,d-used));weekValue.Text=Format(Math.Max(0,w-week));
        dayUsed.Text=Format(used)+" used of "+state.DailyMinutes+" min";weekUsed.Text=Format(week)+" used of "+state.WeeklyMinutes+" min";
        dayProgress.Maximum=Math.Max(1,d);dayProgress.Value=Math.Clamp(used,0,dayProgress.Maximum);
        weekProgress.Maximum=Math.Max(1,w);weekProgress.Value=Math.Clamp(week,0,weekProgress.Maximum);
        overtimeValue.Text="Available now: "+Format(state.Left(day))+"     ·     Overtime today: "+Format(state.OvertimeDays.GetValueOrDefault(AppState.Key(day)));
        for(int i=0;i<weekVisuals.Count;i++)
        {
            var date=AppState.Monday(day).AddDays(i);var v=weekVisuals[i];double seconds=state.BudgetUsed(date);
            v.Day.Text=date.ToString("ddd");v.Day.FontWeight=date==day?FontWeights.SemiBold:FontWeights.Normal;v.Bar.Maximum=Math.Max(1,d);v.Bar.Value=Math.Clamp(seconds,0,v.Bar.Maximum);v.Value.Text=Format(seconds);
        }
        PopulateRows(gameRows,state.PerGame,"No controlled game sessions recorded.");
        UpdateSessionView(wasCharging);
    }
    private Window Dialog(string title,double width,double height,bool resizable=false)
    {
        var w=new Window{Title=title,Owner=this,Width=width,Height=height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=resizable?ResizeMode.CanResize:ResizeMode.NoResize,Background=Canvas,Foreground=Ink,FontFamily=FontFamily,FontSize=14,ShowInTaskbar=false};
        w.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/WindowsTimer;component/DesktopTheme.xaml",UriKind.Relative)});return w;
    }
    private static UIElement DialogActions(Window w,string text)
    {
        var accept=Button(text,()=>w.DialogResult=true,true);accept.IsDefault=true;var cancel=Button("Cancel",()=>w.DialogResult=false);cancel.IsCancel=true;
        var row=Row(accept,cancel);row.HorizontalAlignment=HorizontalAlignment.Right;return row;
    }
    private void CapturePreview(string? directory,string name)
    {
        if(directory==null)return;
        UpdateLayout();
        var visual=(FrameworkElement)Content;
        var width=(int)Math.Ceiling(visual.ActualWidth);var height=(int)Math.Ceiling(visual.ActualHeight);
        if(width<=0||height<=0)throw new InvalidOperationException("Empty UI preview.");
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        System.IO.Directory.CreateDirectory(directory);
        using var output=System.IO.File.Create(System.IO.Path.Combine(directory,name+".png"));encoder.Save(output);
    }
    private void RunViewSmoke(Action<bool,string> check,string? previewDirectory)
    {
        check(pages.Count==4&&pages[0].Visibility==Visibility.Visible&&startButton.IsEnabled,"timer page ready");
        CapturePreview(previewDirectory,"01-timer");
        ShowPage(1);check(pages[1].Visibility==Visibility.Visible&&pages[0].Visibility==Visibility.Collapsed,"activity navigation");
        CapturePreview(previewDirectory,"02-activity");
        ShowPage(2);check(gamesGate.Visibility==Visibility.Visible&&gamesPanel.Visibility==Visibility.Collapsed,"games PIN gate");
        ShowPage(3);check(settingsGate.Visibility==Visibility.Visible&&parentPanel.Visibility==Visibility.Collapsed,"settings PIN gate");
        parentUnlocked=true;authUntil=Native.Now()+TimeSpan.FromMinutes(5);UpdateParentView();
        check(parentPanel.Visibility==Visibility.Visible&&gamesPanel.Visibility==Visibility.Visible,"parent pages unlocked");
        ShowPage(2);CapturePreview(previewDirectory,"03-games");ShowPage(3);CapturePreview(previewDirectory,"04-settings");
        LockParent();check(parentPanel.Visibility==Visibility.Collapsed&&gamesPanel.Visibility==Visibility.Collapsed,"parent pages relock");
        ShowPage(0);UpdateLayout();check(countdown.ActualWidth>0&&startButton.ActualWidth>0,"timer layout rendered");
    }
}
