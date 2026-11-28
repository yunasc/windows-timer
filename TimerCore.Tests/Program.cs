using WindowsTimer.Core;
static void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine("PASS " + name); }
var c = new SessionClock(TimeSpan.FromMinutes(60));
Check(c.Advance(TimeSpan.FromMinutes(30), false) == Warning.None && c.Elapsed == TimeSpan.Zero, "inactive does not charge");
Check(c.Advance(TimeSpan.FromMinutes(30), true) == Warning.Half, "half");
Check(c.Advance(TimeSpan.FromMinutes(20), true) == Warning.TenMinutes, "ten minutes");
Check(c.Advance(TimeSpan.FromMinutes(5), true) == Warning.FiveMinutes, "five minutes");
Check(c.Advance(TimeSpan.FromMinutes(4), true) == Warning.OneMinute, "one minute");
Check(c.Advance(TimeSpan.FromSeconds(50), true) == Warning.TenSeconds, "ten seconds");
Check(c.Advance(TimeSpan.FromSeconds(1), true) == Warning.None, "no repeat");
Check(c.Advance(TimeSpan.FromMinutes(5), true) == Warning.Expired && c.Elapsed == c.Budget, "expiry clamp");
Check(c.Advance(TimeSpan.FromSeconds(1), true) == Warning.None, "expiry once");
c.Extend(TimeSpan.FromMinutes(5));
Check(c.Remaining == TimeSpan.FromMinutes(5), "extension");
var late = new SessionClock(TimeSpan.FromMinutes(60));
Check(late.Advance(TimeSpan.FromMinutes(59.9), true) == Warning.TenSeconds, "highest urgency after delayed update");

// Actual persistence/budget model is linked into this dependency-free test executable.
var state = new WindowsTimer.AppState { DailyMinutes=90, WeeklyMinutes=480 };
var monday = new DateOnly(2026,11,23);
Check(WindowsTimer.AppState.Monday(monday.AddDays(6))==monday, "Monday week boundary");
for(int i=0;i<5;i++) state.Charge(monday.AddDays(i),"Game A",80*60);
var saturday=monday.AddDays(5);
Check(state.Charge(saturday,"Game B",90*60)==80*60, "weekly cap lower than daily");
Check(state.Left(saturday)==0 && state.WeekUsed(saturday)==480*60, "weekly exhausted");
state.Record(saturday,"Game B",120,true);
Check(state.Used(saturday)==82*60 && state.Left(saturday)==0 && state.OvertimeDays[WindowsTimer.AppState.Key(saturday)]==120,"overtime tracked without budget");
Check(state.Left(monday.AddDays(7))==90*60, "next week reset");
var restored=System.Text.Json.JsonSerializer.Deserialize<WindowsTimer.AppState>(System.Text.Json.JsonSerializer.Serialize(state))!;
Check(restored.Left(saturday)==0 && restored.PerGame["Game B"]==82*60,"budget survives restart");
restored.Active=new(){Started=DateTimeOffset.UtcNow,BudgetSeconds=3600,UsedSeconds=1380};
restored=System.Text.Json.JsonSerializer.Deserialize<WindowsTimer.AppState>(System.Text.Json.JsonSerializer.Serialize(restored))!;
Check(restored.Active!.BudgetSeconds-restored.Active.UsedSeconds==2220,"active remaining survives restart");
state.SetPin("123456");
var now=DateTimeOffset.UtcNow;
Check(!state.Verify("000000",now)&&state.RetryAfter>now,"PIN backoff");
Check(!state.Verify("123456",now),"PIN retry blocked");
Check(state.Verify("123456",now.AddMinutes(6))&&state.FailedAttempts==0,"PIN valid after delay");
Check(state.Hash!="123456","PIN not plaintext");

// Independent entertainment accounting and classification.
var folders = new[]{new WindowsTimer.ActivityFolder("Custom engine",System.IO.Path.Combine(System.IO.Path.GetTempPath(),"game-builds"))};
var custom = System.IO.Path.Combine(folders[0].Path,"debug","engine.exe");
Check(WindowsTimer.ActivityTracker.Classify(custom,"Test build",null,null,folders,true)?.Name=="Custom engine","custom builds grouped");
Check(WindowsTimer.ActivityTracker.Classify(folders[0].Path+"-other"+System.IO.Path.DirectorySeparatorChar+"engine.exe","",null,null,folders,true)==null,"folder boundary");
Check(WindowsTimer.ActivityTracker.Classify("javaw.exe","Minecraft 1.21",null,null,folders,true)?.Name=="Minecraft","Minecraft Java title");
Check(WindowsTimer.ActivityTracker.Classify("javaw.exe","Custom modpack title",null,null,folders,true,true)?.Name=="Minecraft","Minecraft Java class");
Check(WindowsTimer.ActivityTracker.Classify("Minecraft.Windows.exe","",null,null,folders,true)?.Name=="Minecraft","Minecraft Bedrock executable");
Check(WindowsTimer.ActivityTracker.Classify("chrome.exe","Minecraft - YouTube - Google Chrome",null,null,folders,true)?.Category=="Video","YouTube is not Minecraft");
Check(WindowsTimer.ActivityTracker.Classify("chrome.exe","Minecraft - YouTube",null,null,folders,false)==null,"YouTube opt-out");
Check(WindowsTimer.ActivityTracker.Classify("javaw.exe","IntelliJ IDEA",null,null,folders,true)==null,"unrelated Java");
var stats = new WindowsTimer.AppState();
stats.RecordActivity(monday,"Games","Minecraft",60);
stats.RecordActivity(monday.AddDays(1),"Video","YouTube",120);
Check(stats.ActivityBetween(monday,monday.AddDays(6)).Values.Sum()==180&&stats.Used(monday)==0,"passive activity does not spend budget");

Check(WindowsTimer.ActivityTracker.Classify(System.IO.Path.Combine(folders[0].Path,"bf2142-recomp.exe"),"Battlefield 2142",null,null,folders,true)?.Name=="Custom engine","explicit folder overrides generic known game");
