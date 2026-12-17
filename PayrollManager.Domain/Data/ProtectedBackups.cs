using Microsoft.Data.Sqlite;
using System.Security.Cryptography;

namespace PayrollManager.Domain.Data;

/// <summary>Windows profile-bound snapshots. Recovery never overwrites a live database.</summary>
public static class ProtectedBackups
{
    private static readonly byte[] Purpose = "PayrollManager.Backup.v1"u8.ToArray();

    public static string Create(string label)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var snapshot = DbPaths.CreateBackup(label) ?? throw new IOException("No payroll database found.");
        var target = snapshot + ".dpapi";
        try
        {
            var data = File.ReadAllBytes(snapshot);
            try
            {
                var encrypted = ProtectedData.Protect(data, Purpose, DataProtectionScope.CurrentUser);
                using var output = new FileStream(target + ".tmp", FileMode.CreateNew, FileAccess.Write);
                output.Write(encrypted);
                output.Flush(true);
            }
            finally { CryptographicOperations.ZeroMemory(data); }
            File.Move(target + ".tmp", target);
            return target;
        }
        finally { File.Delete(snapshot); }
    }

    public static void EnsureDaily()
    {
        var pattern = $"payroll-{DateTime.UtcNow:yyyyMMdd}-*-daily.db.dpapi";
        if (!Directory.EnumerateFiles(DbPaths.GetBackupDirectory(), pattern).Any())
            Create("daily");
    }

    public static string RecoverCopy(string fileName)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName) ||
            fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            !fileName.StartsWith("payroll-", StringComparison.Ordinal) ||
            !fileName.EndsWith(".db.dpapi", StringComparison.Ordinal))
            throw new ArgumentException("Select an encrypted payroll backup.");

        var path = Path.Combine(DbPaths.GetBackupDirectory(), fileName);
        var data = ProtectedData.Unprotect(File.ReadAllBytes(path), Purpose, DataProtectionScope.CurrentUser);
        var folder = Path.Combine(DbPaths.GetDataDirectory(), "Recovery", Guid.NewGuid().ToString("N"));
        var destination = Path.Combine(folder, "payroll.db");
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(destination, data);
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = destination, Mode = SqliteOpenMode.ReadOnly, Pooling = false
            }.ToString());
            db.Open();
            using var check = db.CreateCommand();
            check.CommandText = "PRAGMA integrity_check";
            if (check.ExecuteScalar() as string != "ok")
                throw new InvalidDataException("Recovered database failed its integrity check.");
            return destination;
        }
        catch
        {
            File.Delete(destination);
            throw;
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }
}
