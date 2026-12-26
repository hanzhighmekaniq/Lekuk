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
        "ALTER TABLE task ADD COLUMN repeat TEXT;",
    ];

    private readonly SqliteConnection _db;

    /// <param name="path">":memory:" untuk pengujian.</param>
    /// <param name="rescue">Menaruh cadangan terakhir di <paramref name="path"/> bila datanya rusak, dan menjawab benar bila ada.</param>
    /// <param name="patience">Berapa kali dicoba bila berkasnya sedang dipakai program lain.</param>
    public Store(string path, Func<bool>? rescue = null, int patience = 6)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (path != ":memory:") Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                try { _db = Open(path); }
                catch (SqliteException ex) when (IsBroken(ex))
                {
                    SetAside(path);
                    IsRescued = rescue?.Invoke() == true;
                    IsReset = !IsRescued;
                    _db = Open(path);
                }
                return;
            }
            // Terkunci, disk penuh, atau tidak boleh ditulis: HanzDeck tetap terbuka, dan datanya di disk tidak disentuh.
            catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
            {
                if (attempt < patience) { Thread.Sleep(60 * attempt); continue; }
                (IsTemporary, IsRescued, IsReset) = (true, false, false);
                _db = Open(":memory:");
                return;
            }
        }
    }

    /// <summary>Datanya tidak bisa dibuka, jadi yang ditulis sekarang hanya ada sampai HanzDeck ditutup.</summary>
    public bool IsTemporary { get; }
    /// <summary>Datanya rusak dan sudah diganti dengan cadangan terakhir.</summary>
    public bool IsRescued { get; }
    /// <summary>Datanya rusak dan tidak ada cadangan yang bisa dipakai, jadi dimulai dari kosong.</summary>
    public bool IsReset { get; }
    /// <summary>Perubahan tidak bisa disimpan, misalnya karena disknya penuh.</summary>
    public event Action? Failed;

    private static bool IsBroken(SqliteException ex) => ex.SqliteErrorCode is 11 or 26; // rusak atau bukan basis data

    /// <summary>Berkas log milik data lama tidak boleh tertinggal di sebelah data yang baru.</summary>
    private static readonly string[] Parts = ["-wal", "-shm", ""];

    private static void SetAside(string path)
    {
        foreach (string part in Parts) if (File.Exists(path + part)) File.Move(path + part, path + ".rusak" + part, true);
    }

    internal static void Remove(string path)
    {
        foreach (string part in Parts) File.Delete(path + part);
    }

    /// <summary>Menyalin isi yang sudah tersimpan ke berkas lain, juga selagi dipakai, lalu memastikan salinannya utuh.</summary>
    /// <returns>Salah bila datanya sudah rusak.</returns>
    internal static bool Copy(string from, string to)
    {
        Remove(to);
        try
        {
            using var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = from, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
            using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = to, Pooling = false }.ToString());
            source.Open();
            target.Open();
            source.BackupDatabase(target);
            using var check = target.CreateCommand();
            check.CommandText = "PRAGMA journal_mode=DELETE;"; // tanpa WAL, seluruh isinya ada di satu berkas
            check.ExecuteScalar();
            check.CommandText = "PRAGMA quick_check;";
            return check.ExecuteScalar() as string == "ok";
        }
        catch (SqliteException ex) when (IsBroken(ex)) { return false; }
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
        return Written(command.ExecuteNonQuery);
    }

    private T Written<T>(Func<T> write)
    {
        try { return write(); }
        catch (SqliteException) { Failed?.Invoke(); throw; }
    }

    public long Insert(string sql, params (string Name, object? Value)[] values)
    {
        using var command = Command(sql + "; SELECT last_insert_rowid();", values);
        return Written(() => (long)command.ExecuteScalar()!);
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
