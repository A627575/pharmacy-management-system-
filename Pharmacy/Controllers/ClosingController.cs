namespace Pharmacy.Controllers
{
	// End of day: how much cash should be in the drawer, and what was really counted.
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.MONEY)]
	public class ClosingController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public ClosingController(PharmacyDbContext context)
		{
			_context = context;
		}

		private async Task<DailyClosing> CalculateAsync(DateTime date)
		{
			var from = date.Date;
			var to = from.AddDays(1);

			var orders = await _context.Orders.AsNoTracking().Include(o => o.Payments)
				.Where(o => o.IsWalkIn && o.Status == OrderStatus.Delivered && o.CreatedAt >= from && o.CreatedAt < to)
				.ToListAsync();

			decimal cash = 0, card = 0, bank = 0, credit = 0;
			foreach (var o in orders)
			{
				if (o.Payments.Count > 0)
				{
					cash += o.Payments.Where(p => p.Method == "Cash").Sum(p => p.Amount);
					card += o.Payments.Where(p => p.Method == "Card").Sum(p => p.Amount);
					bank += o.Payments.Where(p => p.Method == "BankTransfer").Sum(p => p.Amount);
					credit += o.TotalAmount - o.AmountPaid;
				}
				else
				{
					// bills made before split payments existed
					if (o.PaymentMethod == "Card") card += o.TotalAmount; else cash += o.TotalAmount;
				}
			}

			var custCash = -(await _context.CustomerLedgerEntries.AsNoTracking()
				.Where(e => e.Type == "Payment" && e.PaymentMethod == "Cash" && e.At >= from && e.At < to)
				.SumAsync(e => (decimal?)e.Amount) ?? 0m);
			var refunds = await _context.SaleReturns.AsNoTracking()
				.Where(r => r.At >= from && r.At < to).SumAsync(r => (decimal?)r.CashRefund) ?? 0m;
			var supp = await _context.SupplierPayments.AsNoTracking()
				.Where(p => p.Method == "Cash" && p.At >= from && p.At < to).SumAsync(p => (decimal?)p.Amount) ?? 0m;
			var exp = await _context.Expenses.AsNoTracking()
				.Where(e => e.PaymentMethod == "Cash" && e.At >= from && e.At < to).SumAsync(e => (decimal?)e.Amount) ?? 0m;

			return new DailyClosing
			{
				Date = from,
				Bills = orders.Count,
				TotalSales = orders.Sum(o => o.TotalAmount),
				CashSales = cash,
				CardSales = card,
				BankSales = bank,
				CreditSales = credit,
				CustomerPaymentsCash = custCash,
				CashRefunds = refunds,
				SupplierPaymentsCash = supp,
				ExpensesCash = exp,
				ExpectedCash = cash + custCash - refunds - supp - exp
			};
		}

		// GET api/Closing/summary?date=2026-11-24
		[HttpGet("summary")]
		public async Task<IActionResult> Summary([FromQuery] DateTime? date)
		{
			var d = (date ?? DateTime.Today).Date;
			var existing = await _context.DailyClosings.AsNoTracking().FirstOrDefaultAsync(c => c.Date == d);
			var calc = await CalculateAsync(d);

			// the same day split by the staff member who made the bills (so each cashier's drawer can be checked)
			var dayOrders = await _context.Orders.AsNoTracking().Include(o => o.Payments).Include(o => o.User)
				.Where(o => o.IsWalkIn && o.Status == OrderStatus.Delivered && o.CreatedAt >= d && o.CreatedAt < d.AddDays(1))
				.ToListAsync();
			var byCashier = dayOrders
				.GroupBy(o => o.User != null && !string.IsNullOrEmpty(o.User.UserName) ? o.User.UserName! : "staff")
				.Select(g => new
				{
					Cashier = g.Key,
					Bills = g.Count(),
					TotalSales = g.Sum(o => o.TotalAmount),
					Cash = g.Sum(o => o.Payments.Count > 0 ? o.Payments.Where(p => p.Method == "Cash").Sum(p => p.Amount) : (o.PaymentMethod == "Card" ? 0m : o.TotalAmount)),
					Card = g.Sum(o => o.Payments.Count > 0 ? o.Payments.Where(p => p.Method == "Card").Sum(p => p.Amount) : (o.PaymentMethod == "Card" ? o.TotalAmount : 0m)),
					Bank = g.Sum(o => o.Payments.Where(p => p.Method == "BankTransfer").Sum(p => p.Amount)),
					Credit = g.Sum(o => o.Payments.Count > 0 ? o.TotalAmount - o.AmountPaid : 0m)
				})
				.OrderByDescending(x => x.TotalSales).ToList();

			return Ok(new { Calculated = calc, Closed = existing, ByCashier = byCashier });
		}

		// POST api/Closing : save the day (once per date)
		[HttpPost]
		public async Task<IActionResult> Close([FromBody] ClosingInput dto)
		{
			var d = dto.Date.Date;
			if (d > DateTime.Today) return BadRequest("You cannot close a future date.");
			if (dto.CountedCash < 0) return BadRequest("Counted cash cannot be negative.");
			if (await _context.DailyClosings.AnyAsync(c => c.Date == d))
				return Conflict("This day is already closed.");

			var c = await CalculateAsync(d);
			c.CountedCash = Math.Round(dto.CountedCash, 2);
			c.Difference = c.CountedCash - c.ExpectedCash;
			c.Note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim();
			c.ClosedBy = User.Identity?.Name ?? "staff";
			c.ClosedAt = DateTime.Now;
			_context.DailyClosings.Add(c);
			await _context.SaveChangesAsync();
			await _context.AuditAsync(User.Identity?.Name, "Day closed", d.ToString("yyyy-MM-dd") + ", expected " + c.ExpectedCash + ", counted " + c.CountedCash + ", difference " + c.Difference);
			return Ok(c);
		}

		// GET api/Closing : past closings
		[HttpGet]
		public async Task<IActionResult> History()
		{
			return Ok(await _context.DailyClosings.AsNoTracking().OrderByDescending(c => c.Date).Take(90).ToListAsync());
		}
	}
}
