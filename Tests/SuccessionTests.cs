using SecondLife;

internal static class SuccessionTests
{
    static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }
    public static void Run()
    {
        using var db=new Store(":memory:");
        var w=World.Create(300);
        void Vote(string action)
        {
            foreach(var p in w.People) {p.Plan=action;p.Partner=1;}
            w.Seconds+=3450;
            w.Advance(150);
        }
        Vote("推举");Vote("世袭议案");
        Check(w.LocalCouncil.Hereditary,"succession motion");
        w.People[2].ParentIdentity=w.People[1].Identity;
        w.People[3].ParentIdentity=w.People[1].Identity;
        w.People[3].AgeDays=12*360;
        w.People[1].AgeDays=100*360-1;
        w.LocalCouncil.Fund=78;
        Vote("劳作");
        Check(!w.People[1].Alive && w.LocalCouncil.Head==1,"death boundary");
        db.Save(w);
        w=db.Load()!;
        Vote("承任");
        Check(w.LocalCouncil.Head==2 && w.LocalCouncil.Fund==78 && w.Governments.Last().Support==0,"adult heir");
        Vote("废除世袭");Vote("罢免");
        Check(!w.LocalCouncil.Hereditary && w.LocalCouncil.Head<0,"repeal");
        w=World.Create(300);
        w.Seconds=1050;
        w.Flowing=false; // Isolate sales of existing inventory from the next harvest.
        w.Buildings.Add(new(7,1,"水磨"){Progress=4,Flour=3});
        w.Buildings.Add(new(2,2,"铺面"){Progress=4});
        w.People[1].Plan="供面";
        w.People[2].Plan="经营饼铺";
        w.People[4].Plan="运面";
        w.People[2].Cash=2;
        w.Advance(150);
        Check(w.Orders.Count==0 && w.Buildings[0].Flour==3,$"underfunded order {w.Orders.Count} {w.Buildings[0].Flour} {w.People[2].Cash} {w.People[1].Plan}");
        w.People[2].Cash=100;
        w.Advance(150);
        Check(w.Orders.Single().Escrow==17 && w.People[2].Cash==83 && w.Buildings[0].Flour==0,"escrow");
        db.Save(w);w=db.Load()!;
        w.Advance(5);
        Check(w.Orders.Single().End==null,"physical transport");
        w.Advance(20);
        Check(w.Orders.Single().Status=="签收" && w.Buildings[1].Flour==3 &&
            w.People[1].Cash==115 && w.People[4].Cash==102,"delivery");
        w.Advance(125);
        Check(w.Production.Any(o=>o.Product=="饼") && w.Ledger.Count==2,"baking");
        w=db.Load()!;
        w.People[4].Alive=false;
        w.Advance(5);
        Check(w.Orders.Single().Status=="退回" && w.Buildings[0].Flour==3 && w.People[2].Cash==100,"refund");
        Console.WriteLine("PASS: succession and repeal, funded flour delivery, baking and refund");
    }
}
