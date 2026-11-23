namespace Pharmacy.Controllers
{
	// Sending bad / expired stock back to the supplier (the supplier credits us the cost).
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM)]
	public class SupplierReturnsController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public SupplierReturnsController(PharmacyDbContext context)
		{
			_context = context;
		}

		[HttpGet]
		public async Task<IActionResult> GetAll()
		{
			var list = await _context.SupplierReturns.AsNoTracking()
				.Include(r => r.Supplier).Include(r => r.Items)
				.OrderByDescending(r => r.At).Take(300).ToListAsync();
			return Ok(list.Select(r => new
			{
				r.Id,
				r.ReturnNo,
				r.SupplierId,
				SupplierName = r.Supplier.Name,
				r.At,
				r.Reason,
				r.TotalCredit,
				r.CreatedBy,
				Items = r.Items.Select(i => new { i.MedicineName, i.BatchNo, i.Quantity, i.CostPrice, i.Amount })
			}));
		}

		[HttpPost]
		public async Task<IActionResult> Create([FromBody] SupplierReturnInput dto)
		{
			var supplier = await _context.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == dto.SupplierId);
			if (supplier == null) return BadRequest("Supplier not found.");
			var lines = (dto.Items ?? new()).Where(i => i.Quantity > 0)
				.GroupBy(i => i.BatchId).Select(g => new SupplierReturnLineInput { BatchId = g.Key, Quantity = g.Sum(x => x.Quantity) }).ToList();
			if (lines.Count == 0) return BadRequest("Choose at least one batch and quantity.");

			var ids = lines.Select(l => l.BatchId).ToList();
			var batches = await _context.Batches.AsNoTracking().Include(b => b.Medicine).Include(b => b.GoodsReceipt)
				.Where(b => ids.Contains(b.Id)).ToListAsync();
			if (batches.Count != ids.Count) return BadRequest("A batch was not found.");
			if (batches.Any(b => b.GoodsReceipt.SupplierId != dto.SupplierId))
				return BadRequest("A selected batch was not bought from this supplier.");

			var user = User.Identity?.Name ?? "staff";
			await using var tx = await _context.Database.BeginTransactionAsync();

			var ret = new SupplierReturn
			{
				SupplierId = dto.SupplierId,
				At = DateTime.Now,
				Reason = string.IsNullOrWhiteSpace(dto.Reason) ? null : (dto.Reason.Trim().Length > 300 ? dto.Reason.Trim().Substring(0, 300) : dto.Reason.Trim()),
				CreatedBy = user
			};

			foreach (var l in lines)
			{
				var b = batches.First(x => x.Id == l.BatchId);
				var batchId = b.Id;
				var qty = l.Quantity;
				var rows = await _context.Batches
					.Where(x => x.Id == batchId && x.QuantityRemaining >= qty)
					.ExecuteUpdateAsync(s => s.SetProperty(x => x.QuantityRemaining, x => x.QuantityRemaining - qty));
				if (rows == 0)
				{
					await tx.RollbackAsync();
					return Conflict(b.Medicine.Name + " batch " + b.BatchNo + ": not enough stock to return " + qty + ".");
				}
				ret.Items.Add(new SupplierReturnItem
				{
					BatchId = b.Id,
					MedicineId = b.MedicineId,
					MedicineName = b.Medicine.Name,
					BatchNo = b.BatchNo,
					Quantity = qty,
					CostPrice = b.CostPrice,
					Amount = b.CostPrice * qty
				});
			}
			ret.TotalCredit = ret.Items.Sum(i => i.Amount);

			_context.SupplierReturns.Add(ret);
			await _context.SaveChangesAsync();
			ret.ReturnNo = "SRT-" + ret.Id.ToString("D6");
			foreach (var i in ret.Items)
				_context.LogStock(i.MedicineId, i.MedicineName, i.BatchId, i.BatchNo, "SupplierReturn", -i.Quantity, ret.ReturnNo, ret.Reason, user);
			await _context.SaveChangesAsync();
			await tx.CommitAsync();

			await _context.AuditAsync(user, "Supplier return", ret.ReturnNo + " to " + supplier.Name + ", credit " + ret.TotalCredit);
			return Ok(new { ret.Id, ret.ReturnNo, ret.TotalCredit, message = "Return to supplier saved." });
		}
	}
}
