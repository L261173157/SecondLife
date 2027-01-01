using SecondLife;
using System.Text.Json;

if(args.Length==1 && args[0]=="--year") { YearTests.Run(); return; }
if(args.Length==2 && args[0]=="--economy") { EconomyTests.Run(int.Parse(args[1])); return; }
if(args.Length==4 && args[0]=="--live") { await Live.Run(int.Parse(args[1]),int.Parse(args[2]),int.Parse(args[3])); return; }
if(args.Length==4 && args[0]=="--live-plans") { await Live.Plans(int.Parse(args[1]),int.Parse(args[2]),int.Parse(args[3])); return; }
if(args.Length==4 && args[0]=="--live-genesis") { await Live.Genesis(int.Parse(args[1]),int.Parse(args[2]),int.Parse(args[3])); return; }
void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}

var brain = new FixtureBrain();
foreach (int n in new[] {300,500})
{
    var town = World.Create(n);
    Check(town.People.Select(p=>p.Name).Distinct().Count()==n,"duplicate names");
    town.People[0].Meals = 0;
    int age = town.People[1].AgeDays;
    for (int i=0;i<7200;i++)
    {
        town.Advance(.5);
        while (town.Queue.Count>0) await town.ProcessNext(brain);
    }
    Check(town.Seconds==3600 && town.Completed==2*n && town.People[1].AgeDays==age+1,"clock or scheduling");
    Check(town.People.All(p=>p.Memory!=""), "missed reflection");
    Console.WriteLine($"{n} residents: {town.Completed} decisions/day, clock={town.Clock}");
    town.People[0].Meals=0;
    town.People[0].Plan="休息";
    town.People[0].Hunger=24;
    town.Food=1;
    Check(town.Eat(),"feed player during starvation test");
    town.Advance(7200);
    Check(!town.People[0].Alive && town.People[1].Alive,"hunger");
    for (int i=1;i<n;i++)
    {
        town.Speak(i,"你好");
        town.Pump(brain,2);
        Check(town.LastLine.StartsWith(town.People[i].Name),"wrong speaker");
    }
}
using var store = new Store(":memory:");
var w = World.Create(500);
w.Speak(0,"明天有船吗？");
await w.ProcessNext(new Offline());
Check(w.Failure!=null,"failure not detected");
var before = JsonSerializer.Serialize(w);
w.Advance(120);
await w.ProcessNext(brain);
store.Save(w);
w = store.Load()!;
Check(before==JsonSerializer.Serialize(w),"paused state changed");
await w.ProcessNext(brain,true);
await w.ProcessNext(brain,true);
Check(w.Failure==null && w.Completed==1 && w.Queue.Count==0,"retry duplicate");
foreach(bool local in new[] {true,false})
{
    using var client = new HttpClient(new Fake(local));
    var remote = new HttpBrain(client,new Uri("https://example.invalid"),"fixture",local);
    w.Speak(0,"你好");
    await w.ProcessNext(remote);
    Check(w.LastLine.Contains("测试回复") && w.Failure==null,"HTTP parsing");
}
var limited = new LimitedBrain(brain,1);
w.Speak(0,"再见");
await w.ProcessNext(limited);
w.Speak(0,"等等");
await w.ProcessNext(limited);
Check(w.Failure!=null && w.Queue.Count==1,"request cap");
Console.WriteLine("PASS: request cap, hunger, dialogue identity, pause, SQLite, retry, both HTTP formats (mock)");
var path = Path.GetTempFileName();
try
{
    var day = new DateOnly(2026, 1, 1);
    DailyBudget OpenBudget() => new(path, .000512m, 0, 1, () => day);
    var ids = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
    {
        try { return OpenBudget().Reserve(10); }
        catch (BudgetException) { return 0L; }
    })));
    var winner = ids.Single(id => id > 0);
    Check(OpenBudget().Summary().Contains("预留 0.000512"),"display hold");
    OpenBudget().Settle(winner, 1, 5);
    Check(OpenBudget().Summary().Contains("估算 0.000005  预留 0 "),"display settlement");
    OpenBudget().Settle(winner, 1, 0);
    using var client = new HttpClient(new Fake(false));
    var paid = new HttpBrain(client,new Uri("https://example.invalid"),"test",false,OpenBudget());
    await w.ProcessNext(paid,true);
    Check(w.Failure?.Contains("预算") == true && w.Queue.Count == 1,"persistent cap");
    day = day.AddDays(1);
    await w.ProcessNext(paid,true);
    Check(w.Failure == null && w.Queue.Count == 0,"next day retry");
    w.Speak(0,"你好");
    await w.ProcessNext(paid);
    Check(w.Failure?.Contains("预算") == true,"missing usage hold");
    day = day.AddDays(1);
    using var timeout = new HttpClient(new TimeoutHandler());
    await w.ProcessNext(new HttpBrain(timeout,new Uri("https://example.invalid"),"test",false,OpenBudget()),true);
    Check(w.Failure?.Contains("Canceled") == true,"timeout pause");
    await w.ProcessNext(paid,true);
    Check(w.Failure?.Contains("预算") == true,"timeout hold");
    foreach (bool local in new[]{true,false})
    {
        day = day.AddDays(1);
        using var metered = new HttpClient(new Fake(local,true));
        var model = new HttpBrain(metered,new Uri("https://example.invalid"),"test",local,OpenBudget());
        await w.ProcessNext(model,true);
        w.Speak(0,"你好");
        await w.ProcessNext(model);
        Check(w.Failure == null && w.Queue.Count == 0,"reported usage release");
        w.Speak(0,"再见");
    }
    Console.WriteLine("PASS: timeout hold and both usage formats");
    Console.WriteLine("PASS: concurrent budget, settlement, restart, rollover, missing usage");
}
finally { File.Delete(path); }
foreach (int n in new[]{300,500})
{
    var town = World.Create(n);
    town.Seconds = 900;
    for (int i=0;i<n;i++) town.Queue.Add(new(++town.Serial,i,"规划","",town.Seconds));
    var gate = new Gate();
    town.Pump(gate,4);
    town.Speak(10,"早");
    gate.Resolve();
    town.Advance(1);
    // Advance also schedules ordinary residents.
    for (int step=0; town.Queue.Count>0 && step<500; step++)
    {
        town.Pump(gate,4);
        Check(town.Active<=4,"capacity");
        if(step==0) Check(gate.Jobs.Any(j=>j.Kind=="对话"),"priority");
        gate.Resolve();
        town.Advance(1);
    }
    Check(town.Completed==town.Serial && town.People.All(x=>x.Plan=="休息") && town.OverdueCompleted==0,"burst");
    Console.WriteLine($"burst {n}: peak {town.PeakPending}, longest queue wait {town.MaxWait}s, overdue {town.OverdueCompleted}");
}
var stalled = World.Create(300);
stalled.Advance(360);
var blocked = new Gate();
stalled.Pump(blocked,4);
Check(stalled.Queue.Any(stalled.Overdue),"backlog");
blocked.Resolve(true);
stalled.Pump(blocked,4);
Check(stalled.Failure!=null && stalled.Completed==0 && stalled.Active==0,"cancel siblings");
store.Save(stalled);
stalled = store.Load()!;
stalled.Pump(brain,4,true);
Check(stalled.Completed==1 && stalled.Failure==null,"retry failed only");
Console.WriteLine("PASS: backlog, failure barrier, saved retry");
int calls = 0;
Task<int> Simulate(int current, HistoryPeriod period, CancellationToken token)
{
    Check(current == period.StartDay,"history gap");
    calls++;
    return Task.FromResult(period.EndDay);
}
try
{
    await store.GenerateHistory(42,0,Simulate,(day,_) => {
        if (day > 32400) throw new InvalidDataException();
    });
    throw new Exception("bad period committed");
}
catch (InvalidDataException) { Check(calls==91,"season boundary"); }
for (int i=0;i<2;i++)
    Check(await store.GenerateHistory(42,0,Simulate,(_,_)=>{})==36000 && calls==131,"history replay");
Console.WriteLine("PASS: 90 years + 40 seasons, failed validation, resume, reload");
var historian=new Historian();
using var historyClient=new HttpClient(historian);
var author=new HttpBrain(historyClient,new Uri("https://example.invalid"),"mock",true);
var file=Path.GetTempFileName();
try
{
    var date=new DateOnly(2026,1,1);
    var money=new DailyBudget(file,1,0,1,()=>date,123,.000512m);
    money.Reserve(1);
    date=date.AddDays(1);
    try { money.Reserve(1); throw new Exception("genesis cap ignored"); }
    catch (BudgetException) { Check(money.Summary().Contains("预留 0 "),"daily rollback"); }
    using (var first=new Store(file))
    {
        try { await first.CreateTown(123,25,author,_=>{},default); throw new Exception("outage ignored"); }
        catch (HttpRequestException) { Check(first.Load()==null,"partial town opened"); }
    }
    historian.Interrupt=false;
    using var second=new Store(file);
    var generated=await second.CreateTown(123,25,author,_=>{},default);
    var history=generated.Origins!;
    Check(historian.Calls==133 && history.Events.Count==130 && history.Transfers.Count>110,"resume");
    Check(history.Shares.Count>0 && history.County.Count==130 && history.Player!.Parent>=0,"kinship and county");
    Check(history.Transfers.All(t=>history.People[t.From].Death==t.Day && history.People[t.To].Parent==t.From),"succession");
    var last=history.Events.Last().Story.Family;
    Resident Owner(int offset)=>generated.People.Single(p=>p.Identity==history.Homes[(last+offset)%110].Owner);
    Check(Owner(0).Knowledge.Any(o=>o.Event==130 && o.Text.Contains("87文")),"private amount");
    Check(Owner(2).Knowledge.Single(o=>o.Event==130).Kind=="目击" &&
        Owner(3).Knowledge.Single(o=>o.Event==130).Source==Owner(2).Identity &&
        Owner(4).Knowledge.All(o=>o.Event!=130),"knowledge scope");
    Check(JsonSerializer.Serialize(second.Load())==JsonSerializer.Serialize(generated),"world reload");
    generated.Speak(0,"明早帮工，八十文");
    await generated.ProcessNext(brain);
    second.Save(generated);
    var reopened=second.Load()!;
    Check(reopened.People[0].Conversations.Single().Heard=="明早帮工，八十文" &&
        reopened.People.Skip(1).All(p=>p.Conversations.Count==0),"private dialogue");
    Check(history.Workshops.All(shop=>shop.Operator==history.Homes[shop.Family].Owner),"workshop inheritance");
    Check(generated.People.Where(p=>p.AgeDays<14*360).All(p=>p.Knowledge.All(k=>k.Kind!="实践")),"early skill");
    var freight=second.Load()!;
    freight.Origins!.County.Add(new(36000,3000,"县衙","水路",true,10));
    freight.Seconds=1100;
    freight.People[1].Place=1;
    Check(freight.Dispatch(0,8) && !freight.Dispatch(0,1),"in transit");
    freight.Advance(145);
    second.Save(freight);
    freight=second.Load()!;
    Check(freight.Away(0) && freight.Warehouse.GetValueOrDefault("茶")==0,"early delivery");
    freight.Advance(155);
    Check(freight.Warehouse["茶"]==8 && !freight.Freight.Single().Informed.Contains(1),"blind courier");
    second.Save(freight);
    freight=second.Load()!;
    freight.Advance(10);
    freight.People[1].Place=freight.People[0].Place;
    Check(freight.Warehouse["茶"]==8 && freight.Relay(1,0,1) && !freight.Relay(1,0,1),"freight duplicate");
    Console.WriteLine("PASS: cross-region transit, single arrival, witness and relay");
    history.Homes[0]=history.Homes[0] with {Coins=history.Homes[0].Coins+1};
    history.Homes[1]=history.Homes[1] with {Coins=history.Homes[1].Coins-1};
    try { history.Verify(36000); throw new Exception("unrecorded transfer"); }
    catch (InvalidDataException) { }
    Console.WriteLine($"PASS: {generated.People.Length} living, {history.Transfers.Count} transfers, 130 episodes, private memory, restart");
}
finally { File.Delete(file); }
// A small model fences its JSON and genesis has to read it all the same; with structured output on,
// every request for a record carries that record's own shape.
Check(HttpBrain.FirstObject("```json\n{\"a\":1}\n```")=="{\"a\":1}" && HttpBrain.FirstObject("好的：{\"a\":\"}{\\\"\":1} 以上。")=="{\"a\":\"}{\\\"\":1}" &&
    HttpBrain.FirstObject("{\"a\":[1,2]") is null && HttpBrain.FirstObject("没有") is null,"first object in a reply");
var fencer=new Fencer();
using var fenced=new HttpClient(fencer);
string[] files=[Path.GetTempFileName(),Path.GetTempFileName(),Path.GetTempFileName()];
try
{
    using var plainStore=new Store(files[0]);
    var town=await plainStore.CreateTown(321,30,new HttpBrain(fenced,new Uri("https://example.invalid/v1/chat/completions"),"mock",false),_=>{},default);
    Check(town.Origins!.Events.Count==130 && town.Origins.Region!.Families==110 && fencer.Shaped==0,"fenced genesis");
    fencer.Reset();
    using var shapedStore=new Store(files[1]);
    var bound=await shapedStore.CreateTown(321,30,new HttpBrain(fenced,new Uri("https://example.invalid/v1/chat/completions"),"mock",false,
        constrained:true),_=>{},default);
    Check(bound.Origins!.Region!.Families==110 && fencer.Shaped==132 && fencer.WellShaped && fencer.Plain && fencer.Hot==132,"shaped genesis");
    // A reply that repeats until it is cut off, or a map with too few trades, is asked for again in other
    // words; a trade named twice is kept once.
    fencer.Reset(); fencer.Loop=2; fencer.Duplicates=true; fencer.Short=true;
    using var loopedStore=new Store(files[2]);
    var looped=await loopedStore.CreateTown(321,30,new HttpBrain(fenced,new Uri("https://example.invalid/v1/chat/completions"),"mock",false,
        constrained:true),_=>{},default);
    Check(looped.Origins!.Events.Count==130 && looped.Origins.Region!.Trades.Length==4 && fencer.Shaped==135 && fencer.Looped==2 &&
        looped.Origins.Events.All(e=>e.Story.Event=="修船"),"repeated reply asked again");
}
finally { foreach(string scratch in files) File.Delete(scratch); }
Console.WriteLine("PASS: fenced JSON read, genesis requests carry their shape, repeated replies asked again");
LifeTests.Run();
EvolutionTests.Run();
UpgradeTests.Run();
SocietyTests.Run();
InstitutionTests.Run();
SuccessionTests.Run();
GovernanceTests.Run();
ConflictTests.Run();
IndustryTests.Run();
TeaTests.Run();
InventionTests.Run();
OffersTests.Run();
class Offline : IBrain
{
    public Task<Decision> Decide(Request job,Resident actor,CancellationToken token) => throw new HttpRequestException();
}
class TimeoutHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        => throw new TaskCanceledException();
}
class Fake(bool local, bool report=false) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
    {
        string content = JsonSerializer.Serialize(new Decision("测试回复"));
        return Task.FromResult(new HttpResponseMessage { Content = new StringContent(
            local ? JsonSerializer.Serialize(new {response=content,prompt_eval_count=1,eval_count=0}) :
            JsonSerializer.Serialize(new {usage=report ? new {prompt_tokens=1,completion_tokens=0} : null,choices=new[]{new {message=new {content}}}})) });
    }
}

class Gate : IBrain
{
    private readonly Dictionary<Request,TaskCompletionSource<Decision>> pending = [];
    public IEnumerable<Request> Jobs => pending.Keys;
    public Task<Decision> Decide(Request job,Resident actor,CancellationToken token)
    {
        if (Jobs.Any(j=>j.Actor==job.Actor)) throw new Exception("actor overlap");
        var source = new TaskCompletionSource<Decision>();
        pending.Add(job,source);
        return source.Task;
    }
    public void Resolve(bool fail=false)
    {
        foreach (var source in pending.Values)
        {
            if (fail) source.SetException(new HttpRequestException());
            else source.SetResult(new Decision("早","休息"));
            fail=false;
        }
        pending.Clear();
    }
}

// A chat-completions model that fences its JSON unless the request names a shape, and checks that shape.
class Fencer : HttpMessageHandler
{
    public int Shaped;
    public bool WellShaped=true,Plain=true,Duplicates,Short;
    public int ShortGiven;
    // How many times to answer a story with a reply that repeats until it is cut off, and how many were given.
    public int Loop,Looped;
    public int Hot;
    public void Reset() { Shaped=0; Hot=0; ShortGiven=0; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        using var json=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        var root=json.RootElement;
        string asked=root.GetProperty("messages")[1].GetProperty("content").GetString()!;
        // Chinese reaches the model as Chinese: escaped, a small model copies the escapes and loses its way.
        Plain&=!asked.Contains("\\u");
        using var prompt=JsonDocument.Parse(asked);
        bool region=prompt.RootElement.ValueKind==JsonValueKind.Number;
        JsonElement family=default;
        bool story=!region && prompt.RootElement.TryGetProperty("Family",out family);
        string[] keys=region ? ["Terrain","Street","County","Route","Product","Trades","Families","Wealth"] :
            story ? ["Event","Response","Family","Loan","Repayment"] : ["Text","Child"];
        object data=region ? new Region("山间河谷","东街","邻县","水路","茶",Short && ShortGiven++==0 ? ["船家","木匠","农户"] :
            Duplicates ? ["船家","船家","茶商","木匠","农户"] : ["船家","茶商","木匠","农户"],110,3000) :
            story ? new Episode("修船","请木匠帮忙",family.GetInt32(),family.GetInt32()%7==0?87:0,family.GetInt32()%7==0?12:0) :
            new LifeStory("自幼在渡口长大");
        string content=JsonSerializer.Serialize(data);
        if(root.TryGetProperty("response_format",out var format))
        {
            var schema=format.GetProperty("json_schema").GetProperty("schema");
            var properties=schema.GetProperty("properties");
            Shaped++;
            // A field's limit from its record travels with the shape.
            WellShaped&=schema.GetProperty("required").EnumerateArray().Select(r=>r.GetString()).ToHashSet().SetEquals(keys) &&
                properties.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(keys) &&
                !schema.GetProperty("additionalProperties").GetBoolean() && format.GetProperty("type").GetString()=="json_schema" &&
                (region ? properties.GetProperty("Terrain").GetProperty("maxLength").GetInt32()==12 &&
                    properties.GetProperty("Trades").GetProperty("minItems").GetInt32()==4 && properties.GetProperty("Trades").GetProperty("maxItems").GetInt32()==20 :
                story ? properties.GetProperty("Response").GetProperty("maxLength").GetInt32()==60 :
                properties.GetProperty("Text").GetProperty("maxLength").GetInt32()==100) &&
                (region ? properties.GetProperty("Trades").GetProperty("type").GetString()=="array" :
                story || properties.GetProperty("Child").GetProperty("anyOf")[1].GetProperty("type").GetString()=="null");
        }
        else content="```json\n"+content+"\n```";
        Hot+=root.TryGetProperty("temperature",out var heat) && heat.GetDouble()>.5 ? 1 : 0;
        if(story && Looped<Loop)
        {
            Looped++;
            content="{\"Event\":\"租期为第12年。\"+\"租期为第12年。";
        }
        return new HttpResponseMessage {Content=new StringContent(JsonSerializer.Serialize(new {choices=new[]{new {message=new {content}}}}))};
    }
}

class Historian : HttpMessageHandler
{
    public int Calls;
    public bool Interrupt=true;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        Calls++;
        if (Interrupt && Calls==65) throw new HttpRequestException();
        using var json=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        using var prompt=JsonDocument.Parse(json.RootElement.GetProperty("prompt").GetString()!);
        var root=prompt.RootElement;
        object data=root.ValueKind==JsonValueKind.Number ?
            new Region("山间河谷","东街","邻县","水路","茶",["船家","茶商","木匠","农户"],110,3000) :
            root.TryGetProperty("Family",out var family) ?
                new Episode("修船","请木匠帮忙",family.GetInt32(),87,12) :
                new Decision("自幼在渡口长大");
        return new HttpResponseMessage {Content=new StringContent(JsonSerializer.Serialize(new {response=JsonSerializer.Serialize(data)}))};
    }
}
