using SecondLife;
using System.Text.Json;

// Cross-region conflict. A declaration needs money and men, the engine resolves each day of war,
// casualties pass through inheritance, an unarmed region is plundered, a ruined council dissolves
// until a later election rebuilds it, and peace reopens the route.
internal static class ConflictTests
{
    static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }
    static World TwoRegions()
    {
        var w=World.Create(300);
        for(int i=0;i<300;i++)
        {
            var p=w.People[i];
            p.AgeDays=30*World.YearDays; p.Partner=-1; p.Plan="劳作";
            p.Place=i<250?i%7:World.CountyPlace;
        }
        return w;
    }
    static void Plans(World w,string town,string county)
    {
        for(int i=0;i<300;i++) w.People[i].Plan=i<250?town:county;
    }
    static void Serve(World w,int first,int count)
    {
        for(int i=first;i<first+count;i++) w.People[i].Plan="从军";
    }
    static void Night(World w)
    {
        w.Seconds=(w.Seconds/World.Day+1)*World.Day-150;
        w.Advance(150);
    }
    static void Elect(World w)
    {
        Plans(w,"推举","推举");
        for(int i=0;i<250;i++) w.People[i].Partner=1;
        for(int i=250;i<300;i++) w.People[i].Partner=251;
        Night(w);
        Check(w.LocalCouncil.Head==1 && w.CountyCouncil.Head==251,"two heads");
    }

    public static void Run()
    {
        using var db=new Store(":memory:");
        // A declaration fails without men or money, and succeeds with both.
        var w=TwoRegions();
        Elect(w);
        w.LocalCouncil.Fund=20;
        Plans(w,"宣战","劳作");
        Night(w);
        Check(!w.AtWar && w.Motions.Last().Subject=="宣战不成：从军不足三人","declaration without men");
        Serve(w,10,3);
        w.LocalCouncil.Fund=3;
        Night(w);
        Check(!w.AtWar && w.Motions.Last().Subject=="宣战不成：库钱不足","declaration without money");
        w.LocalCouncil.Fund=12;
        Night(w);
        Check(w.AtWar && w.LocalCouncil.War && !w.CountyCouncil.War && !w.OpenRoute && !w.MutualTrade,"declaration");
        w.Queue.Clear(); w.People[0].Place=0;
        Check(!w.Relocate(0,true),"migration during war");
        // The unarmed neighbour is raided but had no money to lose, so its council stands.
        // The three volunteers are paid 4 each before the raid, and the levy leaves 0 for the next day.
        Check(w.Battles.Single() is {TownHost:3,CountyHost:0,Fallen.Length:0,Reparations:0} &&
            w.CountyCouncil.Head==251 && w.LocalCouncil.Fund==0 && w.People[10].Cash==104,"raid on an unarmed region");
        // The first survivor reports; everyone else of age in both regions hears it from them.
        Check(w.People[10].Knowledge.Any(k=>k.Kind=="亲历" && k.Text.Contains("突入")) &&
            w.People[11].Knowledge.Last().Kind=="转述" &&
            w.People[270].Knowledge.Any(k=>k.Kind=="转述" && k.Source==w.People[10].Identity),"war news");
        // One side standing down leaves the war on until the other does too.
        w.CountyCouncil.War=true;
        Plans(w,"议和","劳作");
        Night(w);
        Check(!w.LocalCouncil.War && w.AtWar && !w.OpenRoute && w.Motions.Last().Subject=="议和","one-sided peace");
        Plans(w,"议和","议和");
        Night(w);
        Check(!w.AtWar && w.OpenRoute,"peace reopens the route");

        // A pitched battle: the weaker host loses half, the stronger a quarter, the loser pays.
        w=TwoRegions();
        Elect(w);
        w.LocalCouncil.Fund=40; w.CountyCouncil.Fund=40;
        w.People[262].ParentIdentity=w.People[260].Identity; w.People[260].Cash=150;
        Plans(w,"宣战","劳作");
        Serve(w,10,6); Serve(w,260,4);
        Night(w);
        Check(!w.People[10].Alive && !w.People[260].Alive && !w.People[261].Alive && w.People[11].Alive &&
            // The fallen county volunteer had been paid the day's 4 before dying, and his son serves too.
            w.People[262].Cash==258 && w.Estates.Any(e=>e.To==262 && e.Coins==154),"casualties and inheritance");
        // Each council also coffins its own fallen at 3 apiece before the loser pays.
        Check(w.Battles.Single() is {TownHost:6,CountyHost:4,Fallen:[10,260,261],Reparations:12,Outcome:"邻县败退"} &&
            w.LocalCouncil.Fund==25 && w.CountyCouncil.Fund==6 && w.Ledger.Count(l=>l.Item=="漏泽园" && l.From==-3)==1 &&
            w.Ledger.Count(l=>l.Item=="漏泽园" && l.From==-6)==2 && w.Ledger.Where(l=>l.Item=="漏泽园").All(l=>l.Amount==3),"battle account");
        Check(w.People[11].Knowledge.Last().Kind=="亲历" && w.People[12].Knowledge.Last() is {Kind:"转述",Text:var note} &&
            note.Contains("阵亡3人") && w.People[262].Knowledge.Last().Kind=="转述","survivor's report");
        // An equal exchange costs a third on each side and no reparations.
        w=TwoRegions();
        Elect(w);
        w.LocalCouncil.Fund=40; w.CountyCouncil.Fund=40;
        Plans(w,"宣战","宣战");
        Serve(w,10,3); Serve(w,260,3);
        Night(w);
        Check(!w.People[10].Alive && !w.People[260].Alive && w.People[11].Alive && w.People[261].Alive &&
            w.Battles.Single() is {TownHost:3,CountyHost:3,Fallen:[10,260],Reparations:0,Outcome:"两军交锋，势均力敌"} &&
            w.LocalCouncil.Fund==25 && w.CountyCouncil.Fund==25 && w.People[11].Cash==104,"equal hosts");
        // Save and reload in the middle of a war; the next day resolves the same way.
        db.Save(w);
        var copy=db.Load()!;
        Check(JsonSerializer.Serialize(w)==JsonSerializer.Serialize(copy),"war state reloaded");
        Night(w); Night(copy);
        Check(JsonSerializer.Serialize(w)==JsonSerializer.Serialize(copy) && w.Battles.Count==2,"reloaded war diverged");

        // A host that cannot be paid does not take the field; its region is overrun.
        w=TwoRegions();
        Elect(w);
        w.LocalCouncil.Fund=11; w.CountyCouncil.Fund=20;
        w.LocalCouncil.Tariff=true; w.LocalCouncil.Hereditary=true;
        w.Warehouse["木料"]=5; w.Warehouse["茶"]=1;
        var mill=new Building(7,2,"水磨"){Progress=4,Flour=2};
        w.Buildings.Add(mill);
        Plans(w,"劳作","宣战");
        Serve(w,10,3); Serve(w,260,3);
        Night(w);
        Check(w.Battles.Single() is {TownHost:0,CountyHost:3,Fallen.Length:0,Reparations:11} && w.LocalCouncil.Fund==0 &&
            w.CountyCouncil.Fund==19 && w.Warehouse["木料"]==3 && w.Warehouse["茶"]==0 && mill.Wear==100 && mill.Flour==2,
            "unpaid host overrun");
        // Stripped of its funds, the town council dissolves; its laws lapse until a new head rebuilds it.
        Check(w.LocalCouncil.Head==-1 && w.LocalCouncil.Fallen==w.Seconds && !w.LocalCouncil.Tariff &&
            !w.LocalCouncil.Hereditary && !w.LocalCouncil.War && w.Governments.Last().Name=="议事解散" &&
            w.Motions.Last().Subject=="议事解散" && w.People[0].Knowledge.Last().Text.Contains("议事解散"),"dissolution");
        Check(w.AtWar && !w.OpenRoute,"the victor stays at war");
        Plans(w,"推举","劳作");
        for(int i=0;i<250;i++) w.People[i].Partner=2;
        Night(w);
        Check(w.LocalCouncil.Head==2 && w.LocalCouncil.Fallen==0 && w.Governments.Last().Name==w.People[2].Name+"重建议事，任主事" &&
            !w.LocalCouncil.Tariff && w.LocalCouncil.Fund==0,"rebuilt council starts from default laws");
        Console.WriteLine("PASS: declaration, raid, battle, casualties, inheritance, overrun, dissolution, rebuild, peace, reload");
    }
}
