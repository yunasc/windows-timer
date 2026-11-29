using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace WindowsTimer;

internal sealed record ActivityFolder(string Name,string Path);
internal sealed record GameRule(string Name, string Path, string? JavaArgument = null, string? AppId = null)
{
    public override string ToString() => Name;
}
internal sealed record SessionRecord(DateTimeOffset Started, DateTimeOffset Ended, string Game, string Mode, double BudgetMinutes, double PlayedMinutes, string Reason, double FinishingReserveSeconds=0, double FinishingUsedSeconds=0);
internal sealed class ActiveSession
{
    public DateTimeOffset Started { get; set; }
    public GameRule? Game { get; set; }
    public double BudgetSeconds { get; set; }
    public double UsedSeconds { get; set; }
    public string Mode { get; set; } = "Foreground game time";
    public string Action { get; set; } = "Warn only";
    public List<string> GamesPlayed { get; set; } = new();
    public bool Paused { get; set; }
    public bool CalmMode { get; set; }
    public double FinishingReserveSeconds { get; set; }
    public double FinishingUsedSeconds { get; set; }
    public bool FinishingStarted { get; set; }
    public bool PlanningShown { get; set; }
    public WindowsTimer.Core.CalmReminder AdvanceCalm(double remaining,double charged)
    {
        if(!CalmMode)return WindowsTimer.Core.CalmReminder.None;
        var reminder=WindowsTimer.Core.SessionRules.CalmCue(BudgetSeconds,remaining,FinishingReserveSeconds,PlanningShown,FinishingStarted);
        if(reminder==WindowsTimer.Core.CalmReminder.Plan)PlanningShown=true;
        if(reminder==WindowsTimer.Core.CalmReminder.Finish)
        {
            FinishingStarted=true;PlanningShown=true;
            charged=Math.Min(charged,Math.Max(0,FinishingReserveSeconds-remaining));
        }
        if(FinishingStarted)FinishingUsedSeconds=Math.Clamp(FinishingUsedSeconds+Math.Max(0,charged),0,FinishingReserveSeconds);
        return reminder;
    }
}
internal sealed class AppState
{
    public string Salt { get; set; } = "";
    public string Hash { get; set; } = "";
    public int FailedAttempts { get; set; }
    public DateTimeOffset RetryAfter { get; set; }
    public int DailyMinutes { get; set; } = 60;
    public int WeeklyMinutes { get; set; } = 420;
    public int SessionMinutes { get; set; } = 60;
    public string Mode { get; set; } = "Foreground game time";
    public string Action { get; set; } = "Warn only";
    public bool CalmMode { get; set; } = true;
    public int FinishingMinutes { get; set; } = 5;
    public bool Pulse { get; set; }
    public bool Sound { get; set; } = true;
    public bool AutoStart { get; set; } = true;
    public bool LaunchAtLogin { get; set; }
    public bool AutoUpdate { get; set; } = true;
    public bool TrackActivity { get; set; } = true;
    public bool EnforceLimits { get; set; } = true;
    public bool FullScreenEnd { get; set; } = true;
    public string? SessionHoldDay { get; set; }
    public string? SessionHoldAction { get; set; }
    public bool? SessionHoldCalm { get; set; }
    public bool Held(DateOnly day) => SessionHoldDay == Key(day);
    public bool MayStart(DateOnly day) => EnforceLimits && !Held(day) && Left(day)>0;
    public void Hold(DateOnly day,string action,bool? calm=null){SessionHoldDay=Key(day);SessionHoldAction=action;SessionHoldCalm=calm;}
    public void ReleaseHold(){SessionHoldDay=null;SessionHoldAction=null;SessionHoldCalm=null;}
    public bool TrackYouTube { get; set; } = true;
    public bool YouTubeBudget { get; set; }
    public List<ActivityFolder> ActivityFolders { get; set; } = new();
    public Dictionary<string, Dictionary<string, double>> ActivityDays { get; set; } = new();
    public void RecordActivity(DateOnly day, string category, string name, double seconds)
    {
        if(seconds<=0||!double.IsFinite(seconds))return;
        if(!ActivityDays.TryGetValue(Key(day),out var values))ActivityDays[Key(day)]=values=new();
        string key=category+" / "+name;
        values[key]=values.GetValueOrDefault(key)+seconds;
    }
    public Dictionary<string,double> ActivityBetween(DateOnly from,DateOnly to)
    {
        var result=new Dictionary<string,double>();
        foreach(var entry in ActivityDays)
        {
            if(string.CompareOrdinal(entry.Key,Key(from))<0||string.CompareOrdinal(entry.Key,Key(to))>0)continue;
            foreach(var value in entry.Value)result[value.Key]=result.GetValueOrDefault(value.Key)+value.Value;
        }
        return result;
    }
    public Dictionary<string, double> OvertimeDays { get; set; } = new();
    public List<GameRule> Games { get; set; } = new();
    public Dictionary<string, double> Days { get; set; } = new();
    public Dictionary<string, double> PerGame { get; set; } = new();
    public List<SessionRecord> History { get; set; } = new();
    public ActiveSession? Active { get; set; }

    public void SetPin(string pin)
    {
        if (pin.Length < 6 || pin.Length > 12 || !pin.All(char.IsAsciiDigit))
            throw new ArgumentException("Use 6–12 digits.");
        var salt = RandomNumberGenerator.GetBytes(32);
        Salt = Convert.ToBase64String(salt);
        Hash = Convert.ToBase64String(Derive(pin, salt));
        FailedAttempts = 0; RetryAfter = default;
    }
    private static byte[] Derive(string pin, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(pin, salt, 600_000, HashAlgorithmName.SHA256, 32);
    public bool Verify(string pin, DateTimeOffset now)
    {
        if (now < RetryAfter) return false;
        bool ok=CheckPin(pin,Salt,Hash);
        RecordPinAttempt(ok,now);
        return ok;
    }
    internal static bool CheckPin(string pin,string salt,string hash)=>pin.Length<=12&&CryptographicOperations.FixedTimeEquals(Derive(pin,Convert.FromBase64String(salt)),Convert.FromBase64String(hash));
    internal void RecordPinAttempt(bool ok,DateTimeOffset now)
    {
        if (ok) { FailedAttempts = 0; RetryAfter = default; }
        else { FailedAttempts++; RetryAfter = now.AddSeconds(Math.Min(300, 2 * Math.Pow(2, Math.Min(FailedAttempts - 1, 8)))); }
    }
    public static DateOnly Monday(DateOnly day) => day.AddDays(-((int)day.DayOfWeek + 6) % 7);
    public static string Key(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    public double Used(DateOnly day) => Days.GetValueOrDefault(Key(day));
    public double BudgetUsed(DateOnly day) => Math.Max(0,Used(day)-OvertimeDays.GetValueOrDefault(Key(day)));
    public double WeekUsed(DateOnly day) => Enumerable.Range(0, 7).Sum(i => BudgetUsed(Monday(day).AddDays(i)));
    public double Left(DateOnly day) => Math.Max(0, Math.Min(DailyMinutes * 60 - BudgetUsed(day), WeeklyMinutes * 60 - WeekUsed(day)));
    public double Charge(DateOnly day, string game, double seconds)
    {
        double n = Math.Max(0, Math.Min(seconds, Left(day)));
        Record(day, game, n, false);
        return n;
    }
    public void Record(DateOnly day, string game, double seconds, bool overtime)
    {
        if (seconds <= 0) return;
        Days[Key(day)] = Used(day) + seconds;
        PerGame[game] = PerGame.GetValueOrDefault(game) + seconds;
        if (overtime) OvertimeDays[Key(day)] = OvertimeDays.GetValueOrDefault(Key(day)) + seconds;
    }
}
internal sealed class StateStore
{
    private readonly string path;
    internal StateStore(string? file=null){path=file??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowsTimer","state.json");}
    public AppState Load()
    {
        try
        {
            var primary=Read(path);
            // Upgrade existing installs to backup protection even before the next checkpoint.
            if(!File.Exists(path+".bak"))
                try{WriteTemp(primary,path+".bak.tmp");File.Move(path+".bak.tmp",path+".bak",true);}
                catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
            return primary;
        }
        catch(Exception primary) when(primary is IOException or UnauthorizedAccessException or JsonException or FormatException or InvalidDataException)
        {
            try
            {
                var recovered=Read(path+".bak");
                // Repair main atomically without replacing the known-good backup with damaged bytes.
                WriteTemp(recovered,path+".recover");
                File.Move(path+".recover",path,true);
                return recovered;
            }
            catch(Exception backup) when(backup is IOException or UnauthorizedAccessException or JsonException or FormatException or InvalidDataException)
            {
                if(Missing(primary)&&Missing(backup))return new();
                throw new InvalidDataException("Neither state.json nor its backup is readable. Restore a valid backup; PIN will not be reset.",new AggregateException(primary,backup));
            }
        }
    }
    private static bool Missing(Exception e)=>e is FileNotFoundException or DirectoryNotFoundException;
    private static AppState Read(string file)
    {
        var json=File.ReadAllText(file);
        using var doc=JsonDocument.Parse(json);
        if(doc.RootElement.ValueKind!=JsonValueKind.Object||!doc.RootElement.TryGetProperty("Hash",out _)||!doc.RootElement.TryGetProperty("Salt",out _))
            throw new InvalidDataException("Missing state/PIN fields.");
        var state=JsonSerializer.Deserialize<AppState>(json)??throw new InvalidDataException("Invalid timer state.");
        if(state.Hash==null||state.Salt==null||state.Days==null||state.OvertimeDays==null||state.Games==null||state.History==null||state.ActivityDays==null||state.ActivityFolders==null||state.PerGame==null)
            throw new InvalidDataException("Invalid state fields.");
        if((state.Hash.Length==0)!=(state.Salt.Length==0)||state.Hash.Length>0&&(Convert.FromBase64String(state.Hash).Length!=32||Convert.FromBase64String(state.Salt).Length!=32))
            throw new InvalidDataException("Invalid PIN data.");
        if(state.FinishingMinutes is <0 or >15)throw new InvalidDataException("Invalid finishing allowance.");
        if(state.Active is {} active&&(!double.IsFinite(active.FinishingReserveSeconds)||!double.IsFinite(active.FinishingUsedSeconds)||active.FinishingReserveSeconds<0||active.FinishingReserveSeconds>900||active.FinishingUsedSeconds<0||active.FinishingUsedSeconds>active.FinishingReserveSeconds))throw new InvalidDataException("Invalid finishing reserve.");
        return state;
    }
    public void Save(AppState state,bool refreshBackup=false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";
        WriteTemp(state,tmp);
        if(File.Exists(path))File.Replace(tmp,path,path+".bak",true);
        else{File.Move(tmp,path);refreshBackup=true;}
        if(refreshBackup||!File.Exists(path+".bak")){WriteTemp(state,path+".bak.tmp");File.Move(path+".bak.tmp",path+".bak",true);}
    }
    private static void WriteTemp(AppState state,string tmp)
    {
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, state);
            stream.Flush(true);
        }

    }
}
