using SecondLife;
internal static class InstitutionTests
{
    private static void Check(bool pass,string reason){if(!pass) throw new Exception(reason);}
    public static void Run()
    {
        using var db=new Store(":memory:");
        var origins=new Chronicle();
        origins.Found(new("河谷","东街","松县","商道","茶",["船家","茶商","木匠","农户"],110,500),123);
        origins.County.Add(new(36000,1000,"县衙","水路",true,40));
        var w=new World{Origins=origins,People=World.Create(300).People,Seconds=3450};
        for(int i=0;i<300;i++)
        {
            var p=w.People[i];
            p.AgeDays=25*360;
            p.Plan="推举";
            p.Partner=i<250?1:251;
            if(i>=250) p.Place=World.CountyPlace;
        }
        w.Advance(150);
        Check(w.LocalCouncil.Head==1 && w.CountyCouncil.Head==251,"independent elections");
        db.Save(w);
        var original=w;
        w=db.Load()!;
        Vote("任期制","劳作");
        Check(w.LocalCouncil.TermEnd==w.Seconds+30L*World.Day && !w.CountyCouncil.LimitedTerm,"term vote");
        Vote("设常平仓","劳作");
        Check(w.LocalCouncil.Stabilize,"reserve mandate");
        w.People[2].Plan="供粮"; w.People[2].Meals=10; w.People[2].Place=2;
        w.LocalCouncil.Fund=30;w.Price=1;
        int balance=w.People[2].Cash;
        w.Seconds+=1800; w.Advance(150);
        Check(w.Granary.Count==1 && w.People[2].Cash==balance+1 && w.LocalCouncil.Fund==29,"reserve purchase");
        db.Save(w);w=db.Load()!;
        w.People[3].Plan="买粮"; w.People[3].Meals=0; w.People[3].Place=2;
        int buyer=w.People[3].Cash;
        w.Price=20;
        w.Seconds+=3450; w.Advance(150);
        Check(w.Granary.Count==0 && w.GranaryBooks.Last().Sold==1 && buyer-w.People[3].Cash==w.LocalCouncil.Fund-29,"reserve sale after restore");
        w.Granary.Add(new(w.Seconds,2,1));
        w.Seconds=w.LocalCouncil.TermEnd-3600;
        Vote("劳作","劳作");
        Check(w.LocalCouncil.Head==-1 && w.Governments.Last().Leader==-1 && w.CountyCouncil.Head==251,"expired term");
        w.Seconds+=3*World.Day+1800; w.Advance(150);
        Check(w.GranaryBooks.Last().Lost==1 && w.Granary.Count==0,"storage loss during vacancy");
        w=original;
        var maker=w.People[2]; maker.Place=7;
        var idea=new Design("水磨","试磨",["水轮","轴","磨盘"],["安装转轴"],[0]);
        w.Warehouse["木料"]=8;w.Warehouse["谷物"]=8;
        Check(w.Propose(2,idea) && !w.Trial(w.Designs.Single()),"politics is not practical evidence");
        void Vote(string town,string county)
        {
            for(int i=0;i<300;i++) w.People[i].Plan=i<250?town:county;
            w.Seconds+=3450;w.Advance(150);
        }
        Vote("开征商税","封关");
        w.People[0].Place=0;w.Queue.Clear();
        Check(!w.OpenRoute && !w.Dispatch(0,10) && w.LocalCouncil.Tariff && w.LocalCouncil.Fund==0,"embargo");
        Vote("互市","互市");
        w.People[3].Plan="税吏";
        w.Advance(1200);w.Queue.Clear();
        Check(w.MutualTrade && w.Dispatch(0,10) && w.LocalCouncil.Fund==1 && w.People[0].Cash==99,"customs");
        db.Save(w);w=db.Load()!;w.Advance(300);
        Check(w.LocalCouncil.Fund==1 && w.Warehouse["茶"]==10,"tax replay");
        w=World.Create(300);
        w.Seconds=1050;
        var mill=new Building(7,1,"水磨"){Progress=4,Wear=100};
        w.Buildings.Add(mill);
        w.People[2].Plan="修磨";w.People[1].Plan="磨粉";
        w.People[4].Plan="运面";w.People[5].Plan="烙饼";
        w.Warehouse["谷物"]=1;
        w.Advance(150);
        Check(mill.Wear==100 && w.Ledger.Count==0,"repair without stock");
        w.People[2].Stock["木板"]=1;w.People[2].Stock["石料"]=1;
        w.Advance(300);
        Check(w.Production.Any(x=>x.Product=="饼") && mill.Wear==2 && mill.Flour==1 && w.People[1].Cash==90 &&
            w.People[2].Cash==108 && w.People[4].Cash==102 && w.Warehouse["面粉"]==0,"industry chain");
        // The granary's grain goes to the county only by the council's leave, which can be taken back.
        for(int i=0;i<300;i++) w.People[i].Partner=i<250?1:251;
        w.Seconds-=w.Seconds%World.Day;
        Vote("推举","推举");
        Check(w.LocalCouncil.Head==1,"a head for the vote");
        w.Seconds-=w.Seconds%World.Day;
        Vote("粜公粮","劳作");
        Check(w.LocalCouncil.GrainTrade && !w.CountyCouncil.GrainTrade,"grain sale voted");
        w.Seconds-=w.Seconds%World.Day;
        Vote("停粜公粮","劳作");
        Check(!w.LocalCouncil.GrainTrade && !w.CountyCouncil.GrainTrade,"grain sale withdrawn");
        Console.WriteLine("PASS: independent councils, embargo, trade treaty, customs milling chain, term expiry, grain reserves and sale");
    }
}
