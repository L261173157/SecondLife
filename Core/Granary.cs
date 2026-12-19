namespace SecondLife;

public sealed record GrainLot(long Bought,int Seller,int Cost)
{
    public int Units { get; set; }=1;
}
public record GranaryDay(long Day,int Bought,int Sold,int Lost,int Stock,int Fund);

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
        int bought=0,sold=0;
        if(council.Stabilize && council.Head>=0 && adults.Contains(council.Head)
            && People[council.Head].Place<CountyPlace)
        {
            var participants=adults.Where(i=>People[i].Place==2).ToArray();
            int stock=Granary.Sum(l=>l.Units);
            // Use prices known before the current market closes.
            int reference=Prices.Count==0?5:(int)Math.Round(Prices.TakeLast(30).Average(p=>p.Price));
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
                    if(Granary.Count==0 || sold==12) break;
                    // Recover acquisition cost without extracting a scarcity premium.
                    int price=Math.Min(reference,Granary[0].Cost);
                    if(People[i].Cash<price) continue;
                    People[i].Cash-=price;
                    People[i].Meals++;
                    council.Fund+=price;
                    if(--Granary[0].Units==0) Granary.RemoveAt(0);
                    Ledger.Add(new(Ledger.Count+1,Seconds,i,-3,price,"常平仓平粜"));
                    sold++;
                }
            }
        }
        if(council.Stabilize || lost>0 || Granary.Count>0)
        {
            GranaryBooks.Add(new(Seconds/Day,bought,sold,lost,Granary.Sum(l=>l.Units),council.Fund));
            Revision++;
        }
    }
}
