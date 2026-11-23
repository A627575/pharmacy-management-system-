
namespace Pharmacy.Controllers
{
	// Stock is calculated from batches. Sellable stock = batches that are not expired.
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM)]
	public class StockController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public StockController(PharmacyDbContext context)
		{
			_context = context;
		}

		// GET api/Stock : stock of every medicine
		[HttpGet]
		public async Task<IActionResult> GetStock()
		{
			return Ok(await BuildStockAsync());
		}

		// GET api/Stock/low?threshold=10 : medicines whose sellable stock is at or below threshold
		[HttpGet("low")]
		public async Task<IActionResult> GetLowStock([FromQuery] int? threshold)
		{
			var limit = threshold ?? (await _context.GetSettingsAsync()).LowStockThreshold;
			var stock = await BuildStockAsync();
			var low = stock
				.Where(s => s.AvailableQuantity <= limit)
				.OrderBy(s => s.AvailableQuantity)
				.ToList();

			return Ok(low);
		}

		// GET api/Stock/{medicineId}/batches : batches in FEFO order (earliest expiry first)
		[HttpGet("{medicineId}/batches")]
		public async Task<IActionResult> GetBatches(int medicineId)
		{
			var medicineExists = await _context.medicines.AnyAsync(m => m.Id == medicineId);
			if (!medicineExists)
				return NotFound("Medicine not found.");

			var batches = await _context.Batches
				.AsNoTracking()
				.Include(b => b.Medicine)
				.Where(b => b.MedicineId == medicineId && b.QuantityRemaining > 0)
				.OrderBy(b => b.ExpiryDate)
				.ToListAsync();

			return Ok(batches.Select(ToBatchDto));
		}

		// GET api/Stock/expiring?days=90 : batches that will expire within N days
		[HttpGet("expiring")]
		public async Task<IActionResult> GetExpiring([FromQuery] int days = 90)
		{
			var today = DateTime.Today;
			var limit = today.AddDays(days);

			var batches = await _context.Batches
				.AsNoTracking()
				.Include(b => b.Medicine)
				.Where(b => b.QuantityRemaining > 0 && b.ExpiryDate >= today && b.ExpiryDate <= limit)
				.OrderBy(b => b.ExpiryDate)
				.ToListAsync();

			return Ok(batches.Select(ToBatchDto));
		}

		// GET api/Stock/expired : batches that are already expired and still have quantity
		[HttpGet("expired")]
		public async Task<IActionResult> GetExpired()
		{
			var today = DateTime.Today;

			var batches = await _context.Batches
				.AsNoTracking()
				.Include(b => b.Medicine)
				.Where(b => b.QuantityRemaining > 0 && b.ExpiryDate < today)
				.OrderBy(b => b.ExpiryDate)
				.ToListAsync();

			return Ok(batches.Select(ToBatchDto));
		}

		// POST api/Stock/adjust : fix a count, or write off damaged / expired stock
		[HttpPost("adjust")]
		public async Task<IActionResult> Adjust([FromBody] StockAdjustInput dto)
		{
			var types = new[] { "Adjustment", "Damaged", "Expired" };
			if (!types.Contains(dto.Type)) return BadRequest("Type must be Adjustment, Damaged or Expired.");
			if (dto.QuantityChange == 0) return BadRequest("Quantity change cannot be 0.");
			if (dto.Type != "Adjustment" && dto.QuantityChange > 0) return BadRequest("Damaged / expired stock must be a negative number.");
			if (string.IsNullOrWhiteSpace(dto.Note)) return BadRequest("Please write a reason.");

			var batch = await _context.Batches.AsNoTracking().Include(b => b.Medicine).FirstOrDefaultAsync(b => b.Id == dto.BatchId);
			if (batch == null) return NotFound("Batch not found.");

			var change = dto.QuantityChange;
			var id = batch.Id;
			var rows = await _context.Batches
				.Where(b => b.Id == id && b.QuantityRemaining + change >= 0)
				.ExecuteUpdateAsync(s => s.SetProperty(b => b.QuantityRemaining, b => b.QuantityRemaining + change));
			if (rows == 0) return Conflict("Not enough quantity in this batch (" + batch.QuantityRemaining + " left).");

			var user = User.Identity?.Name;
			_context.LogStock(batch.MedicineId, batch.Medicine.Name, batch.Id, batch.BatchNo, dto.Type, change, null, dto.Note!.Trim(), user);
			await _context.SaveChangesAsync();
			await _context.AuditAsync(user, "Stock " + dto.Type.ToLower(), batch.Medicine.Name + " batch " + batch.BatchNo + ": " + change + " (" + dto.Note!.Trim() + ")");
			return Ok(new { message = "Stock updated." });
		}

		// GET api/Stock/batches : every batch that still has stock (used by the adjustment screen)
		[HttpGet("batches")]
		public async Task<IActionResult> AllBatches()
		{
			var batches = await _context.Batches.AsNoTracking().Include(b => b.Medicine).Include(b => b.GoodsReceipt)
				.Where(b => b.QuantityRemaining > 0)
				.OrderBy(b => b.Medicine.Name).ThenBy(b => b.ExpiryDate).ToListAsync();
			return Ok(batches.Select(ToBatchDto));
		}

		// GET api/Stock/transactions?medicineId=&type=&take=200 : stock movement history
		[HttpGet("transactions")]
		public async Task<IActionResult> Transactions([FromQuery] int? medicineId, [FromQuery] string? type, [FromQuery] int take = 200)
		{
			var q = _context.StockTransactions.AsNoTracking().AsQueryable();
			if (medicineId.HasValue) q = q.Where(t => t.MedicineId == medicineId.Value);
			if (!string.IsNullOrWhiteSpace(type)) q = q.Where(t => t.Type == type);
			take = Math.Clamp(take, 1, 1000);
			return Ok(await q.OrderByDescending(t => t.At).ThenByDescending(t => t.Id).Take(take).ToListAsync());
		}

		private async Task<List<StockItemDto>> BuildStockAsync()
		{
			var today = DateTime.Today;

			var medicines = await _context.medicines.AsNoTracking().ToListAsync();
			var batches = await _context.Batches
				.AsNoTracking()
				.Where(b => b.QuantityRemaining > 0)
				.ToListAsync();

			return medicines.Select(m =>
			{
				var medicineBatches = batches.Where(b => b.MedicineId == m.Id).ToList();
				var valid = medicineBatches.Where(b => b.ExpiryDate >= today).ToList();
				var expired = medicineBatches.Where(b => b.ExpiryDate < today).ToList();

				return new StockItemDto
				{
					MedicineId = m.Id,
					MedicineName = m.Name,
					AvailableQuantity = valid.Sum(b => b.QuantityRemaining),
					ExpiredQuantity = expired.Sum(b => b.QuantityRemaining),
					NearestExpiry = valid.Count > 0 ? valid.Min(b => b.ExpiryDate) : (DateTime?)null
				};
			})
			.OrderBy(s => s.MedicineName)
			.ToList();
		}

		private static BatchDto ToBatchDto(Batch b)
		{
			return new BatchDto
			{
				BatchId = b.Id,
				MedicineId = b.MedicineId,
				SupplierId = b.GoodsReceipt?.SupplierId ?? 0,
				MedicineName = b.Medicine.Name,
				BatchNo = b.BatchNo,
				ExpiryDate = b.ExpiryDate,
				DaysToExpiry = (int)(b.ExpiryDate.Date - DateTime.Today).TotalDays,
				QuantityRemaining = b.QuantityRemaining,
				CostPrice = b.CostPrice,
				SalePrice = b.SalePrice
			};
		}
	}
}
