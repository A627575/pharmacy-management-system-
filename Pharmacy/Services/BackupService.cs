namespace Pharmacy.Services
{
	// Database backup (.bak) helpers used by the Backup page and the daily automatic backup.
	public static class BackupHelper
	{
		// Folder where the .bak files are written. This folder is on the computer that runs SQL Server.
		// Set "Backup:Folder" in appsettings.json to change it, otherwise SQL Server's own backup folder is used.
		public static async Task<string> GetFolderAsync(PharmacyDbContext db, IConfiguration cfg)
		{
			var folder = cfg["Backup:Folder"];
			if (!string.IsNullOrWhiteSpace(folder))
			{
				try { Directory.CreateDirectory(folder); } catch { /* SQL Server may still be able to write there */ }
				return folder.Trim();
			}

			var rows = await db.Database
				.SqlQueryRaw<string>("SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(500)) AS [Value]")
				.ToListAsync();
			var path = rows.FirstOrDefault();
			if (string.IsNullOrWhiteSpace(path))
				throw new InvalidOperationException("Could not find the SQL Server backup folder. Set Backup:Folder in appsettings.json.");
			return path.Trim();
		}

		public static async Task<(string fullPath, string fileName)> RunAsync(PharmacyDbContext db, IConfiguration cfg)
		{
			var folder = await GetFolderAsync(db, cfg);
			var dbName = db.Database.GetDbConnection().Database;
			var safeName = new string(dbName.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray());
			var fileName = safeName + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".bak";
			var fullPath = Path.Combine(folder, fileName);

			db.Database.SetCommandTimeout(600);
			await db.Database.ExecuteSqlRawAsync(
				"BACKUP DATABASE [" + dbName.Replace("]", "]]") + "] TO DISK = {0} WITH INIT, CHECKSUM", fullPath);

			// optional second copy (for example a USB drive or a synced Google Drive folder)
			var copyTo = cfg["Backup:CopyTo"];
			if (!string.IsNullOrWhiteSpace(copyTo))
			{
				try
				{
					Directory.CreateDirectory(copyTo);
					File.Copy(fullPath, Path.Combine(copyTo, fileName), true);
				}
				catch { /* the main backup is already safe; the copy is a bonus */ }
			}

			return (fullPath, fileName);
		}

		// delete old automatic backups made by this app (only files named like <db>_yyyyMMdd_HHmmss.bak)
		public static void Cleanup(string folder, string dbName, int keepDays)
		{
			if (keepDays <= 0) return;
			try
			{
				var prefix = new string(dbName.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray()) + "_";
				foreach (var f in Directory.GetFiles(folder, prefix + "*.bak"))
				{
					if (File.GetCreationTime(f) < DateTime.Now.AddDays(-keepDays)) File.Delete(f);
				}
			}
			catch { /* not critical */ }
		}
	}

	public class BackupRow
	{
		public DateTime Finished { get; set; }
		public string Path { get; set; } = string.Empty;
		public long SizeBytes { get; set; }
	}

	// Takes a backup every day at Backup:DailyAt (default 23:00), keeps Backup:KeepDays days (default 14).
	public class DailyBackupService : BackgroundService
	{
		private readonly IServiceScopeFactory _scopes;
		private readonly IConfiguration _cfg;
		private readonly ILogger<DailyBackupService> _log;

		public DailyBackupService(IServiceScopeFactory scopes, IConfiguration cfg, ILogger<DailyBackupService> log)
		{
			_scopes = scopes;
			_cfg = cfg;
			_log = log;
		}

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			if (string.Equals(_cfg["Backup:Daily"], "false", StringComparison.OrdinalIgnoreCase)) return;

			var at = TimeSpan.Zero;
			if (!TimeSpan.TryParse(_cfg["Backup:DailyAt"] ?? "23:00", out at)) at = new TimeSpan(23, 0, 0);
			var keepDays = int.TryParse(_cfg["Backup:KeepDays"], out var k) ? k : 14;

			while (!stoppingToken.IsCancellationRequested)
			{
				var now = DateTime.Now;
				var next = now.Date + at;
				if (next <= now) next = next.AddDays(1);

				try { await Task.Delay(next - now, stoppingToken); }
				catch (OperationCanceledException) { break; }

				try
				{
					using var scope = _scopes.CreateScope();
					var db = scope.ServiceProvider.GetRequiredService<PharmacyDbContext>();
					var (path, name) = await BackupHelper.RunAsync(db, _cfg);
					BackupHelper.Cleanup(System.IO.Path.GetDirectoryName(path) ?? "", db.Database.GetDbConnection().Database, keepDays);
					await db.AuditAsync("system", "Automatic backup", name);
					await db.SaveChangesAsync(stoppingToken);
				}
				catch (Exception ex)
				{
					_log.LogError(ex, "Automatic backup failed");
				}
			}
		}
	}
}
