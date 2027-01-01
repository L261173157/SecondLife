using SecondLife;
using System.Text.Json;

// Imported tea is sold on consignment at the dock and poured by the cup at the tea house. Every copper
// can be followed: buyer to carrier and council, drinker to keeper.
internal static class TeaTests
{
    static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }
    static World Port()
    {
        var origins=new Chronicle();
        origins.Found(new("河谷","东街","松县","商道","茶",["船家","茶商","木匠","农户"],110,500),123);
        origins.County.Add(new(36000,1000,"县衙","水路",true,40));
        var w=new World{Origins=origins,People=World.Create(40).People,Seconds=1050};
        foreach(var p in w.People) { p.AgeDays=30*World.YearDays; p.Partner=-1; }
        return w;
    }
    static long Tea(World w)=>w.Warehouse.GetValueOrDefault("茶")+w.People.Sum(p=>(long)p.Stock.GetValueOrDefault("茶"))+
        w.Ledger.Count(l=>l.Item=="喝茶");

    public static void Run()
    {
        using var db=new Store(":memory:");
        // Two boats land twelve units; a buyer takes ten a time, oldest lot first, and each carrier is paid.
        var w=Port();
        w.Queue.Clear();
        Check(w.Dispatch(0,8) && w.Dispatch(8,4),"two boats");
        w.People[1].Plan="采购";
        long money=Audit.Money(w);
        w.Advance(300);
        Check(w.Warehouse["茶"]==2 && w.People[1].Stock["茶"]==10 && w.People[1].Cash==60 && w.People[0].Cash==116 &&
            w.People[8].Cash==104 && w.Abroad==20 && w.Freight.Select(f=>f.Pending).SequenceEqual(new[]{0,2}),
            "consignment");
        w.Advance(150);
        Check(w.Warehouse["茶"]==0 && w.People[1].Stock["茶"]==12 && w.People[1].Cash==52 && w.People[8].Cash==108 &&
            w.Abroad==24 && w.Freight.All(f=>f.Pending==0),"second lot");
        w.Advance(150);
        Check(w.People[1].Cash==52 && w.Ledger.Count(l=>l.Item=="茶脚")==3 && w.Ledger.Where(l=>l.Item=="茶市").All(l=>l.To==-4) &&
            Audit.Money(w)==money,"nothing left to buy");

        // A keeper who opens a tea house with nothing to pour calls at the post first.
        w=Port(); w.Queue.Clear();
        w.Dispatch(0,8); w.People[1].Plan="经营茶铺";
        w.Advance(450);
        Check(w.People[1].Stock["茶"]==8 && w.People[1].Cash==68 && w.People[0].Cash==116,"keeper buys on the way");
        w.Advance(750);
        Check(w.People[1].Place==1 && w.People[1].Doing=="营业" && w.People[1].Cash==68,"then pours at the tea house");
        db.Save(w); var again=db.Load()!;
        Check(again.People[1].Stock["茶"]==8,"canister reloaded");

        // A carrier who dies before his lot is sold is beyond payment; the county keeps his share.
        w=Port(); w.Queue.Clear();
        w.Dispatch(0,8); w.Advance(300);
        w.People[0].AgeDays=100*World.YearDays; w.Advance(150);
        Check(!w.People[0].Alive,"carrier died");
        money=Audit.Money(w); w.People[1].Plan="采购"; w.Advance(150);
        Check(w.People[1].Stock["茶"]==8 && w.People[1].Cash==68 && w.Abroad==32 && w.People[0].Cash==100 &&
            w.Ledger.Last() is {Amount:32,Item:"茶市",From:1,To:-4} && !w.Ledger.Any(l=>l.Item=="茶脚") && Audit.Money(w)==money,
            "dead carrier's lot");

        // At the tea house a keeper pours one cup a day for each adult who asks and can pay.
        w=Port();
        w.People[2].Plan="经营茶铺"; w.People[2].Stock["茶"]=3;
        w.People[2].Knowledge.Add(new(0,0,"目击",9,"清早看见货船进港")); w.People[3].Knowledge.Add(new(0,0,"亲历",3,"邻居家的狗叫了一夜"));
        w.People[3].Plan="喝茶"; w.People[4].Plan="喝茶"; w.People[4].AgeDays=10*World.YearDays;
        w.People[5].Plan="喝茶"; w.People[5].Cash=5;
        money=Audit.Money(w); long tea=Tea(w);
        w.Advance(300);
        Check(w.People[3].Knowledge.Count(k=>k.Kind=="茶闻" && k.Source==2)==1 && w.People[2].Knowledge.Any(k=>k.Kind=="茶闻" && k.Source==3),
            "news over tea");
        Check(w.People[3] is {Cash:94,LastTea:0} && w.People[2].Cash==106 && w.People[2].Stock["茶"]==2 &&
            w.People[4].Cash==100 && w.People[5].Cash==5 && w.Ledger.Last() is {Amount:6,Item:"喝茶",From:3,To:2} &&
            w.Ledger.Count(l=>l.Item=="喝茶")==1,"one cup a day");
        db.Save(w); var copy=db.Load()!;
        Check(JsonSerializer.Serialize(w)==JsonSerializer.Serialize(copy),"tea state reloaded");
        w.Advance(3600); copy.Advance(3600);
        Check(JsonSerializer.Serialize(w)==JsonSerializer.Serialize(copy) && w.Ledger.Count(l=>l.Item=="喝茶")==2 &&
            w.People[2].Stock["茶"]==1 && Tea(w)==tea && Audit.Money(w)==money,"next day's cup");
        // A pour depends on tea in the keeper's hands: a keeper with no coin cannot buy what lies at the dock.
        w=Port(); w.Warehouse["茶"]=50;
        w.People[2].Plan="经营茶铺"; w.People[2].Cash=0; w.People[3].Plan="喝茶";
        w.Advance(300);
        Check(w.People[3].Cash==100 && w.Ledger.Count(l=>l.Item=="喝茶")==0,"no tea, no cup");

        // Surplus food goes to the county at two a meal, a basket at a time, within the day's quota.
        // The county pays with its own coin: its account with the town may run either way.
        w=Port();
        w.Abroad=10;
        w.People[2].Plan="粜粮"; w.People[2].Meals=21;
        w.People[3].Plan="粜粮"; w.People[3].Meals=13;
        w.People[4].Plan="粜粮"; w.People[4].Meals=12;
        money=Audit.Money(w);
        w.Advance(150);
        Check(w.People[2] is {Meals:17,Cash:108} && w.People[3] is {Meals:12,Cash:102} && w.People[4].Meals==12 &&
            w.People[4].Cash==100 && w.Abroad==0 && w.Provision==5 && w.Ledger.Where(l=>l.Item=="粜粮").Select(l=>l.Amount).SequenceEqual(new[]{8,2}) &&
            w.Ledger.Where(l=>l.Item=="粜粮").All(l=>l.From==-4) && Audit.Money(w)==money,"baskets sold");
        w.Advance(150);
        Check(w.People[2] is {Meals:13,Cash:116} && w.Abroad==-8 && w.Provision==9 && Audit.Money(w)==money,"the county's coin is its own");
        // Seven working ticks remain once the noon market has drawn the seller off the dock and back: seven baskets.
        w=Port(); w.People[2].Plan="粜粮"; w.People[2].Meals=60; w.Abroad=1000;
        w.Advance(1650);
        Check(w.Provision==28 && w.Abroad==944 && w.Ledger.Count(l=>l.Item=="粜粮")==7,"a basket a tick");
        // With two baskets of the day's quota left, only two go out.
        w.Seconds=2400; w.Abroad=1000; w.Provision=38; w.Advance(150);
        Check(w.Provision==40 && w.Abroad==996 && w.Ledger.Last().Amount==4,"the county takes forty a day");
        w.Advance(1050);
        Check(w.Provision==0,"the day's quota starts over");

        // Besides food the county takes sawn planks, quarried stone and the mill's flour, each at its standing
        // price and within its own day's quota. The planks are the carpenter's and the stone the quarryman's,
        // in their own hands; the flour is in the seller's own mill. Nothing in the public store is sold.
        w=Port(); w.Queue.Clear();
        w.People[2].Trade="木匠"; w.Warehouse["木料"]=2; w.Warehouse["石料"]=5;
        w.People[2].Plan="锯板"; w.People[3].Plan="采石"; w.People[3].Place=6;
        w.Buildings.Add(new(7,5,"水磨"){Progress=4,Flour=6});
        money=Audit.Money(w);
        w.Advance(150);
        Check(w.Warehouse["木料"]==1 && w.People[2].Stock["木板"]==1 && w.People[3].Stock["石料"]==1 && w.Warehouse["石料"]==5 &&
            w.People[2].Cash==100 && w.People[3].Cash==100 && w.Production.TakeLast(2).Select(p=>(p.Product,p.Wage)).SequenceEqual(new[]{("木板",0),("石料",0)}),
            "sawn and quarried into their own hands");
        w.People[2].Plan="卖货"; w.People[2].Place=0; w.People[3].Plan="卖货"; w.People[3].Place=0; w.People[5].Plan="卖货"; w.People[5].Place=0;
        w.People[6].Plan="卖货"; // Not his mill: he has nothing to sell.
        w.Advance(150);
        Check(w.People[2] is {Cash:103} && w.People[2].Stock["木板"]==0 && w.People[3] is {Cash:102} && w.People[3].Stock["石料"]==0 &&
            w.People[5].Cash==112 && w.People[6].Cash==100 && w.Buildings[0].Flour==2 &&
            w.Sold["木板"]==1 && w.Sold["石料"]==1 && w.Sold["面粉"]==4 && w.Abroad==-17 &&
            w.Ledger.TakeLast(3).Select(l=>(l.Item,l.From,l.To,l.Amount)).SequenceEqual(new[]{("卖板",-4,2,3),("卖石",-4,3,2),("卖面",-4,5,12)}) &&
            Audit.Money(w)==money,"wares sold at the dock");
        // The county takes ten of a kind a day, four at a time; what is left over waits for the next day.
        w=Port(); w.Queue.Clear();
        w.People[2].Stock["木板"]=30; w.People[2].Plan="卖货";
        w.Advance(450);
        Check(w.Sold["木板"]==10 && w.People[2].Stock["木板"]==20 && w.People[2].Cash==130 && w.Abroad==-30 &&
            w.Ledger.Where(l=>l.Item=="卖板").Select(l=>l.Amount).SequenceEqual(new[]{12,12,6}),"ten planks a day");
        w.Advance(150);
        Check(w.Sold["木板"]==10 && w.People[2].Cash==130 && w.People[2].Stock["木板"]==20 && w.Ledger.Count(l=>l.Item=="卖板")==3,"the county has had its fill");
        db.Save(w); copy=db.Load()!;
        Check(JsonSerializer.Serialize(w)==JsonSerializer.Serialize(copy),"the day's tally reloaded");
        w.Seconds=3450; w.Advance(150);
        Check(w.Sold.Count==0,"the tally starts over at midnight");
        w.Seconds=w.Seconds-w.Seconds%World.Day+1050; w.Advance(150);
        Check(w.Sold["木板"]==4 && w.People[2].Cash==142 && w.Abroad==-42,"and the county buys again");
        // Nothing leaves for the county, food or wares, while the route is closed or the county has shut its side.
        w=Port(); w.Queue.Clear();
        w.People[2].Stock["木板"]=10; w.People[2].Plan="卖货"; w.People[3].Meals=20; w.People[3].Plan="粜粮";
        w.LocalCouncil.Embargo=true;
        money=Audit.Money(w); w.Advance(150);
        Check(w.People[2].Stock["木板"]==10 && w.People[3].Meals==20 && w.People[2].Cash==100 && w.People[3].Cash==100 &&
            w.Sold.Count==0 && w.Provision==0 && w.Ledger.Count==0 && Audit.Money(w)==money,"an embargo closes the county's market");
        w.LocalCouncil.Embargo=false; w.Origins!.County.Add(new(0,1000,"县衙","水路",false,0));
        w.Advance(150);
        Check(w.People[2].Stock["木板"]==10 && w.People[3].Meals==20 && w.Sold.Count==0 && w.Provision==0,"and so does a county that has shut its side");
        w.Origins.County.Add(new(0,1000,"县衙","水路",true,40)); w.Advance(150);
        // Seventeen: four sold, and the ration he earned by his last tick on his feet.
        Check(w.People[2].Stock["木板"]==6 && w.People[3].Meals==17 && w.People[3].Cash==108 && w.Sold["木板"]==4 && w.Provision==4 && w.Abroad==-20 &&
            Audit.Money(w)==money,"open again, both go out");

        // The granary is the council's. Relief comes out of it before the fund buys; with the council's leave
        // the officer sells it to the county into the fund.
        w=Port(); w.Queue.Clear();
        // No farmer is at work here, so the store changes only by what these checks do.
        foreach(var p in w.People) if(p.Trade=="农户") p.Trade="织工";
        w.LocalCouncil.Head=5; w.LocalCouncil.Fund=0; w.People[5].Plan="拨粮"; w.Warehouse["谷物"]=3;
        foreach(int i in new[]{6,7}) { w.People[i].Place=2; w.People[i].Plan="买粮"; w.People[i].Meals=0; w.People[i].Hunger=8; }
        w.Advance(150);
        Check(w.Warehouse["谷物"]==1 && w.People[6].Hunger<8 && w.People[7].Hunger<8 && w.LocalCouncil.Fund==0 &&
            w.ReliefPayments.Count(p=>p.Source==-5)==2 && w.Production.Last() is {Product:"赈济",Quantity:2},"relief from the granary");
        w.LocalCouncil.Tariff=true; w.LocalCouncil.GrainTrade=true; w.People[8].Place=0; w.People[8].Plan="税吏";
        w.Warehouse["谷物"]=10; money=Audit.Money(w);
        w.Advance(150);
        Check(w.Warehouse["谷物"]==6 && w.Provision==4 && w.Abroad==-8 && w.LocalCouncil.Fund==8 && w.People[8].Cash==100 &&
            w.Ledger.Last() is {Item:"粜谷",Amount:8,From:-4,To:-3} && Audit.Money(w)==money,"the officer sells the granary's grain");
        w.Advance(150);
        Check(w.Warehouse["谷物"]==2 && w.LocalCouncil.Fund==14 && w.People[8].Cash==102,"a day's pay out of the sale");
        w.LocalCouncil.GrainTrade=false; w.Advance(150);
        Check(w.Warehouse["谷物"]==2 && w.LocalCouncil.Fund==14,"nothing sold without the council's leave");
        // In a dear year the granary sells below the market's price.
        w=Port(); w.Queue.Clear();
        foreach(var p in w.People) if(p.Trade=="农户") p.Trade="织工";
        w.LocalCouncil.Head=5; w.LocalCouncil.Stabilize=true; w.People[5].Place=2;
        w.People[6].Place=2; w.People[6].Plan="买粮"; w.People[6].Meals=0; w.People[6].Cash=10;
        w.Price=20; w.Prices.Clear(); w.Warehouse["谷物"]=3; w.LocalCouncil.Fund=0;
        w.Seconds=w.Seconds-w.Seconds%World.Day+1800; w.Advance(150);
        Check(w.Warehouse["谷物"]==2 && w.People[6].Meals==1 && w.People[6].Cash==5 && w.LocalCouncil.Fund==5 &&
            w.Ledger.Last() is {Item:"常平仓平粜",Amount:5,From:6,To:-3},"public grain sold below the market");
        // The head may sell the granary's grain into his own purse; whoever else is at the dock sees it.
        w=Port(); w.Queue.Clear();
        foreach(var p in w.People) if(p.Trade=="农户") p.Trade="织工";
        w.LocalCouncil.Head=5; w.People[5].Plan="私粜"; w.People[5].Place=0; w.People[9].Place=0; w.People[9].Plan="税吏";
        w.Warehouse["谷物"]=50; money=Audit.Money(w);
        w.Advance(150);
        Check(w.Warehouse["谷物"]==46 && w.People[5].Cash==108 && w.LocalCouncil.Fund==0 && w.Abroad==-8 && w.Provision==4 &&
            w.Ledger.Last() is {Item:"私粜",Amount:8,From:-4,To:5} && w.People[9].Knowledge.Any(k=>k.Kind=="目击" && k.Text.Contains("私下粜卖")) &&
            Audit.Money(w)==money,"a private sale, and a witness");
        // The public burial ground: one who dies too poor to be buried is coffined at the council's expense,
        // to a carpenter of the same region or, with none, to one beyond the river; one who leaves enough is not.
        w=Port(); w.Queue.Clear();
        foreach(var p in w.People) p.Trade="织工";
        w.LocalCouncil.Fund=10; w.People[6].Trade="木匠"; w.People[6].Place=2;
        w.People[7].Place=2; w.People[7].Cash=5;
        money=Audit.Money(w);
        w.People[7].AgeDays=100*World.YearDays; w.Advance(150);
        Check(!w.People[7].Alive && w.LocalCouncil.Fund==7 && w.People[6].Cash==103 && w.Ledger.Last() is {Item:"漏泽园",From:-3,To:6,Amount:3} &&
            Audit.Money(w)==money,"a pauper buried at the public charge");
        w.People[6].Trade="织工";
        w.People[8].Place=2; w.People[8].Cash=50; w.People[8].AgeDays=100*World.YearDays;
        w.Advance(150);
        Check(!w.People[8].Alive && w.LocalCouncil.Fund==7,"one who leaves enough is not buried by the council");
        w.People[9].Place=2; w.People[9].Cash=5; w.People[9].AgeDays=100*World.YearDays;
        money=Audit.Money(w);
        w.Advance(150);
        Check(!w.People[9].Alive && w.LocalCouncil.Fund==4 && w.Abroad==3 && w.Ledger.Last() is {Item:"漏泽园",From:-3,To:-4,Amount:3} &&
            Audit.Money(w)==money,"no carpenter in town, one beyond the river is paid");
        Console.WriteLine("PASS: consignment, carrier paid, dead carrier, cup a day, reload, grain sold, planks stone and flour sold, quota, closed route, the council's granary, paupers buried");
    }
}
