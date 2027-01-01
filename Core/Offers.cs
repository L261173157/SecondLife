namespace SecondLife;

public sealed partial class World
{
    // One line on what each plan does for the resident, shown beside the plan when the model chooses.
    public static readonly Dictionary<string,string> Notes=new() {
        ["劳作"]="在自己的活计处做工，挣得口粮",["休息"]="在家歇息，不挣口粮",["代班"]="替人照看早市，得二十文",
        ["节食"]="少吃一口，省下口粮",["还款"]="还清欠款",["买粮"]="花五文左右买一份口粮",["赊粮"]="向人赊饭一份，欠五文",
        ["准赊"]="有人赊饭时赊给他",["拒赊"]="拒绝赊饭",["供粮"]="把口粮卖给议事会，每份六文",["粜粮"]="把多出来的口粮挑到渡口卖掉，换铜钱，每份两文",
        ["卖货"]="把自己手里的木板、石料或自家水磨的面粉挑到渡口卖给邻县：木板每块三文、石料每块两文、面粉每担三文，各每日十件",
        ["应募"]="向议事会应募做工，每日四文",["喝茶"]="去茶铺喝茶，听掌柜和茶客说镇上的消息，一盏六文",["采购"]="在渡口买茶，每担四文",
        ["经营茶铺"]="开茶铺卖茶，每盏六文，没茶会先去渡口买",["运货"]="出一趟船，从邻县运一担茶回渡口，茶卖掉时得两文",
        ["运面"]="替饼铺从磨坊运面，得两文",["伐木"]="在田间伐木，木料入公仓",["采石"]="在田间采石，石料归自己",
        ["锯板"]="在工坊把公仓的木料锯成木板，木板归自己",["施工"]="替人施工，每回十文",["修磨"]="用手里的木板石料替人修水磨，得八文",["烙饼"]="在集市用公仓面粉烙饼",
        ["筹建铺面"]="出钱在集市盖一间铺面",["筹建水磨"]="出钱在河湾盖一座水磨",["停业"]="关掉自己的屋舍，屋舍归公待承接",
        ["经营饼铺"]="在自己的铺面烙饼卖饼",["供面"]="开磨磨面，等人来运",["磨粉"]="开磨磨面",["税吏"]="在渡口替议事会收商税，当班每日得两文",
        ["拨粮"]="开公仓放粮救济饥民，仓里没粮时用库钱买",["粜公粮"]="表决：议事会把公仓的粮卖给邻县，钱入库钱",
        ["停粜公粮"]="表决：议事会不再卖公仓的粮",["私粜"]="私下把公仓的粮卖给邻县，每份两文自己收下，在渡口会被人看见",["赈济"]="用商会的钱救济饥民",["准赈"]="把口粮卖给商会去救济饥民",
        ["推举"]="推举某人做主事",["罢免"]="罢免现任主事",["承任"]="依世袭之例接任主事",["结亲"]="与某人结亲",["育儿"]="与配偶生养",
        ["发明"]="提交一项新设计",["试制"]="试制自己的设计",["迁居"]="迁往邻县谋生",["返乡"]="从邻县回到清溪",
        ["传话"]="把听来的消息告诉同处的人",["从军"]="从军守渡口，交战时每日四文",["宣战"]="以主事身份提议向邻县宣战",
        ["议和"]="以主事身份提议与邻县议和",["世袭议案"]="表决：主事身故后由成年子女承任",["废除世袭"]="表决：废除世袭",
        ["任期制"]="表决：主事三十天一任",["撤销任期"]="表决：取消任期",["设常平仓"]="表决：设立常平仓",
        ["停办常平仓"]="表决：停办常平仓",["开征商税"]="表决：开征商税",["废除商税"]="表决：废除商税",["封关"]="表决：封关断商",
        ["互市"]="表决：与邻县互市",["提议护堤"]="在渡口提议成立商会收护堤费",["加入商会"]="加入渡口商会",
        ["收款"]="替商会收护堤费",["缴费"]="缴护堤费两文",["抵制"]="抵制护堤费",["废约"]="提议废除商会规约"
    };

    // What a resident would plainly know about his own circumstances today, said in so many words.
    public IReadOnlyList<string> Plight(int i)
    {
        var a=People[i];
        var lines=new List<string>();
        if(a.AgeDays<16*YearDays) return lines;
        if(a.Cash<Alms) lines.Add($"手头拮据，只剩{a.Cash}文");
        if(a.Meals>12) lines.Add($"口粮有{a.Meals}份，吃不完");
        else if(a.Meals<=2) lines.Add($"口粮只剩{a.Meals}份");
        if(a.AgeDays>=18*YearDays && a.Cash>=TeaOut && (a.LastTea<0 || Seconds/Day-a.LastTea>=2)) lines.Add("两天没去茶铺了");
        if(a.Trade is "船家" or "脚夫" && OpenRoute && Origins?.County.LastOrDefault() is {Trading:true}) lines.Add("商路开放，渡口有活计");
        var house=Buildings.FirstOrDefault(b=>b.Proprietor==i);
        if(house!=null) lines.Add($"你是{Streets.Names[house.Site]}的{house.Kind}主人");
        return lines;
    }

    // Everything a resident could do next that the town could carry out: the civic plans whose conditions
    // are met now and the standing choices. The model is offered this list and nothing else, so a plan
    // nobody can execute is never put in front of it, and what presses now comes first: hunger, an empty
    // purse, food that will spoil; then the day's trade, then small pleasures, then the rest. 结亲, 推举
    // and 发明 travel separately.
    public IReadOnlyList<string> Offers(int i)
    {
        var a=People[i];
        if(a.AgeDays<16*YearDays) return ["劳作","休息"];
        bool voter=a.AgeDays>=18*YearDays;
        var council=LocalCouncil;
        bool governed=council.Head>=0 && Local(council.Head) && People[council.Head].Place!=CountyPlace;
        bool countyOpen=!AtWar && Origins?.County.LastOrDefault()?.Trading!=false;
        bool county=CountyBuying;
        bool river=county && Origins?.County.LastOrDefault() is {Exports:var shipped} && shipped>Exported;
        var house=Buildings.FirstOrDefault(b=>b.Proprietor==i);
        bool Owned(int site)=>Buildings.Any(b=>b.Site==site && b.Proprietor>=0);
        bool Alive(int who)=>who>=0 && People[who].Alive;
        bool Ailing()=>Buildings.Any(b=>b.Complete && b.Kind=="水磨" && Alive(b.Proprietor) && People[b.Proprietor].Cash>=8 &&
            (b.Wear>=80 || !b.Shaft));
        int Store(string good)=>Warehouse.GetValueOrDefault(good);
        bool carrier=a.Trade is "船家" or "脚夫", carpenter=a.Trade=="木匠";
        // What he holds of what the county takes today: planks and stone in his hands, flour in his own mill.
        var mill=Buildings.FirstOrDefault(b=>b.Complete && b.Kind=="水磨" && b.Proprietor==i);
        bool Held()=>World.Wares.Any(w=>w.Value.Quota>Sold.GetValueOrDefault(w.Key) &&
            (w.Key=="面粉" ? mill?.Flour??0 : a.Stock.GetValueOrDefault(w.Key))>0);
        var pressing=new List<string>(); var own=new List<string>(); var ease=new List<string>();
        var open=new List<string>(); var standing=new List<string>(); var business=new List<string>();
        void Add(List<string> to,bool open,params string[] plans) { if(open) to.AddRange(plans); }

        // What presses: hunger, an empty purse, food that will spoil, a debt.
        Add(pressing,a.Meals<=1 && a.Cash>=Price,"买粮");
        Add(pressing,a.Meals==0 && a.Hunger>=8,"赊粮");
        Add(pressing,a.Cash<Alms && governed && council.Fund>=ReliefWage && a.LastHire!=Seconds/Day && Hired<ReliefHires,"应募");
        Add(pressing,a.Meals>12 && county,"粜粮");
        Add(pressing,Credit.Any(l=>l.Buyer==i && l.State=="未还") || Diary.Any(p=>p.Actor==i && p.Life==Generation && p.Status=="待还款"),"还款");

        // One's own trade and office.
        Add(own,carrier && river,"运货");
        Add(own,carrier && (Cargo(i)!=null || Buildings.Any(m=>m.Complete && m.Kind=="水磨" && m.Flour>0 && Alive(m.Proprietor)) &&
            Buildings.Any(s=>s.Complete && s.Kind=="铺面" && s.Flour==0 && Alive(s.Proprietor))),"运面");
        if(house!=null && house.Complete)
            Add(own,true,house.Kind=="铺面" ? ["经营饼铺"] : ["供面","磨粉"]);
        Add(own,a.Stock.GetValueOrDefault("茶")>0,"经营茶铺");
        Add(own,carpenter && Buildings.Any(b=>!b.Complete && Alive(b.Proprietor)),"施工");
        Add(own,carpenter && Ailing() && a.Stock.GetValueOrDefault("木板")>0 && a.Stock.GetValueOrDefault("石料")>0,"修磨");
        Add(own,carpenter && Store("木料")>0,"锯板");
        Add(own,county && Held(),"卖货");
        Add(own,i==council.Head && governed,"拨粮","赈济");
        Add(own,i==council.Head && governed && Store("谷物")>0 && county,"私粜");
        Add(own,council.Tariff && governed,"税吏");

        // Small pleasures, before the trades open to anyone.
        Add(ease,voter && a.Cash>=TeaOut && a.LastTea!=Seconds/Day && People.Any(p=>p.Stock.GetValueOrDefault("茶")>0),"喝茶");

        // Trades open to anyone with the means.
        Add(open,a.Cash>=TeaIn && Store("茶")>0,"经营茶铺");
        Add(open,a.Cash>=TeaIn && Store("茶")>0,"采购");
        Add(open,Store("面粉")>0,"烙饼");
        Add(open,a.Meals>=5,"供粮");
        Add(open,a.Meals>2 && governed,"准赈");
        Add(open,a.Cash>=40 && !Owned(2),"筹建铺面");
        Add(open,a.Cash>=40 && !Owned(7),"筹建水磨");

        // The rest.
        standing.AddRange(["劳作","休息","代班","伐木","采石"]);
        Add(standing,a.Meals>0,"节食");
        Add(standing,a.Meals>1,"准赊");
        Add(standing,house!=null,"停业");
        Add(standing,a.Place==0 && countyOpen,"迁居");
        Add(standing,a.Place==CountyPlace,"返乡");
        Add(standing,Freight.Any(f=>f.Delivered!=null && f.Informed.Contains(i)),"传话");

        // Public business.
        if(voter)
        {
            Add(business,!council.Hereditary,"世袭议案");
            Add(business,council.Hereditary,"废除世袭");
            Add(business,council.Hereditary && council.Claim>=0 && (a.ParentIdentity==council.Claim || a.OtherParent==council.Claim),"承任");
            Add(business,!council.LimitedTerm,"任期制");
            Add(business,council.LimitedTerm,"撤销任期");
            Add(business,!council.Stabilize,"设常平仓");
            Add(business,council.Stabilize,"停办常平仓");
            Add(business,!council.GrainTrade,"粜公粮");
            Add(business,council.GrainTrade,"停粜公粮");
            Add(business,!council.Tariff,"开征商税");
            Add(business,council.Tariff,"废除商税");
            Add(business,!council.Embargo,"封关");
            Add(business,!council.Embargo && !council.TradePact,"互市");
            Add(business,i==council.Head && !council.War && council.Fund>=Levy*Host && Force(council).Length>=Host,"宣战");
            Add(business,i==council.Head && council.War,"议和");
            business.AddRange(["从军","罢免"]);
            Add(business,Designs.Any(d=>d.Maker==i),"试制");
            Add(business,Couples.Any(c=>(c.A==i || c.B==i) && c.Due==null),"育儿");
        }
        // The guild at the dock.
        var guild=Charters.LastOrDefault(c=>c.Repealed==null);
        Add(business,a.Place==0 && guild==null,"提议护堤");
        Add(business,a.Place==0 && guild!=null && a.Cash>=2,"加入商会","缴费");
        Add(business,a.Place==0 && guild!=null && a.Cash>=20 && a.Trade is "茶商" or "掌柜" or "船家","收款");
        Add(business,a.Place==0 && guild!=null && guild.Members.Contains(i),"抵制");
        Add(business,guild!=null && i==guild.Founder && a.Place==0,"废约");
        return [..pressing,..own,..ease,..open,..standing,..business];
    }
}
