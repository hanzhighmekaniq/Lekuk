using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Lekuk.Core.Daily;

/// <summary>Basis data harian di komputer ini. Waktu disimpan sebagai jam dinding setempat.</summary>
public sealed class Store : IDisposable
{
    // Urutannya tidak boleh diubah; perubahan baru ditambahkan di akhir.
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE task(id INTEGER PRIMARY KEY, title TEXT NOT NULL, start TEXT, due TEXT, all_day INTEGER NOT NULL,
            created TEXT NOT NULL, done TEXT, alerted TEXT NOT NULL, snooze TEXT);
        CREATE TABLE water(id INTEGER PRIMARY KEY, at TEXT NOT NULL, ml INTEGER NOT NULL);
        CREATE INDEX water_at ON water(at);
        CREATE TABLE money(id INTEGER PRIMARY KEY, at TEXT NOT NULL, cents INTEGER NOT NULL, category TEXT NOT NULL, note TEXT NOT NULL);
        CREATE INDEX money_at ON money(at);
        """,
        """
        CREATE TABLE note(id INTEGER PRIMARY KEY AUTOINCREMENT, text TEXT NOT NULL, updated TEXT NOT NULL);
        CREATE TABLE power(at TEXT NOT NULL, percent INTEGER NOT NULL, plugged INTEGER NOT NULL);
        CREATE INDEX power_at ON power(at);
        """,
    ];

    private readonly SqliteConnection _db;

    /// <param name="path">":memory:" untuk pengujian.</param>
    public Store(string path)
    {
        if (path != ":memory:") Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try { _db = Open(path); }
        catch (SqliteException ex) when (ex.SqliteErrorCode is 11 or 26) // rusak atau bukan basis data
        {
            File.Move(path, path + ".rusak", true);
            _db = Open(path);
        }
    }

    private static SqliteConnection Open(string path)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        try
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA user_version;";
            int version = 0;
            using (var reader = command.ExecuteReader())
                do while (reader.Read()) if (reader.GetName(0) == "user_version") version = reader.GetInt32(0);
                while (reader.NextResult());
            for (int i = version; i < Migrations.Length; i++)
            {
                using var transaction = db.BeginTransaction();
                using var step = db.CreateCommand();
                step.Transaction = transaction;
                step.CommandText = $"{Migrations[i]} PRAGMA user_version={i + 1};";
                step.ExecuteNonQuery();
                transaction.Commit();
            }
            return db;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    public int Run(string sql, params (string Name, object? Value)[] values)
    {
        using var command = Command(sql, values);
        return command.ExecuteNonQuery();
    }

    public long Insert(string sql, params (string Name, object? Value)[] values)
    {
        using var command = Command(sql + "; SELECT last_insert_rowid();", values);
        return (long)command.ExecuteScalar()!;
    }

    public List<T> Read<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] values)
    {
        using var command = Command(sql, values);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }

    private SqliteCommand Command(string sql, (string Name, object? Value)[] values)
    {
        var command = _db.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values)
            command.Parameters.AddWithValue(name, value switch { null => DBNull.Value, DateTime t => Text(t), _ => value });
        return command;
    }

    public static string Text(DateTime time) => time.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
    public static DateTime Time(SqliteDataReader r, int column) => DateTime.ParseExact(r.GetString(column), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
    public static DateTime? TimeOrNull(SqliteDataReader r, int column) => r.IsDBNull(column) ? null : Time(r, column);

    public void Dispose() => _db.Dispose();
}
