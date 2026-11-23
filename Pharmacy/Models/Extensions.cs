namespace Pharmacy.Models
{
	public static class ContextExtensions
	{
		// Adds one row to the stock movement history (call SaveChanges afterwards).
		public static void LogStock(this PharmacyDbContext context, int medicineId, string medicineName, int? batchId,
			string? batchNo, string type, int quantity, string? reference, string? note, string? user)
		{
			context.StockTransactions.Add(new StockTransaction
			{
				At = DateTime.Now,
				MedicineId = medicineId,
				MedicineName = medicineName.Length > 200 ? medicineName.Substring(0, 200) : medicineName,
				BatchId = batchId,
				BatchNo = batchNo,
				Type = type,
				Quantity = quantity,
				Reference = reference,
				Note = note != null && note.Length > 300 ? note.Substring(0, 300) : note,
				CreatedBy = string.IsNullOrEmpty(user) ? "system" : user
			});
		}

		// The single settings row (created with defaults the first time).
		public static async Task<PharmacySetting> GetSettingsAsync(this PharmacyDbContext context)
		{
			var settings = await context.PharmacySettings.FirstOrDefaultAsync();
			if (settings == null)
			{
				settings = new PharmacySetting();
				context.PharmacySettings.Add(settings);
				await context.SaveChangesAsync();
			}
			return settings;
		}
	}
}
