using System.Text.Json;

namespace SecondLife;

public record LifeStory(string Text,int? Child=null);
public record HistoryPeriod(int StartDay, int EndDay, int Seed);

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
        var initial = new Chronicle { PlayerAge=age };
        var history = await GenerateHistory(seed,initial,async (state,period,ct) =>
        {
            progress(period.StartDay);
            if (state.Region==null)
            {
                var map=await model.Generate<Region>(
                    "架空宋代清溪渡口，按种子设计地理、家庭生计和邻县商路。仅返回JSON，Terrain地貌、Street街名、County邻县、Route商路、Product物产均为中文短语，Trades为4至20个职业字符串数组，Families为100至125整数，Wealth为每户初始铜钱100至10000整数。",
                    seed.ToString(),ct);
                state.Found(map,seed);
            }
            int family=new Random(period.Seed).Next(state.Homes.Count);
            var neighbor=state.Homes[(family+1)%state.Homes.Count];
            var story=await model.Generate<Episode>(
                "你推演架空宋代渡口一段历史。仅返回JSON。Family照抄指定户号，Event为本期发生在该户的具体事件，Response为当事人的行动，各限50字。可向邻户借款，Loan为0至可借上限整数，Repayment为本期已还整数，不能超过Loan。无借款时两项填0。金额只写入数值字段。",
                JsonSerializer.Serialize(new {period,state.Region,Family=family,Home=state.Homes[family],
                    MaxLoan=Math.Min(100,neighbor.Coins*2/3),Recent=state.Events.TakeLast(2)}),ct);
            if (story.Family!=family) throw new InvalidDataException("史事家庭不匹配");
            state.Advance(period,story);
            if (period.EndDay==36000)
            {
                var candidates=state.People.Where(p=>p.Family==state.PlayerFamily && p.Death==null &&
                    p.Born>=state.Player!.Born+18*360 && p.Born<=state.Player.Born+50*360 && p.Id!=state.Player.Parent)
                    .Select(p=>new {p.Id,p.Name,Age=(36000-p.Born)/360}).ToArray();
                var bio=await model.Generate<LifeStory>(
                    "仅返回JSON，Text为不超过90字的第二人称平民生平。按年龄和家庭职业写亲身经历，不推测家中秘密，不虚构债务或资产。若已有子女，Child只能从Candidates选一个Id，否则填null。",
                    JsonSerializer.Serialize(new {state.PlayerAge,state.Player,Candidates=candidates,state.Region,Trade=state.Homes[state.PlayerFamily].Trade}),ct);
                if (string.IsNullOrWhiteSpace(bio.Text) || bio.Text.Length>100) throw new InvalidDataException();
                if(bio.Child!=null && !candidates.Any(c=>c.Id==bio.Child)) throw new InvalidDataException("子女身份无效");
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
