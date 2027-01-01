namespace SecondLife;

// How many characters a text field may run to. It is told to a server that takes a shape, so that a reply
// which begins to repeat is cut off inside its field instead of losing its closing brace at the length cap.
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class LimitAttribute(int characters):Attribute
{
    public int Characters { get; }=characters;
}
// How few and how many entries a list field may hold, told the same way.
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class CountAttribute(int least,int most):Attribute
{
    public int Least { get; }=least;
    public int Most { get; }=most;
}

public record Observation(int Event, int Day, string Kind, int Source, string Text);
public record Citizen(int Id, int Family, string Name, int Born, int Parent, int Lifespan)
{
    public int? Death { get; set; }
    public List<Observation> Knowledge { get; init; } = [];
}
public record Household(int Id, string Home, string Trade, int Owner, int Coins);
public record Workshop(int Family,string Address,string Trade,int Opened,int Operator);
public record Succession(int Day, int Family, int From, int To, int Coins);
public record Episode([Limit(60)] string Event,[Limit(60)] string Response,int Family,int Loan,int Repayment);
public record Region([Limit(12)] string Terrain,[Limit(12)] string Street,[Limit(12)] string County,
    [Limit(12)] string Route,[Limit(12)] string Product,[Count(4,20)] string[] Trades,int Families,int Wealth);
public record Debt(int Day, int Borrower, int Lender, int Principal, int Paid);
public record Entry(int Day, Episode Story, int Actor);

public sealed partial class Chronicle
{
    public Region? Region { get; set; }
    public List<Citizen> People { get; init; } = [];
    public List<Household> Homes { get; init; } = [];
    public List<Workshop> Workshops { get; init; } = [];
    public List<Succession> Transfers { get; init; } = [];
    public List<Entry> Events { get; init; } = [];
    public List<Debt> Debts { get; init; } = [];
    public int PlayerFamily { get; set; }
    public int PlayerAge { get; init; }
    public int? PlayerChild { get; set; }
    public string? Biography { get; set; }

    private static bool Invalid(string? s) => string.IsNullOrWhiteSpace(s) || s.Length > 100;

    public void Found(Region map, int seed)
    {
        map=map with {Trades=map.Trades.Distinct().ToArray()};
        if (Region != null || !Sound(map)) throw new InvalidDataException("地理与户籍配置无效");
        Region = map;
        PlayerFamily=new Random(seed).Next(map.Families);
        var rng = new Random(seed);
        for (int i=0; i<map.Families; i++)
        {
            Homes.Add(new(i,$"{map.Street}{i+1}号",map.Trades[i%map.Trades.Length],People.Count,map.Wealth));
            Workshops.Add(new(i,Homes[i].Home,Homes[i].Trade,0,People.Count));
            int interval = rng.Next(22,27);
            int born = -rng.Next(0,interval)*360 - interval*720;
            int parent = -1;
            for (int generation=0; generation<3; generation++)
            {
                parent = Birth(i,born,parent,interval,rng);
                born += interval*360;
            }
        }
    }

    private int Birth(int family,int born,int parent,int interval,Random rng)
    {
        int id = People.Count;
        const string surnames = "沈陈柳苏顾林徐唐周许陆宋秦程谢方郑卢王赵";
        const string names = "清秋云江竹春锦明如怀禾川安远月风舟石山亭";
        string name = $"{surnames[family%20]}{names[family/20]}{names[parent<0 ? 0 : names.IndexOf(People[parent].Name[2])+1]}";
        People.Add(new(id,family,name,born,parent,interval*1080+rng.Next(0,interval*360)));
        return id;
    }

    public void Advance(HistoryPeriod period, Episode story)
    {
        int day = period.EndDay;
        if (Invalid(story.Event) || Invalid(story.Response) || story.Family < 0 || story.Family >= Homes.Count ||
            story.Loan is <0 or >100 || story.Repayment < 0 || story.Repayment > story.Loan)
            throw new InvalidDataException("史事参数无效");
        var rng = new Random(period.Seed);
        Families(period);
        var groups = People.ToLookup(p=>p.Family);
        for (int i=0;i<Homes.Count;i++)
        {
            var youngest = groups[i].Last();
            int interval = (youngest.Born-People[youngest.Parent].Born)/360;
            int birth = youngest.Born+interval*360;
            if (birth<=day) Birth(i,birth,youngest.Id,interval,rng);
            var home = Homes[i];
            var owner = People[home.Owner];
            int death = owner.Born+owner.Lifespan;
            if (death>day) continue;
            var heir = groups[i].Single(p=>p.Parent==owner.Id);
            owner.Death=death;
            int inherited=Divide(home,death);
            Homes[i]=home with {Owner=heir.Id,Coins=inherited};
            Workshops[i]=Workshops[i] with { Operator=heir.Id };
            Transfers.Add(new(death,i,owner.Id,heir.Id,inherited));
            heir.Knowledge.Add(new(-Transfers.Count,death,"亲历",owner.Id,$"继承{home.Home}及{inherited}文"));
        }
        foreach (var person in People.Where(p=>p.Death==null && p.Parent>=0))
        {
            int training=person.Born+14*360;
            if (training<=day && (training>period.StartDay || period.StartDay==0))
                person.Knowledge.Add(new(0,training,"见习",person.Parent,$"跟随{People[person.Parent].Name}学习{Homes[person.Family].Trade}手艺"));
            if (training+720<=day && (training+720>period.StartDay || period.StartDay==0))
                person.Knowledge.Add(new(0,training+720,"实践",person.Id,$"在{Homes[person.Family].Home}独立做工"));
        }
        int a=story.Family, b=(a+1)%Homes.Count;
        Citizen Head(int index) => People[Homes[index%Homes.Count].Owner];
        var actor=Head(a);
        Events.Add(new(day,story,actor.Id));
        int id=Events.Count;
        actor.Knowledge.Add(new(id,day,"亲历",actor.Id,story.Event+"，"+story.Response));
        if (story.Loan==0) return;
        int balance=story.Loan-story.Repayment;
        if (Homes[b].Coins<story.Loan) throw new InvalidDataException("出借方现钱不足");
        Homes[a]=Homes[a] with {Coins=Homes[a].Coins+balance};
        Homes[b]=Homes[b] with {Coins=Homes[b].Coins-balance};
        Debts.Add(new(day,a,b,story.Loan,story.Repayment));
        var lender=Head(b);
        string note=$"{actor.Name}向{lender.Name}借{story.Loan}文，已还{story.Repayment}文";
        foreach(var p in new[]{actor,lender}) p.Knowledge.Add(new(id,day,"亲历",p.Id,note));
        var witness=Head(a+2);
        string sight=$"{actor.Name}和{lender.Name}在渡口交谈";
        witness.Knowledge.Add(new(id,day,"目击",witness.Id,sight));
        Head(a+3).Knowledge.Add(new(id,day,"转述",witness.Id,sight));
    }

    // Whether a map can be founded: the ranges the town is built on, and no trade named twice.
    public static bool Sound(Region map)=>map.Families is >=100 and <=125 && map.Wealth is >=100 and <=10000 &&
        map.Trades.Distinct().ToArray() is {Length: >=4 and <=20} && map.Trades.All(t=>!Invalid(t)) &&
        new[]{map.Terrain,map.Street,map.County,map.Route,map.Product}.All(t=>!Invalid(t));

    public void Verify(int day)
    {
        if (Region==null || Workshops.Count!=Homes.Count ||
            Workshops.Any(w=>Homes[w.Family].Owner!=w.Operator || w.Address!=Homes[w.Family].Home) ||
            Transfers.Any(t=>People[t.From].Death!=t.Day || People[t.To].Parent!=t.From) ||
            People.Any(p=>p.Knowledge.Any(k=>k.Day<p.Born || k.Day>day || k.Source<0 || k.Source>=People.Count)) ||
            Homes.Any(h=>h.Coins!=Region.Wealth - Shares.Where(s=>s.Family==h.Id).Sum(s=>s.Amount) + Debts.Sum(d=>
                (d.Borrower==h.Id ? 1 : d.Lender==h.Id ? -1 : 0)*(d.Principal-d.Paid))) || Homes.Count!=Region.Families || Shares.Any(s=>s.Amount<0 || People[s.From].Death!=s.Day || !Marriages.Any(m=>m.Parent==s.From && m.Migrant==s.Recipient)) || Homes.Sum(h=>h.Coins)+Shares.Sum(s=>s.Amount)!=Region.Wealth*Homes.Count ||
            Homes.Any(h=>h.Coins<0 || People[h.Owner].Family!=h.Id || People[h.Owner].Death!=null) ||
            People.Count(p=>p.Death==null) is <300 or >500 ||
            People.Any(p=>p.Born>day || p.Parent>=0 && (People[p.Parent].Family!=p.Family ||
                p.Born-People[p.Parent].Born<16*360 || People[p.Parent].Death<=p.Born)) ||
            Debts.Any(d=>d.Paid<0 || d.Paid>d.Principal))
            throw new InvalidDataException("人口、亲缘或财产校验失败");
    }

    public World Open()
    {
        Verify(36000);
        if (Events.LastOrDefault()?.Day!=36000 || Invalid(Biography)) throw new InvalidDataException();
        string[] tempers=["谨慎","直爽","好客","寡言","急性子"];
        return new World { Origins=this, AgeDays=checked(PlayerAge*360), LastLine=$"{PlayerAge}岁 · {Homes[PlayerFamily].Home} · {Biography}", People=People.Where(p=>p.Death==null)
            .OrderByDescending(p=>p.Id==Homes[p.Family].Owner).Select(p=>new Resident {
                Identity=p.Id, ChildOf=PlayerChild==p.Id ? 0 : null, ParentIdentity=p.Parent, Household=p.Family, Cash=Homes[p.Family].Owner==p.Id ? Homes[p.Family].Coins : 0, Name=p.Name, AgeDays=36000-p.Born, Knowledge=[..p.Knowledge],
                Trade=36000-p.Born<16*360 ? "孩童" : Homes[p.Family].Trade, Temper=tempers[p.Id%5]
            }).ToArray() };
    }
}
