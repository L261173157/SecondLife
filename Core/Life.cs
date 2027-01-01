namespace SecondLife;

public static class Streets
{
    public static readonly string[] Names=["渡口","茶铺","集市","工坊","东巷","西巷","田间","河湾"];
    private static readonly int[][] Roads=[[1,7],[0,2,4],[1,3,5],[2,6],[1,5],[2,4,6],[3,5],[0]];
    private static readonly int[,] Routes=Build();
    private static int[,] Build()
    {
        var routes=new int[Names.Length,Names.Length];
        for(int end=0;end<Names.Length;end++)
        {
            var q=new Queue<int>();
            var seen=new HashSet<int>{end};
            q.Enqueue(end);
            routes[end,end]=end;
            while(q.TryDequeue(out int next))
                foreach(int from in Roads[next])
                    if(seen.Add(from)) { routes[from,end]=next; q.Enqueue(from); }
            if(seen.Count!=Names.Length) throw new InvalidDataException("道路中断");
        }
        return routes;
    }
    public static int Next(int from,int to)=>Routes[from,to];
    public static int Work(string trade)=>trade switch {
        "船家" or "脚夫"=>0,"茶商" or "掌柜"=>1,"木匠" or "织工" or "绣娘"=>3,"农户"=>6,_=>2
    };
}

public record Offer(string Kind,string Place,int Hour,int Wage,long Replaces=0);
public sealed record Promise(long Id,int Actor,Offer Terms,long Start)
{
    public int Life { get; init; }
    public string Status { get; set; }="已答应";
    public int Repaid { get; set; }
    public int Worked { get; set; }
    public bool Seen { get; set; }
}
public record Receipt(long Id,long Second,int From,int To,int Amount,string Item,long PromiseId=0,int Life=-1);

public sealed partial class World
{
    public int Location { get; set; }
    public int Destination { get; set; }
    public int Purse { get; set; }=200;
    public int Food { get; set; }
    public List<Promise> Diary { get; init; }=[];
    public List<Receipt> Ledger { get; init; }=[];
    public long Revision { get; set; }
    public int Home(int i)=>4+FamilyOf(i)%2;
    public bool Near(int i)=>!Deceased && !Asleep && Failure==null && Destination==Location && (uint)i<People.Length &&
        Local(i) && People[i].Place==Location && People[i].Doing!="熟睡";

    private void Accept(Request job, Offer terms)
    {
        if (terms.Kind is not ("帮工" or "垂钓" or "见面" or "借出" or "合伙") ||
            !Streets.Names.Contains(terms.Place) || terms.Hour is <0 or >23 ||
            terms.Wage is <0 or >100000 || terms.Kind is "垂钓" or "见面" && terms.Wage!=0 ||
            terms.Kind is "借出" or "合伙" && terms.Wage==0 ||
            terms.Kind is "帮工" or "借出" or "合伙" && People[job.Actor].AgeDays<16*YearDays)
            throw new InvalidDataException("约定无效");
        long start=(job.Created/Day+1)*Day+terms.Hour*150;
        if(start<=Seconds) return;
        if(terms.Replaces!=0)
        {
            var previous=Diary.Find(p=>p.Life==Generation && p.Id==terms.Replaces && p.Actor==job.Actor &&
                p.Status is "已答应" or "待决定" or "动身");
            if(previous==null) throw new InvalidDataException("无法改约");
            previous.Status="已改约";
        }
        var promise=new Promise(job.Id,job.Actor,terms,start){Life=Generation};
        Diary.Add(promise);
        People[job.Actor].Promises.Add(job.Id);
        Revision++;
    }

    private void DecideAttendance(Request job,string action)
    {
        var p=Diary.Single(x=>x.Id==job.PromiseId);
        if(p.Status!="待决定") return;
        p.Status=action switch {
            "赴约"=>"动身","失约"=>"失约",_=>throw new InvalidDataException()
        };
        Revision++;
    }

    public bool Exchange(int i,string action,long promiseId=0)
    {
        if(!Near(i)) return false;
        var r=People[i];
        int amount;
        bool income=false;
        switch(action)
        {
            case "买饭" when Location is 1 or 2 && r.Doing is "营业" or "代班" && r.Meals>1 && Purse>=Price:
                amount=Price; Food++; r.Meals--; break;
            case "卸货" when Location==0 && r.Trade=="船家" && r.Doing=="营业" && r.Cash>=12 &&
                !Ledger.Any(x=>x.Item=="卸货" && x.Second/Day==Seconds/Day):
                amount=12; income=true; break;
            case "交付":
                var contract=Diary.Find(x=>x.Life==Generation && x.Id==promiseId && x.Actor==i && x.Status=="已到场" &&
                    x.Terms.Kind is "合伙" or "借出" && x.Terms.Place==Streets.Names[Location]);
                if(contract==null || !contract.Seen || Purse<contract.Terms.Wage) return false;
                amount=contract.Terms.Wage;
                contract.Status=contract.Terms.Kind=="合伙" ? "已出资" : "待还款";
                break;
            case "还款":
                var debt=Diary.Find(x=>x.Life==Generation && x.Id==promiseId && x.Actor==i && x.Status=="待还款");
                if(debt==null || r.Cash<=0 || r.Plan!="还款") return false;
                amount=Math.Min(r.Cash,debt.Terms.Wage-debt.Repaid);
                debt.Repaid+=amount;
                income=true;
                if(debt.Repaid==debt.Terms.Wage) debt.Status="已还清";
                break;
            case "付薪":
                var p=Diary.Find(x=>x.Life==Generation && x.Id==promiseId && x.Actor==i && x.Status=="已做工");
                if(p==null || Purse<p.Terms.Wage) return false;
                amount=p.Terms.Wage;
                p.Status="已付钱";
                break;
            default: return false;
        }
        Purse+=income ? amount : -amount;
        r.Cash+=income ? -amount : amount;
        Ledger.Add(new(Ledger.Count+1,Seconds,income?i:-1,income?-1:i,amount,action,promiseId,Generation));
        Revision++;
        return true;
    }

    private void Live()
    {
        int hour=(int)(Seconds%Day/150);
        if(Location!=Destination) Location=Streets.Next(Location,Destination);
        var reserved=new Dictionary<int,Promise>();
        foreach(var p in Diary.Where(p=>p.Life==Generation))
        {
            if(p.Status=="已答应" && Seconds>=p.Start-60)
            {
                p.Status="待决定";
                Queue.Add(new(++Serial,p.Actor,"赴约判断","",Seconds,p.Id));
                Revision++;
            }
            if(p.Status=="已做工" && Seconds<p.Start+150) reserved.TryAdd(p.Actor,p);
            if(p.Status is not ("动身" or "已到场" or "待决定")) continue;
            if(Seconds>=p.Start+150 || !People[p.Actor].Alive)
            {
                p.Status="未履行"; Revision++; continue;
            }
            if(p.Status!="待决定") reserved.TryAdd(p.Actor,p);
        }
        var relief=Staff(reserved,hour);
        // Rotate the two-hour visit so commuting does not always cost the same households a shift.
        int firstShopper=(int)((Seconds/Day*100)%People.Length);
        for(int i=0;i<People.Length;i++)
        {
            var r=People[i];
            if(!Local(i)) continue;
            if(r.Place==CountyPlace)
            {
                if(r.Plan=="返乡" && Relocate(i,false)) continue;
                r.Doing=hour is <6 or >=22 ? "熟睡" : "异地谋生";
                if(Seconds%1200==0 && r.Plan!="休息") r.Meals++;
                continue;
            }
            if(r.Plan=="迁居" && r.Place==0 && Relocate(i,true)) continue;
            if(hour is >=7 and <16 && r.Plan=="运货" && r.Trade is "船家" or "脚夫" &&
                r.Place==0 && Dispatch(i,1)) { r.Plan="劳作"; continue; }
            bool child=r.AgeDays<16*YearDays;
            int work=Streets.Work(r.Trade);
            bool sleep=hour<6 || hour>=22;
            bool market=hour is 12 or 13 && (i-firstShopper+People.Length)%People.Length<100;
            bool shift=hour is >=7 and <18 && !child && r.Plan!="休息";
            int goal=market ? 2 : shift ? work : Home(i);
            if(shift && !market)
            {
                goal=CivicGoal(r.Plan)??goal;
                if(r.Plan=="试制") goal=7;
                if(r.Plan=="施工") goal=Buildings.FirstOrDefault(b=>!b.Complete)?.Site??goal;
                if(r.Plan=="停业") goal=Buildings.FirstOrDefault(b=>b.Proprietor==i)?.Site??goal;
            // A tea keeper with an empty canister and the coin for a lot calls at the post on his way.
            if(r.Plan=="经营茶铺" && r.Stock.GetValueOrDefault("茶")==0 && Warehouse.GetValueOrDefault("茶")>0 && r.Cash>=TeaIn) goal=0;
            }
            if(r.Plan=="迁居") goal=0;
            if(Orders.Count>0 && r.Plan=="运面" && Cargo(i)!=null && shift) goal=2;
            if(relief.TryGetValue(i,out var assignment)) goal=assignment.Place;
            if(reserved.TryGetValue(i,out var p)) goal=Array.IndexOf(Streets.Names,p.Terms.Place);
            if(r.Place!=goal)
            {
                r.Place=Streets.Next(r.Place,goal);
                r.Doing="赶路";
                continue;
            }
            if(p!=null)
            {
                if(p.Status=="已做工") { r.Doing="等候结薪"; continue; }
                r.Doing="等候";
                if(Seconds<p.Start) continue;
                if(p.Status=="动身") { p.Status="已到场"; Revision++; }
                if(Asleep || Location!=goal || Destination!=goal) continue;
                p.Seen=true;
                r.Doing=p.Terms.Kind;
                if(p.Terms.Kind is "合伙" or "借出") continue;
                p.Worked+=5;
                if(p.Worked>=30)
                {
                    p.Status=p.Terms.Kind=="帮工" ? "已做工" : "已赴约";
                    Revision++;
                }
                continue;
            }
            if(assignment!=null)
            {
                r.Doing="代班";
                Serve(assignment);
                continue;
            }
            r.Doing=sleep ? "熟睡" : market ? "赶集" : shift ? "营业" : child ? "习艺" : "歇息";
            if(r.Doing=="营业")
            {
                r.WorkSeconds+=5;
                if(r.WorkSeconds%450==0)
                {
                    r.Meals++;
                    r.PracticeRuns++;
                    if(r.PracticeRuns is 1 or 10)
                        r.Knowledge.Add(new(0,36000+(int)(Seconds/Day),"实践",r.Identity,
                            $"在{Streets.Names[work]}完成{r.PracticeRuns}轮{r.Trade}工作"));
                }
            }
        }
    }
}
