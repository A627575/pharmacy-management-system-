namespace Pharmacy.Controllers
{
	// Numbers for the dashboard cards, calculated from the database.
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.STAFF)]
	public class DashboardController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public DashboardController(PharmacyDbContext context)
		{
			_context = context;
		}

		// GET api/Dashboard?lowStock=10&expiryDays=90
		[HttpGet]
		public async Task<IActionResult> Get([FromQuery] int? lowStockLimit, [FromQuery] int? expiryDaysLimit)
		{
			var settings = await _context.GetSettingsAsync();
			var lowStock = lowStockLimit ?? settings.LowStockThreshold;
			var expiryDays = expiryDaysLimit ?? settings.ExpiryAlertDays;
			var today = DateTime.Today;
			var tomorrow = today.AddDays(1);
			var weekStart = today.AddDays(-6);

			var recent = await _context.Orders.AsNoTracking()
				.Where(o => o.CreatedAt >= weekStart && o.CreatedAt < tomorrow && o.Status != OrderStatus.Cancelled)
				.Select(o => new { o.CreatedAt, o.TotalAmount })
				.ToListAsync();

			var todayRows = recent.Where(o => o.CreatedAt >= today).ToList();

			var trend = Enumerable.Range(0, 7)
				.Select(i => weekStart.AddDays(i))
				.Select(d => new
				{
					Date = d.ToString("yyyy-MM-dd"),
					Sales = recent.Where(o => o.CreatedAt.Date == d).Sum(o => o.TotalAmount),
					Bills = recent.Count(o => o.CreatedAt.Date == d)
				})
				.ToList();

			// sellable stock per medicine (expired batches do not count)
			var stock = await _context.Batches.AsNoTracking()
				.Where(b => b.QuantityRemaining > 0 && b.ExpiryDate >= today)
				.GroupBy(b => b.MedicineId)
				.Select(g => new { MedicineId = g.Key, Qty = g.Sum(x => x.QuantityRemaining) })
				.ToListAsync();
			var stockMap = stock.ToDictionary(x => x.MedicineId, x => x.Qty);

			var activeIds = await _context.medicines.AsNoTracking().Where(m => m.IsActive && !m.Name.EndsWith(" (loose)")).Select(m => m.Id).ToListAsync();
			var lowCount = activeIds.Count(id => (stockMap.TryGetValue(id, out var q) ? q : 0) <= lowStock);
			var outOfStock = activeIds.Count(id => !stockMap.ContainsKey(id));

			var limit = today.AddDays(expiryDays);
			var nearExpiry = await _context.Batches.AsNoTracking()
				.CountAsync(b => b.QuantityRemaining > 0 && b.ExpiryDate >= today && b.ExpiryDate <= limit);
			var expired = await _context.Batches.AsNoTracking()
				.CountAsync(b => b.QuantityRemaining > 0 && b.ExpiryDate < today);

			return Ok(new
			{
				TodaySales = todayRows.Sum(o => o.TotalAmount),
				TodayBills = todayRows.Count,
				LowStockItems = lowCount,
				OutOfStockItems = outOfStock,
				NearExpiryBatches = nearExpiry,
				ExpiredBatches = expired,
				MedicinesInCatalog = activeIds.Count,
				Last7Days = trend
			});
		}
	}
}
