using SecondLife;

internal static class SocietyTests
{
    static void Verify(bool ok,string why){if(!ok) throw new Exception(why);}
    public static void Run()
    {
        var w=World.Create(300);
        var a=w.People[1]; var b=w.People[9];
        a.Plan="结亲";a.Partner=9;
        w.Seconds=1050;
        w.Advance(150);
        Verify(w.Couples.Count==0,"unilateral union");
        b.Plan="结亲";b.Partner=1;
        w.Advance(150);
        Verify(w.Couples.Count==1,"mutual marriage");
        a.Plan=b.Plan="育儿"; w.Advance(150);
        var due=w.Couples.Single().Due!.Value;
        Verify(due==w.Seconds+270L*World.Day,"birth schedule");
        using var store=new Store(":memory:");
        store.Save(w);w=store.Load()!;
        w.Seconds=due-150;
        w.Advance(300);
        Verify(w.People.Length==301 && w.People.Last().ParentIdentity==1 && w.People.Last().OtherParent==9,"birth on reload");

        w=World.Create(300);
        foreach(var p in w.People) {p.Plan="推举";p.Partner=4;p.Meals=0;}
        w.Seconds=3450;w.Advance(150);
        Verify(w.Governments.Single().Leader==4 && w.Price>5,"election or scarcity");
        foreach(var p in w.People) {p.Plan="罢免";p.Meals=10;}
        w.Advance(3600);
        Verify(w.Governments.Last().Leader==-1 && w.Price==5,"recall and recovery");
        var maker=w.People[2];maker.Place=7;maker.Hunger=0;
        maker.Knowledge.Add(new(1,1,"实践",2,"木轮练习"));
        var plan=new Design("河湾小锯","锯板",["水轮","齿轮","轴","锯片"],["装配传动轴"],[maker.Knowledge.Count-1]);
        Verify(w.Propose(2,plan) && !w.Trial(w.Designs.Single()),"missing wood");
        w.Warehouse["木料"]=5;w.Flowing=false;
        Verify(!w.Trial(w.Designs[0]) && w.Warehouse["木料"]==5,"dry mill");
        w.Flowing=true;
        Verify(w.Trial(w.Designs[0]) && w.Warehouse["木料"]==0 && w.Warehouse["木板"]==1,"conversion");
        Verify(w.Propose(2,plan with{Name="新奇装置",Parts=["风帆","光轮"]}) && !w.Trial(w.Designs.Last()),"unknown physics");
        store.Save(w);w=store.Load()!;
        Verify(w.Designs.Last().State=="待验证" && w.Designs.First().Uses==1,"design replay");
        w=World.Create(500);
        w.Food=100;
        int coins=w.People.Sum(p=>p.Cash);
        var brain=new FixtureBrain();
        for(int d=0;d<32;d++)
        {
            for(int meal=0;meal<3;meal++)
            {
                w.Advance(1200);
                Verify(w.Eat(),"player meal");
                while(w.Queue.Count>0) w.Pump(brain,12);
            }
            if(d==15){store.Save(w);w=store.Load()!;}
        }
        Verify(w.Prices.Count==32 && w.People.Sum(p=>p.Cash)==coins && w.People.All(p=>p.Alive) &&
            w.Completed==32000 && w.Price>=1,"monthly accounting");
        Console.WriteLine("PASS: 500 residents, 32 days, 32000 decisions, mid-month restore");
        Console.WriteLine("PASS: marriage, birth boundary, election, recall, scarcity, invention validation");
    }
}
