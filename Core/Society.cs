namespace SecondLife;

public sealed record Union(int A,int B,long Wedding)
{
    public long? Due { get; set; }
    public List<int> Children { get; init; }=[];
}
public record Administration(long Start,int Leader,string Name,int Support);
public record MarketDay(long Day,int Price,int Supply,int Demand,int Sales,int Spoiled=0);
public sealed record PublicFund(long Time,int Official,int Source,int Recipient,int Amount);
public record Design(string Name,string Purpose,string[] Parts,string[] Steps,int[] Evidence);
public sealed record Prototype(int Maker,Design Design)
{
    public string State { get; set; }="待验证";
    public int Uses { get; set; }
}

public sealed partial class World
{
    public List<Union> Couples { get; init; }=[];
    public List<Administration> Governments { get; init; }=[];
    public List<MarketDay> Prices { get; init; }=[];
    public List<Prototype> Designs { get; init; }=[];
    public int Price { get; set; }=5;
    public List<PublicFund> ReliefPayments { get; init; }=[];
    private void Market(int[] adults)
    {
        var stalls=new Queue<int>(adults.Where(i=>People[i].Place==2 && People[i].Meals>4 &&
            People[i].Plan is "劳作" or "准赊"));
        foreach(int i in adults.Where(i=>People[i].Place==2 && People[i].Meals<=1 && People[i].Plan=="买粮"))
        {
            if(stalls.Count==0) break;
            var customer=People[i];
            if(customer.Cash<Price) continue;
            int j=stalls.Dequeue();
            var seller=People[j];
            customer.Meals++; seller.Meals--;
            seller.Cash+=Price; customer.Cash-=Price;
            Ledger.Add(new(Ledger.Count+1,Seconds,i,j,Price,"购粮"));
            if(seller.Meals>4) stalls.Enqueue(j);
            Revision++;
        }
    }
    private void Disburse(int[] adults)
    {
        if(Governments.LastOrDefault() is not {Leader:>=0} govt ||
            !Local(govt.Leader) || People[govt.Leader].Plan!="赈济" || People[govt.Leader].Place!=0) return;
        var charter=Charters.LastOrDefault(c=>c.Repealed==null && c.Treasury>=Price);
        if(charter==null || !charter.Members.Contains(govt.Leader)) return;
        foreach(int i in adults.Where(i=>People[i].Place==0 && People[i].Meals==0 && People[i].Hunger>=8))
        {
            if(charter.Treasury<Price) break;
            int seller=adults.FirstOrDefault(j=>People[j].Place==0 && People[j].Plan=="准赈" && People[j].Meals>2,-1);
            if(seller<0) break;
            charter.Treasury-=Price;
            People[seller].Cash+=Price;
            People[seller].Meals--;
            People[i].Meals++;
            ReliefPayments.Add(new(Seconds,govt.Leader,seller,i,Price));
            Revision++;
        }
    }

    private void SocietyTick()
    {
        if(Seconds%150!=0) return;
        int day=(int)(Seconds/Day);
        var adults=Enumerable.Range(0,People.Length).Where(i=>Local(i) && People[i].AgeDays>=18*YearDays).ToArray();
        var paired=Couples.Where(c=>People[c.A].Alive && People[c.B].Alive)
            .SelectMany(c=>new[]{c.A,c.B}).ToHashSet();
        foreach(int a in adults)
        {
            var p=People[a];
            int b=p.Partner;
            if(p.Plan!="结亲" || b<=a || !adults.Contains(b) || paired.Contains(a) || paired.Contains(b) ||
               FamilyOf(a)==FamilyOf(b)) continue;
            var q=People[b];
            if(q.Plan!="结亲" || q.Partner!=a || q.Place!=p.Place || p.Place<0 ||
               p.ParentIdentity==q.Identity || q.ParentIdentity==p.Identity ||
               new[]{p.ParentIdentity,p.OtherParent}.Any(id=>id>=0 && (id==q.ParentIdentity || id==q.OtherParent))) continue;
            Couples.Add(new(a,b,Seconds));
            foreach(var r in new[]{p,q}) r.Knowledge.Add(new(0,36000+day,"亲历",r.Identity,$"{p.Name}与{q.Name}成亲"));
            Revision++;
        }
        foreach(var c in Couples)
        {
            var a=People[c.A]; var b=People[c.B];
            if(c.Due==null && Local(c.A) && Local(c.B) && a.Place==b.Place && a.Plan=="育儿" && b.Plan=="育儿" &&
                Math.Min(a.AgeDays,b.AgeDays)<46*YearDays)
            {
                c.Due=Seconds+270L*Day;
                a.Plan=b.Plan="劳作";
                Revision++;
            }
            if(c.Due==null || Seconds<c.Due) continue;
            c.Due=null;
            if(!a.Alive && !b.Alive) continue;
            int guardian=a.Alive?c.A:c.B;
            int identity=Math.Max(Origins?.People.Count??0,People.Max(p=>p.Identity)+1);
            var baby=new Resident{Identity=identity,Name=a.Name[..1]+"初"+identity,Trade="孩童",Temper="好奇",
                Household=FamilyOf(guardian),ParentIdentity=a.Identity,OtherParent=b.Identity,Cash=0,Meals=0,
                Place=People[guardian].Place<0 ? Home(guardian) : People[guardian].Place};
            c.Children.Add(People.Length);
            People=[..People,baby];
            foreach(var r in new[]{a,b}.Where(r=>r.Alive))
                r.Knowledge.Add(new(0,36000+day,"亲历",identity,$"{baby.Name}出生"));
            Revision++;
        }
        if(Seconds%Day==1950) { SettleGranary(adults); Market(adults); }
        if(Seconds%Day==1500) Disburse(adults);
        if(Seconds%Day!=0) return;
        var electorate=adults.Where(i=>People[i].Place<CountyPlace).ToArray();
        Deliberate(LocalCouncil,electorate);
        Deliberate(CountyCouncil,adults.Where(i=>People[i].Place==CountyPlace).ToArray());
        WarTick();
        int supply=electorate.Sum(i=>Math.Max(0,People[i].Meals-3));
        int demand=electorate.Sum(i=>Math.Max(0,3-People[i].Meals));
        Price=Math.Clamp(Price+Math.Sign(demand-supply),1,50);
        int spoiled=0;
        foreach(var resident in People.Where(r=>r.Alive && !r.Retired && r.Meals>12))
        {
            int lost=(resident.Meals-12+3)/4;
            resident.Meals-=lost; spoiled+=lost;
        }
        Prices.Add(new(day,Price,supply,demand,Ledger.Count(x=>x.Second>Seconds-Day && x.Item is "买饭" or "购粮" or "常平仓平粜"),spoiled));
        Revision++;
    }

    public bool Propose(int maker,Design d)
    {
        if(Failure!=null || Deceased || (uint)maker>=People.Length || !Local(maker) ||
           string.IsNullOrWhiteSpace(d.Name) || string.IsNullOrWhiteSpace(d.Purpose) ||
           d.Parts is not {Length:>=2 and <=24} || d.Steps is not {Length:>=1 and <=12} ||
           d.Parts.Concat(d.Steps).Any(string.IsNullOrWhiteSpace) ||
           Designs.Any(x=>x.Maker==maker && x.Design.Name==d.Name)) return false;
        Designs.Add(new(maker,d));
        Revision++;
        return true;
    }

    public bool Trial(Prototype item)
    {
        if(Failure!=null || Deceased || !Designs.Any(d=>ReferenceEquals(d,item)) || !Local(item.Maker)) return false;
        var d=item.Design;
        var maker=People[item.Maker];
        if(d.Evidence is not {Length:>0} || !d.Evidence.All(n=>n>=0 && n<maker.Knowledge.Count &&
            maker.Knowledge[n].Kind is "实践" or "见习")) return false;
        if(d.Parts.Length<3 || d.Parts.Skip(1).SkipLast(1).Any(p=>p is not ("轴" or "齿轮")) ||
           !d.Parts.Contains("轴") || d.Parts[0] is not ("水轮" or "手柄") ||
           d.Parts[^1] is not ("磨盘" or "锯片")) return false;
        if(d.Parts[0]=="水轮" && (!Flowing || maker.Place!=7)) return false;
        if(item.State=="待验证")
        {
            int wood=d.Parts.Length;
            if(Warehouse.GetValueOrDefault("木料")<wood) return false;
            Warehouse["木料"]-=wood;
            item.State="已装配";
            Revision++;
        }
        string input=d.Parts[^1]=="磨盘"?"谷物":"木料";
        string output=input=="谷物"?"面粉":"木板";
        if(Warehouse.GetValueOrDefault(input)<1 || maker.Hunger>=24) return false;
        Warehouse[input]--;
        Warehouse[output]=Warehouse.GetValueOrDefault(output)+1;
        item.State="试制成功"; item.Uses++; Revision++;
        return true;
    }
}
