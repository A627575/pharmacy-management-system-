namespace Pharmacy.Controllers
{
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.FINANCE)]
	public class ExpensesController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public ExpensesController(PharmacyDbContext context)
		{
			_context = context;
		}

		[HttpGet]
		public async Task<IActionResult> GetAll([FromQuery] DateTime? from, [FromQuery] DateTime? to)
		{
			var q = _context.Expenses.AsNoTracking().AsQueryable();
			if (from.HasValue) q = q.Where(e => e.At >= from.Value.Date);
			if (to.HasValue) q = q.Where(e => e.At < to.Value.Date.AddDays(1));
			return Ok(await q.OrderByDescending(e => e.At).Take(500).ToListAsync());
		}

		[HttpPost]
		public async Task<IActionResult> Create([FromBody] ExpenseInput dto)
		{
			if (string.IsNullOrWhiteSpace(dto.Category)) return BadRequest("Category is required (rent, salary, electricity, ...).");
			var amount = Math.Round(dto.Amount, 2);
			if (amount <= 0) return BadRequest("Amount must be greater than 0.");
			var e = new Expense
			{
				At = dto.At ?? DateTime.Now,
				Category = dto.Category.Trim().Length > 100 ? dto.Category.Trim().Substring(0, 100) : dto.Category.Trim(),
				Amount = amount,
				PaymentMethod = new[] { "Cash", "Card", "BankTransfer" }.Contains(dto.PaymentMethod) ? dto.PaymentMethod! : "Cash",
				Note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim(),
				CreatedBy = User.Identity?.Name ?? "staff"
			};
			_context.Expenses.Add(e);
			await _context.SaveChangesAsync();
			await _context.AuditAsync(User.Identity?.Name, "Expense added", e.Category + " " + e.Amount);
			return Ok(e);
		}

		[HttpDelete("{id:int}")]
		[Authorize(Roles = StaticUserRoles.ADMIN)]
		public async Task<IActionResult> Delete(int id)
		{
			var e = await _context.Expenses.FindAsync(id);
			if (e == null) return NotFound("Expense not found.");
			_context.Expenses.Remove(e);
			await _context.SaveChangesAsync();
			await _context.AuditAsync(User.Identity?.Name, "Expense deleted", e.Category + " " + e.Amount);
			return Ok(new { message = "Expense deleted." });
		}
	}
}
