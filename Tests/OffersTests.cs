using SecondLife;

// The list put in front of the model: what this resident could do that the town could carry out now.
// Everything the engine can execute for someone is offered to that someone, and nothing is offered
// that could not happen.
internal static class OffersTests
{
    static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }
    static World Town()
    {
        var w=World.Create(40);
        foreach(var p in w.People) { p.AgeDays=30*World.YearDays; p.Partner=-1; }
        return w;
    }
    static bool Has(World w,int i,string plan)=>w.Offers(i).Contains(plan);
    // A town with the county's traders at the dock. The county asks for no freight here; the river block below asks.
    static World Harbor()
    {
        var origins=new Chronicle();
        origins.Found(new("河谷","东街","松县","商道","茶",["船家","茶商","木匠","农户"],110,500),123);
        origins.County.Add(new(36000,1000,"县衙","水路",true,0));
        var w=new World{Origins=origins,People=World.Create(40).People};
        foreach(var p in w.People) { p.AgeDays=30*World.YearDays; p.Partner=-1; }
        return w;
    }

    public static void Run()
    {
        var seen=new HashSet<string>();
        void Note(World w) { foreach(var p in w.People) seen.UnionWith(w.Offers(Array.IndexOf(w.People,p))); }

        // A child has only the standing choices; a newcomer with savings may build, sell his labour or move on.
        var w=Town();
        w.People[3].AgeDays=10*World.YearDays;
        Check(w.Offers(3).SequenceEqual(new[]{"劳作","休息"}),"child");
        var plain=w.Offers(5);
        Check(new[]{"代班","伐木","采石","筹建铺面","筹建水磨","准赊","供粮","节食","世袭议案","任期制","设常平仓","开征商税",
            "封关","互市","从军","罢免","迁居","提议护堤"}.All(plain.Contains) &&
            new[]{"喝茶","粜粮","应募","采购","经营茶铺","经营饼铺","停业","税吏","宣战","议和","承任","返乡","买粮","赊粮"}.All(p=>!plain.Contains(p)),
            "newcomer");
        Note(w);

        // Food, coin, tea and the council's purse open and close plans; food is sold only with the county's traders at the dock.
        w=Harbor();
        w.People[5].Meals=15; w.People[5].Cash=12;
        w.People[6].Cash=3; w.People[6].Meals=1;
        w.People[7].Meals=0; w.People[7].Hunger=9;
        w.Warehouse["茶"]=20; w.People[8].Stock["茶"]=5;
        w.LocalCouncil.Head=1; w.LocalCouncil.Fund=100; w.LocalCouncil.Tariff=true;
        Check(Has(w,5,"粜粮") && Has(w,5,"应募") && !Has(w,5,"筹建铺面") && Has(w,5,"喝茶") && Has(w,5,"经营茶铺"),"poor and full");
        Check(!Has(w,6,"买粮") && Has(w,6,"应募") && !Has(w,6,"喝茶"),"too poor to buy");
        Check(Has(w,7,"赊粮") && !Has(w,7,"准赊"),"hungry");
        Check(Has(w,9,"采购") && Has(w,9,"喝茶") && Has(w,8,"经营茶铺") && Has(w,9,"税吏") && Has(w,1,"拨粮") && Has(w,1,"赈济") &&
            Has(w,1,"宣战")==false && Has(w,9,"宣战")==false,"tea, tax officer and the head");
        Note(w);
        w.People[5].LastTea=w.Seconds/World.Day;
        Check(!Has(w,5,"喝茶"),"one cup a day");
        w.Warehouse["茶"]=0; w.People[8].Stock.Clear();
        Check(!Has(w,9,"采购") && !Has(w,9,"喝茶") && !Has(w,9,"经营茶铺"),"no tea anywhere");
        w.Warehouse["茶"]=4; w.People[9].LastTea=-1;
        Check(Has(w,9,"采购") && !Has(w,9,"喝茶"),"tea at the post but nobody pouring");
        w.LocalCouncil.Embargo=true;
        Check(!Has(w,5,"粜粮"),"an embargo closes the county's market");
        Note(w);

        // A resident's plight is put into words for him: short of coin, food to spare, no tea for days.
        w=Town();
        w.People[5].Cash=12; w.People[5].Meals=15;
        Check(w.Plight(5).SequenceEqual(new[]{"手头拮据，只剩12文","口粮有15份，吃不完","两天没去茶铺了"}),"plight");
        w.People[5].LastTea=w.Seconds/World.Day; w.People[5].Meals=1; w.People[5].Cash=100;
        Check(w.Plight(5).SequenceEqual(new[]{"口粮只剩1份"}),"plight changes");
        w.People[3].AgeDays=10*World.YearDays;
        Check(w.Plight(3).Count==0,"a child's plight");

        // Houses, trades and the county.
        w=Town();
        w.Buildings.Add(new(2,5,"铺面"){Progress=4}); w.Buildings.Add(new(7,6,"水磨"){Progress=4,Flour=3,Wear=90});
        w.Buildings.Add(new(1,7,"铺面"){Progress=1});
        w.People[2].Trade="木匠"; w.People[4].Trade="脚夫"; w.People[9].Trade="木匠";
        w.Warehouse["木料"]=2; w.Warehouse["面粉"]=2;
        w.People[2].Stock["木板"]=1; w.People[2].Stock["石料"]=1; w.People[9].Stock["石料"]=1;
        Check(Has(w,5,"经营饼铺") && Has(w,5,"停业") && !Has(w,5,"供面") && Has(w,6,"供面") && Has(w,6,"磨粉") &&
            Has(w,6,"停业") && Has(w,7,"停业") && !Has(w,7,"经营饼铺"),"proprietors");
        Check(Has(w,2,"锯板") && Has(w,2,"施工") && Has(w,2,"修磨") && !Has(w,5,"锯板") && !Has(w,5,"施工") &&
            Has(w,2,"伐木") && Has(w,5,"烙饼") && !Has(w,9,"修磨"),"carpenter, with planks and stone of his own");
        Check(Has(w,4,"运面") && !Has(w,4,"运货") && !Has(w,5,"运面"),"porter without the county");
        Note(w);
        w.Buildings[1].Wear=10;
        Check(!Has(w,2,"修磨"),"a sound mill needs no repair");
        w.Buildings[1].Wear=90; w.People[2].Stock["石料"]=0;
        Check(!Has(w,2,"修磨"),"no stone of his own, no repair");

        // The river: freight and moving house need an open route; returning needs being away.
        w=Harbor(); w.Origins!.County[0]=w.Origins.County[0] with {Exports=40};
        Check(Has(w,4,"运货") && Has(w,5,"迁居"),"route open");
        w.People[6].Place=World.CountyPlace;
        Check(Has(w,6,"返乡") && !Has(w,6,"迁居"),"away in the county");
        w.Freight.Add(new(1,0,"松县","茶",4,0,300){Delivered=300}); w.Freight[0].Informed.Add(8);
        Check(Has(w,8,"传话") && !Has(w,9,"传话"),"news to pass on");
        // An embargo stops trade, not moving house; war stops both.
        w.LocalCouncil.Embargo=true;
        Check(!Has(w,4,"运货") && Has(w,5,"迁居"),"embargo");
        w.LocalCouncil.War=true;
        Check(!Has(w,5,"迁居") && Has(w,5,"议和")==false,"war");
        w.LocalCouncil.Embargo=false; w.LocalCouncil.TradePact=true;
        Check(!Has(w,5,"互市"),"treaty already made");
        Note(w);

        // Laws in force are offered for repeal, not for a second vote; a claim waits for its heir.
        w=Town(); var c=w.LocalCouncil;
        c.Hereditary=c.LimitedTerm=c.Tariff=c.Stabilize=c.Embargo=c.TradePact=true;
        c.Claim=w.People[1].Identity; w.People[5].ParentIdentity=w.People[1].Identity;
        Note(w);
        Check(Has(w,5,"废除世袭") && Has(w,5,"承任") && !Has(w,5,"世袭议案") && Has(w,5,"撤销任期") && Has(w,5,"停办常平仓") &&
            Has(w,5,"废除商税") && !Has(w,5,"任期制") && !Has(w,5,"设常平仓") && !Has(w,5,"开征商税") && !Has(w,5,"封关") &&
            !Has(w,6,"承任"),"laws in force");
        c.Hereditary=false;
        Check(!Has(w,5,"承任") && Has(w,5,"世袭议案"),"a claim rests on hereditary rule");
        Note(w);
        // The granary's grain is sold to the county only by the council's leave; the head may sell it privately
        // while there is any to sell and the county's traders are at the dock.
        w=Harbor(); c=w.LocalCouncil;
        c.GrainTrade=true; c.Head=1; Note(w);
        Check(Has(w,5,"停粜公粮") && !Has(w,5,"粜公粮") && !Has(w,1,"私粜"),"grain sale voted, nothing to sell privately");
        w.Warehouse["谷物"]=3; Note(w);
        Check(Has(w,1,"私粜") && !Has(w,6,"私粜"),"only the head, and only with grain");
        w.LocalCouncil.Embargo=true;
        Check(!Has(w,1,"私粜"),"nothing leaves for the county under an embargo");

        // What a resident holds of what the county takes is his to sell, while its traders are at the dock and
        // its day's want is not yet filled: planks and stone in his hands, flour only in his own finished mill.
        w=Harbor();
        w.People[5].Stock["木板"]=2; w.People[6].Stock["石料"]=1; w.People[9].Meals=15;
        w.Buildings.Add(new(7,7,"水磨"){Progress=4,Flour=3}); w.Buildings.Add(new(7,8,"水磨"){Progress=3,Flour=3});
        Check(Has(w,5,"卖货") && Has(w,6,"卖货") && Has(w,7,"卖货") && !Has(w,8,"卖货") && !Has(w,9,"卖货") && Has(w,9,"粜粮"),
            "wares in hand");
        Note(w);
        w.Sold["木板"]=World.Wares["木板"].Quota; w.Sold["面粉"]=World.Wares["面粉"].Quota;
        Check(!Has(w,5,"卖货") && Has(w,6,"卖货") && !Has(w,7,"卖货"),"the county has taken its fill of a kind");
        w.Sold.Clear(); w.Origins!.County.Add(new(36001,1000,"县衙","水路",false,0));
        Check(!Has(w,5,"卖货") && !Has(w,6,"卖货") && !Has(w,9,"粜粮"),"the county has shut its side");
        w.Origins.County.RemoveAt(w.Origins.County.Count-1); w.LocalCouncil.Embargo=true;
        Check(!Has(w,5,"卖货") && !Has(w,6,"卖货"),"nothing leaves under an embargo");

        // War: the head may declare with money and men, and sue for peace once at war.
        w=Town(); c=w.LocalCouncil; c.Head=1; c.Fund=12;
        foreach(int i in new[]{5,6,7}) w.People[i].Plan="从军";
        Note(w);
        Check(Has(w,1,"宣战") && !Has(w,5,"宣战"),"declaration offered to the head");
        c.Fund=11;
        Check(!Has(w,1,"宣战"),"no money, no war");
        c.Fund=12; c.War=true;
        Check(Has(w,1,"议和") && !Has(w,1,"宣战"),"peace offered");
        Note(w);

        // Debts, designs, a baby on the way, the guild at the dock.
        w=Town();
        w.Credit.Add(new(2,5,100){State="未还"});
        w.Designs.Add(new(3,new("河湾水磨","磨面",["水轮","轴","磨盘"],["装配"],[0])));
        w.Couples.Add(new(6,7,0));
        w.Charters.Add(new(0,1,0)); // founded by the tea merchant, who may then collect the fee
        Check(Has(w,5,"还款") && Has(w,3,"试制") && Has(w,6,"育儿") && Has(w,7,"育儿") && !Has(w,5,"育儿") &&
            Has(w,5,"加入商会") && Has(w,5,"缴费") && Has(w,1,"废约") && Has(w,1,"收款") && !Has(w,5,"收款") &&
            !Has(w,5,"提议护堤"),"debts, designs, family, guild");
        w.Charters[0].Members.Add(5);
        Check(Has(w,5,"抵制"),"a member may resist");
        w.Diary.Add(new(20,9,new("借出","渡口",7,100),0){Status="待还款"});
        Check(Has(w,9,"还款"),"a promise to repay");
        Note(w);

        // Every plan the engine can execute is offered to someone here, and nothing outside the engine's
        // vocabulary is ever offered. 结亲, 推举 and 发明 travel in their own fields; 拒赊 has no effect to offer.
        var expected=World.CivicActions.Except(["结亲","推举","发明","拒赊"]).Concat(["劳作","休息","代班","节食","还款"]).ToHashSet();
        Check(seen.SetEquals(expected),$"plans never offered: {string.Join(",",expected.Except(seen))}; stray: {string.Join(",",seen.Except(expected))}");
        Check(World.CivicActions.Concat(["劳作","休息","代班","节食","还款"]).All(p=>World.Notes.GetValueOrDefault(p,"").Length>0),
            "a plan without a note");
        Console.WriteLine("PASS: plans offered match what the town can carry out");
    }
}
