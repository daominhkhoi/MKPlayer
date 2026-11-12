using System.IO;
using System.Runtime.InteropServices;

namespace MKPlayer;

internal sealed partial class History
{
    /// <summary>Row count of every user table, read through a read-only connection (never upgrades or locks for write).</summary>
    public static Dictionary<string, long> TableCounts(string path)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        if (sqlite3_open_v2(path, out var db, 1, 0) != 0) { sqlite3_close(db); throw new IOException("Không mở được cơ sở dữ liệu để kiểm tra."); }
        try
        {
            var tables = new List<string>();
            Query(db, "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'", row =>
            {
                if (Marshal.PtrToStringUTF8(sqlite3_column_text(row, 0)) is { } name) tables.Add(name);
            });
            foreach (var table in tables)
                Query(db, $"SELECT count(*) FROM \"{table.Replace("\"", "\"\"")}\"", row => result[table] = sqlite3_column_int64(row, 0));
        }
        finally { sqlite3_close(db); }
        return result;
    }

    public bool IntegrityOk()
    {
        var ok = false;
        Run("PRAGMA integrity_check", row => ok = Marshal.PtrToStringUTF8(sqlite3_column_text(row, 0)) == "ok");
        return ok;
    }

    private static void Query(nint db, string sql, Action<nint> row)
    {
        if (sqlite3_prepare_v2(db, sql, -1, out var statement, 0) != 0) throw new IOException("Truy vấn kiểm tra thất bại.");
        try
        {
            int code;
            while ((code = sqlite3_step(statement)) == 100) row(statement);
            if (code != 101) throw new IOException($"SQLite ({code}) khi kiểm tra.");
        }
        finally { sqlite3_finalize(statement); }
    }
}
