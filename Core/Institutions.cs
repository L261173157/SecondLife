namespace SecondLife;

public sealed record Council(string Region)
{
    public int Head { get; set; }=-1;
    public int Fund { get; set; }
    public bool Tariff { get; set; }
    public bool Embargo { get; set; }
    public bool TradePact { get; set; }
    public bool Stabilize { get; set; }
    public bool Hereditary { get; set; }
    public bool LimitedTerm { get; set; }
    public long TermEnd { get; set; }
    public int Officer { get; set; }=-1;
}
public record Motion(long Time,string Region,int Leader,string Subject,int Votes,int Eligible);
public record Output(long Time,int Artisan,string Product,int Quantity,int Wage);

public sealed partial class World
{
    public Council LocalCouncil { get; init; }=new("清溪");
    public Council CountyCouncil { get; init; }=new("邻县");
    public List<Motion> Motions { get; init; }=[];
    public List<Output> Production { get; init; }=[];
    public bool OpenRoute=>!LocalCouncil.Embargo && !CountyCouncil.Embargo;
    public bool MutualTrade=>OpenRoute && LocalCouncil.TradePact && CountyCouncil.TradePact;

    private void Deliberate(Council council,int[] voters)
    {
        bool local=ReferenceEquals(council,LocalCouncil);
        int before=council.Head;
        var eligible=voters.ToHashSet();
        var winner=voters.Where(i=>People[i].Plan=="推举" && eligible.Contains(People[i].Partner))
            .GroupBy(i=>People[i].Partner).FirstOrDefault(g=>g.Count()>voters.Length/2);
        bool expired=before>=0 && council.LimitedTerm && Seconds>=council.TermEnd;
        int recalls=voters.Count(i=>People[i].Plan=="罢免");
        // A vote overrides succession. Neither migration nor retirement conveys an office.
        int heir=-1;
        if(winner==null && council.Hereditary && before>=0 && !People[before].Alive &&
            !expired && recalls<=voters.Length/2)
        {
            int parent=People[before].Identity;
            heir=voters.Where(i=>People[i].Plan=="承任" &&
                    (People[i].ParentIdentity==parent || People[i].OtherParent==parent))
                .OrderByDescending(i=>People[i].AgeDays).ThenBy(i=>People[i].Identity).FirstOrDefault(-1);
        }
        if(winner!=null) council.Head=winner.Key;
        else if(heir>=0) council.Head=heir;
        else if(expired || !eligible.Contains(before) || recalls>voters.Length/2) council.Head=-1;
        bool renewal=expired && before==council.Head;
        void Announce(string text,int votes)
        {
            Motions.Add(new(Seconds,council.Region,council.Head,text,votes,voters.Length));
            foreach(var index in voters)
                People[index].Knowledge.Add(new(-100000-Motions.Count,36000+(int)(Seconds/Day),"亲历",
                    council.Head>=0?People[council.Head].Identity:People[index].Identity,council.Region+"议事："+text));
            Revision++;
        }
        if(before!=council.Head || renewal)
        {
            council.Officer=-1;
            council.TermEnd=council.LimitedTerm && council.Head>=0?Seconds+30L*Day:0;
            string title=council.Head<0?(expired?"任满空缺":"主事离任"):
                People[council.Head].Name+(heir>=0?"依例承任主事":renewal?"连任主事":"接任主事");
            int votes=winner?.Count()??(heir>=0?0:recalls);
            if(local) Governments.Add(new(Seconds,council.Head,title,votes));
            Announce(title,votes);
        }
        if(council.Head<0) return;
        string choice=People[council.Head].Plan;
        int support=voters.Count(i=>People[i].Plan==choice);
        if(support<=voters.Length/2) return;
        switch(choice)
        {
            case "世袭议案" when !council.Hereditary: council.Hereditary=true; break;
            case "废除世袭" when council.Hereditary: council.Hereditary=false; break;
            case "任期制" when !council.LimitedTerm:
                council.LimitedTerm=true; council.TermEnd=Seconds+30L*Day; break;
            case "撤销任期" when council.LimitedTerm:
                council.LimitedTerm=false; council.TermEnd=0; break;
            case "设常平仓" when local && !council.Stabilize: council.Stabilize=true; break;
            case "停办常平仓" when local && council.Stabilize: council.Stabilize=false; break;
            case "开征商税" when !council.Tariff: council.Tariff=true; break;
            case "废除商税" when council.Tariff: council.Tariff=false; break;
            case "封关" when !council.Embargo: council.Embargo=true; council.TradePact=false; break;
            case "互市" when !council.TradePact: council.Embargo=false; council.TradePact=true; break;
            default: return;
        }
        Announce(choice,support);
    }

    private void Industry(int[] here)
    {
        var council=LocalCouncil;
        int officer=here.FirstOrDefault(i=>People[i].Place==0 && People[i].Plan=="税吏",-1);
        council.Officer=officer;
        foreach(int i in here)
        {
            var worker=People[i];
            if(worker.Plan=="采石" && worker.Place==6) Produce(i,"石料",1);
            if(worker.Plan=="烙饼" && worker.Place==2 && Warehouse.GetValueOrDefault("面粉")>0)
            {
                Warehouse["面粉"]--;
                worker.Meals+=2;
                Production.Add(new(Seconds,i,"饼",2,0));
                Revision++;
            }
            if(worker.Plan=="修磨" && worker.Place==7 && worker.Trade=="木匠" &&
               Warehouse.GetValueOrDefault("木板")>=1 && Warehouse.GetValueOrDefault("石料")>=1)
            {
                var mill=Buildings.FirstOrDefault(b=>b.Site==7 && b.Complete && b.Kind=="水磨" &&
                    b.Proprietor>=0 && b.Proprietor!=i && People[b.Proprietor].Alive &&
                    People[b.Proprietor].Cash>=8 && (b.Wear>=80 || !b.Shaft));
                if(mill==null) continue;
                Warehouse["木板"]--; Warehouse["石料"]--;
                People[mill.Proprietor].Cash-=8;worker.Cash+=8;
                mill.Wear=0;mill.Shaft=true;
                Ledger.Add(new(Ledger.Count+1,Seconds,mill.Proprietor,i,8,"修磨"));
                Revision++;
            }
            if(worker.Plan=="运面" && worker.Place==7 && worker.Trade is "船家" or "脚夫")
            {
                if(LoadFlour(i)) continue;
                var mill=Buildings.FirstOrDefault(b=>b.Kind=="水磨" && b.Flour>0 && b.Proprietor>=0 && People[b.Proprietor].Plan!="供面" &&
                    People[b.Proprietor].Alive && People[b.Proprietor].Cash>=2 && b.Proprietor!=i);
                if(mill==null) continue;
                int amount=Math.Min(4,mill.Flour);
                mill.Flour-=amount;
                People[mill.Proprietor].Cash-=2;worker.Cash+=2;
                Ledger.Add(new(Ledger.Count+1,Seconds,mill.Proprietor,i,2,"运面"));
                Produce(i,"面粉",amount,2);
            }
        }
        if(council.Head<0 || !Local(council.Head) || People[council.Head].Place==CountyPlace ||
           council.Fund<6 || People[council.Head].Plan!="拨粮") return;
        int supplier=here.FirstOrDefault(i=>People[i].Meals>=5 && People[i].Plan=="供粮" && People[i].Place==2,-1);
        int hungry=here.FirstOrDefault(i=>People[i].Meals==0 && People[i].Hunger>=8 && People[i].Place==2,-1);
        if(supplier<0 || hungry<0) return;
        council.Fund-=6;
        People[supplier].Meals--;People[supplier].Cash+=6;People[hungry].Meals++;
        Ledger.Add(new(Ledger.Count+1,Seconds,-3,supplier,6,"公仓购粮"));
        ReliefPayments.Add(new(Seconds,council.Head,supplier,hungry,6));Revision++;
    }

    private void Produce(int maker,string product,int amount,int wage=0)
    {
        Warehouse[product]=Warehouse.GetValueOrDefault(product)+amount;
        Production.Add(new(Seconds,maker,product,amount,wage));
        Revision++;
    }

    private bool Customs(int carrier,int units)
    {
        var c=LocalCouncil;
        if(!c.Tariff || c.Head<0 || c.Officer<0 || !Local(c.Head) || People[c.Head].Place==CountyPlace ||
           !Local(c.Officer) || People[c.Officer].Place!=0 || People[c.Officer].Plan!="税吏") return true;
        int due=(units-1)/(MutualTrade?10:5)+1;
        if(People[carrier].Cash<due) return false;
        People[carrier].Cash-=due; c.Fund+=due;
        Ledger.Add(new(Ledger.Count+1,Seconds,carrier,-3,due,"商税"));
        return true;
    }
}
