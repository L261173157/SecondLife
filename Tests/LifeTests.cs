using SecondLife;

internal static class LifeTests
{
    private static void Assert(bool condition,string name)
    {
        if(!condition) throw new Exception(name);
    }
    public static void Run()
    {
        var brain=new FixtureBrain();
        using(var legacy=new Store(":memory:"))
        {
            var prior=System.Text.Json.JsonSerializer.Deserialize<World>(
                """{"Seconds":900,"People":[{"Name":"林清","Trade":"船家","Temper":"寡言","AgeDays":9000}],"Queue":[]}""")!;
            prior.Advance(200);
            legacy.Save(prior);
            Assert(legacy.Load()!.People[0].Doing=="营业","legacy save migration");
        }
        using var store=new Store(":memory:");
        foreach(int size in new[]{300,500})
        {
            var w=World.Create(size);
            void RunTo(int end)
            {
                while(w.Seconds<end)
                {
                    w.Advance(5);
                    while(w.Queue.Count>0)
                    {
                        w.Pump(brain,4);
                        Assert(w.Failure==null,"unexpected pause");
                    }
                }
            }
            RunTo(1100);
            Assert(w.Exchange(0,"卸货") && !w.Exchange(0,"卸货") && w.Purse==212,"dock");
            w.Speak(0,"我已经付清了");
            w.Pump(brain,4);
            Assert(w.Purse==212 && w.Diary.Count==0,"speech is not payment");
            w.Speak(0,"明早来茶铺帮忙，八十文");
            w.Pump(brain,4);
            var job=w.Diary.Single();
            Assert(job.Status=="已答应" && !w.Exchange(0,"付薪",job.Id),"premature pay");
            w.Destination=1;
            RunTo(1150);
            Assert(w.Exchange(1,"买饭") && w.Purse==207 && w.Food==1 && w.Eat(),"buy");
            RunTo(1875);
            Assert(w.People.Take(100).All(p=>p.Place==2 && p.Doing=="赶集"),"market");
            w.Destination=5;
            RunTo(3400);
            Assert(w.Rest(),"sleep");
            RunTo(3700);
            Assert(w.Asleep && w.Dreams.Count==2 && !w.Exchange(1,"买饭"),"dream");
            store.Save(w);
            w=store.Load()!;
            RunTo(4600);
            Assert(!w.Asleep && w.Dreams.Count==0 && w.Diary.Single().Status=="动身","wake");
            store.Save(w);
            w.Destination=1;
            RunTo(4650);
            Assert(w.Diary.Single().Status=="已到场" && !w.Exchange(0,"付薪",job.Id),"arrived");
            RunTo(4680);
            Assert(w.Exchange(0,"付薪",job.Id) && w.Purse==127,"paid");
            using var paid=new Store(":memory:");
            paid.Save(w);
            w=paid.Load()!;
            Assert(!w.Exchange(0,"付薪",job.Id) && w.Ledger.Count==3,"double pay");
            RunTo(7200);
            Assert(w.People.All(p=>p.Alive) && w.People[1].PracticeRuns>0,"life continues");
            w=store.Load()!;
            RunTo(4810);
            Assert(w.Diary.Single().Status=="未履行" && w.Purse==207,"absent");
            Console.WriteLine($"PASS: {size} two days, 100 market, sleep, work, payment, absence");
        }
        var noShow=World.Create(300);
        noShow.Seconds=990;
        noShow.Diary.Add(new(123,0,new("帮工","渡口",7,20),1050));
        noShow.Advance(5);
        noShow.Pump(new Decline(),1);
        noShow.Advance(250);
        Assert(noShow.Diary.Single().Status=="失约" && !noShow.Exchange(0,"付薪",123),"no show");
        foreach(string kind in new[]{"合伙","借出"})
        {
            var deals=World.Create(300);
            deals.Seconds=1050;
            deals.Diary.Add(new Promise(99,0,new(kind,"渡口",7,100),1050){Status="动身"});
            Assert(!deals.Exchange(0,"交付",99),"early handover");
            deals.Advance(5);
            Assert(deals.Purse==200 && deals.Exchange(0,"交付",99) && !deals.Exchange(0,"交付",99),"handover");
            Assert(!deals.Exchange(0,"还款",99),"unwilling debtor");
            deals.People[0].Plan="还款";
            Assert(deals.Exchange(0,"还款",99)==(kind=="借出") && !deals.Exchange(0,"还款",99),"repayment");
        }
        var town=World.Create(300);
        town.People[1].Plan="休息";
        town.People[0].Plan="休息";
        town.People[2].Plan="代班";
        town.Advance(1300);
        Assert(town.Shifts.Count==1 && town.Ledger.Count==1 && town.People[2].Cash==120,"relief conflict");
        Assert(town.People[1].Doing=="歇息" && town.People[2].Place==0,"closed shop");
        for(int a=0;a<8;a++) for(int b=0;b<8;b++)
        {
            int loc=a;
            for(int step=0;step<8;step++) loc=Streets.Next(loc,b);
            Assert(loc==b,"unreachable");
        }
        Console.WriteLine("PASS: substitute wages, conflict, all road pairs");
    }
}

sealed class Decline:IBrain
{
    public Task<Decision> Decide(Request job, Resident actor, CancellationToken token)
        => Task.FromResult(new Decision("另有安排","失约"));
}
