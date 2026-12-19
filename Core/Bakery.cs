namespace SecondLife;

public sealed record FlourOrder(long Start,int Seller,int Buyer,int Carrier,int Amount,int UnitPrice)
{
    public long? End { get; set; }
    public string Status { get; set; }="途中";
    public int Escrow=>End==null?Amount*UnitPrice+2:0;
}

public sealed partial class World
{
    public List<FlourOrder> Orders { get; init; }=[];
    private FlourOrder? Cargo(int i)=>Orders.LastOrDefault(o=>o.Carrier==i && o.End==null);
    private bool LoadFlour(int carrier)
    {
        if(Cargo(carrier)!=null) return true;
        var mill=Buildings.FirstOrDefault(b=>b.Site==7 && b.Complete && b.Kind=="水磨" && b.Flour>0 &&
            b.Proprietor>=0 && Local(b.Proprietor) && b.Proprietor!=carrier && People[b.Proprietor].Place==7 &&
            People[b.Proprietor].Plan=="供面");
        if(mill==null) return false;
        var shop=Buildings.FirstOrDefault(b=>b.Site==2 && b.Kind=="铺面" && b.Complete && b.Flour==0 &&
            b.Proprietor>=0 && Local(b.Proprietor) && People[b.Proprietor].Place==2 &&
            People[b.Proprietor].Plan=="经营饼铺" && People[b.Proprietor].Meals<8 &&
            !Orders.Any(o=>o.End==null && o.Buyer==b.Proprietor));
        if(shop==null) return true;
        var buyer=People[shop.Proprietor];
        int price=Math.Max(1,Price);
        int units=Math.Min(Math.Min(4,mill.Flour),(buyer.Cash-2)/price);
        if(units<=0 || 2*units*Price<=units*price+2) return true;
        var order=new FlourOrder(Seconds,mill.Proprietor,shop.Proprietor,carrier,units,price);
        buyer.Cash-=order.Escrow;
        mill.Flour-=units;
        Orders.Add(order);
        Revision++;
        return true;
    }

    private void DeliverFlour()
    {
        foreach(var o in Orders.Where(o=>o.End==null))
        {
            var shop=Buildings.FirstOrDefault(b=>b.Site==2 && b.Kind=="铺面" && b.Proprietor==o.Buyer && b.Complete);
            var mill=Buildings.FirstOrDefault(b=>b.Site==7 && b.Kind=="水磨");
            var porter=People[o.Carrier];
            bool failed=shop==null || mill==null || !People[o.Seller].Alive || !People[o.Buyer].Alive ||
                !porter.Alive || porter.Retired || Seconds-o.Start>=Day;
            if(!failed && porter.Place!=2) continue;
            if(failed)
            {
                if(mill!=null) mill.Flour+=o.Amount;
                else Warehouse["面粉"]=Warehouse.GetValueOrDefault("面粉")+o.Amount;
                People[o.Buyer].Cash+=o.Escrow;
                o.Status="退回";
            }
            else
            {
                shop!.Flour+=o.Amount;
                People[o.Seller].Cash+=o.Amount*o.UnitPrice;
                porter.Cash+=2;
                Ledger.Add(new(Ledger.Count+1,Seconds,o.Buyer,o.Seller,o.Amount*o.UnitPrice,"订面"));
                Ledger.Add(new(Ledger.Count+1,Seconds,o.Buyer,o.Carrier,2,"配送"));
                o.Status="签收";
            }
            o.End=Seconds;
            Revision++;
        }
    }
}
