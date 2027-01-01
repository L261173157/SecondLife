using SecondLife;
using System.Text.Json;

// An invention is a claim until the engine tries it. Only what the maker has done with his own hands
// counts as evidence, only parts the engine knows turn, and water, wood, grain and the maker's own
// strength decide whether anything comes out. What the model says in passing creates nothing.
internal static class InventionTests
{
    static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }
    // Person 2 is a carpenter at the mill with one hearsay item and one item of practice behind him.
    static World Shop()
    {
        var w=World.Create(40);
        foreach(var p in w.People) { p.AgeDays=30*World.YearDays; p.Partner=-1; }
        w.Seconds=1050;
        var maker=w.People[2]; maker.Place=7; maker.Hunger=0; maker.Trade="木匠";
        maker.Knowledge.Add(new(1,1,"目击",1,"听人说起水轮"));
        maker.Knowledge.Add(new(2,2,"实践",2,"在河湾装过转轴"));
        w.Warehouse["木料"]=20; w.Warehouse["谷物"]=20;
        return w;
    }
    static Design Mill(string name,params string[] parts)=>new(name,"磨面",parts,["装配"],[1]);

    public static void Run()
    {
        using var db=new Store(":memory:");
        // Hearsay is not evidence, a maker keeps one design to a name, and the shape is checked.
        var w=Shop();
        Check(w.Propose(2,Mill("听来的磨","水轮","轴","磨盘") with{Evidence=[0]}) && !w.Trial(w.Designs.Single()) &&
            w.Warehouse["木料"]==20,"hearsay is not evidence");
        Check(!w.Propose(2,Mill("听来的磨","水轮","轴","磨盘")),"one design to a name");
        Check(!w.Propose(2,Mill("独轮","水轮")) && !w.Propose(2,new("无步骤","磨面",["水轮","轴","磨盘"],[],[1])) &&
            !w.Propose(2,new("","磨面",["水轮","轴","磨盘"],["装配"],[1])),"shape is checked");
        Check(w.Propose(2,Mill("越界引证","水轮","轴","磨盘") with{Evidence=[7]}) && !w.Trial(w.Designs.Last()) &&
            w.Warehouse["木料"]==20,"evidence must exist");

        // Only the parts the engine knows turn, and only in the orders it knows.
        foreach(var parts in new[]{new[]{"水轮","帆","磨盘"},new[]{"手柄","锯片","轴"},new[]{"风帆","轴","磨盘"},new[]{"手柄","磨盘"}})
        {
            w=Shop();
            Check(w.Propose(2,Mill("奇怪装置",parts)) && !w.Trial(w.Designs.Single()) && w.Warehouse["木料"]==20,
                $"unknown arrangement {string.Join("/",parts)}");
        }
        // A crank turns anywhere; gears may sit between; a saw makes planks of timber.
        w=Shop(); w.People[2].Place=2;
        Check(w.Propose(2,Mill("手摇磨","手柄","轴","磨盘")) && w.Trial(w.Designs.Single()) && w.Warehouse["木料"]==17 &&
            w.Warehouse["谷物"]==19 && w.Warehouse["面粉"]==1,"crank at the market");
        w=Shop();
        Check(w.Propose(2,new("河湾小锯","锯板",["水轮","齿轮","轴","锯片"],["装配"],[1])) && w.Trial(w.Designs.Single()) &&
            w.Warehouse["木料"]==15 && w.Warehouse["木板"]==1,"gears between, planks out");

        // A wheel away from the mill or without water turns nothing; in water it turns.
        w=Shop(); w.People[2].Place=2;
        Check(w.Propose(2,Mill("河湾水磨","水轮","轴","磨盘")) && !w.Trial(w.Designs.Single()) && w.Warehouse["木料"]==20,
            "a wheel away from the mill");
        w.People[2].Place=7; w.Flowing=false;
        Check(!w.Trial(w.Designs.Single()) && w.Warehouse["木料"]==20,"a wheel without water");
        w.Flowing=true;
        Check(w.Trial(w.Designs.Single()) && w.Warehouse["木料"]==17 && w.Warehouse["谷物"]==19 && w.Warehouse["面粉"]==1,"wheel in water");

        // Wood goes into the frame once; grain goes in every time; a starving maker cannot turn it.
        Check(w.Trial(w.Designs.Single()) && w.Warehouse["木料"]==17 && w.Warehouse["谷物"]==18 && w.Warehouse["面粉"]==2,
            "a second run needs no wood");
        w.Warehouse["谷物"]=0;
        Check(!w.Trial(w.Designs.Single()) && w.Warehouse["面粉"]==2,"no grain, no flour");
        w.Warehouse["谷物"]=5; w.People[2].Hunger=24;
        Check(!w.Trial(w.Designs.Single()) && w.Warehouse["谷物"]==5,"no strength, no work");
        w.People[2].Hunger=0;
        Check(w.Trial(w.Designs.Single()) && w.Designs.Single().Uses==3,"fed again");

        // Conditions change while it stands: the river drops, the maker leaves, both come back.
        w.Flowing=false;
        Check(!w.Trial(w.Designs.Single()),"dry again");
        w.Flowing=true; w.People[2].Place=1;
        Check(!w.Trial(w.Designs.Single()),"maker away");
        w.People[2].Place=7;
        Check(w.Trial(w.Designs.Single()) && w.Designs.Single().Uses==4,"restored");
        db.Save(w); var copy=db.Load()!;
        Check(JsonSerializer.Serialize(w)==JsonSerializer.Serialize(copy) && copy.Designs.Single() is {State:"试制成功",Uses:4},
            "design kept");

        // The maker's own plan drives the trial while he stands at his bench.
        w=Shop(); w.People[2].Plan="试制";
        Check(w.Propose(2,Mill("河湾水磨","水轮","轴","磨盘")),"proposed");
        w.Advance(150);
        Check(w.Warehouse["面粉"]==1 && w.Designs.Single().Uses==1,"the plan drives the trial");

        // What the model says creates nothing. A claimed invention is only recorded and still has to pass
        // the trial; an act the engine does not know stops the world instead of happening.
        w=World.Create(300);
        foreach(var p in w.People) { p.AgeDays=30*World.YearDays; p.Partner=-1; }
        var talker=w.People[0]; talker.Place=7; talker.Knowledge.Add(new(1,1,"目击",1,"听说水轮能磨面"));
        w.Warehouse["木料"]=20; w.Warehouse["谷物"]=20;
        // Timber and anything milled or sawn are what an invention could touch; the farmers' grain is not.
        bool Untouched()=>w.Warehouse["木料"]==20 && w.Warehouse.GetValueOrDefault("面粉")==0 && w.Warehouse.GetValueOrDefault("木板")==0;
        w.Advance(6); // the day's first planning request falls to person 0
        w.Pump(new Alchemist(),1);
        Check(w.Failure==null && w.Designs.Single().Design.Name=="点石成金" && talker.Plan=="试制" && Untouched(),
            "a claim is only recorded");
        w.Queue.Clear(); w.Seconds=1050; w.Advance(150);
        Check(!w.Trial(w.Designs.Single()) && w.Designs.Single().State=="待验证" && Untouched(),"words move no grain");
        w.Queue.Clear(); w.Seconds=3600; w.Advance(6);
        w.Pump(new Sorcerer(),1);
        Check(w.Failure?.StartsWith("模型不可用")==true && Untouched() && w.Designs.Count==1,"an unknown act stops the world");
        Console.WriteLine("PASS: evidence, forms, water, wood, grain, strength, changing conditions, plan, narrative");
    }

    sealed class Alchemist : IBrain
    {
        public Task<Decision> Decide(Request job,Resident actor,CancellationToken token)=>Task.FromResult(
            new Decision("我念咒就能变出面粉","发明",Invention:new("点石成金","凭空得面粉",["水轮","轴","磨盘"],["念咒"],[0])));
    }

    sealed class Sorcerer : IBrain
    {
        public Task<Decision> Decide(Request job,Resident actor,CancellationToken token)=>
            Task.FromResult(new Decision("仓库里凭空多了面粉","变出面粉"));
    }
}
