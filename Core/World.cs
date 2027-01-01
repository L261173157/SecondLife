namespace SecondLife;

public record Conversation(long RequestId,long Second,string Heard,string Said,int Life=0);

public sealed class Resident
{
    public List<string> Qualifications { get; init; }=[];
    public int? Household { get; init; }
    public int Partner {get;set;}=-1;
    public int OtherParent {get;init;}=-1;
    public int ParentIdentity { get; set; }=-1;
    public int? ChildOf { get; set; }
    public bool Retired { get; set; }
    public int Place { get; set; }
    public string Doing { get; set; }="歇息";
    public int Cash { get; set; }=100;
    public int PracticeRuns { get; set; }
    public long WorkSeconds { get; set; }
    public List<long> Promises { get; init; }=[];
    public List<Conversation> Conversations { get; init; } = [];
    public int Identity { get; set; }
    public List<Observation> Knowledge { get; init; } = [];
    public required string Name { get; init; }
    public required string Trade { get; set; }
    public required string Temper { get; init; }
    public int AgeDays { get; set; }
    public int Hunger { get; set; }
    public int Meals { get; set; } = 6;
    public bool Alive { get; set; } = true;
    public string Plan { get; set; } = "劳作";
    public string Memory { get; set; } = "";
    // Goods held for sale, and the day a cup of tea was last taken.
    public Dictionary<string,int> Stock { get; init; }=[];
    public long LastTea { get; set; }=-1;
    // The day the council last paid this resident for work relief.
    public long LastHire { get; set; }=-1;
}

// Plans is filled in by the simulation when a planning request is sent: what this resident could do now.
public record Request(long Id, int Actor, string Kind, string Speech, long Created = 0,long PromiseId=0,Promise[]? Schedule=null,int Speaker=0,int[]? Nearby=null,IReadOnlyList<string>? Plans=null,IReadOnlyList<string>? Plight=null);
public record Decision(string Text, string Action = "",Offer? Agreement=null,int Target=-1,Design? Invention=null);
public interface IBrain
{
    Task<Decision> Decide(Request job, Resident actor, CancellationToken token);
}

public sealed partial class World
{
    public Chronicle? Origins { get; init; }
    public const int CurrentVersion=3;
    public int SaveVersion=>CurrentVersion;
    public const int Day = 3600;
    public const int YearDays = 360;
    public float PlayerX { get; set; } = 320;
    public float PlayerY { get; set; } = 390;
    public long Seconds { get; set; }
    public double Remainder { get; set; }
    public long Serial { get; set; }
    public long Completed { get; set; }
    public required Resident[] People { get; set; }
    public List<Request> Queue { get; init; } = [];
    public string? Failure { get; set; }
    public string LastLine { get; set; } = "";
    public string Clock => $"第 {Seconds / Day + 1} 日  {Seconds % Day / 150:00}时{Seconds % 150 * 60 / 150:00}分";

    public static World Create(int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        string[] trades = ["船家","茶商","木匠","织工","脚夫","农户","绣娘","掌柜"];
        string[] tempers = ["谨慎","直爽","好客","寡言","急性子"];
        const string clans = "沈陈柳苏顾林徐唐周许陆宋秦程谢方郑卢王赵";
        const string first = "清秋云江竹春锦明如怀";
        const string last = "禾川安远月风舟石山亭";
        return new World { People = Enumerable.Range(0, size).Select(i => new Resident {
            Identity=i, Name = $"{clans[i%20]}{first[i/20%10]}{last[i/200%10]}",
            Trade = trades[i%8], Temper = tempers[i/8%5],
            AgeDays = (16 + i*17%54)*YearDays + i%YearDays
        }).ToArray() };
    }

    public void Speak(int actor, string speech)
    {
        if ((uint)actor>=People.Length || Deceased || !Local(actor) || Asleep || Away(actor) || Failure != null || !People[actor].Alive || string.IsNullOrWhiteSpace(speech)) return;
        Queue.Add(new(++Serial, actor, "对话", speech, Seconds));
    }

    // Simulation time only advances from active elapsed time, never wall-clock differences.
    public void Advance(double elapsed)
    {
        if (Failure != null || Deceased) return;
        if (!double.IsFinite(elapsed) || elapsed < 0) throw new ArgumentOutOfRangeException(nameof(elapsed));
        Remainder += elapsed;
        while (Remainder >= 1)
        {
            Remainder--;
            Seconds++;
            SleepTick();
            if(Seconds%150==0) AgePlayer();
            if(Seconds%5==0) { RegionalTick(); Deliver(); Live(); CivicTick(); SocietyTick(); }
            int slot = (int)((Seconds-1) % (Day/2));
            for (int i = slot * People.Length / (Day/2); i < (slot+1)*People.Length/(Day/2); i++)
                if (People[i].Alive && !People[i].Retired)
                    Queue.Add(new(++Serial, i, (Seconds-1)%Day < Day/2 ? "规划" : "反思", "", Seconds));
            if (Seconds % 150 != 0) continue;
            for(int index=0;index<People.Length;index++)
            {
                var person=People[index];
                if(!person.Alive || person.Retired) continue;
                if (Seconds % Day == 0)
                {
                    person.AgeDays++;
                    if(person.Trade=="孩童" && person.AgeDays>=16*YearDays)
                        person.Trade=Origins?.Homes[FamilyOf(index)].Trade??People.FirstOrDefault(r=>r.Identity==person.ParentIdentity)?.Trade??"农户";
                }
                person.Hunger++;
                if(person.Hunger>=8 && person.Meals==0 && person.AgeDays<16*YearDays)
                {
                    int family=FamilyOf(index);
                    var provider=People.FirstOrDefault(r=>r.Alive && !r.Retired && r.Place>=0 && r.Meals>1 && r.AgeDays>=16*YearDays &&
                        (r.Household??r.Identity/4)==family && r.Place==person.Place);
                    if(provider!=null) { provider.Meals--; person.Meals++; }
                }
                if (person.Hunger >= 8 && person.Meals > 0 && person.Plan != "节食")
                {
                    person.Meals--;
                    person.Hunger -= 8;
                }
                if (person.Hunger >= 72 || person.AgeDays>=100*YearDays) Inherit(index);
            }
            if(Deceased) { Remainder=0; break; }
        }
    }

    private readonly Dictionary<Request, Task<Decision>> running = [];
    private CancellationTokenSource cycle = new();
    private int dialogueStreak;
    public int PeakPending { get; set; }
    public long MaxWait { get; set; }
    public long OverdueCompleted { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public int Active => running.Count;
    public long Age(Request job) => Math.Max(0, Seconds - job.Created);
    public bool Overdue(Request job) => Age(job) >= (job.Kind == "对话" ? 5 : 300);

    // Only the simulation thread polls and commits. In-flight jobs stay in the save.
    public void Pump(IBrain brain, int capacity, bool retry = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        PeakPending = Math.Max(PeakPending, Queue.Count);
        Finish();
        if(Deceased && Failure==null) return;
        if (Failure != null && (!retry || Active != 0)) return;
        if (cycle.IsCancellationRequested)
        {
            cycle.Dispose();
            cycle = new();
        }
        int slots = Failure == null ? capacity - Active : 1;
        while (slots-- > 0 && Queue.Count > 0)
        {
            bool Free(Request j) => !running.Keys.Any(r => r.Actor == j.Actor ||
                (j.Kind == "对话" && r.Kind == "对话"));
            var talk = Queue.Find(j => j.Kind == "对话");
            var work = Queue.Find(j=>j.Kind is "赴约判断" or "梦境" && Free(j)) ?? Queue.Find(j => j.Kind != "对话" && Free(j));
            var job = Failure != null ? Queue[0] :
                talk != null && Free(talk) && (dialogueStreak < 3 || work == null) ? talk : work;
            if (job == null) break;
            var actor = job.Kind=="梦境" ? Dreamer() : People[job.Actor];
            if (!actor.Alive) { Queue.Remove(job); Failure = null; continue; }
            dialogueStreak = job.Kind == "对话" ? dialogueStreak + 1 : 0;
            MaxWait = Math.Max(MaxWait, Age(job));
            running.Add(job, Invoke(brain, job with {Nearby=job.Kind=="规划" ? Enumerable.Range(0,People.Length).Where(i=>Local(i) && People[i].Place==actor.Place).Take(20).ToArray():null,Speaker=Generation,Schedule=Diary.Where(p=>p.Actor==job.Actor && p.Life==Generation).ToArray(),
                    Plans=job.Kind=="规划"?Offers(job.Actor):null,Plight=job.Kind=="规划"?Plight(job.Actor):null}, actor, cycle.Token));
            if (running[job].IsCompleted) Finish();
            if (Failure != null) break;
        }
    }

    private static async Task<Decision> Invoke(IBrain brain, Request job, Resident actor, CancellationToken token)
        => await brain.Decide(job, actor, token).ConfigureAwait(false);

    private void Finish()
    {
        foreach (var (job, task) in running.Where(pair => pair.Value.IsCompleted).ToArray())
        {
            running.Remove(job);
            if (cycle.IsCancellationRequested) { _ = task.Exception; continue; }
            try
            {
                var result = task.GetAwaiter().GetResult();
                var actor = job.Kind=="梦境" ? Dreamer() : People[job.Actor];
                if (string.IsNullOrWhiteSpace(result.Text)) throw new InvalidDataException();
                if (actor.Alive)
                {
                    if(job.Kind=="梦境")
                    {
                        if(Asleep && job.PromiseId==Wake) { Dreams.Add(result.Text); Revision++; }
                    }
                    else if (job.Kind == "对话")
                    {
                        if(result.Agreement!=null && Negotiation.Possible(job with {
                            Speaker=Generation,Schedule=Diary.Where(p=>p.Actor==job.Actor && p.Life==Generation).ToArray()
                        },actor)) Accept(job,result.Agreement);
                        Revision++;
                        actor.Conversations.Add(new(job.Id,Seconds,job.Speech,result.Text,Generation));
                        LastLine = $"{actor.Name}　{result.Text}";
                    }
                    else if (job.Kind=="赴约判断") DecideAttendance(job,result.Action);
                    else if (job.Kind == "反思") actor.Memory = result.Text;
                    else if(result.Action=="发明")
                    {
                        if(result.Invention==null) throw new InvalidDataException();
                        Propose(job.Actor,result.Invention);
                        actor.Plan="试制";
                    }
                    else if(result.Action is "结亲" or "推举")
                    {
                        if((uint)result.Target>=People.Length) throw new InvalidDataException();
                        actor.Partner=result.Target;
                        actor.Plan=result.Action;
                    }
                    else if (result.Action=="运货")
                    {
                        actor.Plan="运货";
                    }
                    else if (result.Action is "劳作" or "休息" or "节食" or "代班" or "还款" || CivicActions.Contains(result.Action)) actor.Plan = result.Action;
                    else throw new InvalidDataException();
                    Completed++;
                    if (Overdue(job)) OverdueCompleted++;
                }
                Queue.Remove(job);
                Failure = null;
            }
            catch (Exception e)
            {
                Failure = e switch
                {
                    BudgetException => e.Message + " · 世界已暂停",
                    Microsoft.Data.Sqlite.SqliteException or OverflowException => "费用账本或金额异常 · 世界已暂停",
                    RequestLimitException => "本次启动请求额度已用完 · 保存退出后可重新设置",
                    _ => $"模型不可用 · {e.GetType().Name} · 世界已暂停"
                };
                Queue.Remove(job);
                Queue.Insert(0, job);
                cycle.Cancel();
            }
        }
    }

    public async Task ProcessNext(IBrain brain, bool retry = false, CancellationToken token = default)
    {
        if (Active != 0) return;
        Pump(brain, 1, retry);
        if (Active == 0) return;
        using var registration = token.Register(cycle.Cancel);
        await ((Task)Task.WhenAll(running.Values)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (token.IsCancellationRequested) Failure = "任务取消 · 世界已暂停";
        Finish();
    }
}
