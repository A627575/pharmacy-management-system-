namespace Pharmacy.Models
{
	// Who did what and when (void sale, price change, new staff, ...).
	public class AuditLog
	{
		public int Id { get; set; }
		public DateTime At { get; set; }

		[MaxLength(100)]
		public string UserName { get; set; } = string.Empty;

		[MaxLength(100)]
		public string Action { get; set; } = string.Empty;

		[MaxLength(500)]
		public string Details { get; set; } = string.Empty;
	}

	public static class AuditExtensions
	{
		public static async Task AuditAsync(this PharmacyDbContext context, string? userName, string action, string details)
		{
			if (details.Length > 500) details = details.Substring(0, 500);
			context.AuditLogs.Add(new AuditLog
			{
				At = DateTime.Now,
				UserName = string.IsNullOrEmpty(userName) ? "system" : userName,
				Action = action,
				Details = details
			});
			await context.SaveChangesAsync();
		}
	}
}
