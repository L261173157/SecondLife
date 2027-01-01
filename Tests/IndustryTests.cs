using SecondLife;

// What the whole town holds, counted the way the ledgers count it.
internal static class Audit
{
    // Cash in hand and in escrow, both councils, guild treasuries and the player's purse.
    public static long Money(World w)=>w.People.Sum(p=>(long)p.Cash)+w.Orders.Sum(o=>(long)o.Escrow)+w.LocalCouncil.Fund+
        w.CountyCouncil.Fund+w.Charters.Sum(c=>(long)c.Treasury)+w.Purse+w.Abroad;
    // Flour in the mill and the shop, in the public store and on the road.
    public static long Flour(World w)=>w.Buildings.Sum(b=>(long)b.Flour)+w.Warehouse.GetValueOrDefault("面粉")+
        w.Orders.Where(o=>o.End==null).Sum(o=>(long)o.Amount);
}

// The milling and bakery chain when something gives way: a party dies, withdraws or retires while
// flour is on the road, the stream stops, materials run out, the route closes, an order runs out of
// time. Cash and escrow, flour in stock and on the road, change hands but are never created nor lost.
internal static class IndustryTests
{
    static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }

    static Chronicle County()
    {
        var origins=new Chronicle();
        origins.Found(new("河谷","东街","松县","商道","茶",["船家","茶商","木匠","农户"],110,500),123);
        origins.County.Add(new(36000,1000,"县衙","水路",true,40));
        return origins;
    }
    // Person 250 carries: he is outside both days' rotating market parties, so he never passes the shop by chance.
    const int Porter=250;
    // Seven in the morning: the mill has flour, the shop wants it, the porter carries it.
    static World Town(Chronicle? origins=null)
    {
        var w=origins==null ? World.Create(300) : new World{Origins=origins,People=World.Create(300).People};
        foreach(var p in w.People) { p.AgeDays=30*World.YearDays; p.Partner=-1; }
        w.Seconds=1050;
        w.Flowing=false; // Hold the mill's stock still so that only the road moves flour.
        w.Buildings.Add(new(7,1,"水磨"){Progress=4,Flour=6});
        w.Buildings.Add(new(2,2,"铺面"){Progress=4});
        w.People[1].Plan="供面"; w.People[2].Plan="经营饼铺";
        w.People[Porter].Trade="脚夫"; w.People[Porter].Plan="运面";
        return w;
    }
    // Runs to the first working tick, which leaves four loads and the porter's fee in escrow.
    static FlourOrder Ordered(World w)
    {
        w.Advance(150);
        var order=w.Orders.Single();
        Check(order is {End:null,Amount:4,Escrow:22,Seller:1,Buyer:2,Carrier:Porter} && w.People[2].Cash==78 &&
            w.Buildings[0].Flour==2,"order placed");
        return order;
    }

    public static void Run()
    {
        long money,flour;
        // The road takes three ticks from the mill to the shop and pays seller and porter from escrow.
        var w=Town(); var order=Ordered(w);
        money=Audit.Money(w); flour=Audit.Flour(w);
        w.Advance(5);
        Check(order.End==null,"signed for on the way");
        w.Advance(10);
        Check(order is {Status:"签收",End:1215} && w.Buildings[1].Flour==4 && w.People[1].Cash==120 && w.People[Porter].Cash==102 &&
            w.People[2].Cash==78 && w.Ledger.Count(l=>l.Item=="订面")==1 && Audit.Money(w)==money && Audit.Flour(w)==flour,"delivery");

        // The seller dies: the flour goes back to his mill, which passes with his cash to his heir.
        w=Town(); order=Ordered(w); w.People[Porter].Plan="劳作";
        w.People[10].ParentIdentity=w.People[1].Identity;
        w.People[1].AgeDays=100*World.YearDays;
        money=Audit.Money(w); flour=Audit.Flour(w);
        w.Advance(150);
        Check(order.Status=="退回" && w.Buildings[0].Flour==6 && w.People[2].Cash==100 && w.Buildings[0].Proprietor==10 &&
            w.People[10].Cash==200 && Audit.Money(w)==money && Audit.Flour(w)==flour,"seller died on the road");
        w.People[10].Plan="供面"; w.People[10].Place=7; w.People[Porter].Plan="运面"; w.People[Porter].Place=7;
        w.Advance(150);
        Check(w.Orders.Count==2 && w.Orders.Last() is {End:null,Seller:10,Amount:4},"the heir carries on the mill");

        // The buyer dies: his refund joins the estate before it is shared, and the shop passes to the first heir.
        w=Town(); order=Ordered(w); w.People[Porter].Plan="劳作";
        w.People[11].ParentIdentity=w.People[12].ParentIdentity=w.People[2].Identity;
        w.People[2].AgeDays=100*World.YearDays;
        money=Audit.Money(w); flour=Audit.Flour(w);
        w.Advance(150);
        Check(order.Status=="退回" && w.Buildings[0].Flour==6 && w.Buildings[1].Proprietor==11 && w.Estates.Count==2 &&
            w.Estates.All(e=>e.Coins==50) && w.People[11].Cash==150 && w.People[12].Cash==150 &&
            Audit.Money(w)==money && Audit.Flour(w)==flour,"buyer died on the road");

        // An owner without an heir leaves his house vacant; the council sells it, stock included, for the work in it.
        w=Town(); order=Ordered(w); w.People[Porter].Plan="劳作";
        w.People[1].AgeDays=100*World.YearDays;
        w.People[21].Cash=40; w.People[21].Plan="筹建水磨"; w.People[21].Place=7;
        w.Advance(150);
        Check(order.Status=="退回" && w.Buildings[0].Proprietor==-1 && w.Buildings[0].Flour==6 && w.Buildings.Count==2 &&
            w.People[21].Cash==40,"a childless owner's house falls vacant");
        w.People[21].Cash=30; money=Audit.Money(w); w.Advance(150);
        Check(w.Buildings[0].Proprietor==-1 && w.People[21].Cash==30 && w.LocalCouncil.Fund==0,"a vacant mill is not given away");
        w.People[21].Cash+=15; money=Audit.Money(w); w.Advance(150);
        Check(w.Buildings[0].Proprietor==21 && w.People[21].Cash==5 && w.LocalCouncil.Fund==40 &&
            w.Ledger.Last() is {Amount:40,Item:"承接屋舍",From:21,To:-3} && Audit.Money(w)==money,"vacant mill sold to the highest saver");

        // An owner may close his house. An order on the road to it returns, and the house waits with its stock.
        w=Town(); order=Ordered(w); w.People[Porter].Plan="劳作";
        w.People[2].Plan="停业"; w.Advance(150);
        Check(order.End==null && w.Buildings[1].Proprietor==-1 && w.People[2].Plan=="劳作" &&
            w.People[2].Knowledge.Last().Text.Contains("停办"),"closing");
        w.Advance(5);
        Check(order.Status=="退回" && w.People[2].Cash==100,"the order to a closed shop returns");
        w.People[2].Plan="经营饼铺"; w.Advance(150);
        Check(w.Buildings[1].Proprietor==-1,"a closed house is not resumed by walking back in");
        w.People[22].Cash=40; w.People[22].Plan="筹建铺面"; w.People[22].Place=2;
        money=Audit.Money(w); w.Advance(150);
        Check(w.Buildings[1].Proprietor==22 && w.People[22].Cash==0 && w.LocalCouncil.Fund==40 && Audit.Money(w)==money,"closed shop taken over");

        // The porter turns to other work: the order waits a day, then everything goes back.
        w=Town(); order=Ordered(w); w.People[Porter].Plan="劳作";
        money=Audit.Money(w); flour=Audit.Flour(w);
        w.Advance(order.Start+World.Day-5-w.Seconds);
        Check(order.End==null && w.Buildings[1].Flour==0,"a porter who changes his mind does not deliver");
        w.Advance(5);
        Check(order is {Status:"退回",End:4800} && w.Buildings[0].Flour==6 && w.People[2].Cash==100 && w.People[Porter].Cash==100 &&
            Audit.Money(w)==money && Audit.Flour(w)==flour,"an order a day old returns");

        // The last tick of the day still signs; the one after it sends the flour back.
        foreach(long late in new[]{5L,0L})
        {
            w=Town(); order=Ordered(w); w.People[Porter].Plan="劳作";
            w.Advance(order.Start+World.Day-late-w.Seconds-5);
            w.People[Porter].Place=1; w.People[Porter].Plan="运面";
            w.Advance(5+late);
            Check(order.Status==(late==5?"签收":"退回"),$"deadline with {late} seconds to spare");
        }

        // A retired porter hands the goods back at once.
        w=Town(); order=Ordered(w); w.People[Porter].Retired=true;
        money=Audit.Money(w); flour=Audit.Flour(w);
        w.Advance(5);
        Check(order.Status=="退回" && w.Buildings[0].Flour==6 && w.People[2].Cash==100 && Audit.Money(w)==money && Audit.Flour(w)==flour,
            "a retired porter returns the goods");

        // Goods already paid for still arrive when the buyer gives up baking.
        w=Town(); order=Ordered(w); w.People[2].Plan="劳作";
        money=Audit.Money(w); flour=Audit.Flour(w);
        w.Advance(15);
        Check(order.Status=="签收" && w.Buildings[1].Flour==4 && Audit.Money(w)==money && Audit.Flour(w)==flour,"buyer withdrew");

        // Nobody leaves town with another's goods in hand: not by freight, not by moving house.
        w=Town(County()); order=Ordered(w);
        w.Queue.Clear(); w.People[Porter].Place=0;
        Check(!w.Dispatch(Porter,1) && !w.Relocate(Porter,true),"no departure with goods in hand");
        w.People[Porter].Plan="迁居"; w.Advance(10);
        Check(w.People[Porter].Place==0 && order.End==null,"the migrant waits at the dock");
        money=Audit.Money(w); flour=Audit.Flour(w);
        w.Advance(order.Start+World.Day-w.Seconds);
        Check(order.Status=="退回" && Audit.Money(w)==money && Audit.Flour(w)==flour,"the goods he held go back at the deadline");
        w.Queue.Clear();
        Check(w.Relocate(Porter,true),"free of the goods, he may leave");

        // A run already on the river lands after the route closes; nobody new sets out until it reopens.
        w=Town(County()); w.People[Porter].Plan="劳作"; w.Queue.Clear();
        Check(w.Dispatch(0,3) && w.People[0].Place==-1 && w.Exported==3,"freight departs");
        w.LocalCouncil.Embargo=true;
        Check(!w.OpenRoute && !w.Dispatch(8,3),"embargo stops departures");
        w.Advance(300);
        Check(w.Freight.Single().Delivered==1350 && w.Warehouse["茶"]==3 && w.People[0].Place==0,"a run on the river lands");
        w.LocalCouncil.Embargo=false; w.LocalCouncil.War=true;
        Check(!w.Dispatch(0,3),"war stops departures");
        w.LocalCouncil.War=false; w.Queue.Clear();
        Check(w.Dispatch(0,3) && w.Exported==6,"the route reopens");

        // A carrier who dies on the river takes his cargo with him: nothing lands, and the next boat still sails.
        w=Town(County()); w.People[Porter].Plan="劳作"; w.Queue.Clear();
        w.Dispatch(0,5); w.People[0].AgeDays=100*World.YearDays;
        w.Advance(150);
        Check(!w.People[0].Alive && w.Freight.Single() is {Delivered:null,Lost:null},"lost with the boat");
        w.Advance(150);
        Check(w.Freight.Single() is {Delivered:null,Lost:1350} && w.Warehouse.GetValueOrDefault("茶")==0,"nothing lands");
        w.Queue.Clear();
        Check(w.Dispatch(8,5) && w.Freight.Last().Lost==null,"the next boat sails");

        // A dry mill grinds nothing until the water returns.
        w=Town(); w.People[Porter].Plan="劳作"; w.Buildings[0].Grain=2; w.Buildings[0].Flour=0;
        w.Advance(300);
        Check(w.Buildings[0] is {Flour:0,Grain:2,Wear:0},"a dry mill grinds nothing");
        w.Flowing=true; w.Advance(150);
        Check(w.Buildings[0] is {Flour:1,Grain:1,Wear:1},"the wheel turns with the water");

        // No flour in the store means no cakes; a builder without money pays no wages and makes no progress.
        w=Town(); w.People[Porter].Plan="劳作"; w.People[5].Plan="烙饼"; w.Buildings[1].Progress=0;
        w.People[2].Cash=5; w.People[3].Trade="木匠"; w.People[3].Plan="施工"; w.Warehouse["木料"]=4;
        money=Audit.Money(w);
        w.Advance(300);
        Check(!w.Production.Any(p=>p.Product=="饼") && w.Buildings[1].Progress==0 && w.People[3].Cash==100 && Audit.Money(w)==money,
            "no flour and no money");
        w.People[2].Cash+=45; money=Audit.Money(w); w.Advance(150);
        Check(w.Buildings[1].Progress==1 && w.People[2].Cash==40 && w.People[3].Cash==110 && w.Warehouse["木料"]==3 &&
            w.Ledger.Single() is {Amount:10,Item:"施工",From:2,To:3} && Audit.Money(w)==money,"funded builder");
        // Planks come off the carpenter's bench into his own hands, stone from his own quarrying; with both
        // in hand he puts a worn mill right, and the public store's stone stays where it is.
        w=Town(); w.People[Porter].Plan="劳作"; w.Buildings[0].Wear=100; w.Buildings[0].Grain=1;
        w.Warehouse["木料"]=2; w.Warehouse["石料"]=1;
        w.People[3].Trade="木匠"; w.People[3].Plan="锯板";
        money=Audit.Money(w);
        w.Advance(150);
        Check(w.Warehouse["木料"]==1 && w.People[3].Stock["木板"]==1 && w.Warehouse.GetValueOrDefault("木板")==0 &&
            w.Buildings[0] is {Flour:6,Wear:100},"planks sawn, his own");
        w.People[3].Plan="采石"; w.Advance(150);
        Check(w.People[3].Stock["石料"]==1 && w.Warehouse["石料"]==1,"stone he quarried himself");
        w.People[3].Plan="修磨"; w.Advance(150);
        Check(w.Buildings[0] is {Wear:0,Shaft:true} && w.People[3].Stock["木板"]==0 && w.People[3].Stock["石料"]==0 && w.Warehouse["石料"]==1 &&
            w.People[1].Cash==92 && w.People[3].Cash==108 && w.Ledger.Last() is {Amount:8,Item:"修磨",From:1,To:3} &&
            Audit.Money(w)==money,"worn mill repaired");
        // Work relief: a council with money hires the poor for the day at the dock, ten at most, once each.
        w=Town(); w.People[Porter].Plan="劳作"; w.LocalCouncil.Fund=100;
        foreach(int i in Enumerable.Range(30,12)) { w.People[i].Plan="应募"; w.People[i].Cash=10; }
        w.People[42].Plan="应募"; w.People[42].Cash=100;
        money=Audit.Money(w);
        w.Advance(150);
        Check(w.People[30].Cash==10 && w.Hired==0,"no head, no hire");
        w.LocalCouncil.Head=1; w.Advance(150);
        Check(Enumerable.Range(30,10).All(i=>w.People[i].Cash==14) && w.People[40].Cash==10 && w.People[41].Cash==10 &&
            w.People[42].Cash==100 && w.LocalCouncil.Fund==60 && w.Hired==10 && w.Ledger.Count(l=>l.Item=="工赈")==10,
            "the poor are hired");
        w.Advance(150);
        Check(w.Hired==10 && w.People[30].Cash==14,"once a day");
        w.Advance(3300);
        Check(w.People[30].Cash==18 && w.LocalCouncil.Fund==20 && w.Hired==10,"hired again while still poor");
        foreach(int i in Enumerable.Range(30,10)) w.People[i].Cash=20; money=Audit.Money(w);
        w.Advance(3600);
        Check(w.People[40].Cash==14 && w.People[41].Cash==14 && w.People[30].Cash==20 && w.LocalCouncil.Fund==12 && w.Hired==2 &&
            Audit.Money(w)==money,"those lifted out of need give way");
        w.LocalCouncil.Fund=3; w.People[43].Plan="应募"; w.People[43].Cash=0;
        w.Advance(3600);
        Check(w.People[43].Cash==0 && w.LocalCouncil.Fund==3 && w.Hired==0,"a fund too small for a wage hires nobody");

        // Collecting the river tax is paid work: the officer on duty is paid once a day while the fund can pay.
        w=Town(County()); w.People[Porter].Plan="劳作"; w.Queue.Clear();
        w.LocalCouncil.Head=1; w.LocalCouncil.Tariff=true; w.LocalCouncil.Fund=10;
        w.People[30].Plan="税吏"; w.People[30].Place=0;
        money=Audit.Money(w);
        w.Advance(150);
        Check(w.LocalCouncil.Officer==30 && w.People[30].Cash==102 && w.LocalCouncil.Fund==8 && w.Ledger.Last() is {Amount:2,Item:"俸禄",From:-3,To:30},
            "the officer is paid");
        w.Advance(150);
        Check(w.People[30].Cash==102 && w.LocalCouncil.Fund==8,"once a day");
        w.People[31].Place=0; w.Queue.Clear();
        Check(w.Dispatch(31,1) && w.People[31].Cash==99 && w.LocalCouncil.Fund==9 && w.People[31].Place==-1,"and collects the tax");
        Check(Audit.Money(w)==money,"officer's books");
        Console.WriteLine("PASS: delivery, death on the road, withdrawal, retirement, deadline, departure, closed route, dry mill, missing stock, planks, work relief");
    }
}
