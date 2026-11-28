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
