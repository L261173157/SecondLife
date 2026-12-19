using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace SecondLife;

public sealed partial class Store : IDisposable
{
    private readonly SqliteConnection db;
    public Store(string path)
    {
        db = new(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS saves(slot INTEGER PRIMARY KEY, state TEXT NOT NULL)";
        cmd.ExecuteNonQuery();
    }

    public World? Load()
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT state FROM saves WHERE slot=1";
        if(cmd.ExecuteScalar() is not string json) return null;
        using var doc=JsonDocument.Parse(json);
        int version=doc.RootElement.TryGetProperty("SaveVersion",out var v)?v.GetInt32():0;
        if(version>World.CurrentVersion) throw new InvalidDataException("请使用新版游戏打开存档");
        var world=JsonSerializer.Deserialize<World>(json)??throw new InvalidDataException();
        if(version<World.CurrentVersion && db.DataSource!=":memory:" && db.DataSource.Length>0)
            Snapshot("upgrade");
        if(version==0)
        {
            if(world.Origins!=null)
            {
                world.AgeDays=checked(world.Origins.PlayerAge*360+(int)(world.Seconds/World.Day));
                foreach(var r in world.People)
                    r.ParentIdentity=world.Origins.People[r.Identity].Parent;
            }
            else for(int i=0;i<world.People.Length;i++) world.People[i].Identity=i;
            // Preserve the old snapshot before allowing any overwrite.
            cmd.CommandText="INSERT OR IGNORE INTO saves(slot,state) SELECT 100,state FROM saves WHERE slot=1";
            cmd.ExecuteNonQuery();
        }
        if(version<3 && world.Generation==0)
            for(int i=0;i<world.Ledger.Count;i++)
                world.Ledger[i]=world.Ledger[i] with {Life=0};
        return world;
    }

    public void Save(World world)
    {
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT OR REPLACE INTO saves VALUES(1, $state)";
        cmd.Parameters.AddWithValue("$state", JsonSerializer.Serialize(world));
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    public string Snapshot(string label="manual")
    {
        if(db.DataSource.Length==0 || db.DataSource==":memory:") throw new InvalidOperationException("内存世界不可备份");
        string file=db.DataSource+"."+DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff")+"."+label+".db";
        using var copy=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=file,Pooling=false}.ToString());
        copy.Open();
        db.BackupDatabase(copy);
        return file;
    }

    public string? Latest()
    {
        if(db.DataSource.Length==0 || db.DataSource==":memory:") return null;
        return Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(db.DataSource))!,Path.GetFileName(db.DataSource)+".*.manual.db")
            .OrderDescending().FirstOrDefault();
    }

    public World RestoreLatest()
    {
        string file=Latest()??throw new InvalidOperationException("尚未备份");
        using var copy=new SqliteConnection(new SqliteConnectionStringBuilder{
            DataSource=file,Pooling=false,Mode=SqliteOpenMode.ReadOnly}.ToString());
        copy.Open();
        using var cmd=copy.CreateCommand();
        cmd.CommandText="PRAGMA integrity_check";
        if(cmd.ExecuteScalar() as string!="ok") throw new InvalidDataException("备份损坏");
        cmd.CommandText="SELECT state FROM saves WHERE slot=1";
        if(cmd.ExecuteScalar() is not string json) throw new InvalidDataException();
        using var doc=JsonDocument.Parse(json);
        if(doc.RootElement.GetProperty("SaveVersion").GetInt32()!=World.CurrentVersion) throw new InvalidDataException("备份版本不符");
        var restored=JsonSerializer.Deserialize<World>(json)??throw new InvalidDataException();
        if(restored.People.Length==0 || restored.Queue.Any(j=>j.Actor>=restored.People.Length || j.Actor<0 && j.Kind!="梦境"))
            throw new InvalidDataException("人物索引无效");
        Snapshot("before-restore");
        Save(restored);
        return restored;
    }

    public void Dispose() => db.Dispose();
}
