namespace SecondLife;

public sealed record Council(string Region)
{
    public int Head { get; set; }=-1;
    public int Fund { get; set; }
    public bool Tariff { get; set; }
    public bool Embargo { get; set; }
    public bool TradePact { get; set; }
    public bool Stabilize { get; set; }
    // Whether the council has voted to sell the public granary's grain to the county. Until then the grain is
    // for relief and for holding the price down, which is what an ever-normal granary was for.
    public bool GrainTrade { get; set; }
    public bool Hereditary { get; set; }
    public bool LimitedTerm { get; set; }
    public long TermEnd { get; set; }
    public int Officer { get; set; }=-1;
    // Identity of a hereditary holder who died in office before an heir could take the seat.
    public int Claim { get; set; }=-1;
    // This council has declared war on the other region, and when its last administration dissolved.
    public bool War { get; set; }
    public long Fallen { get; set; }
}
public record Motion(long Time,string Region,int Leader,string Subject,int Votes,int Eligible);
public record Battle(long Time,int TownHost,int CountyHost,int[] Fallen,int Reparations,string Outcome);
public record Output(long Time,int Artisan,string Product,int Quantity,int Wage);

public sealed partial class World
{
    public Council LocalCouncil { get; init; }=new("清溪");
    public Council CountyCouncil { get; init; }=new("邻县");
    public List<Motion> Motions { get; init; }=[];
    public List<Output> Production { get; init; }=[];
    public List<Battle> Battles { get; init; }=[];
    // The daily pay of one volunteer and the smallest host that may take the field.
    private const int Levy=4, Host=3;
    // What the council pays a carpenter to coffin one who died too poor to be buried.
    public const int Burial=3;
    public bool AtWar=>LocalCouncil.War || CountyCouncil.War;
    public bool OpenRoute=>!LocalCouncil.Embargo && !CountyCouncil.Embargo && !AtWar;
    public bool MutualTrade=>OpenRoute && LocalCouncil.TradePact && CountyCouncil.TradePact;

    // Settling outside a council's region vacates its office; a short freight run does not.
    private bool Departed(Council council,int i)
    {
        bool local=ReferenceEquals(council,LocalCouncil);
        bool Outside(int place)=>local ? place==CountyPlace : place!=CountyPlace;
        return People[i].Place>=0 ? Outside(People[i].Place) :
            Moves.Any(m=>m.Person==i && m.Completed==null && Outside(m.To));
    }

    private void Deliberate(Council council,int[] voters)
    {
        bool local=ReferenceEquals(council,LocalCouncil);
        int before=council.Head;
        var eligible=voters.ToHashSet();
        var winner=voters.Where(i=>People[i].Plan=="推举" && eligible.Contains(People[i].Partner))
            .GroupBy(i=>People[i].Partner).FirstOrDefault(g=>g.Count()>voters.Length/2);
        bool expired=before>=0 && council.LimitedTerm && Seconds>=council.TermEnd;
        int recalls=voters.Count(i=>People[i].Plan=="罢免");
        bool endorsed=recalls<=voters.Length/2;
        // A vote overrides succession. Neither migration nor retirement conveys an office.
        // A holder who dies under hereditary rule leaves a claim that an underage heir may take up at majority.
        int claimant=before>=0 ? (People[before].Alive?-1:People[before].Identity) : council.Claim;
        int heir=-1;
        if(winner==null && council.Hereditary && !expired && endorsed && claimant>=0)
            heir=voters.Where(i=>People[i].Plan=="承任" &&
                    (People[i].ParentIdentity==claimant || People[i].OtherParent==claimant))
                .OrderByDescending(i=>People[i].AgeDays).ThenBy(i=>People[i].Identity).FirstOrDefault(-1);
        if(winner!=null) council.Head=winner.Key;
        else if(heir>=0) council.Head=heir;
        else if(expired || !endorsed || before>=0 &&
            (Departed(council,before) || !People[before].Alive || People[before].Retired)) council.Head=-1;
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
            // The claim outlives the vacancy only when the holder died in office and the house was not recalled.
            council.Claim=council.Head<0 && !renewal && council.Hereditary && !expired && endorsed &&
                before>=0 && !People[before].Alive ? People[before].Identity:-1;
            string title=council.Head<0?(expired?"任满空缺":council.Claim>=0?"主事身故，暂无承任":"主事离任"):
                council.Fallen>0?People[council.Head].Name+"重建议事，任主事":
                People[council.Head].Name+(heir>=0?"依例承任主事":renewal?"连任主事":"接任主事");
            council.Fallen=council.Head>=0?0:council.Fallen;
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
            case "废除世袭" when council.Hereditary: council.Hereditary=false; council.Claim=-1; break;
            case "任期制" when !council.LimitedTerm:
                council.LimitedTerm=true; council.TermEnd=Seconds+30L*Day; break;
            case "撤销任期" when council.LimitedTerm:
                council.LimitedTerm=false; council.TermEnd=0; break;
            case "设常平仓" when local && !council.Stabilize: council.Stabilize=true; break;
            case "停办常平仓" when local && council.Stabilize: council.Stabilize=false; break;
            case "粜公粮" when local && !council.GrainTrade: council.GrainTrade=true; break;
            case "停粜公粮" when local && council.GrainTrade: council.GrainTrade=false; break;
            case "开征商税" when !council.Tariff: council.Tariff=true; break;
            case "废除商税" when council.Tariff: council.Tariff=false; break;
            case "封关" when !council.Embargo: council.Embargo=true; council.TradePact=false; break;
            case "互市" when !council.TradePact: council.Embargo=false; council.TradePact=true; break;
            case "宣战" when !council.War:
                // A declaration needs the first day's pay for a full host and enough volunteers to form one.
                if(council.Fund<Levy*Host || Force(council).Length<Host)
                {
                    Announce("宣战不成："+(council.Fund<Levy*Host?"库钱不足":"从军不足三人"),support);
                    return;
                }
                council.War=true; council.TradePact=false; break;
            case "议和" when council.War: council.War=false; break;
            default: return;
        }
        Announce(choice,support);
    }

    private bool RegionOf(Council council,Resident r)=>ReferenceEquals(council,LocalCouncil) ? r.Place<CountyPlace : r.Place==CountyPlace;
    // Adults of a region who have chosen to serve. They muster at the dock during the day.
    private int[] Force(Council council)=>Enumerable.Range(0,People.Length).Where(i=>Local(i) &&
        People[i].AgeDays>=18*YearDays && RegionOf(council,People[i]) && People[i].Plan=="从军").ToArray();

    private void Tell(IEnumerable<int> audience,string kind,int source,string text)
    {
        foreach(int i in audience) People[i].Knowledge.Add(new(0,36000+(int)(Seconds/Day),kind,source,text));
        Revision++;
    }

    // A day of war. Each volunteer is paid for the day by his council, the weaker host loses more men, and
    // a region without a paid host is plundered. A plundered council that can no longer pay a volunteer dissolves.
    private void WarTick()
    {
        if(!AtWar) return;
        var town=LocalCouncil; var county=CountyCouncil;
        // A host whose council cannot pay every man for the day does not take the field.
        int[] Field(Council side)
        {
            int[] host=Force(side);
            if(host.Length==0 || side.Fund<Levy*host.Length) return [];
            foreach(int i in host) { People[i].Cash+=Levy; side.Fund-=Levy; }
            return host;
        }
        int Plunder(Council from,Council to)
        {
            int taken=Math.Min(12,from.Fund);
            from.Fund-=taken; to.Fund+=taken;
            return taken;
        }
        var home=Field(town); var away=Field(county);
        if(home.Length==0 && away.Length==0) return;
        var fallen=new List<int>();
        Council? raided=null; int purse=0;
        int reparations=0; string outcome;
        if(home.Length==0 || away.Length==0)
        {
            raided=home.Length==0?town:county; purse=raided.Fund;
            reparations=Plunder(raided,raided==town?county:town);
            outcome=(raided==town?county:town).Region+"突入"+raided.Region+"，掠得库钱"+reparations+"文";
        }
        else
        {
            int fewer=Math.Min(home.Length,away.Length);
            int Lost(int size)=>home.Length==away.Length ? size/3 : size==fewer ? (fewer+1)/2 : fewer/4;
            foreach(var (host,size) in new[]{(home,home.Length),(away,away.Length)}) fallen.AddRange(host.Take(Lost(size)));
            var loser=home.Length<away.Length?town:away.Length<home.Length?county:town;
            if(home.Length!=away.Length) reparations=Plunder(loser,loser==town?county:town);
            outcome=home.Length==away.Length?"两军交锋，势均力敌":loser.Region+"败退";
        }
        foreach(int i in fallen) if(People[i].Alive) Inherit(i,fallen:true);
        if(raided==town)
        {
            foreach(var product in Warehouse.Keys.ToArray()) Warehouse[product]=Math.Max(0,Warehouse[product]-2);
            foreach(var mill in Buildings.Where(b=>b.Complete && b.Kind=="水磨")) mill.Wear=100;
        }
        Battles.Add(new(Seconds,home.Length,away.Length,fallen.ToArray(),reparations,outcome));
        string report=outcome+"。"+(fallen.Count==0?"":$"阵亡{fallen.Count}人。");
        int witness=home.Concat(away).FirstOrDefault(i=>People[i].Alive,-1);
        if(witness<0) witness=Enumerable.Range(0,People.Length).FirstOrDefault(i=>Local(i) && People[i].AgeDays>=18*YearDays,-1);
        if(witness>=0)
        {
            if(home.Concat(away).Contains(witness)) People[witness].Knowledge.Add(new(0,36000+(int)(Seconds/Day),"亲历",People[witness].Identity,report));
            Tell(Enumerable.Range(0,People.Length).Where(i=>i!=witness && Local(i) && People[i].AgeDays>=18*YearDays),
                "转述",People[witness].Identity,report);
        }
        // Only a council that had money and lost it counts as ruined by the raid.
        if(raided!=null && purse>0 && raided.Fund<Levy) Dissolve(raided);
        Revision++;
    }

    // The administration steps down and its laws lapse until a later council elects a new head.
    private void Dissolve(Council council)
    {
        council.Head=-1; council.Claim=-1; council.Officer=-1; council.TermEnd=0; council.Fallen=Seconds;
        council.Hereditary=council.LimitedTerm=council.Tariff=council.Embargo=council.TradePact=council.Stabilize=council.GrainTrade=council.War=false;
        Motions.Add(new(Seconds,council.Region,-1,"议事解散",0,0));
        if(ReferenceEquals(council,LocalCouncil)) Governments.Add(new(Seconds,-1,"议事解散",0));
        Tell(Enumerable.Range(0,People.Length).Where(i=>Local(i) && RegionOf(council,People[i]) && People[i].AgeDays>=18*YearDays),
            "亲历",People.FirstOrDefault(p=>RegionOf(council,p))?.Identity??-1,council.Region+"议事解散，库钱不足以支应战事");
    }

    private void Industry(int[] here)
    {
        var council=LocalCouncil;
        int officer=here.FirstOrDefault(i=>People[i].Place==0 && People[i].Plan=="税吏",-1);
        council.Officer=officer;
        // Collecting the tax is paid work: the officer on duty draws a day's pay from the fund.
        if(officer>=0 && OfficerPaid!=Seconds/Day && council.Fund>=OfficerPay)
        {
            council.Fund-=OfficerPay; People[officer].Cash+=OfficerPay; OfficerPaid=Seconds/Day;
            Ledger.Add(new(Ledger.Count+1,Seconds,-3,officer,OfficerPay,"俸禄"));
            Revision++;
        }
        // With the council's leave the officer on duty also sells the public granary's grain to the county, at
        // what a resident gets for his own and into the fund.
        if(officer>=0 && council.GrainTrade) SellGrain();
        foreach(int i in here)
        {
            var worker=People[i];
            // Stone and planks are the quarryman's and the carpenter's own, to use or to sell; logs stay in the public store.
            if(worker.Plan=="采石" && worker.Place==6)
            {
                worker.Stock["石料"]=worker.Stock.GetValueOrDefault("石料")+1;
                Production.Add(new(Seconds,i,"石料",1,0));
                Revision++;
            }
            // Planks for repairs and for sale come off the carpenter's bench, not only from an invention.
            if(worker.Plan=="锯板" && worker.Place==3 && worker.Trade=="木匠" && Warehouse.GetValueOrDefault("木料")>0)
            {
                Warehouse["木料"]--;
                worker.Stock["木板"]=worker.Stock.GetValueOrDefault("木板")+1;
                Production.Add(new(Seconds,i,"木板",1,0));
                Revision++;
            }
            if(worker.Plan=="烙饼" && worker.Place==2 && Warehouse.GetValueOrDefault("面粉")>0)
            {
                Warehouse["面粉"]--;
                worker.Meals+=2;
                Production.Add(new(Seconds,i,"饼",2,0));
                Revision++;
            }
            if(worker.Plan=="修磨" && worker.Place==7 && worker.Trade=="木匠" &&
               worker.Stock.GetValueOrDefault("木板")>=1 && worker.Stock.GetValueOrDefault("石料")>=1)
            {
                var mill=Buildings.FirstOrDefault(b=>b.Site==7 && b.Complete && b.Kind=="水磨" &&
                    b.Proprietor>=0 && b.Proprietor!=i && People[b.Proprietor].Alive &&
                    People[b.Proprietor].Cash>=8 && (b.Wear>=80 || !b.Shaft));
                if(mill==null) continue;
                worker.Stock["木板"]--; worker.Stock["石料"]--;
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
            if(worker.Plan is "采购" or "经营茶铺" && worker.Place==0) BuyTea(i);
            if(worker.Plan=="粜粮" && worker.Place==0) SellMeal(i);
            if(worker.Plan=="卖货" && worker.Place==0) SellWares(i);
            // The head keeps the keys of the granary and may sell its grain into his own purse. Nothing in the
            // engine stops him: whoever else is at the dock sees it, and what the town makes of that is theirs.
            if(worker.Plan=="私粜" && i==council.Head && worker.Place==0 && CountyBuying)
            {
                int units=Math.Min(4,Math.Min(Warehouse.GetValueOrDefault("谷物"),ExportQuota-Provision));
                if(units>0)
                {
                    Warehouse["谷物"]-=units; Provision+=units; Abroad-=MealOut*units; worker.Cash+=MealOut*units;
                    Ledger.Add(new(Ledger.Count+1,Seconds,-4,i,MealOut*units,"私粜"));
                    foreach(int witness in here.Where(j=>j!=i && People[j].Place==0))
                        People[witness].Knowledge.Add(new(0,36000+(int)(Seconds/Day),"目击",People[witness].Identity,
                            $"{worker.Name}在渡口私下粜卖公仓的粮{units}份"));
                    Revision++;
                }
            }
            // A keeper pours one cup a day for each adult who asks and can pay.
            if(worker.Plan=="喝茶" && worker.Place==1 && worker.AgeDays>=18*YearDays && worker.LastTea!=Seconds/Day &&
               worker.Cash>=TeaOut && here.FirstOrDefault(k=>k!=i && People[k].Place==1 && People[k].Plan=="经营茶铺" &&
                   People[k].Stock.GetValueOrDefault("茶")>0,-1) is int keeper && keeper>=0)
            {
                worker.LastTea=Seconds/Day; worker.Cash-=TeaOut;
                People[keeper].Cash+=TeaOut; People[keeper].Stock["茶"]--;
                Ledger.Add(new(Ledger.Count+1,Seconds,i,keeper,TeaOut,"喝茶"));
                // A cup comes with the talk of the house: each takes the other's latest news of the day.
                int today=(int)(Seconds/Day);
                Trade(keeper,i,today); Trade(i,keeper,today);
                Revision++;
            }
        }
        // Work relief: the poor are hired for the day at the dock while the fund can pay them.
        if(council.Head>=0 && Local(council.Head) && People[council.Head].Place!=CountyPlace && Hired<ReliefHires)
            foreach(int i in here.Where(i=>People[i].Place==0 && People[i].Plan=="应募" && People[i].Cash<Alms &&
                People[i].LastHire!=Seconds/Day).Take(ReliefHires-Hired))
            {
                if(council.Fund<ReliefWage) break;
                council.Fund-=ReliefWage; People[i].Cash+=ReliefWage; People[i].LastHire=Seconds/Day; Hired++;
                Ledger.Add(new(Ledger.Count+1,Seconds,-3,i,ReliefWage,"工赈"));
                Revision++;
            }
        if(council.Head<0 || !Local(council.Head) || People[council.Head].Place==CountyPlace ||
           People[council.Head].Plan!="拨粮") return;
        // The granary is the council's, filled by the harvest. Under the head's relief it feeds the hungry at
        // the market straight from the store; only with the store empty does the fund buy a ration.
        int relieved=0;
        while(relieved<4 && Warehouse.GetValueOrDefault("谷物")>0 &&
              here.FirstOrDefault(i=>People[i].Meals==0 && People[i].Hunger>=8 && People[i].Place==2,-1) is int poor && poor>=0)
        {
            Warehouse["谷物"]--; People[poor].Meals++; relieved++;
            ReliefPayments.Add(new(Seconds,council.Head,-5,poor,0));
        }
        if(relieved>0) { Production.Add(new(Seconds,-3,"赈济",relieved,0)); Revision++; }
        if(relieved>0 || council.Fund<6) return;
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

    // The duty officer is whoever stands at the customs house at this moment, not at the last bell:
    // the river men sail at first light and would otherwise always be gone before the book is opened.
    private int DutyOfficer()=>Enumerable.Range(0,People.Length).FirstOrDefault(i=>Local(i) && People[i].AgeDays>=16*YearDays &&
        People[i].Place==0 && People[i].Plan=="税吏" && People[i].Doing=="营业",-1);

    // News travels over tea: what was seen today and not already known passes as hearsay, two items at most.
    private void Trade(int from,int to,int day)
    {
        int passed=0;
        foreach(var seen in People[from].Knowledge.Where(k=>k.Day==day && k.Kind is "亲历" or "目击" or "茶闻")
                     .Reverse().TakeWhile(_=>passed<2))
        {
            var tell=seen with {Kind="茶闻",Source=People[from].Identity,Event=0};
            if(People[to].Knowledge.Any(k=>k.Text==tell.Text && k.Day==day)) continue;
            People[to].Knowledge.Add(tell);
            passed++;
        }
    }

    private bool Customs(int carrier,int units)
    {
        var c=LocalCouncil;
        if(!c.Tariff || c.Head<0 || DutyOfficer()<0 || !Local(c.Head) || People[c.Head].Place==CountyPlace) return true;
        int due=(units-1)/(MutualTrade?10:5)+1;
        if(People[carrier].Cash<due) return false;
        People[carrier].Cash-=due; c.Fund+=due;
        Ledger.Add(new(Ledger.Count+1,Seconds,carrier,-3,due,"商税"));
        return true;
    }
}
