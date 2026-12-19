using SecondLife;

// Deterministic policy and trade stress. Never wired to a player save or model.
internal static class YearTests
{
    public static void Run()
    {
        var w=World.Create(500);
        using var store=new Store(":memory:");
        var brain=new FixtureBrain();
        w.Food=1080;
        w.LocalCouncil.Fund=240;
        long Money()=>w.People.Sum(p=>(long)p.Cash)+w.LocalCouncil.Fund;
        long initial=Money();
        for(int d=0;d<World.YearDays;d++)
        {
            for(int h=1;h<=24;h++)
            {
                // Controlled harvest shocks and explicit requests to sell/buy.
                if(h==13 && d>=3)
                {
                    bool abundant=d%10<5;
                    w.Price=abundant?2:12;
                    for(int i=10;i<18;i++)
                    {
                        var r=w.People[i];
                        r.Place=2;
                        r.Meals=abundant?10:0;
                        r.Plan=abundant?"供粮":"买粮";
                    }
                }
                if(h==24)
                {
                    bool ballot=d==0 || d%30==1 && d>1;
                    foreach(var p in w.People)
                    {
                        p.Plan=ballot?"推举":d==1?"任期制":d==2?"设常平仓":"劳作";
                        if(ballot) p.Partner=1+(d/30)%3;
                    }
                }
                w.Advance(150);
                if(h%8==0 && !w.Eat()) throw new Exception("player hunger");
                while(w.Queue.Count>0)
                {
                    w.Pump(brain,12);
                    if(w.Failure!=null || w.Deceased) throw new Exception("clock stalled");
                }
            }
            if(Money()!=initial || w.LocalCouncil.Fund<0 || w.People.Any(p=>p.Cash<0 || p.Meals<0))
                throw new Exception($"negative balance or money creation day {d+1}");
            if(d%30==29)
            {
                store.Save(w);
                w=store.Load()!;
                Console.WriteLine($"day={d+1} funds={w.LocalCouncil.Fund} stock={w.Granary.Count} decisions={w.Completed} leader={w.LocalCouncil.Head}");
            }
        }
        int received=w.GranaryBooks.Sum(b=>b.Bought), sold=w.GranaryBooks.Sum(b=>b.Sold), lost=w.GranaryBooks.Sum(b=>b.Lost);
        if(w.Completed!=360000 || w.Prices.Count!=360 || w.Governments.Count!=12 || w.People.Any(p=>!p.Alive)
            || sold<1000 || lost>100 || received!=sold+lost+w.Granary.Count || Money()!=initial)
            throw new Exception("annual audit");
        Console.WriteLine($"PASS 360 days, 12 administrations, received={received} sold={sold} lost={lost} cash={initial}");
    }
}
