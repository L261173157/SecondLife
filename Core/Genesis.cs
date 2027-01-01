using System.Text.Json;

namespace SecondLife;

public record LifeStory([Limit(100)] string Text,int? Child=null);
public record HistoryPeriod(int StartDay, int EndDay, int Seed);

// What a period may be about. The engine names one so that a hundred years do not read as one story
// repeated: a small model writes back whatever the last few stories were.
public static class Topics
{
    public static readonly string[] Matters=["婚嫁","丧葬","生子","学艺","分家","远行","水患","火灾","丰收","歉收","改行","建屋","借贷"];
}

public sealed partial class Store
{
    // Store each validated result before asking for the next period.
    public async Task<T> GenerateHistory<T>(int seed, T initial,
        Func<T,HistoryPeriod,CancellationToken,Task<T>> simulate,
        Action<T,HistoryPeriod> validate, CancellationToken token = default) where T : notnull
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS genesis(day INTEGER PRIMARY KEY, seed INTEGER NOT NULL, state TEXT NOT NULL);
            INSERT OR IGNORE INTO genesis VALUES(0,$seed,$initial);
            """;
        cmd.Parameters.AddWithValue("$seed", seed);
        cmd.Parameters.AddWithValue("$initial", JsonSerializer.Serialize(initial));
        cmd.ExecuteNonQuery();
        int day;
        T state;
        cmd.CommandText = "SELECT day,seed,state FROM genesis ORDER BY day DESC LIMIT 1";
        using (var row = cmd.ExecuteReader())
        {
            if (!row.Read() || row.GetInt32(1) != seed) throw new InvalidDataException("创世种子不匹配");
            day = row.GetInt32(0);
            state = JsonSerializer.Deserialize<T>(row.GetString(2)) ?? throw new InvalidDataException();
        }
        while (day < 100 * World.YearDays)
        {
            token.ThrowIfCancellationRequested();
            int end = day + (day < 90 * World.YearDays ? World.YearDays : World.YearDays / 4);
            var period = new HistoryPeriod(day,end,unchecked(seed * 397 ^ day));
            state = await simulate(state,period,token);
            token.ThrowIfCancellationRequested();
            validate(state,period);
            using var insert = db.CreateCommand();
            insert.CommandText = "INSERT INTO genesis VALUES($day,$seed,$state)";
            insert.Parameters.AddWithValue("$day",end);
            insert.Parameters.AddWithValue("$seed",seed);
            insert.Parameters.AddWithValue("$state",JsonSerializer.Serialize(state));
            insert.ExecuteNonQuery();
            day=end;
        }
        return state;
    }
}

public sealed partial class Store
{
    public async Task<World> CreateTown(int seed,int age,HttpBrain model,Action<int> progress,CancellationToken token)
    {
        if (age<0) throw new ArgumentOutOfRangeException(nameof(age));
        var initial = new Chronicle { PlayerAge = age };
        var history = await GenerateHistory(seed,initial,async (state,period,ct) =>
        {
            progress(period.StartDay);
            // A server that samples from a fixed seed answers the same question the same way, so to ask again
            // is to ask differently. A reply that did not parse is asked for again as a matter of course; one
            // that parses is held to the town's checks, and only three failures in a row stop the genesis.
            async Task<T> Ask<T>(string[] sayings,string context,Func<T,bool> whole) where T:class
            {
                for(int attempt=0;;attempt++)
                {
                    T reply;
                    try { reply=await model.Generate<T>(sayings[Math.Min(attempt,sayings.Length-1)],context,ct,heat:.8); }
                    catch(Exception e) when (attempt<2 && e is JsonException or InvalidDataException) { continue; }
                    if(attempt==2 || whole(reply)) return reply;
                }
            }
            if (state.Region==null)
            {
                const string rules="为一处以宋代为原型的渡口小镇设定地理与营生，只返回JSON对象。Terrain是地貌，两到四字。Street是镇上主街的名字，两字，另取一个。"+
                    "County是邻县的名字，以县字结尾。"+
                    "Route是商路所经，如水路、官道。Product是此地外销的一种物产，两字。Trades是镇上的营生，四到二十种，各不重复，各两字，如船家、木匠。"+
                    "Families是户数，100到125的整数。Wealth是每户的铜钱，100到10000的整数。";
                var map=await Ask<Region>([rules,rules+"Trades至少四种，Families在100到125之间，Wealth在100到10000之间。",rules+"换一套设定，照上面的要求填。"],
                    seed.ToString(),Chronicle.Sound);
                state.Found(map,seed);
            }
            int family=new Random(period.Seed).Next(state.Homes.Count);
            var neighbor=state.Homes[(family+1)%state.Homes.Count];
            var home=state.Homes[family];
            string matter=Topics.Matters[new Random(period.Seed*7+3).Next(Topics.Matters.Length)];
            const string story="你在为一座以宋代为原型的渡口小镇补写家史，本期落在下面这一户。只返回JSON对象。"+
                "Event写本期落在这一户头上的具体事，Response写这家人的应对，各不超过三十字，要有事由、人物和结果。"+
                "可以围绕提示的事来写，也可以写别的。Family填本期的户号。";
            // Borrowing is on the table only in a period named for it. Asked about it every time, a small model
            // has half the town borrowing every year.
            bool lending=matter=="借贷";
            string terms=lending ? "这期可以向邻户借钱：Loan是本期借来的文数，不超过可借上限，Repayment是本期已还的文数，不能超过Loan；没有借就都填0。" :
                "这期没有借钱，Loan和Repayment都填0。";
            var asked=new Dictionary<string,object>{{"Year",period.EndDay/360+1},{"Family",family},{"Home",home.Home},{"Trade",home.Trade},{"提示",matter}};
            if(lending) asked["MaxLoan"]=Math.Min(100,neighbor.Coins*2/3);
            string context=JsonSerializer.Serialize(asked,HttpBrain.PlainJson);
            // A loan the neighbour cannot cover, or more repaid than borrowed, is no story the town can carry.
            bool Whole(Episode s)=>!string.IsNullOrWhiteSpace(s.Event) && s.Event.Length<=100 && !string.IsNullOrWhiteSpace(s.Response) &&
                s.Response.Length<=100 && s.Loan>=0 && s.Loan<=100 && s.Loan<=neighbor.Coins && s.Repayment>=0 && s.Repayment<=s.Loan;
            var tale=await Ask<Episode>([story+terms,story+terms+"本期不必围绕提示的事。",story+terms+"换一件事写。"],context,Whole);
            if(!Whole(tale)) throw new InvalidDataException("史事不成");
            // Which house a period falls on is the engine's choice. A small model copies the number from
            // elsewhere in the context or leaves it out; that does not move the story to another house.
            state.Advance(period,tale with {Family=family});
            if (period.EndDay==36000)
            {
                var candidates=state.People.Where(p=>p.Family==state.PlayerFamily && p.Death==null &&
                    p.Born>=state.Player!.Born+18*360 && p.Born<=state.Player.Born+50*360 && p.Id!=state.Player.Parent)
                    .Select(p=>new {p.Id,p.Name,Age=(36000-p.Born)/360}).ToArray();
                const string life="只返回JSON对象。Text是一段用「你」称呼对方的生平，不超过七十字，句子要写完整：写给一位生于渡口小镇的平民，按所选年龄和家里的营生写他亲身做过的事，不推测家里的秘密，不虚构债务或资产。若已有子女，Child只能从Candidates里选一个Id填，没有就填null。";
                bool Fitting(LifeStory b)=>!string.IsNullOrWhiteSpace(b.Text) && b.Text.Length<=100 && (b.Child==null || candidates.Any(c=>c.Id==b.Child));
                var bio=await Ask<LifeStory>([life,life+"Child没有合适的就填null。",life+"换一段生平，Child填null。"],
                    JsonSerializer.Serialize(new {state.PlayerAge,state.Player,Candidates=candidates,state.Region,Trade=state.Homes[state.PlayerFamily].Trade},
                        HttpBrain.PlainJson),Fitting);
                if(!Fitting(bio)) throw new InvalidDataException("子女身份无效");
                state.PlayerChild=bio.Child;
                state.Biography=bio.Text;
            }
            return state;
        },(state,period)=>state.Verify(period.EndDay),token);
        var town=history.Open();
        Save(town);
        return town;
    }
}
