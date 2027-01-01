using SecondLife;

// A town left to itself. Nobody is told how to vote, no price or stock is set, and every plan follows
// from what the resident has, owes and can see standing in town. The run checks that money, meals and
// materials are only ever moved, and reports what the townsfolk actually did.
internal static class EconomyTests
{
    static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }

    public static void Run(int days)
    {
        var origins=new Chronicle();
        origins.Found(new("河谷","东街","松县","商道","茶",["船家","茶商","木匠","农户"],110,500),123);
        origins.County.Add(new(36000,1000,"县衙","水路",true,40));
        var w=new World{Origins=origins,People=World.Create(300).People};
        // One in twelve is in his last year, so houses change hands during the run.
        for(int i=0;i<w.People.Length;i+=12) w.People[i].AgeDays=99*World.YearDays+i%300;
        w.People[7].Hunger=8; w.People[7].Meals=0; w.People[7].Cash=3; // One poor man starts hungry.
        w.Food=12*days; // The player keeps to his own pantry and takes no part in the town's trade.
        var brain=new Householder(w);
        long money=Audit.Money(w),cupsAtHalf=0;
        for(int d=0;d<days;d++)
        {
            // Weather and the neighbour's mood are the only things imposed: a dry month, then a closed county.
            if(d==days/3) w.Flowing=false;
            if(d==days/3+20) w.Flowing=true;
            if(d==2*days/3) origins.County.Add(new((int)w.Seconds,900,"县衙","水路",false,0));
            if(d==2*days/3+10) origins.County.Add(new((int)w.Seconds,950,"县衙","水路",true,40));
            for(int h=0;h<24;h++)
            {
                w.Advance(150);
                if(h%8==0 && !w.Eat()) throw new Exception("player hunger");
                    // A queue that no longer shrinks means nobody left can act: fail instead of waiting.
                for(int waited=0;w.Queue.Count>0;waited++)
                {
                    int pending=w.Queue.Count;
                    w.Pump(brain,12);
                    if(w.Failure!=null) throw new Exception(w.Failure);
                    if(w.Queue.Count>=pending && waited>=1000) throw new Exception($"queue stuck at {w.Queue.First().Kind}");
                }
            }
            Check(Audit.Money(w)==money && w.People.All(p=>p.Cash>=0 && p.Meals>=0) && w.LocalCouncil.Fund>=0 &&
                w.CountyCouncil.Fund>=0,$"money or stock went missing on day {d+1}");
            Check(w.Buildings.All(b=>b.Proprietor<0 || w.People[b.Proprietor].Alive) &&
                w.Orders.All(o=>o.End!=null || w.Seconds-o.Start<=World.Day),$"orphaned house or order on day {d+1}");
            if(d+1==days/2) cupsAtHalf=w.Ledger.Count(l=>l.Item=="喝茶");
            if((d+1)%30==0 || d+1==days) Report(w,d+1);
        }
        // Every ledger line is backed by a delivery, a day's work, a run past the customs house or a sale.
        long Taken(string item)=>w.Ledger.Where(l=>l.Item==item).Sum(l=>(long)l.Amount);
        long Buried()=>w.Ledger.Where(l=>l.Item=="漏泽园" && l.From==-3).Sum(l=>(long)l.Amount);
        int signed=w.Orders.Count(o=>o.Status=="签收"),runs=w.Freight.Count(f=>f.Delivered!=null);
        long held=w.People.Sum(p=>(long)p.Stock.GetValueOrDefault("茶"));
        long Made(string product)=>w.Production.Where(p=>p.Product==product).Sum(p=>(long)p.Quantity);
        long InHand(string good)=>w.People.Sum(p=>(long)p.Stock.GetValueOrDefault(good));
        long repairs=w.Ledger.Count(l=>l.Item=="修磨");
        var sales=w.Ledger.Where(l=>l.Item is "卖板" or "卖石" or "卖面").ToArray();
        Check(Taken("订面")==w.Orders.Where(o=>o.Status=="签收").Sum(o=>(long)o.Amount*o.UnitPrice) && Taken("配送")==2*signed &&
            Taken("施工")==10*w.Buildings.Sum(b=>b.Progress) && w.Ledger.Where(l=>l.Item=="商税").All(l=>l.Amount==1) &&
            Taken("商税")>0 && w.LocalCouncil.Fund==Taken("商税")+Taken("承接屋舍")+Taken("粜谷")-Taken("公仓购粮")-Taken("工赈")-Taken("俸禄")-Buried() &&
            Taken("工赈")>0 && w.Ledger.Where(l=>l.Item=="工赈").All(l=>l is {Amount:4,From:-3}) &&
            // Every unit landed is still at the post, in a canister, or drunk; buyers paid TeaIn for each,
            // and tea kept flowing after the first month.
            w.Warehouse["茶"]+held+Taken("喝茶")/World.TeaOut==runs && Taken("喝茶")>cupsAtHalf &&
            Taken("茶脚")+Taken("茶市")==World.TeaIn*(held+Taken("喝茶")/World.TeaOut) &&
            // The county's account holds what tea buyers paid less what it paid for food and wares.
            w.Abroad==Taken("茶市")-Taken("粜粮")-Taken("粜谷")-Taken("私粜")-sales.Sum(l=>(long)l.Amount)+w.Ledger.Where(l=>l.Item=="漏泽园" && l.To==-4).Sum(l=>(long)l.Amount) &&
            Taken("粜粮")>0 &&
            // What was sawn and quarried is sold to the county, used in a repair, or still in someone's hands;
            // each sale is the county's coin for a kind, at its standing price, four of a kind at most.
            sales.Select(l=>l.Item).Distinct().Count()==World.Wares.Count && sales.All(l=>l.From==-4 && l.Amount%World.Wares.First(w=>w.Value.Item==l.Item).Value.Price==0 &&
                l.Amount<=4*World.Wares.First(w=>w.Value.Item==l.Item).Value.Price) &&
            Made("木板")==Taken("卖板")/World.Wares["木板"].Price+repairs+InHand("木板") &&
            Made("石料")==Taken("卖石")/World.Wares["石料"].Price+repairs+InHand("石料") &&
            w.Warehouse.GetValueOrDefault("石料")==0 && w.Warehouse.GetValueOrDefault("木板")==0,
            $"ledgers disagree: {string.Join(",",w.Ledger.GroupBy(l=>l.Item).Select(g=>$"{g.Key}={g.Sum(l=>l.Amount)}"))} fund={w.LocalCouncil.Fund}");
        Console.WriteLine($"PASS {days} days left alone, money {money} unchanged, wares sold {string.Join(",",sales.GroupBy(l=>l.Item).Select(g=>$"{g.Key}{g.Sum(l=>l.Amount)/World.Wares.First(w=>w.Value.Item==g.Key).Value.Price}"))}");
    }

    static void Report(World w,int day)
    {
        var alive=w.People.Where(p=>p.Alive).ToArray();
        var meals=alive.Select(p=>p.Meals).OrderBy(m=>m).ToArray();
        string Count<TSource,TKey>(IEnumerable<TSource> rows,Func<TSource,TKey> key)=>string.Join(",",
            rows.GroupBy(key).Select(g=>$"{g.Key}{g.Count()}"));
        long Sold(string item)=>w.Ledger.Where(l=>l.Item==item).Sum(l=>(long)l.Amount)/World.Wares.First(x=>x.Value.Item==item).Value.Price;
        Console.WriteLine($"day={day} alive={alive.Length} price={w.Price} meals={meals[0]}/{meals[meals.Length/2]}/{meals[^1]}"+
            $" spoiled={w.Prices.Sum(p=>p.Spoiled)} ledger[{Count(w.Ledger,l=>l.Item)}] made[{Count(w.Production,p=>p.Product)}]"+
            $" orders={w.Orders.Count(o=>o.Status=="签收")}/{w.Orders.Count(o=>o.Status=="退回")} freight={w.Freight.Count(f=>f.Delivered!=null)}"+
            $" cups={w.Ledger.Count(l=>l.Item=="喝茶")} sold={w.Ledger.Where(l=>l.Item=="粜粮").Sum(l=>l.Amount)/World.MealOut}"+
            $" wares[板{Sold("卖板")} 石{Sold("卖石")} 面{Sold("卖面")}] in hand[板{alive.Sum(p=>(long)p.Stock.GetValueOrDefault("木板"))} 石{alive.Sum(p=>(long)p.Stock.GetValueOrDefault("石料"))}]"+
            $" fund={w.LocalCouncil.Fund} officerPay={w.Ledger.Count(l=>l.Item=="俸禄")} hired={w.Ledger.Count(l=>l.Item=="工赈")} abroad={w.Abroad}"+
            $" store[{string.Join(",",w.Warehouse.Where(k=>k.Value>0).Select(k=>$"{k.Key}{k.Value}"))}]"+
            $" houses[{string.Join(";",w.Buildings.Select(b=>$"{Streets.Names[b.Site]}{b.Kind}{(b.Proprietor<0?"无主":b.Complete?"成":"建"+b.Progress)}"+
                (b.Kind=="水磨"?$"面{b.Flour}损{b.Wear}":$"面{b.Flour}")))}]");
    }

    // Stands in for the model: each plan follows from what the resident has, owes and can see in town.
    sealed class Householder(World w) : IBrain
    {
        public Task<Decision> Decide(Request job,Resident a,CancellationToken token)
        {
            if(job.Kind=="梦境") return Task.FromResult(new Decision("梦里，河水漫过码头。"));
            if(job.Kind=="赴约判断") return Task.FromResult(new Decision("按约前往","赴约"));
            if(job.Kind=="反思") return Task.FromResult(new Decision("照旧过日子"));
            if(job.Kind=="对话") return Task.FromResult(new Decision("今日风平浪静。"));
            int first=Enumerable.Range(0,w.People.Length).FirstOrDefault(j=>w.Local(j) && w.People[j].AgeDays>=18*World.YearDays,-1);
            var (plan,target)=Plan(a,first);
            return Task.FromResult(new Decision("安排今日",plan,Target:target));
        }

        // The second item is the candidate when the plan is 推举.
        (string,int) Plan(Resident a,int first)
        {
            if(a.AgeDays<16*World.YearDays) return ("劳作",0);
            int i=Array.IndexOf(w.People,a);
            var council=w.LocalCouncil;
            // The town keeps a head and votes him the river tax; he stands ready to buy relief for the hungry.
            if(council.Head<0) return ("推举",first);
            if(!council.Tariff) return ("开征商税",0);
            if(i==council.Head) return ("拨粮",0);
            // The first innkeeper collects the tax; the first farmer with spare food supplies the relief.
            int keeper=Enumerable.Range(0,w.People.Length).FirstOrDefault(j=>w.People[j].Alive && w.People[j].Trade=="掌柜",-1);
            if(i==keeper) return ("税吏",0);
            int farmer=Enumerable.Range(0,w.People.Length).FirstOrDefault(j=>w.People[j].Alive && w.People[j].Trade=="农户",-1);
            if(i==farmer && a.Meals>=5) return ("供粮",0);
            // Tea merchants buy at the dock when their canister is empty and pour at the tea house.
            if(a.Trade is "茶商" or "掌柜" && i!=keeper)
                return a.Stock.GetValueOrDefault("茶")>0 ? ("经营茶铺",0) :
                    w.Warehouse.GetValueOrDefault("茶")>0 && a.Cash>=World.TeaIn ? ("采购",0) : ("劳作",0);
            if(a.Meals<=1) return (a.Cash>=w.Price ? "买粮":"赊粮",0);
            long day=w.Seconds/World.Day;
            // The county's traders are at the dock and have not yet taken their fill of a ware today.
            bool Wanted(string good)=>w.CountyBuying && w.Sold.GetValueOrDefault(good)<World.Wares[good].Quota;
            int Held(string good)=>a.Stock.GetValueOrDefault(good);
            var mine=w.Buildings.FirstOrDefault(b=>b.Proprietor==i);
            // A batch of planks or stone in hand goes to the dock on its owner's day in the rotation, drawn by
            // lot from day to day: one carpenter in twelve, one quarryman in eight, each while the county
            // still wants that ware.
            bool Lot(int cycle)=>(int)((((uint)(i*73856093)^(uint)day*19349663u)*2654435761u>>13)%(uint)cycle)==0;
            if(mine==null && Held("木板")>=4 && Lot(12) && Wanted("木板")) return ("卖货",0);
            if(mine==null && Held("石料")>=4 && Lot(8) && Wanted("石料")) return ("卖货",0);
            if(mine!=null)
            {
                if(!mine.Complete) return (mine.Kind=="水磨"?"筹建水磨":"筹建铺面",0);
                // With flour to spare and no shop waiting on the mill, the miller takes a batch to the county.
                if(mine.Kind=="水磨" && mine.Flour>=4 && Wanted("面粉") &&
                    !w.Buildings.Any(s=>s.Complete && s.Kind=="铺面" && s.Flour==0 && s.Proprietor>=0 && w.People[s.Proprietor].Plan=="经营饼铺"))
                    return ("卖货",0);
                return (mine.Kind=="水磨"?"供面":"经营饼铺",0);
            }
            bool Owned(int site)=>w.Buildings.Any(b=>b.Site==site && b.Proprietor>=0);
            if(a.Trade=="木匠")
            {
                if(w.Buildings.Any(b=>!b.Complete && b.Proprietor>=0 && w.People[b.Proprietor].Cash>=10))
                    return (w.Warehouse.GetValueOrDefault("木料")>0 ? "施工":"伐木",0);
                // The first carpenter keeps the mill turning: planks, then stone, then the repair, all of his own.
                bool ailing=w.Buildings.Any(b=>b.Complete && b.Kind=="水磨" && b.Proprietor>=0 && w.People[b.Proprietor].Cash>=8 && (b.Wear>=80 || !b.Shaft));
                int Stock(string good)=>w.Warehouse.GetValueOrDefault(good);
                if(ailing && i==Enumerable.Range(0,w.People.Length).FirstOrDefault(j=>w.People[j].Alive && w.People[j].Trade=="木匠",-1))
                    return Held("木板")==0 ? (Stock("木料")>0 ? "锯板":"伐木",0) : Held("石料")==0 ? ("采石",0) : ("修磨",0);
                // The rest keep a batch of planks by them for the county, sawing it again once it is sold.
                if(Held("木板")<4 && (Held("木板")>0 || Wanted("木板")))
                    return (Stock("木料")>0 ? "锯板":"伐木",0);
                return ("劳作",0);
            }
            // With spare coin and a full belly, a cup once a day.
            if(a.Stock.GetValueOrDefault("茶")==0 && a.Cash>=4*World.TeaOut && a.Meals>=10 && a.LastTea!=day) return ("喝茶",0);
            if(a.Trade is "船家" or "脚夫")
            {
                // Flour is wanted while the mill has some and the shop has none.
                // One porter at a time answers the shop's want; the rest keep to the river.
                bool wanted=w.Buildings.Any(m=>m.Complete && m.Kind=="水磨" && m.Flour>0 && Owned(m.Site)) &&
                    w.Buildings.Any(s=>s.Complete && s.Kind=="铺面" && s.Flour==0 && Owned(s.Site));
                int porter=Enumerable.Range(0,w.People.Length).FirstOrDefault(j=>w.People[j].Alive && j!=council.Head &&
                    w.People[j].Trade is "船家" or "脚夫",-1);
                if(w.Orders.Any(o=>o.Carrier==i && o.End==null) || wanted && w.Orders.All(o=>o.End!=null) && i==porter) return ("运面",0);
                if(w.OpenRoute && w.Origins?.County.LastOrDefault() is {Trading:true}) return ("运货",0);
            }
            // Short of coin, a resident spends the day at the dock, where the post buys whatever he has over;
            // a rotating twenty-fourth of the town also asks the council for the day's work. While the county
            // still wants stone he keeps a batch of it by him, quarried at the field and topped up once sold.
            if(a.Cash<World.Alms && (i+day)%24==0) return ("应募",0);
            if(a.Cash<4*World.TeaOut)
            {
                if(Held("石料")<4 && Wanted("石料")) return ("采石",0);
                return ("粜粮",0);
            }
            // Savings go into a house: the shop first, then the mill, or one left vacant.
            if(a.Cash>=40 && !Owned(2)) return ("筹建铺面",0);
            if(a.Cash>=40 && !Owned(7)) return ("筹建水磨",0);
            return ("劳作",0);
        }
    }
}
