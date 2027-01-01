using SecondLife;
using System.Text.Json;

// Council continuity: the vacancy after a death, an underage heir's claim, departures,
// competing candidates, recall against election, and state kept across a reload.
internal static class GovernanceTests
{
    static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }
    static World Town()
    {
        var w=World.Create(300);
        foreach(var p in w.People) { p.AgeDays=30*World.YearDays; p.Partner=-1; }
        return w;
    }
    static void Plans(World w,string plan)
    {
        foreach(var p in w.People) { p.Plan="劳作"; p.Partner=-1; }
        for(int i=0;i<w.People.Length;i++) w.People[i].Plan=plan;
    }
    static void Elect(World w,int candidate)
    {
        Plans(w,"推举");
        for(int i=0;i<200;i++) w.People[i].Partner=candidate;
    }
    // The council meets when the day turns over.
    static void Night(World w)
    {
        w.Seconds=(w.Seconds/World.Day+1)*World.Day-150;
        w.Advance(150);
    }
    // A resident past the lifespan dies at the next quarter-hour tick.
    static void Die(World w,int index)
    {
        w.People[index].AgeDays=100*World.YearDays;
        w.Advance(150);
        Check(!w.People[index].Alive,$"resident {index} did not die");
    }
    static void Market(World w)
    {
        w.LocalCouncil.Fund=20;
        w.People[1].Plan="拨粮";
        w.People[2].Place=2; w.People[2].Plan="供粮"; w.People[2].Meals=5;
        w.People[3].Place=2; w.People[3].Plan="买粮"; w.People[3].Meals=0; w.People[3].Hunger=8;
        w.Seconds=6*World.Day+1050;
    }

    public static void Run()
    {
        using var db=new Store(":memory:");
        // The same market pays out while the head lives and stays idle from the death to the midnight council.
        var w=Town();
        Elect(w,1); Night(w);
        Check(w.LocalCouncil.Head==1 && w.Governments.Last().Leader==1,"election");
        Market(w);
        w.Advance(150);
        Check(w.LocalCouncil.Fund==14 && w.ReliefPayments.Count==1,"relief under a living head");
        w.LocalCouncil.Fund=20; w.People[2].Meals=5; w.People[3].Meals=0; w.People[3].Hunger=8;
        Die(w,1);
        // The head was alive for the industry of the tick before dying, so count from there.
        w.LocalCouncil.Fund=20; w.People[2].Meals=5; w.People[3].Meals=0; w.People[3].Hunger=8;
        int paid=w.ReliefPayments.Count;
        w.Advance(300);
        // The seller may earn rations by working; what must not change is the fund and the hungry buyer.
        Check(w.LocalCouncil.Head==1 && w.LocalCouncil.Fund==20 && w.People[2].Meals>=5 &&
            w.ReliefPayments.Count==paid && w.People[3].Meals==0,"dead head still served");
        long midnight=(w.Seconds/World.Day+1)*World.Day;
        Night(w);
        Check(w.LocalCouncil.Head==-1 && w.Governments.Last() is {Leader:-1,Name:"主事离任",Support:0} &&
            w.Governments.Last().Start==midnight && w.Motions.Last().Subject=="主事离任","seat vacated at the next council");

        // A child under age cannot inherit; the claim waits for majority and survives a reload.
        w=Town();
        Elect(w,1); Night(w);
        Plans(w,"世袭议案"); Night(w);
        Check(w.LocalCouncil.Hereditary,"hereditary motion");
        w.People[2].ParentIdentity=w.People[1].Identity; w.People[2].AgeDays=15*World.YearDays;
        Plans(w,"劳作"); w.People[2].Plan="承任";
        Die(w,1); Night(w);
        Check(w.LocalCouncil.Head==-1 && w.LocalCouncil.Claim==w.People[1].Identity &&
            w.Governments.Last().Name=="主事身故，暂无承任","minor cannot inherit");
        Night(w);
        Check(w.LocalCouncil.Head==-1 && w.LocalCouncil.Claim==w.People[1].Identity,"claim kept while vacant");
        db.Save(w); w=db.Load()!;
        w.People[2].AgeDays=18*World.YearDays-1; Night(w);
        Check(w.LocalCouncil.Head==-1 && w.Governments.Last().Name=="主事身故，暂无承任","council meets before the birthday");
        Night(w);
        Check(w.LocalCouncil.Head==2 && w.LocalCouncil.Claim==-1 &&
            w.Governments.Last().Name==w.People[2].Name+"依例承任主事","heir takes the claim at majority");

        // A third generation follows, and a recalling majority overrides the heir.
        w.People[3].ParentIdentity=w.People[2].Identity; w.People[3].Plan="承任";
        w.LocalCouncil.Fund=78;
        Die(w,2); Night(w);
        Check(w.LocalCouncil.Head==3 && w.LocalCouncil.Fund==78,"third generation");
        w.People[4].ParentIdentity=w.People[3].Identity; w.People[4].Plan="承任";
        for(int i=10;i<161;i++) w.People[i].Plan="罢免";   // 1 and 2 have died and no longer vote
        Die(w,3); Night(w);
        Check(w.LocalCouncil.Head==-1 && w.LocalCouncil.Claim==-1 && w.Governments.Last().Support==151,
            "recall overrides succession");

        // A freight run keeps the office; settling elsewhere, retiring or being recalled gives it up.
        w=Town();
        Elect(w,1); Night(w);
        Plans(w,"劳作");
        w.People[1].Place=-1;
        Night(w);
        Check(w.LocalCouncil.Head==1 && w.Governments.Count==1,"freight run vacated the office");
        w.People[1].Place=0; w.Moves.Add(new(1,w.Seconds,World.CountyPlace,w.Seconds+300)); w.People[1].Place=-1;
        Night(w);
        Check(w.LocalCouncil.Head==-1 && w.Governments.Last().Name=="主事离任","emigration keeps the office");
        w.People[1].Place=0; w.Moves.Clear();
        Elect(w,1); Night(w);
        w.People[1].Place=World.CountyPlace; Night(w);
        Check(w.LocalCouncil.Head==-1,"a county resident keeps the office");
        w.People[1].Place=0;
        Elect(w,1); Night(w);
        w.People[1].Retired=true; Night(w);
        Check(w.LocalCouncil.Head==-1,"a retired player heir keeps the office");

        // Competing candidates need a majority of present adults; an election outranks a recalling minority.
        w=Town();
        Elect(w,1); Night(w);
        Plans(w,"劳作");
        for(int i=0;i<100;i++) { w.People[i].Plan="推举"; w.People[i].Partner=2; }
        for(int i=100;i<200;i++) { w.People[i].Plan="推举"; w.People[i].Partner=3; }
        Night(w);
        Check(w.LocalCouncil.Head==1 && w.Governments.Count==1,"no majority replaces the incumbent");
        w.People[4].AgeDays=10*World.YearDays;
        for(int i=0;i<200;i++) w.People[i].Partner=4;
        Night(w);
        Check(w.LocalCouncil.Head==1,"a minor was elected");
        w.People[4].AgeDays=30*World.YearDays; w.People[4].Place=World.CountyPlace;
        Night(w);
        Check(w.LocalCouncil.Head==1,"an outsider was elected");
        w.People[4].Place=0;
        for(int i=0;i<151;i++) { w.People[i].Plan="推举"; w.People[i].Partner=3; }
        for(int i=151;i<200;i++) w.People[i].Plan="罢免";
        Night(w);
        Check(w.LocalCouncil.Head==3 && w.Governments.Last() is {Leader:3,Support:151} &&
            w.Governments.Last().Name==w.People[3].Name+"接任主事","election outranks a recalling minority");
        Plans(w,"劳作");
        for(int i=0;i<150;i++) w.People[i].Plan="罢免";
        Night(w);
        Check(w.LocalCouncil.Head==3 && w.Governments.Count==2,"half the house is a recall");
        for(int i=0;i<151;i++) w.People[i].Plan="罢免";
        for(int i=151;i<251;i++) { w.People[i].Plan="推举"; w.People[i].Partner=2; }
        Night(w);
        Check(w.LocalCouncil.Head==-1 && w.Governments.Last().Support==151,"a recalling minority emptied the seat");

        // Laws, fund, claim and what voters remember survive a reload and steer the same next council.
        w=Town();
        Elect(w,1); Night(w);
        Plans(w,"世袭议案"); Night(w);
        Plans(w,"任期制"); Night(w);
        Plans(w,"开征商税"); Night(w);
        Plans(w,"封关"); Night(w);
        w.People[2].ParentIdentity=w.People[1].Identity; w.People[2].AgeDays=15*World.YearDays;
        Plans(w,"劳作"); w.People[2].Plan="承任";
        w.LocalCouncil.Fund=55;
        Die(w,1); Night(w);
        int motions=w.Motions.Count;
        Check(w.People[5].Knowledge.Count(k=>k.Text.StartsWith("清溪议事："))==motions,"voters heard every motion");
        db.Save(w);
        var copy=db.Load()!;
        Check(JsonSerializer.Serialize(w)==JsonSerializer.Serialize(copy),"council state reloaded");
        foreach(var world in new[]{w,copy}) world.People[2].AgeDays=18*World.YearDays-1;
        Night(w); Night(copy); Night(w); Night(copy);
        Check(JsonSerializer.Serialize(w)==JsonSerializer.Serialize(copy),"reloaded council diverged");
        Check(w.LocalCouncil.Head==2 && w.LocalCouncil is {Tariff:true,Embargo:true,TradePact:false,Hereditary:true,
            LimitedTerm:true,Fund:55,Claim:-1} && !w.OpenRoute,"laws and fund kept through succession");
        Console.WriteLine("PASS: death vacancy, underage claim, third generation, recall, departure, contested election, reload");
    }
}
