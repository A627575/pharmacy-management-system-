namespace Pharmacy.Controllers
{
	// What we owe each supplier: purchases - payments - returns.
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM + "," + StaticUserRoles.ACCOUNTANT)]
	public class SupplierAccountsController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public SupplierAccountsController(PharmacyDbContext context)
		{
			_context = context;
		}

		[HttpGet]
		public async Task<IActionResult> Balances()
		{
			var suppliers = await _context.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToListAsync();
			var bought = await _context.GoodsReceipts.AsNoTracking().GroupBy(g => g.SupplierId).Select(g => new { g.Key, Sum = g.Sum(x => x.TotalCost) }).ToListAsync();
			var paid = await _context.SupplierPayments.AsNoTracking().GroupBy(g => g.SupplierId).Select(g => new { g.Key, Sum = g.Sum(x => x.Amount) }).ToListAsync();
			var returned = await _context.SupplierReturns.AsNoTracking().GroupBy(g => g.SupplierId).Select(g => new { g.Key, Sum = g.Sum(x => x.TotalCredit) }).ToListAsync();

			return Ok(suppliers.Select(s =>
			{
				var b = bought.FirstOrDefault(x => x.Key == s.Id)?.Sum ?? 0m;
				var p = paid.FirstOrDefault(x => x.Key == s.Id)?.Sum ?? 0m;
				var r = returned.FirstOrDefault(x => x.Key == s.Id)?.Sum ?? 0m;
				return new { SupplierId = s.Id, s.Name, s.Phone, Purchased = b, Paid = p, Returned = r, Balance = b - p - r };
			}));
		}

		[HttpGet("{id:int}/ledger")]
		public async Task<IActionResult> Ledger(int id)
		{
			var s = await _context.Suppliers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
			if (s == null) return NotFound("Supplier not found.");

			var rows = new List<(DateTime At, string Type, string Ref, decimal Amount)>();
			rows.AddRange((await _context.GoodsReceipts.AsNoTracking().Where(g => g.SupplierId == id).ToListAsync())
				.Select(g => (g.ReceivedDate, "Purchase", "GRN-" + g.Id + (string.IsNullOrEmpty(g.InvoiceNo) ? "" : " / " + g.InvoiceNo), g.TotalCost)));
			rows.AddRange((await _context.SupplierPayments.AsNoTracking().Where(g => g.SupplierId == id).ToListAsync())
				.Select(g => (g.At, "Payment", g.Method + (string.IsNullOrEmpty(g.Note) ? "" : " - " + g.Note), -g.Amount)));
			rows.AddRange((await _context.SupplierReturns.AsNoTracking().Where(g => g.SupplierId == id).ToListAsync())
				.Select(g => (g.At, "Return", g.ReturnNo, -g.TotalCredit)));

			decimal running = 0;
			var ledger = rows.OrderBy(r => r.At).Select(r =>
			{
				running += r.Amount;
				return new { r.At, r.Type, Reference = r.Ref, r.Amount, Balance = running };
			}).Reverse().ToList();

			return Ok(new { SupplierId = s.Id, s.Name, Balance = running, Ledger = ledger });
		}

		[HttpPost("{id:int}/payments")]
		[Authorize(Roles = StaticUserRoles.FINANCE)]
		public async Task<IActionResult> Pay(int id, [FromBody] SupplierPaymentInput dto)
		{
			var s = await _context.Suppliers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
			if (s == null) return NotFound("Supplier not found.");
			var amount = Math.Round(dto.Amount, 2);
			if (amount <= 0) return BadRequest("Enter an amount greater than 0.");
			var method = new[] { "Cash", "Card", "BankTransfer" }.Contains(dto.Method) ? dto.Method! : "Cash";

			_context.SupplierPayments.Add(new SupplierPayment
			{
				SupplierId = id,
				At = DateTime.Now,
				Amount = amount,
				Method = method,
				Note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim(),
				CreatedBy = User.Identity?.Name ?? "staff"
			});
			await _context.SaveChangesAsync();
			await _context.AuditAsync(User.Identity?.Name, "Supplier payment", s.Name + " paid " + amount + " (" + method + ")");
			return Ok(new { message = "Payment saved." });
		}
	}
}
