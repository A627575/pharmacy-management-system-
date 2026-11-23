namespace Pharmacy.Controllers
{
	// Orders placed with suppliers. A Goods Receipt can be linked to one.
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM)]
	public class PurchaseOrdersController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public PurchaseOrdersController(PharmacyDbContext context)
		{
			_context = context;
		}

		private static object ToDto(PurchaseOrder p) => new
		{
			p.Id,
			p.PoNo,
			p.SupplierId,
			SupplierName = p.Supplier.Name,
			p.CreatedAt,
			p.CreatedBy,
			p.ExpectedDate,
			Status = p.Status.ToString(),
			p.Notes,
			Total = p.Items.Sum(i => i.QuantityOrdered * i.UnitCost),
			Items = p.Items.Select(i => new { i.Id, i.MedicineId, i.MedicineName, i.QuantityOrdered, i.QuantityReceived, i.UnitCost })
		};

		[HttpGet]
		public async Task<IActionResult> GetAll([FromQuery] string? status)
		{
			var q = _context.PurchaseOrders.AsNoTracking().Include(p => p.Supplier).Include(p => p.Items).AsQueryable();
			if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<PurchaseOrderStatus>(status, true, out var st))
				q = q.Where(p => p.Status == st);
			var list = await q.OrderByDescending(p => p.CreatedAt).Take(300).ToListAsync();
			return Ok(list.Select(ToDto));
		}

		[HttpGet("{id:int}")]
		public async Task<IActionResult> Get(int id)
		{
			var p = await _context.PurchaseOrders.AsNoTracking().Include(x => x.Supplier).Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id);
			if (p == null) return NotFound("Purchase order not found.");
			return Ok(ToDto(p));
		}

		[HttpPost]
		public async Task<IActionResult> Create([FromBody] PurchaseOrderInput dto)
		{
			if (!await _context.Suppliers.AnyAsync(s => s.Id == dto.SupplierId)) return BadRequest("Supplier not found.");
			var lines = (dto.Items ?? new()).Where(i => i.Quantity > 0).ToList();
			if (lines.Count == 0) return BadRequest("Add at least one medicine with a quantity.");
			if (lines.Any(l => l.UnitCost < 0)) return BadRequest("Cost cannot be negative.");

			var ids = lines.Select(l => l.MedicineId).Distinct().ToList();
			var meds = await _context.medicines.AsNoTracking().Where(m => ids.Contains(m.Id)).ToListAsync();
			if (meds.Count != ids.Count) return BadRequest("A medicine was not found.");

			var po = new PurchaseOrder
			{
				SupplierId = dto.SupplierId,
				CreatedAt = DateTime.Now,
				CreatedBy = User.Identity?.Name ?? "staff",
				ExpectedDate = dto.ExpectedDate,
				Status = PurchaseOrderStatus.Open,
				Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim(),
				Items = lines.GroupBy(l => l.MedicineId).Select(g => new PurchaseOrderItem
				{
					MedicineId = g.Key,
					MedicineName = meds.First(m => m.Id == g.Key).Name,
					QuantityOrdered = g.Sum(x => x.Quantity),
					UnitCost = g.Last().UnitCost
				}).ToList()
			};
			_context.PurchaseOrders.Add(po);
			await _context.SaveChangesAsync();
			po.PoNo = "PO-" + po.Id.ToString("D5");
			await _context.SaveChangesAsync();
			await _context.AuditAsync(User.Identity?.Name, "Purchase order created", po.PoNo);
			return Ok(new { po.Id, po.PoNo, message = "Purchase order created." });
		}

		[HttpPost("{id:int}/cancel")]
		public async Task<IActionResult> Cancel(int id)
		{
			var po = await _context.PurchaseOrders.FirstOrDefaultAsync(p => p.Id == id);
			if (po == null) return NotFound("Purchase order not found.");
			if (po.Status != PurchaseOrderStatus.Open) return Conflict("Only an order with nothing received can be cancelled.");
			po.Status = PurchaseOrderStatus.Cancelled;
			await _context.SaveChangesAsync();
			await _context.AuditAsync(User.Identity?.Name, "Purchase order cancelled", po.PoNo);
			return Ok(new { message = "Purchase order cancelled." });
		}
	}
}
