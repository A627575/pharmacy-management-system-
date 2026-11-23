
namespace Pharmacy.Controllers
{
	// GRN: receiving medicines from a supplier. Every line creates a stock batch.
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM)]
	public class GoodsReceiptsController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public GoodsReceiptsController(PharmacyDbContext context)
		{
			_context = context;
		}

		[HttpGet]
		public async Task<IActionResult> GetAll()
		{
			var receipts = await _context.GoodsReceipts
				.AsNoTracking()
				.OrderByDescending(g => g.ReceivedDate)
				.Select(g => new
				{
					g.Id,
					g.SupplierId,
					SupplierName = g.Supplier.Name,
					g.InvoiceNo,
					g.ReceivedDate,
					g.TotalCost,
					ItemCount = g.Batches.Count
				})
				.ToListAsync();

			return Ok(receipts);
		}

		[HttpGet("{id}")]
		public async Task<IActionResult> GetById(int id)
		{
			var receipt = await _context.GoodsReceipts
				.AsNoTracking()
				.Include(g => g.Supplier)
				.Include(g => g.Batches)
					.ThenInclude(b => b.Medicine)
				.FirstOrDefaultAsync(g => g.Id == id);

			if (receipt == null)
				return NotFound("Goods receipt not found.");

			return Ok(ToDto(receipt));
		}

		[HttpPost]
		public async Task<IActionResult> Create(CreateGoodsReceiptDto dto)
		{
			if (dto.Items == null || dto.Items.Count == 0)
				return BadRequest("At least one item is required.");

			var supplier = await _context.Suppliers.FindAsync(dto.SupplierId);
			if (supplier == null)
				return BadRequest("Supplier not found.");

			var medicineIds = dto.Items.Select(i => i.MedicineId).Distinct().ToList();
			var existingMedicineIds = await _context.medicines
				.Where(m => medicineIds.Contains(m.Id))
				.Select(m => m.Id)
				.ToListAsync();

			var missing = medicineIds.Except(existingMedicineIds).ToList();
			if (missing.Count > 0)
				return BadRequest($"Medicine ids not found: {string.Join(", ", missing)}");

			// Validate each line
			var today = DateTime.Today;
			var seenKeys = new HashSet<string>();
			foreach (var item in dto.Items)
			{
				if (string.IsNullOrWhiteSpace(item.BatchNo))
					return BadRequest("Batch number is required for every item.");
				if (item.Quantity <= 0)
					return BadRequest($"Quantity must be greater than 0 (batch {item.BatchNo}).");
				if (item.CostPrice < 0 || item.SalePrice < 0)
					return BadRequest($"Prices cannot be negative (batch {item.BatchNo}).");
				if (item.ExpiryDate.Date <= today)
					return BadRequest($"Expiry date must be in the future (batch {item.BatchNo}).");
				if (item.ManufactureDate.HasValue && item.ManufactureDate.Value.Date > item.ExpiryDate.Date)
					return BadRequest($"Manufacture date is after expiry date (batch {item.BatchNo}).");

				if (!seenKeys.Add($"{item.MedicineId}|{item.BatchNo.Trim().ToUpper()}"))
					return BadRequest($"Duplicate batch {item.BatchNo} for the same medicine in this receipt.");
			}

			// A batch number must be unique for a medicine
			var batchNos = dto.Items.Select(i => i.BatchNo.Trim()).Distinct().ToList();
			var existingBatches = await _context.Batches
				.Where(b => medicineIds.Contains(b.MedicineId) && batchNos.Contains(b.BatchNo))
				.Select(b => new { b.MedicineId, b.BatchNo })
				.ToListAsync();

			foreach (var item in dto.Items)
			{
				if (existingBatches.Any(b => b.MedicineId == item.MedicineId &&
					string.Equals(b.BatchNo, item.BatchNo.Trim(), StringComparison.OrdinalIgnoreCase)))
				{
					return BadRequest($"Batch {item.BatchNo} already exists for medicine id {item.MedicineId}.");
				}
			}

			PurchaseOrder? po = null;
			if (dto.PurchaseOrderId.HasValue)
			{
				po = await _context.PurchaseOrders.Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == dto.PurchaseOrderId.Value);
				if (po == null) return BadRequest("Purchase order not found.");
				if (po.SupplierId != dto.SupplierId) return BadRequest("This purchase order belongs to another supplier.");
				if (po.Status == PurchaseOrderStatus.Cancelled || po.Status == PurchaseOrderStatus.Received)
					return BadRequest("This purchase order is already " + po.Status + ".");
			}

			var receipt = new GoodsReceipt
			{
				PurchaseOrderId = po?.Id,
				SupplierId = dto.SupplierId,
				InvoiceNo = dto.InvoiceNo,
				ReceivedDate = DateTime.Now,
				Batches = dto.Items.Select(i => new Batch
				{
					MedicineId = i.MedicineId,
					BatchNo = i.BatchNo.Trim(),
					ManufactureDate = i.ManufactureDate,
					ExpiryDate = i.ExpiryDate.Date,
					QuantityReceived = i.Quantity,
					QuantityRemaining = i.Quantity,
					CostPrice = i.CostPrice,
					SalePrice = i.SalePrice
				}).ToList()
			};

			receipt.TotalCost = receipt.Batches.Sum(b => b.QuantityReceived * b.CostPrice);

			if (po != null)
			{
				foreach (var line in dto.Items)
				{
					var poItem = po.Items.FirstOrDefault(i => i.MedicineId == line.MedicineId);
					if (poItem != null) poItem.QuantityReceived += line.Quantity;
				}
				po.Status = po.Items.All(i => i.QuantityReceived >= i.QuantityOrdered)
					? PurchaseOrderStatus.Received
					: PurchaseOrderStatus.PartiallyReceived;
			}

			_context.GoodsReceipts.Add(receipt);
			await _context.SaveChangesAsync();

			var medNames = await _context.medicines.AsNoTracking().Where(m => medicineIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Name);
			foreach (var b in receipt.Batches)
				_context.LogStock(b.MedicineId, medNames.TryGetValue(b.MedicineId, out var nm) ? nm : "Medicine " + b.MedicineId, b.Id, b.BatchNo, "Purchase", b.QuantityReceived, "GRN-" + receipt.Id, null, User.Identity?.Name);
			await _context.SaveChangesAsync();
			await _context.AuditAsync(User.Identity?.Name, "Stock received", "GRN #" + receipt.Id + ", total cost " + receipt.TotalCost);

			var saved = await _context.GoodsReceipts
				.AsNoTracking()
				.Include(g => g.Supplier)
				.Include(g => g.Batches)
					.ThenInclude(b => b.Medicine)
				.FirstAsync(g => g.Id == receipt.Id);

			return CreatedAtAction(nameof(GetById), new { id = receipt.Id }, ToDto(saved));
		}

		private static GoodsReceiptDto ToDto(GoodsReceipt receipt)
		{
			return new GoodsReceiptDto
			{
				Id = receipt.Id,
				SupplierId = receipt.SupplierId,
				SupplierName = receipt.Supplier.Name,
				InvoiceNo = receipt.InvoiceNo,
				ReceivedDate = receipt.ReceivedDate,
				TotalCost = receipt.TotalCost,
				Items = receipt.Batches.Select(b => new GoodsReceiptLineDto
				{
					BatchId = b.Id,
					MedicineId = b.MedicineId,
					MedicineName = b.Medicine.Name,
					BatchNo = b.BatchNo,
					ManufactureDate = b.ManufactureDate,
					ExpiryDate = b.ExpiryDate,
					Quantity = b.QuantityReceived,
					CostPrice = b.CostPrice,
					SalePrice = b.SalePrice
				}).ToList()
			};
		}
	}
}
