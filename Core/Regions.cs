namespace SecondLife;

public sealed record Move(int Person,long Started,int To,long Arrival)
{
    public long? Completed { get; set; }
}

public sealed partial class World
{
    public const int CountyPlace=8;
    public List<Move> Moves { get; init; }=[];
    // Nobody settles elsewhere while carrying another's goods.
    public bool Relocate(int i,bool outward)
    {
        if(Failure!=null || Deceased || (uint)i>=People.Length || !Local(i) || Cargo(i)!=null ||
           People[i].Place!=(outward?0:CountyPlace) || People[i].AgeDays<16*YearDays ||
           Origins?.County.LastOrDefault()?.Trading==false || AtWar || Queue.Any(j=>j.Actor==i)) return false;
        Moves.Add(new(i,Seconds,outward?CountyPlace:0,Seconds+300));
        People[i].Place=-1;
        People[i].Doing="迁居途中";
        Revision++;
        return true;
    }
    private void RegionalTick()
    {
        foreach(var move in Moves.Where(m=>m.Completed==null && Seconds>=m.Arrival))
        {
            var person=People[move.Person];
            move.Completed=Seconds;
            if(!person.Alive) continue;
            person.Place=move.To;
            person.Doing="安家";
            person.Plan="劳作";
            person.Knowledge.Add(new(0,36000+(int)(Seconds/Day),"亲历",person.Identity,
                move.To==0?"返回清溪":"迁往"+(Origins?.Region?.County??"邻县")));
            Revision++;
        }
        if(Seconds%Day==0) { Exported=Provision=Hired=0; Sold.Clear(); }
        if(Seconds%150!=0) return;
        foreach(var f in Freight.Where(f=>f.Delivered!=null))
        {
            foreach(int from in f.Informed.ToArray())
            {
                if(!Local(from) || People[from].Plan!="传话") continue;
                for(int to=0;to<People.Length;to++)
                    if(Local(to) && Relay(f.Id,from,to)) { Revision++; break; }
            }
        }
    }
}
