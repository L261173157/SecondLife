namespace SecondLife;

public sealed record Building(int Site,int Owner,string Kind)
{
    public int Proprietor { get; set; }=Owner;
    public int Progress { get; set; }
    public long LastSale { get; set; }
    public int Grain { get; set; }
    public int Flour { get; set; }
    public int Wear { get; set; }
    public bool Shaft { get; set; }=true;
    public bool Complete=>Progress>=4;
    public bool Grind(bool flowing)
    {
        if(Kind!="水磨" || !Complete || !flowing || !Shaft || Grain==0 || Wear>=100) return false;
        Grain--; Flour++; Wear++;
        return true;
    }
}
public sealed record Charter(int Place,int Founder,long Created)
{
    public int Collector { get; set; }=-1;
    public HashSet<int> Members { get; init; }=[];
    public HashSet<int> Informed { get; init; }=[];
    public long? Repealed { get; set; }
    public int Treasury { get; set; }
}
public sealed record GrainLoan(int Seller,int Buyer,long Due)
{
    public string State { get; set; }="未还";
}
public sealed partial class World
{
    public static readonly string[] CivicActions=["世袭议案","废除世袭","承任","经营饼铺","供面","设常平仓","停办常平仓","任期制","撤销任期","开征商税","废除商税","封关","互市","从军","宣战","议和","税吏","拨粮","供粮","采石","修磨","运面","烙饼","买粮","赈济","准赈","结亲","育儿","推举","罢免","发明","试制","迁居","返乡","传话","伐木","筹建铺面","筹建水磨","停业","施工","磨粉","锯板","采购","经营茶铺","喝茶","粜粮","卖货","应募",
        "提议护堤","加入商会","收款","缴费","抵制","废约","赊粮","准赊","拒赊","粜公粮","停粜公粮","私粜"];
    public List<Building> Buildings { get; init; }=[];
    public List<Charter> Charters { get; init; }=[];
    public List<GrainLoan> Credit { get; init; }=[];
    public bool Flowing { get; set; }=true;

    private static int? CivicGoal(string plan)=>plan switch {
        "税吏" or "赈济" or "准赈" or "提议护堤" or "加入商会" or "收款" or "缴费" or "抵制" or "废约" or "从军" or "采购" or "粜粮" or "卖货" or "应募" or "私粜"=>0,
        "经营茶铺" or "喝茶"=>1,
        "经营饼铺" or "供粮" or "烙饼" or "买粮" or "筹建铺面" or "赊粮" or "准赊" or "拒赊"=>2,
        "供面" or "筹建水磨" or "磨粉" or "运面" or "修磨"=>7,"伐木" or "采石"=>6,"锯板"=>3,_=>null
    };

    private void CivicTick()
    {
        DeliverFlour();
        if(Seconds%150!=0) return;
        foreach(var loan in Credit.Where(l=>l.State=="未还" && Seconds>=l.Due))
        {
            var buyer=People[loan.Buyer];
            if(buyer.Alive && buyer.Plan=="还款" && buyer.Cash>=5 && Local(loan.Seller) &&
               Local(loan.Buyer) && People[loan.Seller].Place==buyer.Place)
            {
                buyer.Cash-=5;
                People[loan.Seller].Cash+=5;
                Ledger.Add(new(Ledger.Count+1,Seconds,loan.Buyer,loan.Seller,5,"偿还粮款"));
                loan.State="还清";
            }
            else loan.State="违约";
            Revision++;
        }
        if(Seconds%Day/150 is <7 or >=18) return;
        var here=Enumerable.Range(0,People.Length).Where(i=>Local(i) && People[i].Place<CountyPlace &&
            People[i].AgeDays>=16*YearDays && People[i].Doing=="营业").ToArray();
        Industry(here);
        var dock=here.Where(i=>People[i].Place==0).ToArray();
        var rule=Charters.LastOrDefault(c=>c.Repealed==null);
        int founder=dock.FirstOrDefault(i=>People[i].Plan=="提议护堤",-1);
        if(rule==null && founder>=0)
        {
            rule=new(0,founder,Seconds);
            rule.Members.Add(founder);
            Charters.Add(rule);
            Revision++;
        }
        if(rule!=null)
        {
            foreach(int i in dock)
            {
                if(rule.Informed.Add(i)) People[i].Knowledge.Add(new(0,36000+(int)(Seconds/Day),"目击",
                    People[rule.Founder].Identity,"渡口商会提议每天缴护堤费两文"));
                if(People[i].Plan is "加入商会" or "收款" or "缴费") rule.Members.Add(i);
                if(People[i].Plan=="抵制") rule.Members.Remove(i);
            }
            if(dock.Contains(rule.Founder) && People[rule.Founder].Plan=="废约")
            {
                rule.Repealed=Seconds;
                Revision++;
            }
            rule.Collector=dock.FirstOrDefault(i=>People[i].Plan=="收款",-1);
            if(rule.Repealed==null && rule.Collector>=0 && rule.Members.Count>=2)
                foreach(int i in dock)
                {
                    var payer=People[i];
                    if(payer.Plan!="缴费" || payer.Cash<2 || Ledger.Any(l=>l.Item=="护堤费" && l.From==i &&
                        l.Second/Day==Seconds/Day)) continue;
                    payer.Cash-=2; rule.Treasury+=2;
                    Ledger.Add(new(Ledger.Count+1,Seconds,i,-2,2,"护堤费"));
                    Revision++;
                }
        }
        foreach(int i in here)
        {
            var r=People[i];
            if(r.Plan=="试制" && Designs.LastOrDefault(d=>d.Maker==i) is {} draft) Trial(draft);
            if(r.Trade=="农户" && r.Place==6 && r.Plan=="劳作") Warehouse["谷物"]=Warehouse.GetValueOrDefault("谷物")+1;
            if(r.Plan=="伐木" && r.Place==6) Warehouse["木料"]=Warehouse.GetValueOrDefault("木料")+1;
            if(r.Plan is "筹建铺面" or "筹建水磨" && r.Cash>=40 && r.Place==CivicGoal(r.Plan))
            {
                // One house to a site. The council sells a vacant one for the work that has gone into it.
                var house=Buildings.FirstOrDefault(b=>b.Site==r.Place);
                if(house==null) Buildings.Add(new(r.Place,i,r.Plan=="筹建水磨"?"水磨":"铺面"));
                else if(house.Proprietor<0 && r.Cash>=10*house.Progress)
                {
                    int price=10*house.Progress;
                    r.Cash-=price; LocalCouncil.Fund+=price; house.Proprietor=i;
                    Ledger.Add(new(Ledger.Count+1,Seconds,i,-3,price,"承接屋舍"));
                    r.Knowledge.Add(new(0,36000+(int)(Seconds/Day),"亲历",r.Identity,
                        $"出资{price}文承接{Streets.Names[r.Place]}的{house.Kind}"));
                }
                Revision++;
            }
            if(r.Plan=="赊粮" && r.Place==2 && r.Meals==0 && r.Hunger>=8 &&
                !Credit.Any(c=>c.Buyer==i && c.State!="还清"))
            {
                int seller=here.FirstOrDefault(j=>j!=i && People[j].Place==2 && People[j].Plan=="准赊" &&
                    People[j].Meals>1,-1);
                if(seller<0) continue;
                People[seller].Meals--;
                r.Hunger-=8;
                Credit.Add(new(seller,i,Seconds+Day));
                foreach(int j in new[]{i,seller}) People[j].Knowledge.Add(new(0,36000+(int)(Seconds/Day),"亲历",
                    r.Identity,$"{r.Name}向{People[seller].Name}赊饭一份，欠五文"));
                Revision++;
            }
        }
        foreach(var b in Buildings)
        {
            if(b.Proprietor<0) continue;
            var owner=People[b.Proprietor];
            if(!owner.Alive) continue;
            // Closing a house leaves it vacant, with what is in it, for the next owner.
            if(owner.Plan=="停业" && here.Contains(b.Proprietor) && owner.Place==b.Site)
            {
                b.Proprietor=-1; owner.Plan="劳作";
                owner.Knowledge.Add(new(0,36000+(int)(Seconds/Day),"亲历",owner.Identity,
                    $"停办{Streets.Names[b.Site]}的{b.Kind}，屋舍待人承接"));
                Revision++; continue;
            }
            int worker=here.FirstOrDefault(i=>i!=b.Proprietor && People[i].Place==b.Site && People[i].Plan=="施工" &&
                People[i].Trade=="木匠",-1);
            if(!b.Complete && worker>=0 && owner.Cash>=10 && Warehouse.GetValueOrDefault("木料")>0)
            {
                Warehouse["木料"]--; owner.Cash-=10; People[worker].Cash+=10;
                Ledger.Add(new(Ledger.Count+1,Seconds,b.Proprietor,worker,10,"施工"));
                b.Progress++;
                if(b.Complete && !People[worker].Qualifications.Contains(b.Kind))
                {
                    People[worker].Qualifications.Add(b.Kind);
                    People[worker].Knowledge.Add(new(0,36000+(int)(Seconds/Day),"实践",People[worker].Identity,
                        $"在{Streets.Names[b.Site]}参与{b.Kind}竣工"));
                }
                Revision++;
            }
            if(!b.Complete || !here.Contains(b.Proprietor) || owner.Place!=b.Site) continue;
            if(b.Kind=="水磨" && owner.Plan is "磨粉" or "供面")
            {
                if(b.Grain==0 && Warehouse.GetValueOrDefault("谷物")>0) { Warehouse["谷物"]--; b.Grain++; }
                if(b.Grind(Flowing)) Revision++;
            }
            if(b.Kind=="铺面" && owner.Plan=="经营饼铺" && owner.Meals<8 && b.Flour>0)
            {
                b.Flour--;owner.Meals+=2;
                Production.Add(new(Seconds,b.Proprietor,"饼",2,0));
                Revision++;
            }
            if(b.Kind=="铺面" && owner.Meals>1)
            {
                int customer=here.FirstOrDefault(i=>i!=b.Proprietor && People[i].Place==b.Site && People[i].Meals==0 &&
                    People[i].Cash>=Price && People[i].Hunger>=8 && People[i].Plan!="赊粮",-1);
                if(customer<0) continue;
                owner.Meals--; People[customer].Meals++; owner.Cash+=Price; People[customer].Cash-=Price;
                b.LastSale=Seconds;
                Ledger.Add(new(Ledger.Count+1,Seconds,customer,b.Proprietor,Price,"购粮"));
                Revision++;
            }
        }
    }
}
