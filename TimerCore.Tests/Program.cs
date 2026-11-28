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
