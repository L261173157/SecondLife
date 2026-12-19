using Microsoft.Data.Sqlite;
using SecondLife;

internal static class UpgradeTests
{
    public static void Run()
    {
        string path=Path.GetTempFileName();
        try
        {
            using var store=new Store(path);
            using var db=new SqliteConnection($"Data Source={path};Pooling=False");
            db.Open();
            using var sql=db.CreateCommand();
            const string original="""{"Seconds":100,"People":[{"Name":"陆安","Temper":"安静","Trade":"木匠"},{"Name":"周秀","Temper":"安静","Trade":"掌柜"}]}""";
            sql.CommandText="INSERT INTO saves VALUES(1,$json)";
            sql.Parameters.AddWithValue("$json",original);
            sql.ExecuteNonQuery();
            var migrated=store.Load()!;
            if(migrated.People[1].Identity!=1) throw new Exception("identity migration");
            store.Save(migrated);
            if(!Directory.GetFiles(Path.GetDirectoryName(path)!,Path.GetFileName(path)+".*.upgrade.db").Any()) throw new Exception("external snapshot");
            store.Snapshot();
            migrated.Seconds=200; store.Save(migrated);
            if(store.RestoreLatest().Seconds!=100 || store.Load()!.Seconds!=100) throw new Exception("manual restore");
            File.WriteAllText(store.Latest()!,"broken");
            try { store.RestoreLatest(); throw new Exception("accepted corrupt backup"); }
            catch(SqliteException) {}
            if(store.Load()!.Seconds!=100) throw new Exception("lost current state");
            sql.CommandText="SELECT state FROM saves WHERE slot=100";
            if((string?)sql.ExecuteScalar()!=original) throw new Exception("missing backup");
            sql.CommandText="""UPDATE saves SET state='{"SaveVersion":999}' WHERE slot=1""";
            sql.ExecuteNonQuery();
            try { store.Load(); throw new Exception("unknown version"); }
            catch(InvalidDataException) { }
            Console.WriteLine("PASS: SQLite legacy backup, identity upgrade, newer version rejection");
        }
        finally {
            foreach(var copy in Directory.GetFiles(Path.GetDirectoryName(path)!,Path.GetFileName(path)+".*.db")) File.Delete(copy);
            File.Delete(path);
        }
    }
}
