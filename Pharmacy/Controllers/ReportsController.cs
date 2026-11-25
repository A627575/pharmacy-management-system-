namespace Pharmacy.Controllers
{
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.FINANCE)]
	public class ReportsController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public ReportsController(PharmacyDbContext context)
		{
			_context = context;
		}

		private static (DateTime From, DateTime To) Range(DateTime? from, DateTime? to)
		{
			var f = (from ?? DateTime.Today.AddDays(-29)).Date;
			var t = (to ?? DateTime.Today).Date.AddDays(1);
			return (f, t);
		}

		// GET api/Reports/sales?from=&to=&groupBy=day|month
		[HttpGet("sales")]
		public async Task<IActionResult> Sales([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string groupBy = "day")
		{
			var (f, t) = Range(from, to);
			var orders = await _context.Orders.AsNoTracking()
				.Where(o => o.IsWalkIn && o.Status == OrderStatus.Delivered && o.CreatedAt >= f && o.CreatedAt < t)
				.Select(o => new { o.CreatedAt, o.Subtotal, o.DiscountAmount, o.TaxAmount, o.TotalAmount, o.AmountPaid })
				.ToListAsync();
			var returns = await _context.SaleReturns.AsNoTracking()
				.Where(r => r.At >= f && r.At < t)
				.Select(r => new { r.At, r.RefundAmount }).ToListAsync();

			string Key(DateTime d) => groupBy == "month" ? d.ToString("yyyy-MM") : d.ToString("yyyy-MM-dd");

			var keys = orders.Select(o => Key(o.CreatedAt)).Concat(returns.Select(r => Key(r.At))).Distinct().OrderBy(k => k).ToList();
			var rows = keys.Select(k =>
			{
				var os = orders.Where(o => Key(o.CreatedAt) == k).ToList();
				var rs = returns.Where(r => Key(r.At) == k).Sum(r => r.RefundAmount);
				var total = os.Sum(o => o.TotalAmount);
				return new
				{
					Period = k,
					Bills = os.Count,
					Subtotal = os.Sum(o => o.Subtotal > 0 ? o.Subtotal : o.TotalAmount),
					Discount = os.Sum(o => o.DiscountAmount),
					Tax = os.Sum(o => o.TaxAmount),
					Total = total,
					Returns = rs,
					Net = total - rs
				};
			}).ToList();

			return Ok(new
			{
				From = f,
				To = t.AddDays(-1),
				Rows = rows,
				Totals = new
				{
					Bills = rows.Sum(r => r.Bills),
					Subtotal = rows.Sum(r => r.Subtotal),
					Discount = rows.Sum(r => r.Discount),
					Tax = rows.Sum(r => r.Tax),
					Total = rows.Sum(r => r.Total),
					Returns = rows.Sum(r => r.Returns),
					Net = rows.Sum(r => r.Net)
				}
			});
		}

		// GET api/Reports/profit?from=&to=
		[HttpGet("profit")]
		public async Task<IActionResult> Profit([FromQuery] DateTime? from, [FromQuery] DateTime? to)
		{
			var (f, t) = Range(from, to);

			var orders = await _context.Orders.AsNoTracking()
				.Where(o => o.IsWalkIn && o.Status == OrderStatus.Delivered && o.CreatedAt >= f && o.CreatedAt < t)
				.Select(o => new { o.TotalAmount, o.TaxAmount })
				.ToListAsync();
			var sales = orders.Sum(o => o.TotalAmount);
			var tax = orders.Sum(o => o.TaxAmount);

			var refunds = await _context.SaleReturns.AsNoTracking()
				.Where(r => r.At >= f && r.At < t).SumAsync(r => (decimal?)r.RefundAmount) ?? 0m;

			// cost of what was really sold (returned units that went back to the shelf are not counted)
			var allocs = await _context.OrderItemBatches.AsNoTracking()
				.Where(a => a.OrderItem.Order.IsWalkIn && a.OrderItem.Order.Status == OrderStatus.Delivered
					&& a.OrderItem.Order.CreatedAt >= f && a.OrderItem.Order.CreatedAt < t)
				.Select(a => new { a.Quantity, a.ReturnedQuantity, Cost = a.Batch.CostPrice })
				.ToListAsync();
			var cogs = allocs.Sum(a => (a.Quantity - a.ReturnedQuantity) * a.Cost);

			var expenses = await _context.Expenses.AsNoTracking()
				.Where(e => e.At >= f && e.At < t).SumAsync(e => (decimal?)e.Amount) ?? 0m;

			var netSales = sales - tax - refunds;
			var gross = netSales - cogs;
			return Ok(new
			{
				From = f,
				To = t.AddDays(-1),
				Sales = sales,
				Tax = tax,
				Refunds = refunds,
				NetSales = netSales,
				CostOfGoods = cogs,
				GrossProfit = gross,
				Expenses = expenses,
				NetProfit = gross - expenses
			});
		}

		// GET api/Reports/top-medicines?from=&to=
		[HttpGet("top-medicines")]
		public async Task<IActionResult> Top([FromQuery] DateTime? from, [FromQuery] DateTime? to)
		{
			var (f, t) = Range(from, to);
			var items = await _context.OrderItems.AsNoTracking()
				.Where(i => i.Order.IsWalkIn && i.Order.Status == OrderStatus.Delivered && i.Order.CreatedAt >= f && i.Order.CreatedAt < t)
				.Select(i => new { i.MedicineName, i.Quantity, i.ReturnedQuantity, i.UnitPrice })
				.ToListAsync();
			var rows = items.GroupBy(i => i.MedicineName)
				.Select(g => new
				{
					Medicine = g.Key,
					Quantity = g.Sum(i => i.Quantity - i.ReturnedQuantity),
					Revenue = g.Sum(i => (i.Quantity - i.ReturnedQuantity) * i.UnitPrice)
				})
				.OrderByDescending(r => r.Quantity).Take(20).ToList();
			return Ok(rows);
		}

		// GET api/Reports/stock-value
		[HttpGet("stock-value")]
		public async Task<IActionResult> StockValue()
		{
			var today = DateTime.Today;
			var batches = await _context.Batches.AsNoTracking().Include(b => b.Medicine)
				.Where(b => b.QuantityRemaining > 0).ToListAsync();
			var rows = batches.GroupBy(b => b.Medicine.Name).Select(g => new
			{
				Medicine = g.Key,
				Quantity = g.Sum(b => b.QuantityRemaining),
				CostValue = g.Sum(b => b.QuantityRemaining * b.CostPrice),
				RetailValue = g.Sum(b => b.QuantityRemaining * b.SalePrice),
				ExpiredQuantity = g.Where(b => b.ExpiryDate < today).Sum(b => b.QuantityRemaining)
			}).OrderBy(r => r.Medicine).ToList();
			return Ok(new
			{
				Rows = rows,
				TotalCost = rows.Sum(r => r.CostValue),
				TotalRetail = rows.Sum(r => r.RetailValue),
				ExpiredCost = batches.Where(b => b.ExpiryDate < today).Sum(b => b.QuantityRemaining * b.CostPrice)
			});
		}

		// GET api/Reports/low-stock : same list as the Stock screen, for accountants too
		[HttpGet("low-stock")]
		public async Task<IActionResult> LowStock()
		{
			var limit = (await _context.GetSettingsAsync()).LowStockThreshold;
			var today = DateTime.Today;
			var medicines = await _context.medicines.AsNoTracking().ToListAsync();
			var batches = await _context.Batches.AsNoTracking().Where(b => b.QuantityRemaining > 0 && b.ExpiryDate >= today).ToListAsync();
			var rows = medicines.Select(m =>
			{
				var mine = batches.Where(b => b.MedicineId == m.Id).ToList();
				return new StockItemDto
				{
					MedicineId = m.Id,
					MedicineName = m.Name,
					AvailableQuantity = mine.Sum(b => b.QuantityRemaining),
					NearestExpiry = mine.Count > 0 ? mine.Min(b => b.ExpiryDate) : (DateTime?)null
				};
			}).Where(r => r.AvailableQuantity <= limit && !r.MedicineName.EndsWith(" (loose)")).OrderBy(r => r.AvailableQuantity).ThenBy(r => r.MedicineName).ToList();
			return Ok(rows);
		}

		// GET api/Reports/expiry?days=90 : expired batches and batches expiring soon
		// GET api/Reports/rx-register?from=&to= : every prescription-only medicine sold at the counter
		// (date, bill, customer, doctor/note, quantity, staff). Kept for inspections and for your own safety.
		[HttpGet("rx-register")]
		public async Task<IActionResult> RxRegister([FromQuery] DateTime? from, [FromQuery] DateTime? to)
		{
			var (f, t) = Range(from, to);
			var rows = await _context.OrderItems.AsNoTracking()
				.Where(i => i.Medicine.RequiresPrescription && i.Order.IsWalkIn
					&& i.Order.Status != OrderStatus.Cancelled
					&& i.Order.CreatedAt >= f && i.Order.CreatedAt < t)
				.OrderByDescending(i => i.Order.CreatedAt)
				.Select(i => new
				{
					At = i.Order.CreatedAt,
					BillNo = i.Order.OrderNo,
					Customer = i.Order.CustomerName,
					Phone = i.Order.Phone,
					Medicine = i.MedicineName,
					Quantity = i.Quantity - i.ReturnedQuantity,
					Note = i.Order.PrescriptionNote,
					Staff = i.Order.User.UserName
				})
				.ToListAsync();
			return Ok(rows);
		}

		[HttpGet("expiry")]
		public async Task<IActionResult> Expiry([FromQuery] int? days)
		{
			var d = days ?? (await _context.GetSettingsAsync()).ExpiryAlertDays;
			var limit = DateTime.Today.AddDays(d);
			var batches = await _context.Batches.AsNoTracking().Include(b => b.Medicine)
				.Where(b => b.QuantityRemaining > 0 && b.ExpiryDate <= limit)
				.OrderBy(b => b.ExpiryDate).ToListAsync();
			return Ok(batches.Select(b => new BatchDto
			{
				BatchId = b.Id,
				MedicineId = b.MedicineId,
				MedicineName = b.Medicine.Name,
				BatchNo = b.BatchNo,
				ExpiryDate = b.ExpiryDate,
				DaysToExpiry = (int)(b.ExpiryDate.Date - DateTime.Today).TotalDays,
				QuantityRemaining = b.QuantityRemaining,
				CostPrice = b.CostPrice,
				SalePrice = b.SalePrice
			}));
		}
	}
}
