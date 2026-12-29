static class Database
{
    public const string SeverityRank = "CASE MAX(p.severity) WHEN 'Critical' THEN 0 WHEN 'Important' THEN 1 WHEN 'Moderate' THEN 2 WHEN 'Low' THEN 3 ELSE 4 END";

    internal static SqliteConnection Open()
    {
        var c = new SqliteConnection($"Data Source={Path.Combine(App.Data, "patchbolt.db")};Default Timeout=5");
        c.Open();
        using var pragma = c.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;";
        pragma.ExecuteNonQuery();
        return c;
    }

    public static DataTable Sql(string sql, params object[] args)
    {
        using var c = Open();
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        for (int i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("@p" + i, args[i] ?? "");
        using var r = cmd.ExecuteReader();
        var t = new DataTable();
        for (int i = 0; i < r.FieldCount; i++) t.Columns.Add(r.GetName(i), typeof(object));
        while (r.Read()) { var v = new object[r.FieldCount]; r.GetValues(v); t.Rows.Add(v); }
        return t;
    }
}
