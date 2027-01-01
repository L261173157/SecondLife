using SecondLife;
using System.Diagnostics;
using System.Text.Json;

static class Live
{
    public static async Task Run(int size,int days,int talks)
    {
        int realtime=int.Parse(Environment.GetEnvironmentVariable("SL_LIVE_SECONDS")??"0");
        if(realtime<0 || days<0 || talks<0 || realtime>0 && days>0) throw new ArgumentException("Use zero days for realtime sampling");
        bool secondary=Environment.GetEnvironmentVariable("SL_LIVE_PORT")=="18420";
        string run=secondary?".tools/llm/secondary":".tools/llm";
        int port=secondary?18420:18419;
        using var http=new HttpClient{Timeout=TimeSpan.FromSeconds(60)};
        http.DefaultRequestHeaders.Authorization=new("Bearer",File.ReadAllText(Path.Combine(run,"local.key")).Trim());
        var model=new HttpBrain(http,new Uri($"http://127.0.0.1:{port}/v1/chat/completions"),"qwen",false,constrained:true);
        var w=World.Create(size);
        var timer=Stopwatch.StartNew();
        var latency=new List<double>();
        long peak=0;
        using var db=new Store(":memory:");
        string[] lines=["今儿渡口水势如何？","你在镇上做什么营生？","家里人最近都好吗？","眼下可有空说会儿话？","市上有新茶吗？"];
        async Task Drain(int slots)
        {
            while(w.Queue.Count>0)
            {
                w.Pump(model,slots);
                peak=Math.Max(peak,System.Environment.WorkingSet);
                if(w.Failure!=null) throw new Exception($"{w.Failure} {w.Queue[0].Kind} completed={w.Completed}");
                if(w.Deceased && w.Active==0) throw new Exception("player died with pending work");
                if(w.Active>0) await Task.Delay(5);
            }
        }
        int echo=0;
        for(int i=0;i<talks;i++)
        {
            double start=timer.Elapsed.TotalMilliseconds;
            w.Speak(i%size,lines[i%lines.Length]);
            await Drain(1);
            if(w.Diary.Count!=0) throw new Exception("spurious agreement");
            var said=w.People[i%size].Conversations.Last().Said;
            if(said==lines[i%lines.Length] || said.Length<3) echo++;
            latency.Add(timer.Elapsed.TotalMilliseconds-start);
            if(i<3 || i%20==19)Console.WriteLine($"dialogue {i+1}: {latency.Last():F0} ms {w.LastLine}");
        }
        if(talks>0) Console.WriteLine($"echoOrShort={echo} P95={latency.Order().ElementAt((int)Math.Ceiling(.95*talks)-1):F0} ms");
        if(realtime>0)
        {
            var utc=DateTimeOffset.UtcNow;
            var clock=Stopwatch.StartNew();
            int peakQueue=0;
            bool strict=Environment.GetEnvironmentVariable("SL_STRICT_CLOCK")=="1";
            for(int second=1;second<=realtime;)
            {
                if(clock.Elapsed.TotalSeconds>=second)
                {
                    double wall=(DateTimeOffset.UtcNow-utc).TotalSeconds;
                    if(strict && Math.Abs(wall-second)>5)
                        throw new Exception($"wall clock gap: UTC={wall:F2}s active={clock.Elapsed.TotalSeconds:F2}s tick={second}");
                    w.Advance(1);
                    if(w.Seconds!=second) throw new Exception($"clock stalled at {w.Seconds}");
                    if(second%60==0) Console.WriteLine($"wall={clock.Elapsed.TotalSeconds:F2} second={second} pending={w.Queue.Count} count={w.Completed}");
                    second++;
                }
                peakQueue=Math.Max(peakQueue,w.Queue.Count);
                peak=Math.Max(peak,Environment.WorkingSet);
                w.Pump(model,8);
                if(w.Failure!=null) throw new Exception(w.Failure.ToString());
                await Task.Delay(20);
            }
            await Drain(8);
            Console.WriteLine($"utcElapsed={(DateTimeOffset.UtcNow-utc).TotalSeconds:F2}");
            Console.WriteLine($"realtime={realtime} peakQueue={peakQueue} maxWait={w.MaxWait} tail={clock.Elapsed.TotalSeconds-realtime:F2}s");
        }
        for(int d=0;d<days;d++)
        {
            for(int step=0;step<60;step++)
            {
                w.Advance(60);
                await Drain(8);
                if(step%5==4) Console.WriteLine($"{w.Clock} count={w.Completed} elapsed={timer.Elapsed.TotalSeconds:F1}s");
            }
            db.Save(w); w=db.Load()!;
        }
        Console.WriteLine($"DONE n={size} days={days} tasks={w.Completed} elapsed={timer.Elapsed.TotalSeconds:F1}s peakMB={peak/1048576}");
    }

    // What the model itself chooses when the new trades are open to it. One town with the county route
    // and tea at the post, several game days, every planning answer counted by action and by who gave it.
    public static async Task Plans(int size,int days,int _)
    {
        bool secondary=Environment.GetEnvironmentVariable("SL_LIVE_PORT")=="18420";
        string run=secondary?".tools/llm/secondary":".tools/llm";
        int port=secondary?18420:18419;
        using var http=new HttpClient{Timeout=TimeSpan.FromSeconds(60)};
        http.DefaultRequestHeaders.Authorization=new("Bearer",File.ReadAllText(Path.Combine(run,"local.key")).Trim());
        var model=new HttpBrain(http,new Uri($"http://127.0.0.1:{port}/v1/chat/completions"),"qwen",false,constrained:true);
        var origins=new Chronicle();
        origins.Found(new("河谷","东街","松县","商道","茶",["船家","茶商","木匠","农户"],110,500),123);
        origins.County.Add(new(36000,1000,"县衙","水路",true,40));
        var w=new World{Origins=origins,People=World.Create(size).People};
        w.Warehouse["茶"]=80;
        w.Food=3*days; // The player keeps to his own pantry and takes no part in the town's trade.
        // Every new trade is within someone's reach from the first morning: a third are short of coin,
        // a fifth have food to spare, the council has money for work relief, and innkeepers open with tea.
        for(int i=0;i<size;i++)
        {
            if(i%3==0) w.People[i].Cash=12;
            if(i%5==0) w.People[i].Meals=15;
        }
        w.LocalCouncil.Head=0; w.LocalCouncil.Fund=300; w.LocalCouncil.Tariff=true;
        for(int i=7;i<size;i+=8) { w.People[i].Stock["茶"]=20; w.People[i].Plan="经营茶铺"; }
        var tally=new Tally(model);
        var timer=Stopwatch.StartNew();
        async Task Drain(int slots)
        {
            while(w.Queue.Count>0)
            {
                w.Pump(tally,slots);
                if(w.Failure!=null)
                {
                    // An answer the engine rejects is counted, then asked again; a run that keeps failing ends here.
                    if(++tally.Rejected>200) throw new Exception($"{w.Failure} completed={w.Completed}");
                    w.Pump(tally,slots,true);
                }
                if(w.Deceased && w.Active==0) throw new Exception("player died with pending work");
                if(w.Active>0) await Task.Delay(5);
            }
        }
        try
        {
            for(int d=0;d<days;d++)
            {
                for(int step=0;step<60;step++)
                {
                    w.Advance(60);
                    if(w.PlayerHunger>=8) w.Eat();
                    await Drain(8);
                }
                Console.WriteLine($"day={d+1} {w.Clock} plans={w.Completed} tea={w.Warehouse["茶"]} cups={w.Ledger.Count(l=>l.Item=="喝茶")} "+
                    $"runs={w.Freight.Count(f=>f.Delivered!=null)} sold={w.Provision} hired={w.Ledger.Count(l=>l.Item=="工赈")} fund={w.LocalCouncil.Fund} alive={w.People.Count(p=>p.Alive)} "+
                    $"meals={w.People.Where(p=>p.Alive).Min(p=>p.Meals)}/{w.People.Where(p=>p.Alive).OrderBy(p=>p.Meals).ElementAt(size/2).Meals}/{w.People.Max(p=>p.Meals)} elapsed={timer.Elapsed.TotalSeconds:F0}s");
            }
        }
        // Whatever stopped the run, what was observed so far is still reported.
        finally { tally.Report(timer.Elapsed.TotalSeconds); }
        Console.WriteLine($"DONE n={size} days={days} tasks={w.Completed} elapsed={timer.Elapsed.TotalSeconds:F1}s");
    }

    // A hundred years of history from the real model: whether it keeps to what the engine asks of it
    // (plain JSON, the family it was given, a loan the neighbour can cover), how long that takes, and
    // what the opening town is like. With days above zero the new town is then left to the model.
    public static async Task Genesis(int seed,int age,int days)
    {
        bool secondary=Environment.GetEnvironmentVariable("SL_LIVE_PORT")=="18420";
        string run=secondary?".tools/llm/secondary":".tools/llm";
        int port=secondary?18420:18419;
        var probe=new Probe();
        using var http=new HttpClient(probe){Timeout=TimeSpan.FromSeconds(120)};
        http.DefaultRequestHeaders.Authorization=new("Bearer",File.ReadAllText(Path.Combine(run,"local.key")).Trim());
        // SL_JSON_SCHEMA=1 is what the game runs with when the server takes a shape; unset is its default.
        bool constrained=Environment.GetEnvironmentVariable("SL_JSON_SCHEMA")=="1";
        var model=new HttpBrain(http,new Uri($"http://127.0.0.1:{port}/v1/chat/completions"),"qwen",false,constrained:constrained);
        string file=Path.Combine(Path.GetTempPath(),$"secondlife-genesis-{seed}-{Environment.ProcessId}.db");
        var timer=Stopwatch.StartNew();
        World? town=null;
        try
        {
            using var store=new Store(file);
            town=await store.CreateTown(seed,age,model,_=>{},default);
            var history=town.Origins!;
            Console.WriteLine($"GENESIS_READY seed={seed} age={age} residents={town.People.Length} families={history.Homes.Count} events={history.Events.Count} "+
                $"transfers={history.Transfers.Count} debts={history.Debts.Count} marriages={history.Marriages.Count} elapsed={timer.Elapsed.TotalSeconds:F0}s");
            // What the suite asks of a generated town: every handover had its parties as they were, a
            // workshop is run by the owner of its house, the player has a parent, and nobody knows
            // something from before he was born or from a person who never existed.
            Console.WriteLine("GENESIS_CHECKS "+
                $"transfers={history.Transfers.All(t=>history.People[t.From].Death==t.Day && history.People[t.To].Parent==t.From)} "+
                $"workshops={history.Workshops.All(shop=>shop.Operator==history.Homes[shop.Family].Owner)} "+
                $"playerParent={history.Player?.Parent} "+
                $"knowledge={town.People.All(p=>p.Knowledge.All(k=>k.Day<=36000 && k.Source>=0 && k.Source<history.People.Count))}");
            int[] cash=town.People.Select(p=>p.Cash).Order().ToArray();
            Console.WriteLine($"GENESIS_TOWN children={town.People.Count(p=>p.AgeDays<16*World.YearDays)} withCoin={cash.Count(c=>c>0)} "+
                $"cashMin={cash[0]} cashMid={cash[cash.Length/2]} cashMax={cash[^1]} "+
                $"knowledge={town.People.Sum(p=>p.Knowledge.Count)/town.People.Length} mostKnown={town.People.Max(p=>p.Knowledge.Count)} "+
                $"trades={string.Join(",",town.People.GroupBy(p=>p.Trade).OrderByDescending(g=>g.Count()).Take(8).Select(g=>$"{g.Key}{g.Count()}"))}");
        }
        catch(Exception e)
        {
            Console.WriteLine($"GENESIS_FAILED schema={constrained} {e.GetType().Name} {e.Message} requests={probe.Calls} elapsed={timer.Elapsed.TotalSeconds:F0}s");
            // Where in this code it broke, without the async plumbing.
            foreach(var frame in (e.StackTrace??"").Split('\n').Where(l=>l.Contains(":")).Take(4)) Console.WriteLine("GENESIS_WHERE "+frame.Trim());
            foreach(var (kind,line) in probe.Last) Console.WriteLine($"GENESIS_LAST {kind} {line}");
            Environment.ExitCode=1;
        }
        probe.Closed=true;
        probe.Report();
        foreach(string suffix in new[]{"","-wal","-shm"}) if(File.Exists(file+suffix)) File.Delete(file+suffix);
        if(town==null || days<=0) return;

        // The opening town under the model. The player keeps to his own pantry and takes no part.
        var tally=new Tally(new HttpBrain(http,new Uri($"http://127.0.0.1:{port}/v1/chat/completions"),"qwen",false,constrained:true));
        town.Food=3*days;
        async Task Drain(int slots)
        {
            while(town.Queue.Count>0)
            {
                town.Pump(tally,slots);
                if(town.Failure!=null)
                {
                    if(++tally.Rejected>200) throw new Exception($"{town.Failure} completed={town.Completed}");
                    town.Pump(tally,slots,true);
                }
                if(town.Deceased && town.Active==0) throw new Exception("player died with pending work");
                if(town.Active>0) await Task.Delay(5);
            }
        }
        try
        {
            for(int d=0;d<days;d++)
            {
                for(int step=0;step<60;step++)
                {
                    town.Advance(60);
                    if(town.PlayerHunger>=8) town.Eat();
                    await Drain(8);
                }
                var alive=town.People.Where(p=>p.Alive).ToArray();
                Console.WriteLine($"day={d+1} {town.Clock} plans={town.Completed} alive={alive.Length} fund={town.LocalCouncil.Fund} "+
                    $"meals={alive.Min(p=>p.Meals)}/{alive.OrderBy(p=>p.Meals).ElementAt(alive.Length/2).Meals}/{alive.Max(p=>p.Meals)} elapsed={timer.Elapsed.TotalSeconds:F0}s");
            }
        }
        // Whatever stopped the run, what was observed so far is still reported.
        finally { tally.Report(timer.Elapsed.TotalSeconds); }
        Console.WriteLine($"DONE n={town.People.Length} days={days} tasks={town.Completed} elapsed={timer.Elapsed.TotalSeconds:F1}s");
    }

    // Forwards each request to the model and keeps what was asked and answered, so a run can say which
    // kind of call failed and what came back. Nothing here is written anywhere.
    sealed class Probe : DelegatingHandler
    {
        readonly List<(string Kind,double Ms,int In,int Out)> calls=[];
        readonly Dictionary<string,string> last=[];
        readonly List<(int Family,int Max,int? Got,int? Loan,int? Repaid,string Reply)> stories=[];
        public bool Closed;
        public int Calls;
        public IReadOnlyDictionary<string,string> Last=>last;
        public Probe()=>InnerHandler=new HttpClientHandler();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            using var ask=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            string context=ask.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
            string kind="生平"; int family=-1,max=0;
            using(var value=JsonDocument.Parse(context))
            {
                if(value.RootElement.ValueKind==JsonValueKind.Number) kind="地理";
                else if(value.RootElement.TryGetProperty("Family",out var f))
                {
                    // The ceiling is told only in a period in which borrowing is on the table.
                    kind="史事"; family=f.GetInt32();
                    if(value.RootElement.TryGetProperty("MaxLoan",out var ceiling)) max=ceiling.GetInt32();
                }
            }
            var watch=Stopwatch.StartNew();
            using var response=await base.SendAsync(request,token);
            string text=await response.Content.ReadAsStringAsync(token);
            watch.Stop();
            if(!Closed)
            {
                int input=0,output=0; string reply=text;
                try
                {
                    using var answer=JsonDocument.Parse(text);
                    if(answer.RootElement.TryGetProperty("usage",out var usage))
                    {
                        input=usage.GetProperty("prompt_tokens").GetInt32(); output=usage.GetProperty("completion_tokens").GetInt32();
                    }
                    reply=answer.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()??"";
                }
                catch(Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException) { }
                int? got=Number(reply,"Family"),loan=Number(reply,"Loan"),repaid=Number(reply,"Repayment");
                lock(calls)
                {
                    calls.Add((kind,watch.Elapsed.TotalMilliseconds,input,output)); Calls++;
                    last[kind]=$"status={(int)response.StatusCode} ask={context} answer={reply}";
                    if(kind=="史事") stories.Add((family,max,got,loan,repaid,reply));
                }
            }
            return new HttpResponseMessage(response.StatusCode){Content=new StringContent(text,System.Text.Encoding.UTF8,"application/json")};
        }

        static int? Number(string reply,string name)
        {
            try
            {
                using var story=JsonDocument.Parse(reply);
                return story.RootElement.ValueKind==JsonValueKind.Object && story.RootElement.TryGetProperty(name,out var n) &&
                    n.ValueKind==JsonValueKind.Number && n.TryGetInt32(out int value) ? value : null;
            }
            catch(JsonException) { return null; }
        }
        static string Field(string reply,string name)
        {
            try
            {
                using var story=JsonDocument.Parse(reply);
                return story.RootElement.ValueKind==JsonValueKind.Object && story.RootElement.TryGetProperty(name,out var s) &&
                    s.ValueKind==JsonValueKind.String ? s.GetString()! : "";
            }
            catch(JsonException) { return ""; }
        }

        public void Report()
        {
            Console.WriteLine($"GENESIS_CALLS {Calls}");
            foreach(var group in calls.GroupBy(c=>c.Kind).OrderBy(g=>g.Key))
            {
                var ms=group.Select(c=>c.Ms).Order().ToArray();
                Console.WriteLine($"GENESIS_LATENCY {group.Key} n={ms.Length} p50={ms[ms.Length/2]:F0} p95={ms[(int)Math.Ceiling(.95*ms.Length)-1]:F0} max={ms[^1]:F0} ms "+
                    $"prompt={group.Sum(c=>c.In)/Math.Max(1,ms.Length)} output={group.Sum(c=>c.Out)/Math.Max(1,ms.Length)} tokens");
            }
            foreach(string kind in new[]{"地理","生平"}) if(last.TryGetValue(kind,out var line)) Console.WriteLine($"GENESIS_{kind} {line}");
            string[] texts=stories.SelectMany(s=>new[]{Field(s.Reply,"Event"),Field(s.Reply,"Response")}).ToArray();
            Console.WriteLine($"GENESIS_STORIES n={stories.Count} loans={stories.Count(s=>s.Loan>0)} lent={stories.Sum(s=>s.Loan??0)} repaid={stories.Sum(s=>s.Repaid??0)} "+
                $"wrongFamily={stories.Count(s=>s.Got!=s.Family)} overLimit={stories.Count(s=>s.Loan>s.Max)} unparsed={stories.Count(s=>s.Got==null)} "+
                $"distinct={texts.Distinct().Count()} longest={texts.Select(t=>t.Length).DefaultIfEmpty(0).Max()}");
            foreach(var s in stories.Where(s=>s.Loan>0).Take(6))
                Console.WriteLine($"GENESIS_SAMPLE 家{s.Family} 借{s.Loan} 还{s.Repaid} {Field(s.Reply,"Event")}，{Field(s.Reply,"Response")}");
        }
    }

    // Counts every planning answer by action and by the sort of resident who gave it, and times each answer.
    sealed class Tally(HttpBrain inner) : IBrain
    {
        public int Rejected;
        readonly object gate=new();
        readonly Dictionary<string,Chosen> plans=[];
        readonly Dictionary<string,List<double>> latency=[];
        sealed class Chosen
        {
            public int Count;
            public long Cash,Meals;
            public readonly Dictionary<string,int> Trades=[];
            public readonly List<string> Said=[];
        }
        public async Task<Decision> Decide(Request job,Resident actor,CancellationToken token)
        {
            var watch=Stopwatch.StartNew();
            var answer=await inner.Decide(job,actor,token);
            watch.Stop();
            // Answers land on several threads at once and these are plain collections.
            lock(gate)
            {
                if(!latency.TryGetValue(job.Kind,out var times)) latency[job.Kind]=times=[];
                times.Add(watch.Elapsed.TotalMilliseconds);
                if(job.Kind=="规划")
                {
                    if(!plans.TryGetValue(answer.Action,out var slot)) plans[answer.Action]=slot=new();
                    slot.Count++; slot.Cash+=actor.Cash; slot.Meals+=actor.Meals;
                    slot.Trades[actor.Trade]=slot.Trades.GetValueOrDefault(actor.Trade)+1;
                    // A few of the model's own reasons, to see why a plan was taken.
                    if(slot.Said.Count<4) slot.Said.Add($"{actor.Trade} 现金{actor.Cash} 口粮{actor.Meals}：{answer.Text}");
                }
            }
            return answer;
        }
        // An answer still in flight when the run stopped must not write while the count is read out.
        public void Report(double seconds) { lock(gate) Tell(seconds); }
        void Tell(double seconds)
        {
            Console.WriteLine($"REJECTED {Rejected}");
            foreach(var (kind,times) in latency.OrderBy(k=>k.Key))
            {
                var sorted=times.Order().ToArray();
                Console.WriteLine($"LATENCY {kind} n={sorted.Length} p50={sorted[sorted.Length/2]:F0} p95={sorted[(int)Math.Ceiling(.95*sorted.Length)-1]:F0} max={sorted[^1]:F0} ms");
            }
            foreach(var (action,slot) in plans.OrderByDescending(p=>p.Value.Count))
                Console.WriteLine($"ACTION {action} n={slot.Count} cash={slot.Cash/Math.Max(1,slot.Count):F0} meals={slot.Meals/Math.Max(1,slot.Count):F1} "+
                $"trades={string.Join(",",slot.Trades.OrderByDescending(t=>t.Value).Select(t=>$"{t.Key}{t.Value}"))}");
            Console.WriteLine($"PLANS {plans.Values.Sum(p=>p.Count)}");
            foreach(var (action,slot) in plans.OrderByDescending(p=>p.Value.Count))
                foreach(var line in slot.Said) Console.WriteLine($"SAID {action} | {line}");
        }
    }
}
