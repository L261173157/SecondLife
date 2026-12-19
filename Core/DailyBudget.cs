using Microsoft.Data.Sqlite;
using System.Globalization;

namespace SecondLife;

public sealed class BudgetException(string message) : Exception(message);

// Integer millionths of one currency unit. Uncertain requests retain their hold.
public sealed class DailyBudget(string path, decimal limit, decimal inputPrice, decimal outputPrice,
    Func<DateOnly>? today = null, int? genesis = null, decimal genesisLimit = 0)
{
    public const int MaxOutput = 512;
    private string Day => (today?.Invoke() ?? DateOnly.FromDateTime(DateTime.Now)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private SqliteConnection Open()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        try
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS charges(id INTEGER PRIMARY KEY, day TEXT, amount INTEGER, settled INTEGER DEFAULT 0);
                CREATE TABLE IF NOT EXISTS creation(id INTEGER PRIMARY KEY, seed INTEGER NOT NULL);
                CREATE INDEX IF NOT EXISTS charges_day ON charges(day);
                """;
            cmd.ExecuteNonQuery();
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    private long Cost(int input, int output) =>
        checked((long)decimal.Ceiling(input * inputPrice + output * outputPrice));

    public string Summary()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT coalesce(sum(amount*settled),0), coalesce(sum(amount*(1-settled)),0)
            FROM charges WHERE day=$day
            """;
        cmd.Parameters.AddWithValue("$day", Day);
        using var reader = cmd.ExecuteReader();
        reader.Read();
        return FormattableString.Invariant($"今日估算 {reader.GetInt64(0)/1000000m:0.######}  预留 {reader.GetInt64(1)/1000000m:0.######}  上限 {limit}");
    }

    public long Reserve(int input)
    {
        if (limit < 0 || inputPrice < 0 || outputPrice < 0 || input < 0)
            throw new BudgetException("费用配置无效");
        using var db = Open();
        using var cmd = db.CreateCommand();
        using var tx = db.BeginTransaction();
        cmd.Transaction = tx;
        // Check and debit in a single SQLite write statement across processes.
        cmd.CommandText = """
            INSERT INTO charges(day,amount)
            SELECT $day,$cost WHERE (SELECT coalesce(sum(amount),0) FROM charges WHERE day=$day) <= $remaining
            RETURNING id
            """;
        long cost = Cost(input, MaxOutput);
        cmd.Parameters.AddWithValue("$day", Day);
        cmd.Parameters.AddWithValue("$cost", cost);
        cmd.Parameters.AddWithValue("$remaining", checked((long)(limit * 1000000)) - cost);
        if (cmd.ExecuteScalar() is not long id) throw new BudgetException("今日预算不足，次日可重试");
        if (genesis is int seed)
        {
            cmd.Parameters.Clear();
            cmd.CommandText = "INSERT INTO creation VALUES($id,$seed)";
            cmd.Parameters.AddWithValue("$seed",seed);
            cmd.Parameters.AddWithValue("$id",id);
            cmd.ExecuteNonQuery();
            cmd.CommandText = "SELECT sum(amount) FROM charges JOIN creation USING(id) WHERE seed=$seed";
            if ((long)cmd.ExecuteScalar()! > genesisLimit*1000000m)
                throw new BudgetException("创世额度不足");
        }
        tx.Commit();
        return id;
    }

    public void Settle(long id, int input, int output)
    {
        if (input < 0 || output < 0) return;
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "UPDATE charges SET amount=$amount, settled=1 WHERE id=$id AND settled=0";
        cmd.Parameters.AddWithValue("$amount", Cost(input, output));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }
}
