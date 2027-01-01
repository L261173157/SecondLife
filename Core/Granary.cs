namespace SecondLife;

public sealed record GrainLot(long Bought,int Seller,int Cost)
{
    public int Units { get; set; }=1;
}
public record GranaryDay(long Day,int Bought,int Sold,int Lost,int Stock,int Fund)
{
    // Units let out of the public store behind the purchased lots, which the books above do not count.
    public int Released { get; set; }
}

public sealed partial class World
{
    public List<GrainLot> Granary { get; init; }=[];
    public List<GranaryDay> GranaryBooks { get; init; }=[];

    // Only present, consenting traders participate. Inventory survives a change of office.
    private void SettleGranary(int[] adults)
    {
        var council=LocalCouncil;
        int lost=Granary.Where(l=>Seconds-l.Bought>=30L*Day).Sum(l=>l.Units);
        Granary.RemoveAll(l=>Seconds-l.Bought>=30L*Day);
        int bought=0,sold=0,released=0;
        if(council.Stabilize && council.Head>=0 && adults.Contains(council.Head)
            && People[council.Head].Place<CountyPlace)
        {
            var participants=adults.Where(i=>People[i].Place==2).ToArray();
            int stock=Granary.Sum(l=>l.Units);
            // Use prices known before the current market closes.
            int reference=Prices.Count==0?5:(int)Math.Round(Prices.TakeLast(30).Average(p=>p.Price));
            // The public store goes at what grain cost in the last cheap season, behind lots at what they cost.
            int season=Prices.Count==0?reference:Prices.TakeLast(30).Min(p=>p.Price);
            // Keep a small emergency reserve, then replenish against observed sales.
            // No price forecast or knowledge of future harvests is available to the council.
            int target=GranaryBooks.Count<15?40:
                Math.Clamp(GranaryBooks.TakeLast(15).Sum(b=>b.Sold)+8,12,120);
            if(Price<reference)
            {
                foreach(int i in participants.Where(i=>People[i].Plan=="供粮" && People[i].Meals>6))
                {
                    if(council.Fund<Price || stock+bought>=target || bought==12) break;
                    council.Fund-=Price;
                    People[i].Cash+=Price;
                    People[i].Meals--;
                    Granary.Add(new(Seconds,i,Price));
                    Ledger.Add(new(Ledger.Count+1,Seconds,-3,i,Price,"常平仓收粮"));
                    bought++;
                }
            }
            else if(Price>reference)
            {
                foreach(int i in participants.Where(i=>People[i].Plan=="买粮" && People[i].Meals<=1)
                    .OrderByDescending(i=>People[i].Hunger))
                {
                    if(sold==12) break;
                    // Purchased lots go first, at what they cost without a scarcity premium; behind them the
                    // public store, at what grain last cost in a cheap season, which in a dear year is well below
                    // the market's. Priced nearer the market, it drains the very people it is meant to feed.
                    bool lot=Granary.Count>0;
                    if(!lot && Warehouse.GetValueOrDefault("谷物")==0) break;
                    int price=lot ? Math.Min(reference,Granary[0].Cost) : Math.Min(reference,season);
                    if(People[i].Cash<price) continue;
                    People[i].Cash-=price;
                    People[i].Meals++;
                    council.Fund+=price;
                    if(lot) { if(--Granary[0].Units==0) Granary.RemoveAt(0); }
                    else { Warehouse["谷物"]--; released++; }
                    Ledger.Add(new(Ledger.Count+1,Seconds,i,-3,price,"常平仓平粜"));
                    sold++;
                }
            }
        }
        if(council.Stabilize || lost>0 || Granary.Count>0)
        {
            GranaryBooks.Add(new(Seconds/Day,bought,sold-released,lost,Granary.Sum(l=>l.Units),council.Fund) { Released=released });
            Revision++;
        }
    }
}
