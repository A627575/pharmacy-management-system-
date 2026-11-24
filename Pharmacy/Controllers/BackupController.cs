using Pharmacy.Services;

namespace Pharmacy.Controllers
{
	// Database backup for the Admin: take a backup now and see the recent ones.
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.ADMIN)]
	public class BackupController : ControllerBase
	{
		private readonly PharmacyDbContext _context;
		private readonly IConfiguration _cfg;

		public BackupController(PharmacyDbContext context, IConfiguration cfg)
		{
			_context = context;
			_cfg = cfg;
		}

		// GET api/Backup : recent backups of this database (from SQL Server's own backup history)
		[HttpGet]
		public async Task<IActionResult> List()
		{
			string folder = "";
			try { folder = await BackupHelper.GetFolderAsync(_context, _cfg); } catch { /* shown as empty */ }

			var items = new List<object>();
			try
			{
				var rows = await _context.Database.SqlQueryRaw<BackupRow>(
					"SELECT TOP 20 bs.backup_finish_date AS Finished, bmf.physical_device_name AS [Path], " +
					"CAST(bs.backup_size AS bigint) AS SizeBytes " +
					"FROM msdb.dbo.backupset bs JOIN msdb.dbo.backupmediafamily bmf ON bs.media_set_id = bmf.media_set_id " +
					"WHERE bs.database_name = DB_NAME() AND bs.type = 'D' ORDER BY bs.backup_finish_date DESC").ToListAsync();
				foreach (var r in rows)
					items.Add(new { finished = r.Finished, path = r.Path, sizeMb = Math.Round(r.SizeBytes / 1048576.0, 2) });
			}
			catch { /* no permission on msdb: the list stays empty, backing up still works */ }

			return Ok(new
			{
				folder,
				daily = !string.Equals(_cfg["Backup:Daily"], "false", StringComparison.OrdinalIgnoreCase),
				dailyAt = _cfg["Backup:DailyAt"] ?? "23:00",
				items
			});
		}

		// POST api/Backup : take a backup now
		[HttpPost]
		public async Task<IActionResult> Run()
		{
			try
			{
				var (path, name) = await BackupHelper.RunAsync(_context, _cfg);
				await _context.AuditAsync(User.Identity?.Name, "Backup taken", name);
				return Ok(new { fileName = name, path });
			}
			catch (Exception ex)
			{
				var msg = ex.GetBaseException().Message;
				return BadRequest("Backup failed: " + msg);
			}
		}
	}
}
