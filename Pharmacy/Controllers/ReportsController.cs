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
				.Where(o => o.Status == OrderStatus.Delivered && o.CreatedAt >= f && o.CreatedAt < t)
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
				.Where(o => o.Status == OrderStatus.Delivered && o.CreatedAt >= f && o.CreatedAt < t)
				.Select(o => new { o.TotalAmount, o.TaxAmount })
				.ToListAsync();
			var sales = orders.Sum(o => o.TotalAmount);
			var tax = orders.Sum(o => o.TaxAmount);

			var refunds = await _context.SaleReturns.AsNoTracking()
				.Where(r => r.At >= f && r.At < t).SumAsync(r => (decimal?)r.RefundAmount) ?? 0m;

			// cost of what was really sold (returned units that went back to the shelf are not counted)
			var allocs = await _context.OrderItemBatches.AsNoTracking()
				.Where(a => a.OrderItem.Order.Status == OrderStatus.Delivered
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
				.Where(i => i.Order.Status == OrderStatus.Delivered && i.Order.CreatedAt >= f && i.Order.CreatedAt < t)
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

		// GET api/Reports/profit-by-medicine?from=&to=&by=medicine|company
		// profit of each medicine (or each company) = what was really sold minus what it cost us
		[HttpGet("profit-by-medicine")]
		public async Task<IActionResult> ProfitByMedicine([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string by = "medicine")
		{
			var (f, t) = Range(from, to);

			var items = await _context.OrderItems.AsNoTracking()
				.Where(i => i.Order.Status == OrderStatus.Delivered && i.Order.CreatedAt >= f && i.Order.CreatedAt < t)
				.Select(i => new
				{
					i.Id,
					i.MedicineName,
					Company = i.Medicine.Manufacturer != null ? i.Medicine.Manufacturer.Name : "No company",
					i.Quantity,
					i.ReturnedQuantity,
					i.UnitPrice
				})
				.ToListAsync();

			// cost per sale line, from the batches the units were taken from
			var costs = await _context.OrderItemBatches.AsNoTracking()
				.Where(a => a.OrderItem.Order.Status == OrderStatus.Delivered
					&& a.OrderItem.Order.CreatedAt >= f && a.OrderItem.Order.CreatedAt < t)
				.Select(a => new { a.OrderItemId, a.Quantity, a.ReturnedQuantity, Cost = a.Batch.CostPrice })
				.ToListAsync();
			var costByItem = costs.GroupBy(c => c.OrderItemId)
				.ToDictionary(g => g.Key, g => g.Sum(c => (c.Quantity - c.ReturnedQuantity) * c.Cost));

			var byCompany = string.Equals(by, "company", StringComparison.OrdinalIgnoreCase);
			var rows = items
				.GroupBy(i => byCompany ? i.Company : i.MedicineName)
				.Select(g =>
				{
					var qty = g.Sum(i => i.Quantity - i.ReturnedQuantity);
					var revenue = g.Sum(i => (i.Quantity - i.ReturnedQuantity) * i.UnitPrice);
					var cost = g.Sum(i => costByItem.TryGetValue(i.Id, out var c) ? c : 0m);
					return new
					{
						Name = g.Key,
						Quantity = qty,
						Revenue = revenue,
						Cost = cost,
						Profit = revenue - cost,
						MarginPercent = revenue > 0 ? Math.Round((revenue - cost) / revenue * 100m, 1) : 0m
					};
				})
				.Where(r => r.Quantity > 0)
				.OrderByDescending(r => r.Profit)
				.ToList();
			return Ok(rows);
		}

		// GET api/Reports/slow-stock?days=60
		// medicines that are on the shelf but have not sold for N days (money lying idle)
		[HttpGet("slow-stock")]
		public async Task<IActionResult> SlowStock([FromQuery] int days = 60)
		{
			if (days < 7) days = 7;
			if (days > 730) days = 730;
			var since = DateTime.Today.AddDays(-days);

			var inStock = await _context.Batches.AsNoTracking().Include(b => b.Medicine)
				.Where(b => b.QuantityRemaining > 0)
				.ToListAsync();

			var soldIds = await _context.OrderItems.AsNoTracking()
				.Where(i => i.Order.Status == OrderStatus.Delivered && i.Order.CreatedAt >= since)
				.Select(i => i.MedicineId).Distinct().ToListAsync();
			var sold = new HashSet<int>(soldIds);

			var lastSale = await _context.OrderItems.AsNoTracking()
				.Where(i => i.Order.Status == OrderStatus.Delivered)
				.GroupBy(i => i.MedicineId)
				.Select(g => new { MedicineId = g.Key, At = g.Max(i => i.Order.CreatedAt) })
				.ToListAsync();
			var lastSaleById = lastSale.ToDictionary(x => x.MedicineId, x => x.At);

			var rows = inStock
				.Where(b => !sold.Contains(b.MedicineId))
				.GroupBy(b => new { b.MedicineId, b.Medicine.Name })
				.Select(g => new
				{
					Medicine = g.Key.Name,
					Quantity = g.Sum(b => b.QuantityRemaining),
					CostValue = g.Sum(b => b.QuantityRemaining * b.CostPrice),
					NearestExpiry = g.Min(b => b.ExpiryDate),
					LastSold = lastSaleById.TryGetValue(g.Key.MedicineId, out var at) ? (DateTime?)at : null
				})
				.OrderByDescending(r => r.CostValue)
				.ToList();
			return Ok(new { Days = days, Rows = rows, TotalCost = rows.Sum(r => r.CostValue) });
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
				.Where(i => i.Medicine.RequiresPrescription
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
