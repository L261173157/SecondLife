using SecondLife;

internal static class EvolutionTests
{
    static void Check(bool ok,string message)
    {
        if(!ok) throw new Exception(message);
    }

    public static void Run()
    {
        using var store=new Store(":memory:");
        var w=World.Create(300);
        w.People[0].Memory="我在东巷学艺";
        Check(w.Relocate(0,true) && !w.Relocate(0,true),"duplicate migration");
        w.Advance(140);
        store.Save(w);
        w=store.Load()!;
        w.Advance(160);
        Check(w.People[0].Place==World.CountyPlace && w.Moves.Count==1,"arrival");
        while(w.Queue.Count>0) w.Pump(new FixtureBrain(),4);
        Check(w.Relocate(0,false),"return");
        w.Advance(300);
        Check(w.People[0].Place!=World.CountyPlace && w.People[0].Memory=="我在东巷学艺","identity");

        w=World.Create(300);
        w.People[2].ChildOf=0;
        w.People[2].Memory="旧手艺";
        w.People[2].Knowledge.Add(new(1,1,"目击",0,"看见交谈"));
        w.People[0].Conversations.Add(new(1,0,"债务秘密","一百文"));
        w.Memories.Add(new(2,1,"亲历",0,"债务秘密"));
        w.PlayerHunger=71;
        w.Advance(300);
        Check(w.Deceased && w.Seconds==150,"death boundary");
        store.Save(w);
        Check(!w.ContinueAs(3) && w.ContinueAs(2) && w.Purse==300 && w.People[2].Retired &&
            w.Memories.Single().Text=="看见交谈" && w.Biography.Contains("旧手艺"),"family");
        w=store.Load()!;
        Check(w.ContinueAs(null) && w.PlayerHouse!=0 && w.Purse==0 && w.Memories.Count==0 &&
            w.People[0].Conversations.Count==1 && !w.ContinueAs(null),"reincarnation");
        w.Location=w.Destination=4;
        Check(w.Rest(),"new life rest");
        w.Advance(150);
        var spy=new Spy();
        while(w.Queue.Count>0) w.Pump(spy,4);
        Check(spy.Safe,"dream leaked");
        w=World.Create(300);
        w.People[1].ParentIdentity=w.People[2].ParentIdentity=0;
        w.People[0].Hunger=71; w.People[0].Meals=0;
        w.Advance(150); store.Save(w); w=store.Load()!; w.Advance(150);
        Check(w.Estates.Count==2 && w.People[1].Cash==150 && w.People[0].Cash==0,"inheritance");

        w=World.Create(300);
        w.Seconds=1050;
        w.People[1].Plan="筹建水磨";
        w.People[2].Plan="施工";
        w.Advance(300);
        Check(w.Buildings.Single().Progress==0 && w.Ledger.Count==0,"construction without wood");
        w.Warehouse["木料"]=4;
        w.Advance(1050);
        var mill=w.Buildings.Single();
        Check(mill.Complete && w.People[2].Qualifications.Contains("水磨") && w.People[1].Cash==60 && w.People[2].Cash==140 && w.Warehouse["木料"]==0,"wages");
        mill.Grain=2;
        Check(!mill.Grind(false) && mill.Grind(true),"water");
        mill.Shaft=false;
        Check(!mill.Grind(true),"shaft");
        store.Save(w);
        mill=store.Load()!.Buildings.Single();
        Check(mill.Flour==1 && mill.Grain==1 && mill.Wear==1,"mill persistence");

        w=World.Create(300); w.Seconds=1050;
        w.People[0].Plan="提议护堤"; w.People[1].Plan="缴费";
        w.Advance(150);
        Check(w.Charters.Single().Treasury==0,"missing collector");
        w.People[2].Plan="收款"; w.Advance(300);
        Check(w.Charters.Single().Treasury==2 && w.People[1].Cash==98,"repeated fee");
        w.People[0].Plan="废约"; w.Advance(150);
        Check(w.Charters.Single().Repealed!=null,"repeal");

        w=World.Create(300); w.Seconds=1050;
        w.People[0].Plan="赊粮"; w.People[1].Plan="拒赊";
        w.People[0].Meals=0; w.People[0].Hunger=9;
        w.Advance(150);
        Check(w.Credit.Count==0,"refusal");
        w.People[1].Plan="准赊"; w.Advance(150);
        Check(w.Credit.Count==1 && w.People[0].Hunger==3 && w.People[2].Knowledge.Count==0,"credit");
        w.Advance(3600);
        Check(w.Credit.Single().State=="违约","default");
        w=World.Create(300);
        var chat=World.Create(300);
        foreach(string line in new[]{"你在镇上做什么营生？","要是明早帮我卸货呢？","明早别来了"})
        {
            chat.Speak(0,line);
            chat.Pump(new Change(),1);
            Check(chat.Failure==null && chat.Diary.Count==0,"spurious appointment");
        }
        w.Speak(0,"明早来茶铺帮忙，八十文");
        w.Pump(new FixtureBrain(),1);
        w.Speak(0,"改到八时");
        w.Pump(new Change(),1);
        Check(w.Diary[0].Status=="已改约" && w.Diary[1].Start==4800,"reschedule");
        w.Diary.Add(new(20,0,new("借出","渡口",7,100),0){Status="待还款"});
        w.People[0].Cash=40; w.People[0].Plan="还款";
        Check(w.Exchange(0,"还款",20) && w.Diary.Last().Repaid==40,"partial");
        store.Save(w); w=store.Load()!;
        w.People[0].Cash=75;
        Check(w.Exchange(0,"还款",20) && w.People[0].Cash==15 && !w.Exchange(0,"还款",20),"paid off");
        Console.WriteLine("PASS: reschedule, partial repayment and reload");
        Console.WriteLine("PASS: migration, heirs, rebirth privacy, construction, mill, charter, credit");
    }

    sealed class Change:IBrain
    {
        public Task<Decision> Decide(Request job,Resident actor,CancellationToken token)=>
            Task.FromResult(new Decision("好，八时见。","",new("帮工","茶铺",8,80,1)));
    }

    sealed class Spy:IBrain
    {
        public bool Safe;
        public Task<Decision> Decide(Request job,Resident actor,CancellationToken token)
        {
            if(job.Kind=="梦境") Safe=actor.Conversations.Count==0 && actor.Memory=="" && actor.Knowledge.Count==0;
            return Task.FromResult(new Decision("平静","劳作"));
        }
    }
}
