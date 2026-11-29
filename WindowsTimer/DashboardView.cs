using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using WindowsTimer.Core;

namespace WindowsTimer;

internal sealed partial class Dashboard
{
    private static readonly Brush Ink=Paint("#1F2328"), Muted=Paint("#5E6873"), Accent=Paint("#1F5FA6"), Line=Paint("#DDE2E7"), Paper=Paint("#FFFFFF"), Canvas=Paint("#F4F6F8"), WarningInk=Paint("#8A5300"), DangerInk=Paint("#A12424"),
        AccentSoft=Paint("#E5EEF8"), GoodInk=Paint("#1D6B36"), GoodSoft=Paint("#E5F3E8"), WarningSoft=Paint("#FFF3DE"), DangerSoft=Paint("#FCEBEB"), NeutralSoft=Paint("#ECEFF2");
    private static readonly FontFamily Icons=new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private readonly TextBlock sessionLabel=new(),sessionDetail=new(),dayValue=new(),weekValue=new(),dayUsed=new(),weekUsed=new(),overtimeValue=new(),activityDay=new(),activityWeek=new(),gameDetails=new(),pageTitle=new(),pageSubtitle=new(),statusIcon=new();
    private readonly ProgressBar dayProgress=new(){Height=6},weekProgress=new(){Height=6};
    private readonly ListBox approvedGames=new(){DisplayMemberPath="Name",MinHeight=140,MaxHeight=280};
    private readonly StackPanel activityRows=new(),gameRows=new(),gamesPanel=new();
    private readonly Border gamesGate=new(),settingsGate=new(),statePill=new(),statusBar=new();
    private readonly Grid pageHost=new();
    private readonly List<Button> navigation=new();
    private readonly List<ScrollViewer> pages=new();
    private readonly List<(TextBlock Day,ProgressBar Bar,TextBlock Value)> weekVisuals=new();
    private Button startButton=null!,finishButton=null!,parentButton=null!;
    private string? problemText;
    private bool problemNotified;
    private static readonly (string Title,string Subtitle,string Glyph)[] PageInfo=
    {
        ("Timer","Start a session and see how much time is left.","\uE916"),
        ("Activity","What was played and watched. Everything stays on this PC.","\uE9D2"),
        ("Games","Choose which games count toward play time.","\uE7FC"),
        ("Settings","Time limits, warnings and app options.","\uE713"),
    };
    private static Brush Paint(string hex){var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;b.Freeze();return b;}
    private static TextBlock Label(string text,double size=14,Brush? color=null,bool bold=false)=>new(){Text=text,FontSize=size,Foreground=color??Ink,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap};
    private static TextBlock Note(string s)=>Label(s,13,Muted);
    private static TextBlock Heading(string s)=>new(){Text=s,FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=Ink,Margin=new Thickness(0,0,0,4)};
    private static TextBlock Glyph(string glyph,double size,Brush color)=>new(){Text=glyph,FontFamily=Icons,FontSize=size,Foreground=color,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    private static Button Button(string s,Action a,bool primary=false)
    {
        var b=new Button{Content=s};
        if(primary)b.SetResourceReference(StyleProperty,"PrimaryButton");
        b.Click+=(_,_)=>a();return b;
    }
    private static Button Styled(string s,Action a,string style){var b=Button(s,a);b.SetResourceReference(StyleProperty,style);return b;}
    private static WrapPanel Row(params UIElement[] elements)
    {
        var p=new WrapPanel{Margin=new Thickness(0,12,0,0)};
        foreach(var e in elements){if(e is FrameworkElement f){f.Margin=new Thickness(0,0,8,6);f.VerticalAlignment=VerticalAlignment.Center;}p.Children.Add(e);}return p;
    }
    private static StackPanel Stack(params UIElement[] items){var p=new StackPanel();foreach(var item in items)p.Children.Add(item);return p;}
    private static Border Section(UIElement content)=>new(){Child=content,Background=Paper,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(20,18,20,18),Margin=new Thickness(0,0,0,14)};
    private static Border Card(string title,string? note,params UIElement[] items)
    {
        var p=Stack(Heading(title));
        if(note!=null){var n=Note(note);n.Margin=new Thickness(0,0,0,6);p.Children.Add(n);}
        foreach(var item in items)p.Children.Add(item);
        return Section(p);
    }
    private static Grid Pair(UIElement left,UIElement right)
    {
        var g=new Grid();g.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});g.ColumnDefinitions.Add(new(){Width=new GridLength(24)});g.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});g.Children.Add(left);Grid.SetColumn(right,2);g.Children.Add(right);return g;
    }
    private static StackPanel Field(string title,Control control,string? suffix=null)
    {
        var caption=Label(title,13,Ink,true);caption.Margin=new Thickness(0,0,0,6);control.HorizontalAlignment=HorizontalAlignment.Stretch;
        UIElement body=control;
        if(suffix!=null)
        {
            var g=new Grid();g.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});g.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
            var s=Label(suffix,13,Muted);s.Margin=new Thickness(8,0,0,0);s.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(s,1);g.Children.Add(control);g.Children.Add(s);body=g;
        }
        var p=Stack(caption,body);p.Margin=new Thickness(0,8,0,8);return p;
    }
    private static void ValueStyle(TextBlock text,double size=28){text.FontSize=size;text.FontWeight=FontWeights.SemiBold;text.Foreground=Ink;}
    /// <summary>Plain duration for budgets and statistics, e.g. "1 h 05 min". The live countdown keeps clock format.</summary>
    private static string Duration(double sec)
    {
        if(sec<=0)return "0 min";
        if(sec<60)return "under 1 min";
        long minutes=(long)Math.Floor(sec/60);long h=minutes/60,m=minutes%60;
        return h==0?m+" min":m==0?h+" h":$"{h} h {m:00} min";
    }
    private static string MinutesText(int minutes)=>Duration(minutes*60.0);
    // Stored values stay as they are in state.json; only their on-screen wording changes.
    private static string ModeText(object? value)=>(value as string) switch
    {
        "Foreground game time"=>"Only while an approved game is on screen",
        "Manual timer"=>"Nonstop from the moment a session starts",
        var other=>other??"",
    };
    private static string ActionText(object? value)=>(value as string) switch
    {
        "Warn only"=>"Just show a reminder",
        "Minimize"=>"Minimize the game",
        "Close"=>"Ask the game to close",
        "Force terminate"=>"Force the game to quit (can lose progress)",
        var other=>other??"",
    };
    private readonly TextBlock shortcutHint=new(),finishingHint=new(),outcomes=new();
    private static string ResultText(object? value)=>(value as string) switch
    {
        string s when s.StartsWith("Expired",StringComparison.Ordinal)=>"Time ran out",
        "Finished early"=>"Ended by player",
        "Limits disabled by parent"=>"Limits turned off",
        var other=>other??"",
    };
    private static void HumanItems(ComboBox combo,Func<object?,string> text)
    {
        var factory=new FrameworkElementFactory(typeof(TextBlock));
        factory.SetBinding(TextBlock.TextProperty,new Binding{Converter=new TextConverter(text)});
        combo.ItemTemplate=new DataTemplate{VisualTree=factory};
    }
    private void BuildView()
    {
        Title="Windows Timer";Width=900;Height=720;MinWidth=760;MinHeight=540;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=Canvas;Foreground=Ink;FontFamily=new FontFamily("Segoe UI");FontSize=14;UseLayoutRounding=true;
        Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/WindowsTimer;component/DesktopTheme.xaml",UriKind.Relative)});
        var shell=new Grid();Content=shell;
        shell.ColumnDefinitions.Add(new(){Width=new GridLength(212)});shell.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});

        // Sidebar: app name, page navigation, parent access.
        var sidebar=new DockPanel{LastChildFill=false};
        var brand=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(20,22,16,22)};
        var badge=new Border{Width=32,Height=32,CornerRadius=new CornerRadius(8),Background=Accent,Child=Glyph("\uE916",16,Brushes.White)};
        var brandText=Label("Windows Timer",15,Ink,true);brandText.Margin=new Thickness(10,0,0,0);brandText.VerticalAlignment=VerticalAlignment.Center;
        brand.Children.Add(badge);brand.Children.Add(brandText);DockPanel.SetDock(brand,Dock.Top);sidebar.Children.Add(brand);
        var nav=new StackPanel{Margin=new Thickness(10,0,10,0)};
        foreach(var info in PageInfo)
        {
            int index=navigation.Count;
            // No explicit foreground, so the icon and text follow the active/inactive button style.
            var content=new StackPanel{Orientation=Orientation.Horizontal};
            content.Children.Add(new TextBlock{Text=info.Glyph,FontFamily=Icons,FontSize=16,VerticalAlignment=VerticalAlignment.Center});
            content.Children.Add(new TextBlock{Text=info.Title,FontSize=14,Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center});
            var item=new Button{Content=content};item.SetResourceReference(StyleProperty,"NavButton");item.Click+=(_,_)=>ShowPage(index);
            navigation.Add(item);nav.Children.Add(item);
        }
        DockPanel.SetDock(nav,Dock.Top);sidebar.Children.Add(nav);
        var hide=Styled("Hide to tray",Hide,"QuietButton");hide.HorizontalAlignment=HorizontalAlignment.Stretch;hide.Margin=new Thickness(0,6,0,0);
        auth.FontSize=12;auth.Foreground=Muted;auth.TextWrapping=TextWrapping.Wrap;auth.Margin=new Thickness(0,4,0,12);
        parentButton=Button("Unlock",()=>{if(Authorized())LockParent();else Unlock();});parentButton.HorizontalAlignment=HorizontalAlignment.Stretch;
        var parentTitle=new StackPanel{Orientation=Orientation.Horizontal};parentTitle.Children.Add(Glyph("\uE72E",14,Muted));var pt=Label("Parent access",13,Ink,true);pt.Margin=new Thickness(8,0,0,0);parentTitle.Children.Add(pt);
        var parentCard=new Border{Background=Canvas,CornerRadius=new CornerRadius(8),Padding=new Thickness(14),Margin=new Thickness(12,0,12,16),Child=Stack(parentTitle,auth,parentButton,hide)};
        DockPanel.SetDock(parentCard,Dock.Bottom);sidebar.Children.Add(parentCard);
        shell.Children.Add(new Border{Child=sidebar,Background=Paper,BorderBrush=Line,BorderThickness=new Thickness(0,0,1,0)});

        // Content: page title, scrolling page, status line.
        var main=new DockPanel{LastChildFill=true};Grid.SetColumn(main,1);shell.Children.Add(main);
        ValueStyle(pageTitle,24);pageSubtitle.Foreground=Muted;pageSubtitle.FontSize=13;pageSubtitle.Margin=new Thickness(0,2,0,0);
        var titleArea=Stack(pageTitle,pageSubtitle);titleArea.Margin=new Thickness(28,22,28,14);DockPanel.SetDock(titleArea,Dock.Top);main.Children.Add(titleArea);
        status.VerticalAlignment=VerticalAlignment.Center;status.FontSize=13;
        var statusRow=new DockPanel();statusIcon.FontFamily=Icons;statusIcon.FontSize=14;statusIcon.VerticalAlignment=VerticalAlignment.Center;statusIcon.Margin=new Thickness(0,0,10,0);
        DockPanel.SetDock(statusIcon,Dock.Left);statusRow.Children.Add(statusIcon);statusRow.Children.Add(status);
        statusBar.Child=statusRow;statusBar.Padding=new Thickness(14,9,14,9);statusBar.Margin=new Thickness(28,4,28,16);statusBar.CornerRadius=new CornerRadius(8);statusBar.BorderThickness=new Thickness(1);
        DockPanel.SetDock(statusBar,Dock.Bottom);main.Children.Add(statusBar);main.Children.Add(pageHost);
        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock)).AddValueChanged(status,(_,_)=>UpdateStatusLook());
        UpdateStatusLook();
        AddPage(BuildTimerPage());AddPage(BuildActivityPage());AddPage(BuildGamesPage());AddPage(BuildSettingsPage());ShowPage(0);
    }
    /// <summary>Shows a problem the parent should notice: red status line and, once per run, a tray notice.</summary>
    internal void ShowProblem(string text)
    {
        problemText=text;status.Text=text;UpdateStatusLook();
        if(!problemNotified&&!smokeMode){problemNotified=true;tray.ShowBalloonTip(5000,"Windows Timer",text,System.Windows.Forms.ToolTipIcon.Warning);}
    }
    private void UpdateStatusLook()
    {
        bool problem=problemText!=null&&status.Text==problemText;
        if(!problem)problemText=null;
        statusBar.Background=problem?DangerSoft:Paper;statusBar.BorderBrush=problem?DangerSoft:Line;
        status.Foreground=problem?DangerInk:Muted;statusIcon.Foreground=problem?DangerInk:Accent;statusIcon.Text=problem?"\uE783":"\uE946";
        statusBar.Visibility=string.IsNullOrWhiteSpace(status.Text)?Visibility.Collapsed:Visibility.Visible;
    }
    private void AddPage(UIElement content)
    {
        var scroll=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(28,0,28,8),Visibility=Visibility.Collapsed};
        pages.Add(scroll);pageHost.Children.Add(scroll);
    }
    private void ShowPage(int index)
    {
        for(int i=0;i<pages.Count;i++){pages[i].Visibility=i==index?Visibility.Visible:Visibility.Collapsed;navigation[i].SetResourceReference(StyleProperty,i==index?"ActiveNavButton":"NavButton");}
        pageTitle.Text=PageInfo[index].Title;pageSubtitle.Text=PageInfo[index].Subtitle;
        UpdateParentView();
    }
    private void UpdateParentView()
    {
        bool open=Authorized();
        auth.Text=open?"Unlocked. Locks again by itself after 5 minutes.":"Locked. Games and Settings need the parent PIN.";
        parentButton.Content=open?"Lock now":"Unlock";
        parentPanel.Visibility=open?Visibility.Visible:Visibility.Collapsed;gamesPanel.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        gamesGate.Visibility=open?Visibility.Collapsed:Visibility.Visible;settingsGate.Visibility=open?Visibility.Collapsed:Visibility.Visible;
    }
    private UIElement BuildTimerPage()
    {
        sessionLabel.FontSize=12;sessionLabel.FontWeight=FontWeights.SemiBold;
        statePill.Child=sessionLabel;statePill.CornerRadius=new CornerRadius(12);statePill.Padding=new Thickness(12,4,12,4);statePill.HorizontalAlignment=HorizontalAlignment.Center;
        countdown.FontSize=72;countdown.HorizontalAlignment=HorizontalAlignment.Center;countdown.Margin=new Thickness(0,6,0,0);
        sessionDetail.Foreground=Muted;sessionDetail.FontSize=14;sessionDetail.TextWrapping=TextWrapping.Wrap;sessionDetail.TextAlignment=TextAlignment.Center;sessionDetail.Margin=new Thickness(0,0,0,16);
        startButton=Button("Start session",StartChosen,true);startButton.MinWidth=150;startButton.MinHeight=40;
        finishButton=Button("I’m done",FinishVoluntarily);finishButton.MinWidth=150;finishButton.MinHeight=40;
        games.SelectionChanged+=(_,_)=>UpdateSessionView();games.MinWidth=240;games.MinHeight=40;
        HumanItems(length,x=>x is int m?Duration(m*60):"");length.MinWidth=120;length.MinHeight=40;
        length.SelectionChanged+=(_,_)=>UpdateSessionView();
        progress.Height=8;progress.Margin=new Thickness(40,0,40,20);
        var gameCaption=Label("Game",13,Muted);
        var lengthCaption=Label("for",13,Muted);
        var controls=Row(gameCaption,games,lengthCaption,length,startButton,finishButton);controls.HorizontalAlignment=HorizontalAlignment.Center;controls.Margin=new Thickness(0);
        finishingHint.Foreground=Muted;finishingHint.FontSize=13;finishingHint.TextWrapping=TextWrapping.Wrap;finishingHint.TextAlignment=TextAlignment.Center;finishingHint.Margin=new Thickness(0,10,0,0);
        shortcutHint.Foreground=Muted;shortcutHint.FontSize=12;shortcutHint.TextWrapping=TextWrapping.Wrap;shortcutHint.TextAlignment=TextAlignment.Center;shortcutHint.Margin=new Thickness(0,8,0,0);UpdateShortcutHint();
        var hero=Section(Stack(statePill,countdown,sessionDetail,progress,controls,finishingHint,shortcutHint));hero.Padding=new Thickness(24,26,24,20);
        var today=BudgetColumn("Today",dayValue,dayUsed,dayProgress);var week=BudgetColumn("This week",weekValue,weekUsed,weekProgress);
        overtimeValue.Foreground=Muted;overtimeValue.FontSize=13;overtimeValue.Margin=new Thickness(0,16,0,0);overtimeValue.TextWrapping=TextWrapping.Wrap;
        return Stack(hero,Card("Time left",null,Pair(today,week),overtimeValue));
    }
    private static UIElement BudgetColumn(string label,TextBlock value,TextBlock used,ProgressBar bar)
    {
        ValueStyle(value,26);used.FontSize=13;used.Foreground=Muted;bar.Margin=new Thickness(0,8,0,6);
        var caption=Note(label);caption.Margin=new Thickness(0,6,0,2);
        return Stack(caption,value,bar,used);
    }
    private UIElement BuildActivityPage()
    {
        ValueStyle(activityDay,24);ValueStyle(activityWeek,24);
        activityNow.Text="Right now: no game or video on screen.";activityNow.TextWrapping=TextWrapping.Wrap;activityNow.Margin=new Thickness(0,14,0,0);activityNow.FontSize=13;
        for(int i=0;i<7;i++)
        {
            var day=Label("",13);day.VerticalAlignment=VerticalAlignment.Center;var bar=new ProgressBar{Height=8,VerticalAlignment=VerticalAlignment.Center};var value=Label("",13,Muted);value.TextAlignment=TextAlignment.Right;value.VerticalAlignment=VerticalAlignment.Center;
            var grid=new Grid{Margin=new Thickness(0,4,0,4)};grid.ColumnDefinitions.Add(new(){Width=new GridLength(48)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(110)});grid.Children.Add(day);Grid.SetColumn(bar,1);grid.Children.Add(bar);Grid.SetColumn(value,2);grid.Children.Add(value);weekBars.Children.Add(grid);weekVisuals.Add((day,bar,value));
        }
        var columns=new (string Header,string Path,double Width,Func<object?,string>? Convert)[]
        {
            ("When","Started",1.4,v=>v is DateTimeOffset d?d.ToLocalTime().ToString("ddd d MMM, HH:mm",CultureInfo.CurrentCulture):""),
            ("Game","Game",1.6,null),
            ("Played","PlayedMinutes",0.9,v=>v is double m?Duration(m*60):""),
            ("How it ended","Reason",1.3,ResultText),
        };
        foreach(var c in columns)
        {
            var binding=new Binding(c.Path);if(c.Convert!=null)binding.Converter=new TextConverter(c.Convert);
            history.Columns.Add(new DataGridTextColumn{Header=c.Header,Binding=binding,Width=new DataGridLength(c.Width,DataGridLengthUnitType.Star)});
        }
        history.HeadersVisibility=DataGridHeadersVisibility.Column;history.SelectionMode=DataGridSelectionMode.Single;
        return Stack(Section(Stack(Heading("Games and videos"),Pair(Stack(Note("Today"),activityDay),Stack(Note("This week"),activityWeek)),activityNow)),
            Card("Apps this week",null,activityRows),
            Card("Session time by day","Time counted inside sessions this week. A full bar means the daily limit.",weekBars),
            Card("Play time by game","Everything recorded since the app was set up.",gameRows),
            Card("How sessions ended","All sessions this week. A limit reached is not proof the game was forcibly closed.",outcomes),
            Card("Recent sessions","The latest 100 sessions.",history));
    }
    private UIElement Gate(Border gate,string title,string detail)
    {
        var unlock=Button("Enter parent PIN",Unlock,true);unlock.HorizontalAlignment=HorizontalAlignment.Left;unlock.Margin=new Thickness(0,16,0,0);
        gate.Background=Paper;gate.BorderBrush=Line;gate.BorderThickness=new Thickness(1);gate.Padding=new Thickness(24);gate.CornerRadius=new CornerRadius(8);
        var icon=new Border{Width=44,Height=44,CornerRadius=new CornerRadius(22),Background=AccentSoft,Margin=new Thickness(0,0,0,14),HorizontalAlignment=HorizontalAlignment.Left,Child=Glyph("\uE72E",18,Accent)};
        gate.Child=Stack(icon,Heading(title),Note(detail),unlock);return gate;
    }
    private UIElement BuildGamesPage()
    {
        approvedGames.Margin=new Thickness(0,12,0,0);approvedGames.SelectionChanged+=(_,_)=>RefreshGameDetails();
        gamesPanel.Children.Add(Card("Approved games","Only these games count toward play time. Pick the game itself, not its launcher.",Row(Button("Find games on this PC…",Discover,true),Button("Add by file…",Browse)),approvedGames));
        gameDetails.Foreground=Muted;gameDetails.FontSize=13;gameDetails.TextWrapping=TextWrapping.Wrap;gameDetails.Margin=new Thickness(0,4,0,0);
        var controlNote=Note("If the game is running, you can minimize or close it from here.");controlNote.Margin=new Thickness(0,14,0,0);
        gamesPanel.Children.Add(Card("Selected game",null,gameDetails,controlNote,Row(Button("Minimize",()=>GameAction("Minimize")),Button("Close",()=>GameAction("Close")),Styled("Force quit",()=>GameAction("Force terminate"),"DangerButton"),Styled("Remove from list",RemoveGame,"DangerButton"))));
        gamesPanel.Children.Add(Card("Game build folders","For self-made or development builds: everything started from one folder is counted under one name in Activity.",Row(Button("Add folder…",AddFolder),Button("Manage folders…",ManageFolders))));
        return Stack(Gate(gamesGate,"This page is for parents","Adding, removing and closing games needs the parent PIN."),gamesPanel);
    }
    private UIElement BuildSettingsPage()
    {
        daily.MinWidth=84;weekly.MinWidth=84;duration.MinWidth=84;
        HumanItems(mode,ModeText);HumanItems(action,ActionText);
        var limitFields=new Grid();for(int i=0;i<3;i++)limitFields.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        var fields=new[]{Field("Per day",daily,"min"),Field("Per week",weekly,"min"),Field("Usual session",duration,"min")};
        for(int i=0;i<3;i++){fields[i].Margin=new Thickness(0,8,i==2?0:16,8);Grid.SetColumn(fields[i],i);limitFields.Children.Add(fields[i]);}
        var actions=Row(Button("Save changes",SaveSettings,true),Button("Change PIN…",ChangePin),Button("Lock now",LockParent));actions.Margin=new Thickness(0,0,0,8);
        parentPanel.Children.Add(actions);
        parentPanel.Children.Add(Card("Time limits","The day and week limits both apply, and whichever has less time left wins.",enforceLimits,limitFields,Field("Count play time",mode),Field("When time runs out",action),auto));
        HumanItems(finishing,x=>x is int m?m==0?"No reserve":MinutesText(m):"");
        parentPanel.Children.Add(Card("Ending a session","Calm mode uses brief, quiet reminders and a finishing allowance inside the agreed time. No ticking overlay, red edges or dimming. Changes apply to the next session.",calm,Field("Finishing allowance",finishing),Note("Classic mode only:"),sound,pulse,fullEnd));
        parentPanel.Children.Add(Card("Activity statistics","Counts time in games and videos, even without a session. Nothing leaves this PC.",trackActivity,trackYouTube,youtubeBudget));
        parentPanel.Children.Add(Card("Current session","Extra time always stays within today's and this week's limits.",Row(Button("Allow another session",ReleaseHold),Button("Pause or resume",TogglePause),Button("Add 5 minutes",Extend))));
        parentPanel.Children.Add(Card("App","Version "+Updater.CurrentVersion.ToString(3),login,autoUpdate,Row(Button("Check for updates",()=>CheckUpdates(true)),Styled("Quit Windows Timer",Exit,"DangerButton"))));
        return Stack(Gate(settingsGate,"This page is for parents","Limits, warnings and app options need the parent PIN."),parentPanel);
    }
    private void RefreshGameDetails()
    {
        if(approvedGames.SelectedItem is GameRule rule)gameDetails.Text=rule.Name+"\n"+Identity(rule);
        else gameDetails.Text="No game selected.";
    }
    private void SetPill(string text,Brush ink,Brush back){sessionLabel.Text=text;sessionLabel.Foreground=ink;statePill.Background=back;}
    private void UpdateShortcutHint(){shortcutHint.Text=(peekRegistered||smokeMode?"Ctrl+Alt+T: check time. ":"Check time from the tray. ")+(finishRegistered||smokeMode?"Ctrl+Alt+F: finish after saving.":"Finish from the timer or tray.");}
    private void UpdateSessionView(bool? charging=null)
    {
        if(startButton==null)return;
        var a=state.Active;var day=Today();bool held=state.Held(day)||state.Left(day)<=0;
        // A finished session can be followed by another one the parent starts with the PIN.
        bool ready=state.EnforceLimits&&state.Left(day)>0&&!saveFailed&&!string.IsNullOrEmpty(state.Hash);
        var game=games.SelectedItem as GameRule;
        startButton.IsEnabled=a==null&&ready&&(game!=null||state.Mode=="Manual timer"&&state.Action=="Warn only");
        finishButton.IsEnabled=a!=null;finishButton.Visibility=a!=null?Visibility.Visible:Visibility.Collapsed;
        startButton.Visibility=a==null?Visibility.Visible:Visibility.Collapsed;games.IsEnabled=a==null;length.IsEnabled=a==null;
        double remaining=a==null?Math.Min(ChosenMinutes()*60,state.Left(day)):SessionRules.EffectiveRemaining(a.BudgetSeconds,a.UsedSeconds,state.Left(day));
        countdown.Text=!state.EnforceLimits?"—":a==null&&held?"00:00":Format(remaining);
        progress.Value=a==null?0:Math.Clamp(a.UsedSeconds/a.BudgetSeconds,0,1);
        countdown.Foreground=a!=null&&!a.CalmMode&&remaining<=60?DangerInk:a!=null&&!a.CalmMode&&remaining<=300?WarningInk:Ink;
        double reserve=a?.FinishingReserveSeconds??(state.CalmMode?SessionRules.FinishingReserve(remaining,state.FinishingMinutes):0);
        finishingHint.Text=held&&a==null?"":reserve>0?(a?.FinishingStarted==true?"Finishing allowance used: "+Duration(a.FinishingUsedSeconds)+" of "+Duration(reserve):"Includes "+Duration(reserve)+" to finish and save. No extra time is added."):"";
        finishingHint.Visibility=string.IsNullOrEmpty(finishingHint.Text)?Visibility.Collapsed:Visibility.Visible;
        if(!state.EnforceLimits)SetPill("Tracking only",Muted,NeutralSoft);
        else if(a!=null&&a.Paused)SetPill("Paused",WarningInk,WarningSoft);
        else if(a!=null&&a.FinishingStarted)SetPill("Finishing up",Accent,AccentSoft);
        else if(a!=null&&charging==true)SetPill("Playing",Accent,AccentSoft);
        else if(a!=null)SetPill("Waiting for a game",WarningInk,WarningSoft);
        else if(held)SetPill("Done for now",Muted,NeutralSoft);
        else SetPill("Ready",GoodInk,GoodSoft);
        if(!state.EnforceLimits)sessionDetail.Text="Time limits are off. Activity can still be recorded.";
        else if(a!=null)sessionDetail.Text=a.Paused?"A parent paused this session.":charging==true?"Play time is counting.":"Time counts only while an approved game is on screen.";
        else if(held)sessionDetail.Text="Done for now. "+NextPlayText(day);
        else if(string.IsNullOrEmpty(state.Hash))sessionDetail.Text="A parent needs to set up a PIN first.";
        else if(game==null&&state.Mode!="Manual timer")sessionDetail.Text="A parent needs to add a game first.";
        else sessionDetail.Text="The next session can last "+Duration(remaining)+(ChosenMinutes()>state.SessionMinutes?". Longer than usual, so it needs the parent PIN.":state.AutoStart?". It starts by itself when an approved game opens.":". Pick a game and press Start.");
    }
    private static void PopulateRows(StackPanel panel,IEnumerable<KeyValuePair<string,double>> data,string empty)
    {
        panel.Children.Clear();var items=data.OrderByDescending(x=>x.Value).Take(30).ToArray();
        if(items.Length==0){var n=Note(empty);n.Margin=new Thickness(0,6,0,0);panel.Children.Add(n);return;}
        double max=Math.Max(1,items[0].Value);
        foreach(var item in items)
        {
            var row=new Grid{Margin=new Thickness(0,6,0,4)};row.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
            row.RowDefinitions.Add(new());row.RowDefinitions.Add(new());
            var name=Label(item.Key,13);name.Margin=new Thickness(0,0,12,0);row.Children.Add(name);var value=Label(Duration(item.Value),13,Muted,true);Grid.SetColumn(value,1);row.Children.Add(value);
            var bar=new ProgressBar{Height=4,Maximum=max,Value=item.Value,Margin=new Thickness(0,5,0,0)};Grid.SetRow(bar,1);Grid.SetColumnSpan(bar,2);row.Children.Add(bar);
            panel.Children.Add(row);
        }
    }
    private void UpdateActivityView(Dictionary<string,double> day,Dictionary<string,double> week)
    {
        activityDay.Text=Duration(day.Values.Sum());activityWeek.Text=Duration(week.Values.Sum());
        PopulateRows(activityRows,week,"Nothing recorded this week yet.");
        var records=state.History.Where(h=>DateOnly.FromDateTime(h.Ended.LocalDateTime)>=AppState.Monday(Today())).ToArray();
        int voluntary=records.Count(h=>SessionRules.EndKind(h.Reason)==SessionEnd.Voluntary), expired=records.Count(h=>SessionRules.EndKind(h.Reason)==SessionEnd.LimitReached), enforced=records.Count(h=>SessionRules.EnforcementRequested(h.Reason));
        outcomes.Text=$"Ended by player: {voluntary}\nTime limit reached: {expired} (enforcement configured: {enforced})\nOther: {records.Length-voluntary-expired}\nFinishing time used: {Duration(records.Sum(h=>h.FinishingUsedSeconds))}";outcomes.TextWrapping=TextWrapping.Wrap;
    }
    private void UpdateBudgetView()
    {
        var day=Today();double used=state.BudgetUsed(day),week=state.WeekUsed(day);
        double d=state.DailyMinutes*60,w=state.WeeklyMinutes*60;
        dayValue.Text=Duration(Math.Max(0,d-used));weekValue.Text=Duration(Math.Max(0,w-week));
        dayUsed.Text=Duration(used)+" used of "+MinutesText(state.DailyMinutes);weekUsed.Text=Duration(week)+" used of "+MinutesText(state.WeeklyMinutes);
        dayProgress.Maximum=Math.Max(1,d);dayProgress.Value=Math.Clamp(used,0,dayProgress.Maximum);
        weekProgress.Maximum=Math.Max(1,w);weekProgress.Value=Math.Clamp(week,0,weekProgress.Maximum);
        double overtime=state.OvertimeDays.GetValueOrDefault(AppState.Key(day));
        overtimeValue.Text="Available right now: "+Duration(state.Left(day))+"."+(overtime>=60?" Played "+Duration(overtime)+" past the limit today.":"");
        for(int i=0;i<weekVisuals.Count;i++)
        {
            var date=AppState.Monday(day).AddDays(i);var v=weekVisuals[i];double seconds=state.BudgetUsed(date);
            v.Day.Text=date.ToString("ddd",CultureInfo.CurrentCulture);v.Day.FontWeight=date==day?FontWeights.SemiBold:FontWeights.Normal;v.Bar.Maximum=Math.Max(1,d);v.Bar.Value=Math.Clamp(seconds,0,v.Bar.Maximum);v.Value.Text=date>day?"":Duration(seconds);
        }
        PopulateRows(gameRows,state.PerGame,"No sessions recorded yet.");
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
    private void CapturePreview(string? directory,string name){UpdateLayout();CaptureElement((FrameworkElement)Content,directory,name);}
    private static void CaptureElement(FrameworkElement? visual,string? directory,string name)
    {
        if(directory==null||visual==null)return;
        visual.UpdateLayout();
        var width=(int)Math.Ceiling(visual.ActualWidth);var height=(int)Math.Ceiling(visual.ActualHeight);
        if(width<=0||height<=0)throw new InvalidOperationException("Empty UI preview.");
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        System.IO.Directory.CreateDirectory(directory);
        using var output=System.IO.File.Create(System.IO.Path.Combine(directory,name+".png"));encoder.Save(output);
    }
    private sealed class Picker
    {
        public DockPanel Root=null!;public ListBox List=null!;public TextBox Search=null!,Name=null!;public TextBlock Details=null!;public Button Add=null!;
        public GameCandidate? Selected;
    }
    // The "Add a game" list: grouped rows with a short hint under each name, search, and the name to show on the timer.
    private Picker BuildPicker(GameCandidate[] all,Action add,Action cancel)
    {
        var picker=new Picker();
        var root=new DockPanel{Margin=new Thickness(24,20,24,20),Background=Canvas};picker.Root=root;
        var header=Stack(Heading("Which game should count as play time?"),Note("Open the game first and it shows up under Open right now. Pick the game itself, not its launcher."));
        var search=new TextBox{Margin=new Thickness(0,14,0,0)};picker.Search=search;
        var searchHint=Label("Search by name",12,Muted);searchHint.Margin=new Thickness(0,12,0,0);
        header.Children.Add(searchHint);header.Children.Add(search);header.Margin=new Thickness(0,0,0,12);
        DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var list=new ListBox{BorderThickness=new Thickness(1)};picker.List=list;
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        var name=new TextBox();picker.Name=name;
        var details=Note("Choose a game from the list.");details.Margin=new Thickness(0,8,0,0);picker.Details=details;
        var addButton=Button("Add game",()=>{if(picker.Selected!=null&&name.Text.Trim().Length>0)add();},true);addButton.IsEnabled=false;addButton.IsDefault=true;picker.Add=addButton;
        var cancelButton=Button("Cancel",cancel);cancelButton.IsCancel=true;
        var actions=Row(addButton,cancelButton);actions.HorizontalAlignment=HorizontalAlignment.Right;
        var nameCaption=Label("Name on the timer",13,Ink,true);nameCaption.Margin=new Thickness(0,14,0,6);
        var foot=Stack(details,nameCaption,name,actions);
        DockPanel.SetDock(foot,Dock.Bottom);root.Children.Add(foot);root.Children.Add(list);
        void Fill(GameCandidate[] shown)
        {
            list.Items.Clear();string? group=null;
            foreach(var c in shown)
            {
                if(c.Group!=group)
                {
                    group=c.Group;
                    var head=Label(group.ToUpperInvariant(),11,Muted,true);
                    list.Items.Add(new ListBoxItem{Content=head,IsEnabled=false,Focusable=false,Padding=new Thickness(10,list.Items.Count==0?6:16,10,4)});
                }
                bool approved=AlreadyApproved(c.Rule);
                var title=Label(c.Rule.Name,14,Ink,true);var hint=Label(approved?"Already on your list":c.Detail,12,Muted);hint.Margin=new Thickness(0,2,0,0);
                list.Items.Add(new ListBoxItem{Content=Stack(title,hint),Tag=c,IsEnabled=!approved,Opacity=approved?0.6:1});
            }
            if(shown.Length==0)list.Items.Add(new ListBoxItem{Content=Note("Nothing found. Try another word, or close this and use Add by file."),IsEnabled=false,Focusable=false});
        }
        Fill(all);
        list.SelectionChanged+=(_,_)=>{
            picker.Selected=(list.SelectedItem as ListBoxItem)?.Tag as GameCandidate;
            addButton.IsEnabled=picker.Selected!=null;
            if(picker.Selected is {} c){name.Text=c.Rule.Name;details.Text=Identity(c.Rule);}
            else details.Text="Choose a game from the list.";
        };
        list.MouseDoubleClick+=(_,_)=>{if(picker.Selected!=null)add();};
        search.TextChanged+=(_,_)=>Fill(GamePicker.Search(all,search.Text));
        name.TextChanged+=(_,_)=>addButton.IsEnabled=picker.Selected!=null&&name.Text.Trim().Length>0;
        return picker;
    }
    private void RunPickerSmoke(Action<bool,string> check,string? previewDirectory)
    {
        var sample=GamePicker.Arrange(new GameCandidate[]{
            new(new("Roblox",@"C:\Users\Kid\AppData\Local\Roblox\RobloxPlayerBeta.exe"),GamePicker.OpenNow,"RobloxPlayerBeta.exe"),
            new(GameDiscovery.MinecraftRule,GamePicker.Games,"Works with TLauncher, the official launcher and any other, with or without mods"),
            new(new("Terraria",@"C:\Steam\steamapps\common\Terraria\Terraria.exe"),GamePicker.Games,"Steam · Terraria.exe"),
            new(new("Calculator","",null,"Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"),GamePicker.Other,"Windows app"),
        });
        var w=Dialog("Add a game",760,600,true);
        var picker=BuildPicker(sample,()=>{},()=>{});w.Content=picker.Root;w.Show();
        try
        {
            check(picker.List.Items.Count==7&&picker.List.Items.OfType<ListBoxItem>().Count(x=>x.Tag==null)==3,"game list is grouped");
            var minecraft=picker.List.Items.OfType<ListBoxItem>().First(x=>x.Tag is GameCandidate c&&c.Rule==GameDiscovery.MinecraftRule);
            picker.List.SelectedItem=minecraft;
            check(picker.Name.Text==MinecraftJava.DisplayName&&picker.Add.IsEnabled&&picker.Details.Text.Contains("TLauncher"),"choosing Minecraft fills the name");
            picker.Name.Text="Minecraft";check(picker.Add.IsEnabled,"name can be changed before adding");
            CaptureElement(w.Content as FrameworkElement,previewDirectory,"06-add-game");
            picker.Search.Text="terra";
            check(picker.List.Items.OfType<ListBoxItem>().Count(x=>x.Tag!=null)==1&&picker.Selected==null&&!picker.Add.IsEnabled,"search narrows the list");
            picker.Search.Text="nothing like this";
            check(picker.List.Items.Count==1&&!picker.Add.IsEnabled,"search with no match says so");
        }
        finally{w.Close();}
    }
    private void RunViewSmoke(Action<bool,string> check,string? previewDirectory)
    {
        check(pages.Count==4&&pages[0].Visibility==Visibility.Visible&&startButton.IsEnabled,"timer page ready");
        check(Duration(0)=="0 min"&&Duration(59)=="under 1 min"&&Duration(3900)=="1 h 05 min"&&Duration(7200)=="2 h"&&Format(3725)=="1:02:05"&&Format(65)=="01:05","human durations");
        CapturePreview(previewDirectory,"01-timer");
        ShowPage(1);check(pages[1].Visibility==Visibility.Visible&&pages[0].Visibility==Visibility.Collapsed,"activity navigation");
        CapturePreview(previewDirectory,"02-activity");
        ShowPage(2);check(gamesGate.Visibility==Visibility.Visible&&gamesPanel.Visibility==Visibility.Collapsed,"games PIN gate");
        CapturePreview(previewDirectory,"03-games-locked");
        ShowPage(3);check(settingsGate.Visibility==Visibility.Visible&&parentPanel.Visibility==Visibility.Collapsed,"settings PIN gate");
        parentUnlocked=true;authUntil=Native.Now()+TimeSpan.FromMinutes(5);UpdateParentView();
        check(parentPanel.Visibility==Visibility.Visible&&gamesPanel.Visibility==Visibility.Visible,"parent pages unlocked");
        ShowPage(2);CapturePreview(previewDirectory,"04-games");ShowPage(3);CapturePreview(previewDirectory,"05-settings");
        RunPickerSmoke(check,previewDirectory);
        LockParent();check(parentPanel.Visibility==Visibility.Collapsed&&gamesPanel.Visibility==Visibility.Collapsed,"parent pages relock");
        var before=status.Text;ShowProblem("Test problem");check(statusBar.Background==DangerSoft&&status.Foreground==DangerInk,"problem is highlighted in the status line");
        status.Text=before;check(statusBar.Background==Paper&&status.Foreground==Muted,"status line returns to normal");
        ShowPage(0);UpdateLayout();check(countdown.ActualWidth>0&&startButton.ActualWidth>0,"timer layout rendered");
    }
    private sealed class TextConverter(Func<object?,string> convert):IValueConverter
    {
        public object? Convert(object? value,Type targetType,object? parameter,CultureInfo culture)=>convert(value);
        public object? ConvertBack(object? value,Type targetType,object? parameter,CultureInfo culture)=>Binding.DoNothing;
    }
}
