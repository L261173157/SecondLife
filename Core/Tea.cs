namespace SecondLife;

public sealed partial class World
{
    // The post at the dock trades both ways with the county. Imported tea is sold on consignment: of the
    // TeaIn a unit that the buyer pays, the carrier who brought it takes TeaCarry and the county traders
    // keep the rest. The county buys surplus food at MealOut a meal, no more than ExportQuota a day, and
    // pays for it with its own coin. A keeper resells tea by the cup at the tea house for TeaOut.
    public const int TeaIn=4, TeaCarry=2, TeaOut=6, MealOut=2, ExportQuota=40;

    // What else the county's traders take at the dock, at what standing price, how much in a day, and under
    // what name it is written in the book. A quota is what the county will take that day, not a law of the
    // town: whether anyone saws, quarries or grinds for it is left to each resident.
    public static readonly Dictionary<string,(int Price,int Quota,string Item)> Wares=new() {
        ["木板"]=(3,10,"卖板"),["石料"]=(2,10,"卖石"),["面粉"]=(3,10,"卖面")
    };
    // Of each ware, what the county has taken today.
    public Dictionary<string,int> Sold { get; set; }=[];
    // The county's traders are at the dock: the route open and the county trading. While it is not so,
    // nothing leaves for the county.
    public bool CountyBuying=>OpenRoute && Origins?.County.LastOrDefault() is {Trading:true};

    // What the county has been paid for tea less what it has paid for food and wares, and the food sold to it today.
    public int Abroad { get; set; }
    public int Provision { get; set; }

    // Work relief: with money in its fund, the council hires residents of small means for the day's work
    // at the dock, at ReliefWage each and no more than ReliefHires a day.
    public const int Alms=20, ReliefWage=4, ReliefHires=10, OfficerPay=2;
    public int Hired { get; set; }
    // The day the officer on duty was last paid.
    public long OfficerPaid { get; set; }=-1;

    // Tea is bought from the post lot by lot in the order the boats brought it, ten units at a time.
    private void BuyTea(int buyer)
    {
        int units=Math.Min(10,Math.Min(Warehouse.GetValueOrDefault("茶"),People[buyer].Cash/TeaIn));
        void Sold(int carrier,int carry,int n)
        {
            People[buyer].Cash-=TeaIn*n;
            People[buyer].Stock["茶"]=People[buyer].Stock.GetValueOrDefault("茶")+n;
            Warehouse["茶"]-=n;
            if(carry>0) Ledger.Add(new(Ledger.Count+1,Seconds,buyer,carrier,carry*n,"茶脚"));
            Ledger.Add(new(Ledger.Count+1,Seconds,buyer,-4,(TeaIn-carry)*n,"茶市"));
            People[carrier].Cash+=carry*n; Abroad+=(TeaIn-carry)*n;
        }
        foreach(var lot in Freight.Where(f=>f.Delivered!=null && f.Pending>0))
        {
            if(units==0) return;
            int n=Math.Min(units,lot.Pending);
            units-=n; lot.Pending-=n;
            // A carrier who has died cannot be paid; the county keeps his share.
            bool found=People[lot.Carrier].Alive && !People[lot.Carrier].Retired;
            Sold(lot.Carrier,found?TeaCarry:0,n);
            Revision++;
        }
        // Tea that arrived before lots were kept has no carrier to pay.
        int loose=Math.Min(units,Warehouse.GetValueOrDefault("茶"));
        if(loose>0) Sold(buyer,0,loose);
    }

    // With the council's leave, the officer sells the public granary's grain to the county on the same terms as
    // a resident sells his own; the coin goes to the fund.
    private void SellGrain()
    {
        int units=Math.Min(4,Math.Min(Warehouse.GetValueOrDefault("谷物"),ExportQuota-Provision));
        if(units<=0 || !CountyBuying) return;
        Warehouse["谷物"]-=units; Abroad-=MealOut*units; Provision+=units; LocalCouncil.Fund+=MealOut*units;
        Ledger.Add(new(Ledger.Count+1,Seconds,-4,-3,MealOut*units,"粜谷"));
        Revision++;
    }

    // What a household cannot eat before it spoils goes to the county, a basket at a time.
    private void SellMeal(int seller)
    {
        var resident=People[seller];
        int meals=Math.Min(Math.Min(4,resident.Meals-12),ExportQuota-Provision);
        if(meals<=0 || !CountyBuying) return;
        resident.Meals-=meals; resident.Cash+=MealOut*meals;
        Abroad-=MealOut*meals; Provision+=meals;
        Ledger.Add(new(Ledger.Count+1,Seconds,-4,seller,MealOut*meals,"粜粮"));
        Revision++;
    }

    // What a resident holds of his own goes to the county's traders at the dock, four of a kind at a time:
    // the planks he sawed and the stone he quarried are in his hands, the flour in his own mill.
    private void SellWares(int seller)
    {
        if(!CountyBuying) return;
        var resident=People[seller];
        var mill=Buildings.FirstOrDefault(b=>b.Complete && b.Kind=="水磨" && b.Proprietor==seller);
        foreach(var (good,(price,quota,item)) in Wares)
        {
            int held=good=="面粉" ? mill?.Flour??0 : resident.Stock.GetValueOrDefault(good);
            int units=Math.Min(Math.Min(4,held),quota-Sold.GetValueOrDefault(good));
            if(units<=0) continue;
            if(good=="面粉") mill!.Flour-=units; else resident.Stock[good]=held-units;
            resident.Cash+=price*units;
            Abroad-=price*units;
            Sold[good]=Sold.GetValueOrDefault(good)+units;
            Ledger.Add(new(Ledger.Count+1,Seconds,-4,seller,price*units,item));
            Revision++;
        }
    }
}
