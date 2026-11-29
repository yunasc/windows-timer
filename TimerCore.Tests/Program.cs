using WindowsTimer.Core;
static void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine("PASS " + name); }
// Verify the same session rules used by Dashboard.Tick, not a second clock implementation.
Check(!SessionRules.ChargeSample(true,false,1,false),"inactive does not charge");
Check(SessionRules.Crossed(1801,1800,3600)==Warning.Half,"half");
Check(SessionRules.Crossed(601,600,3600)==Warning.TenMinutes,"ten minutes");
Check(SessionRules.Crossed(301,300,3600)==Warning.FiveMinutes,"five minutes");
Check(SessionRules.Crossed(61,60,3600)==Warning.OneMinute,"one minute");
Check(SessionRules.Crossed(11,10,3600)==Warning.TenSeconds,"ten seconds");
Check(SessionRules.Crossed(10,9,3600)==Warning.None,"no repeat");
Check(SessionRules.EffectiveRemaining(60,65,100)==0,"expiry clamp");
Check(SessionRules.EffectiveRemaining(60,10,20)==20,"remaining respects available budget");
Check(SessionRules.EffectiveRemaining(3600+300,3600,600)==300,"extension");
Check(SessionRules.Crossed(3600,9,3600)==Warning.TenSeconds,"highest urgency after delayed update");

// Actual production persistence/budget model lives in TimerCore.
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
var overtime=new WindowsTimer.AppState{DailyMinutes=60,WeeklyMinutes=120};
overtime.Charge(monday,"Game",3600);overtime.Record(monday,"Game",1800,true);
Check(overtime.Used(monday)==5400&&overtime.BudgetUsed(monday)==3600&&overtime.Left(monday.AddDays(1))==3600,"overtime does not consume tomorrow's weekly budget");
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

var guard=new WindowsTimer.AppState { DailyMinutes=90,WeeklyMinutes=480 };
Check(guard.MayStart(monday),"session initially permitted");
guard.Hold(monday,"Close");
Check(!guard.MayStart(monday)&&guard.Left(monday)>0,"expired session blocks restart even with daily budget");
guard=System.Text.Json.JsonSerializer.Deserialize<WindowsTimer.AppState>(System.Text.Json.JsonSerializer.Serialize(guard))!;
Check(!guard.MayStart(monday)&&guard.SessionHoldAction=="Close","session hold survives restart and focus changes");
guard.ReleaseHold();Check(guard.MayStart(monday),"parent releases session hold");
guard.Hold(monday,"Warn only");Check(guard.MayStart(monday.AddDays(1)),"session hold resets next day");
guard.Charge(monday, "Game",90*60);guard.ReleaseHold();Check(!guard.MayStart(monday),"parent hold release cannot override daily cap");
Check(SessionRules.Stage(301)==OverlayStage.None&&SessionRules.Stage(300)==OverlayStage.Orange,"orange boundary");
Check(SessionRules.Stage(60)==OverlayStage.Red&&SessionRules.Stage(10)==OverlayStage.Final&&SessionRules.Stage(0)==OverlayStage.Finished,"red pulse finish boundaries");
Check(SessionRules.Crossed(301,299,3600)==Warning.FiveMinutes&&SessionRules.Crossed(61,59,3600)==Warning.OneMinute,"production warning transitions");
Check(SessionRules.Crossed(1000,9,3600)==Warning.TenSeconds&&SessionRules.Crossed(9,0,3600)==Warning.Expired,"production delayed tick and expiry");
Check(!SessionRules.ChargeSample(true,false,0.25,false)&&!SessionRules.ChargeSample(false,true,0.25,false),"focus changes do not charge");
Check(!SessionRules.ChargeSample(true,true,20,false)&&SessionRules.ChargeSample(true,true,20,true),"ambiguous foreground gap vs manual");
Check(SessionRules.CanApplyUpdate(false,false,false)&&!SessionRules.CanApplyUpdate(true,false,false)&&!SessionRules.CanApplyUpdate(false,true,false)&&!SessionRules.CanApplyUpdate(false,false,true),"update idle gate");
string metadata(string tag,string digest,long size)=>System.Text.Json.JsonSerializer.Serialize(new{tag_name=tag,assets=new[]{new{name="WindowsTimer.exe",digest,size}}});
string goodHash="sha256:"+new string('a',64);
Check(ReleaseInfo.Parse(metadata("v0.0.2",goodHash,100),new Version(0,0,1,0))?.Version==new Version(0,0,2,0),"new release version");
Check(ReleaseInfo.Parse(metadata("v0.0.1",goodHash,100),new Version(0,0,1,0))==null&&ReleaseInfo.Parse(metadata("v0.0.1",goodHash,100),new Version(0,0,2,0))==null,"no downgrade or same version");
void Reject(string json,string label){try{ReleaseInfo.Parse(json,new Version(0,0,1,0));throw new Exception(label);}catch(System.IO.InvalidDataException){Check(true,label);}}
Reject(metadata("v0.0.2","sha256:bad",100),"reject bad release digest");
Reject(metadata("v0.0.2",goodHash,0),"reject empty release");
Reject(metadata("v0.0.2",goodHash,300000001),"reject oversize release");
Reject(metadata("v0.0.2-beta",goodHash,100),"reject invalid release version");

var stateDir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"WindowsTimer-recovery-"+Guid.NewGuid());
try
{
    var path=System.IO.Path.Combine(stateDir,"state.json");var store=new WindowsTimer.StateStore(path);
    var enrolled=new WindowsTimer.AppState();enrolled.SetPin("654321");enrolled.Hold(monday,"Close");store.Save(enrolled);
    enrolled.DailyMinutes=77;store.Save(enrolled);
    System.IO.File.WriteAllText(path,"{broken");
    var recovered=store.Load();
    Check(recovered.Hash==enrolled.Hash&&recovered.Held(monday)&&recovered.DailyMinutes==60,"corrupt primary recovers previous PIN and hold");
    recovered.DailyMinutes=80;store.Save(recovered);
    System.IO.File.Delete(path);
    Check(store.Load().Hash==enrolled.Hash,"missing primary recovers PIN");
    System.IO.File.WriteAllText(path,"{}");System.IO.File.WriteAllText(path+".bak","null");
    try{store.Load();throw new Exception("corrupt state must fail closed");}catch(System.IO.InvalidDataException){Check(true,"both invalid fail closed without PIN reset");}
}
finally{if(System.IO.Directory.Exists(stateDir))System.IO.Directory.Delete(stateDir,true);}

Check(SessionRules.Crossed(599,598,3600)==Warning.None,"production warning does not repeat");
var pinDir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"WindowsTimer-auth-backup-"+Guid.NewGuid());
try
{
    var file=System.IO.Path.Combine(pinDir,"state.json");var pinStore=new WindowsTimer.StateStore(file);
    var pinState=new WindowsTimer.AppState();pinStore.Save(pinState);
    pinState.SetPin("123456");pinStore.Save(pinState,true);
    System.IO.File.WriteAllText(file,"{}");
    Check(pinStore.Load().Hash==pinState.Hash,"enrollment backup cannot restore blank PIN");
    pinState.SetPin("654321");pinStore.Save(pinState,true);
    System.IO.File.Delete(file);
    Check(pinStore.Load().Hash==pinState.Hash,"PIN change refreshes backup credentials");
}
finally{if(System.IO.Directory.Exists(pinDir))System.IO.Directory.Delete(pinDir,true);}

// Both release channels share a version but never silently substitute the other package.
string channelMetadata=System.Text.Json.JsonSerializer.Serialize(new{tag_name="v0.0.9",assets=new[]{new{name="WindowsTimer.exe",digest=goodHash,size=90_000_000L},new{name="WindowsTimer-lite.exe",digest="sha256:"+new string('b',64),size=200_000L}}});
Check(ReleaseInfo.Parse(channelMetadata,new Version(0,0,8,0))?.Size==90_000_000L,"standalone update stays standalone");
Check(ReleaseInfo.Parse(channelMetadata,new Version(0,0,8,0),"WindowsTimer-lite.exe")?.Size==200_000L,"lite update selects exact asset");
try{ReleaseInfo.Parse(metadata("v0.0.9",goodHash,100),new Version(0,0,8,0),"WindowsTimer-lite.exe");throw new Exception("missing lite asset must not fall back");}catch(System.IO.InvalidDataException){Check(true,"missing lite asset rejected");}

// Minecraft Java is recognized from the game's own entry point, whichever launcher started it.
string[] Launch(string main,params string[] rest)=>new[]{"-Xmx2G","-cp","libraries.jar",main}.Concat(rest).ToArray();
Check(WindowsTimer.MinecraftJava.IsClient(Launch("net.minecraft.client.main.Main","--username","Player","--version","1.21.1")),"vanilla Minecraft client");
Check(WindowsTimer.MinecraftJava.IsClient(Launch("cpw.mods.bootstraplauncher.BootstrapLauncher","--launchTarget","forgeclient")),"Forge client from TLauncher");
Check(WindowsTimer.MinecraftJava.IsClient(Launch("net.minecraft.launchwrapper.Launch","--tweakClass","optifine.OptiFineTweaker")),"OptiFine client");
Check(WindowsTimer.MinecraftJava.IsClient(Launch("org.quiltmc.loader.impl.launch.knot.KnotClient")),"Quilt client");
Check(!WindowsTimer.MinecraftJava.IsClient(new[]{"-jar","C:\\Games\\TLauncher\\TLauncher.jar"}),"TLauncher itself is not the game");
Check(!WindowsTimer.MinecraftJava.IsClient(Launch("cpw.mods.bootstraplauncher.BootstrapLauncher","--launchTarget","forgeserver")),"Forge server is not play");
Check(!WindowsTimer.MinecraftJava.IsClient(Launch("net.minecraft.launchwrapper.Launch","nogui")),"server with nogui is not play");
Check(!WindowsTimer.MinecraftJava.IsClient(new[]{"-cp","app.jar","com.jetbrains.Main"})&&!WindowsTimer.MinecraftJava.IsClient(null),"unrelated Java is not Minecraft");
Check(WindowsTimer.MinecraftJava.CoversAnyClient("net.minecraft.client.main.Main")&&WindowsTimer.MinecraftJava.CoversAnyClient(WindowsTimer.MinecraftJava.AnyClient)&&!WindowsTimer.MinecraftJava.CoversAnyClient("TLauncher.jar"),"old Minecraft rules cover every launcher");

// "Add a game" list: helper programs are hidden, groups keep a fixed order, Minecraft leads the games.
Check(WindowsTimer.GamePicker.IsNoise(@"C:\Games\X\unins000.exe")&&WindowsTimer.GamePicker.IsNoise(@"C:\Games\X\UnityCrashHandler64.exe")&&WindowsTimer.GamePicker.IsNoise(@"C:\Games\X\EasyAntiCheat_Setup.exe")&&WindowsTimer.GamePicker.IsNoise(@"C:\Games\X\vcredist_x64.exe"),"installers and helpers are hidden");
Check(!WindowsTimer.GamePicker.IsNoise(@"C:\Games\Terraria\Terraria.exe")&&!WindowsTimer.GamePicker.IsNoise(@"C:\Roblox\RobloxPlayerBeta.exe")&&!WindowsTimer.GamePicker.IsNoise(""),"real games stay");
var anyMinecraft=new WindowsTimer.GameRule("Minecraft: Java Edition","",WindowsTimer.MinecraftJava.AnyClient);
var arranged=WindowsTimer.GamePicker.Arrange(new WindowsTimer.GameCandidate[]{
    new(new("Zoo","z.exe"),WindowsTimer.GamePicker.Other,""),
    new(new("Alpha","a.exe"),WindowsTimer.GamePicker.Games,"Steam"),
    new(anyMinecraft,WindowsTimer.GamePicker.Games,""),
    new(new("Roblox","r.exe"),WindowsTimer.GamePicker.OpenNow,""),
    new(new("Roblox again","R.EXE"),WindowsTimer.GamePicker.Other,"")});
Check(string.Join(",",arranged.Select(x=>x.Rule.Name))=="Roblox,Minecraft: Java Edition,Alpha,Zoo","groups in order, Minecraft first among games, duplicates dropped");
Check(WindowsTimer.GamePicker.Search(arranged,"steam").Single().Rule.Name=="Alpha"&&WindowsTimer.GamePicker.Search(arranged,"  ").Length==4,"search by name or hint");

Check(SessionRules.FinishingReserve(3600,5)==300&&SessionRules.FinishingReserve(60,5)==20&&SessionRules.FinishingReserve(3600,0)==0,"reserve bounded by session and settings");
var calmSession=new WindowsTimer.ActiveSession{CalmMode=true,BudgetSeconds=3600,FinishingReserveSeconds=300};
Check(calmSession.AdvanceCalm(900,1)==CalmReminder.Plan&&calmSession.AdvanceCalm(899,1)==CalmReminder.None,"one planning cue");
Check(calmSession.AdvanceCalm(299,2)==CalmReminder.Finish&&calmSession.FinishingUsedSeconds==1,"charge only portion inside reserve");
calmSession.AdvanceCalm(289,10);
calmSession=System.Text.Json.JsonSerializer.Deserialize<WindowsTimer.ActiveSession>(System.Text.Json.JsonSerializer.Serialize(calmSession))!;
Check(calmSession.FinishingStarted&&calmSession.PlanningShown&&calmSession.FinishingUsedSeconds==11,"calm phase and used reserve persist");
calmSession.BudgetSeconds+=300;
Check(calmSession.AdvanceCalm(588,1)==CalmReminder.None&&calmSession.FinishingUsedSeconds==12,"parent extension does not reset reserve");
calmSession.AdvanceCalm(0,600);
Check(calmSession.FinishingUsedSeconds==300,"reserve usage bounded");
Check(SessionRules.EndKind("Finished early")==SessionEnd.Voluntary&&SessionRules.EndKind("Expired: Warn only")==SessionEnd.LimitReached&&!SessionRules.EnforcementRequested("Expired: Warn only")&&SessionRules.EnforcementRequested("Expired: Close")&&SessionRules.EndKind("Limits disabled by parent")==SessionEnd.Other,"honest ending categories including legacy history");
Check(new WindowsTimer.AppState().CalmMode&&new WindowsTimer.AppState().FinishingMinutes==5,"calm default for new sessions");
