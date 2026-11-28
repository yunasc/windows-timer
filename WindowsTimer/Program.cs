using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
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
    [STAThread] public static void Main()
    {
        var app = new Application();
        app.Run(new Dashboard());
    }
}

internal sealed record SessionRecord(DateTimeOffset Started, DateTimeOffset Ended, string Game, string Mode, double BudgetMinutes, double PlayedMinutes, string Reason);

internal sealed class Dashboard : Window
{
    private readonly TextBox minutes = new() { Text = "60", Width = 80 };
    private readonly TextBox game = new() { IsReadOnly = true, MinWidth = 250 };
    private readonly ComboBox mode = new() { ItemsSource = new[] { "Foreground game time", "Manual timer" }, SelectedIndex = 0 };
    private readonly ComboBox endAction = new() { ItemsSource = new[] { "Warn only", "Minimize", "Close", "Force terminate" }, SelectedIndex = 0 };
    private readonly CheckBox pulse = new() { Content = "Gentle final pulse", IsChecked = false };
    private readonly CheckBox sound = new() { Content = "Play warning sound", IsChecked = true };
    private readonly TextBlock countdown = new() { FontSize = 58, FontWeight = FontWeights.Light, Foreground = Brushes.White };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gainsboro };
    private readonly TextBlock totals = new() { Foreground = Brushes.Gainsboro };
    private readonly ProgressBar progress = new() { Height = 8, Minimum = 0, Maximum = 1 };
    private readonly DataGrid history = new() { IsReadOnly = true, AutoGenerateColumns = true, Height = 170, CanUserAddRows = false };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Overlay overlay = new();
    private readonly Forms.NotifyIcon tray = new() { Icon = System.Drawing.SystemIcons.Application, Text = "Windows Timer", Visible = true };
    private readonly string historyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowsTimer", "history.jsonl");
    private readonly List<SessionRecord> records = new();
    private SessionClock? clock;
    private string target = "", sessionMode = "", policy = "", transient = "";
    private DateTimeOffset started;
    private TimeSpan lastTick, transientUntil;
    private bool paused, locked, wasCharging, finalized;
    private bool manual => sessionMode == "Manual timer";

    internal Dashboard()
    {
        Title = "Windows Timer"; Width = 790; Height = 770; MinWidth = 650; MinHeight = 600;
        Background = new SolidColorBrush(Color.FromRgb(25,29,36)); Foreground = Brushes.White;
        FontFamily = new FontFamily("Segoe UI"); FontSize = 14;
        var root = new StackPanel { Margin = new Thickness(24) };
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Children.Add(new TextBlock { Text = "Gaming session", FontSize = 26, FontWeight = FontWeights.SemiBold });
        root.Children.Add(countdown); countdown.Text = "—";
        root.Children.Add(progress);
        root.Children.Add(status); status.Text = "Choose a game or start a manual timer.";
        var pick = Button("Browse…", () => { var dialog = new OpenFileDialog { Filter = "Windows executables (*.exe)|*.exe", CheckFileExists = true }; if (dialog.ShowDialog(this) == true) game.Text = dialog.FileName; });
        root.Children.Add(Row(new TextBlock { Text = "Game executable", Width = 130 }, game, pick));
        root.Children.Add(Row(new TextBlock { Text = "Duration (min)", Width = 130 }, minutes, mode));
        root.Children.Add(Row(new TextBlock { Text = "At expiration", Width = 130 }, endAction, pulse, sound));
        root.Children.Add(Row(Button("Start", Start), Button("Pause / resume", TogglePause), Button("+5 min", Extend), Button("End session", () => Finish("Ended manually")), Button("To tray", Hide)));
        root.Children.Add(Row(Button("Minimize game", () => GameAction("Minimize")), Button("Close game", () => GameAction("Close")), Button("Force terminate", () => GameAction("Force terminate"))));
        root.Children.Add(new TextBlock { Text = "Session history", FontSize = 21, Margin = new Thickness(0,16,0,8) });
        root.Children.Add(totals); root.Children.Add(history);
        root.Children.Add(new TextBlock { Text = "Local prototype · No account or network · Borderless/windowed games recommended", Foreground = Brushes.Gainsboro, Margin = new Thickness(0,12,0,0), TextWrapping = TextWrapping.Wrap });
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(() => { Show(); WindowState = WindowState.Normal; Activate(); });
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open timer", null, (_, _) => Dispatcher.Invoke(() => { Show(); WindowState = WindowState.Normal; Activate(); }));
        menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(Close));
        tray.ContextMenuStrip = menu;
        timer.Tick += (_, _) => Tick();
        SystemEvents.SessionSwitch += OnSessionSwitch;
        Closed += (_, _) => { timer.Stop(); Finish("Timer exited"); SystemEvents.SessionSwitch -= OnSessionSwitch; overlay.Close(); tray.Dispose(); };
        LoadHistory();
        timer.Start();
    }

    private static Button Button(string text, Action action)
    {
        var b = new Button { Content = text, Padding = new Thickness(12,7,12,7), MinHeight = 32 };
        b.Click += (_, _) => action(); return b;
    }
    private static WrapPanel Row(params UIElement[] children)
    {
        var row = new WrapPanel { Margin = new Thickness(0,10,0,0) };
        foreach (var child in children)
        {
            if (child is FrameworkElement f) { f.Margin = new Thickness(0,0,8,5); f.VerticalAlignment = VerticalAlignment.Center; }
            row.Children.Add(child);
        }
        return row;
    }
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionLogoff or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect)
            { locked = true; wasCharging = false; overlay.Hide(); }
            else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
            { locked = false; lastTick = Native.Now(); wasCharging = false; }
        }));
    }
    private void Start()
    {
        if (clock != null && !finalized) { status.Text = "End the current session first."; return; }
        if (!double.TryParse(minutes.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var m) || !double.IsFinite(m) || m < 1 || m > 720)
        { status.Text = "Duration must be between 1 and 720 minutes."; return; }
        target = game.Text; sessionMode = (string)mode.SelectedItem; policy = (string)endAction.SelectedItem;
        if ((!manual || policy != "Warn only") && !File.Exists(target))
        { status.Text = "Select the actual game executable."; return; }
        if (policy == "Force terminate" && MessageBox.Show(this, "Force termination may lose unsaved progress. Enable for this session?", "Windows Timer", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        clock = new SessionClock(TimeSpan.FromMinutes(m)); started = DateTimeOffset.Now;
        lastTick = Native.Now(); wasCharging = false; paused = false; finalized = false;
        transient = ""; status.Text = "Session started.";
        countdown.Text = Format(clock.Remaining);
    }

    private void Tick()
    {
        var c = clock;
        if (c == null || finalized) return;
        var now = Native.Now(); var delta = now - lastTick; lastTick = now;
        var hwnd = Native.GetForegroundWindow();
        bool foreground = Native.Matches(Native.ForegroundPath(hwnd), target);
        bool charging = !paused && !locked && (manual || foreground);
        // Foreground sampling is approximate; do not infer activity across long UI stalls.
        var warning = c.Advance(delta > TimeSpan.FromSeconds(2) && !manual ? TimeSpan.Zero : delta, wasCharging && charging);
        wasCharging = charging;
        countdown.Text = Format(c.Remaining);
        progress.Value = Math.Clamp(c.Elapsed.TotalSeconds / c.Budget.TotalSeconds, 0, 1);
        tray.Text = "Windows Timer · " + countdown.Text;
        if (warning == Warning.Expired)
        {
            Notify("Time is up. Thanks for playing.");
            var result = policy == "Warn only" ? "No automatic game action." : Native.ActOnGame(target, policy);
            Finish("Expired: " + policy);
            status.Text = "Time is up. " + result;
            tray.ShowBalloonTip(5000, "Session finished", status.Text, Forms.ToolTipIcon.Info);
            Show(); WindowState = WindowState.Normal; // no forced foreground activation
            return;
        }
        if (warning != Warning.None)
        {
            var text = warning switch
            {
                Warning.Half => "Half of your session remains.",
                Warning.TenMinutes => "10 minutes left — plan your last match.",
                Warning.FiveMinutes => "5 minutes left — finish your match.",
                Warning.OneMinute => "1 minute left — save your progress.",
                Warning.TenSeconds => "Time is almost up.",
                _ => ""
            };
            Notify(text); transient = text; transientUntil = now + TimeSpan.FromSeconds(6);
        }
        status.Text = paused ? "Paused manually" : locked ? "Windows session locked" : charging ? "Counting play time" : "Waiting for the selected game";
        bool show = !paused && !locked && (manual || foreground);
        bool edge = c.Remaining.TotalSeconds <= 300;
        if (show && (edge || now < transientUntil))
        {
            var text = edge ? Format(c.Remaining) + (c.Remaining.TotalSeconds <= 60 ? " · Save your progress" : " · Finish your match") : transient;
            overlay.Render(Native.ScreenFor(hwnd), text, edge, c.Remaining.TotalSeconds <= 60, pulse.IsChecked == true && c.Remaining.TotalSeconds <= 10, now);
        }
        else overlay.Hide();
    }

    private void Notify(string text)
    {
        if (sound.IsChecked == true) System.Media.SystemSounds.Asterisk.Play();
        tray.ShowBalloonTip(3500, "Windows Timer", text, Forms.ToolTipIcon.Info);
    }
    private void TogglePause()
    {
        if (clock == null || finalized) return;
        paused = !paused; wasCharging = false; lastTick = Native.Now();
        if (paused) overlay.Hide();
    }
    private void Extend()
    {
        if (clock == null || finalized) return;
        clock.Extend(TimeSpan.FromMinutes(5)); transient = "5 extra minutes"; transientUntil = Native.Now() + TimeSpan.FromSeconds(4);
    }
    private void GameAction(string action)
    {
        var path = clock != null && !finalized ? target : game.Text;
        if (action == "Force terminate" && MessageBox.Show(this, "Terminate the selected game? Unsaved progress may be lost.", "Windows Timer", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        status.Text = Native.ActOnGame(path, action);
    }
    private void Finish(string reason)
    {
        if (clock == null || finalized) return;
        finalized = true; wasCharging = false; overlay.Hide();
        var record = new SessionRecord(started, DateTimeOffset.Now, string.IsNullOrEmpty(target) ? "(manual)" : Path.GetFileName(target), sessionMode, Math.Round(clock.Budget.TotalMinutes, 2), Math.Round(clock.Elapsed.TotalMinutes, 2), reason);
        records.Add(record);
        try { Directory.CreateDirectory(Path.GetDirectoryName(historyPath)!); File.AppendAllText(historyPath, JsonSerializer.Serialize(record) + Environment.NewLine); status.Text = reason; }
        catch (IOException ex) { status.Text = "History write failed: " + ex.Message; }
        catch (UnauthorizedAccessException ex) { status.Text = "History write failed: " + ex.Message; }
        RefreshHistory();
    }
    private void LoadHistory()
    {
        try { if (File.Exists(historyPath)) foreach (var line in File.ReadLines(historyPath)) { try { var r = JsonSerializer.Deserialize<SessionRecord>(line); if (r != null) records.Add(r); } catch (JsonException) { } } }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = "History read failed: " + ex.Message; }
        RefreshHistory();
    }
    private void RefreshHistory()
    {
        history.ItemsSource = records.OrderByDescending(r => r.Started).ToArray();
        totals.Text = $"Today: {records.Where(r => r.Started.LocalDateTime.Date == DateTime.Today).Sum(r => r.PlayedMinutes):0.0} min   ·   All sessions: {records.Count}";
    }
    private static string Format(TimeSpan value)
    {
        var seconds = (int)Math.Ceiling(value.TotalSeconds);
        return $"{seconds / 60:00}:{seconds % 60:00}";
    }
}
