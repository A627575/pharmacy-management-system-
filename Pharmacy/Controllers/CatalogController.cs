namespace Pharmacy.Controllers
{
	// The medicine catalog as seen at the counter: details + company price + live stock.
	[Route("api/[controller]")]
	[ApiController]
	[Authorize]
	public class CatalogController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public CatalogController(PharmacyDbContext context)
		{
			_context = context;
		}

		// GET api/Catalog?search=panadol   (search by name, generic name, company, barcode or category)
		[HttpGet]
		public async Task<IActionResult> Get([FromQuery] string? search, [FromQuery] bool includeInactive = false)
		{
			var query = _context.medicines.AsNoTracking()
				.Include(m => m.Category)
				.Include(m => m.Manufacturer)
				.AsQueryable();

			if (!includeInactive)
				query = query.Where(m => m.IsActive);

			if (!string.IsNullOrWhiteSpace(search))
			{
				var s = search.Trim();
				query = query.Where(m =>
					m.Name.Contains(s) ||
					(m.GenericName != null && m.GenericName.Contains(s)) ||
					(m.Barcode != null && m.Barcode == s) ||
					(m.Manufacturer != null && m.Manufacturer.Name.Contains(s)) ||
					m.Category.Name.Contains(s));
			}

			return Ok(await BuildItemsAsync(query));
		}

		// GET api/Catalog/barcode/6281001234567
		[HttpGet("barcode/{code}")]
		public async Task<IActionResult> ByBarcode(string code)
		{
			var c = (code ?? string.Empty).Trim();
			if (c.Length == 0) return BadRequest("Barcode is empty.");

			var query = _context.medicines.AsNoTracking()
				.Include(m => m.Category)
				.Include(m => m.Manufacturer)
				.Where(m => m.IsActive && m.Barcode == c);

			var items = await BuildItemsAsync(query);
			if (items.Count == 0) return NotFound("No medicine with this barcode in the catalog.");
			return Ok(items[0]);
		}

		// A loose item is a normal medicine of its own, named "<pack name> (loose)", with its own stock, price and batches.
		// Because it is a normal medicine, billing, returns, cancel and reports work for it without any special case.
		private const string LooseSuffix = " (loose)";

		// POST api/Catalog/5/break-pack : opens N packs/strips of medicine 5 and puts N x unitsPerPack single units in stock
		[HttpPost("{id:int}/break-pack")]
		[Authorize(Roles = StaticUserRoles.STAFF)]
		public async Task<IActionResult> BreakPack(int id, [FromBody] BreakPackInput dto)
		{
			var packs = dto.Packs;
			var perPack = dto.UnitsPerPack;
			if (packs < 1 || packs > 50) return BadRequest("Packs to open must be between 1 and 50.");
			if (perPack < 2 || perPack > 1000) return BadRequest("Units per pack must be between 2 and 1000.");
			if (dto.LoosePrice.HasValue && dto.LoosePrice.Value <= 0) return BadRequest("Loose price must be more than zero.");

			var pack = await _context.medicines.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id);
			if (pack == null) return NotFound("Medicine not found.");
			if (pack.Name.EndsWith(LooseSuffix)) return BadRequest("This is already a loose item.");

			var looseName = pack.Name + LooseSuffix;
			var today = DateTime.Today;
			var source = await _context.Batches.AsNoTracking()
				.Where(b => b.MedicineId == id && b.QuantityRemaining >= packs && b.ExpiryDate >= today)
				.OrderBy(b => b.ExpiryDate)
				.FirstOrDefaultAsync();
			if (source == null) return BadRequest("No non-expired batch has " + packs + " pack(s) in stock.");

			var user = User.Identity?.Name;
			var units = packs * perPack;
			var unitPrice = dto.LoosePrice ?? Math.Round(pack.Price / perPack, 2);

			await using var tx = await _context.Database.BeginTransactionAsync();

			var taken = await _context.Batches
				.Where(b => b.Id == source.Id && b.QuantityRemaining >= packs)
				.ExecuteUpdateAsync(s => s.SetProperty(b => b.QuantityRemaining, b => b.QuantityRemaining - packs));
			if (taken == 0)
			{
				await tx.RollbackAsync();
				return BadRequest("Stock has just changed. Please try again.");
			}

			var loose = await _context.medicines.FirstOrDefaultAsync(m => m.Name.ToLower() == looseName.ToLower());
			if (loose == null)
			{
				loose = new Medicine
				{
					Name = looseName,
					Description = pack.Description ?? string.Empty,
					Price = unitPrice,
					RequiresPrescription = pack.RequiresPrescription,
					GenericName = pack.GenericName,
					ManufacturerId = pack.ManufacturerId,
					Strength = pack.Strength,
					DosageForm = pack.DosageForm,
					PackSize = "1 unit (loose)",
					IsActive = true,
					CategoryId = pack.CategoryId
				};
				_context.medicines.Add(loose);
			}
			else
			{
				loose.IsActive = true;
				if (dto.LoosePrice.HasValue) loose.Price = unitPrice;
			}
			await _context.SaveChangesAsync();

			var looseBatchNo = (source.BatchNo.Length > 47 ? source.BatchNo.Substring(0, 47) : source.BatchNo) + "-L";
			var unitCost = Math.Round(source.CostPrice / perPack, 2);
			var existing = await _context.Batches.AsNoTracking()
				.FirstOrDefaultAsync(b => b.MedicineId == loose.Id && b.BatchNo == looseBatchNo);

			int looseBatchId;
			if (existing == null)
			{
				var nb = new Batch
				{
					MedicineId = loose.Id,
					GoodsReceiptId = source.GoodsReceiptId,
					BatchNo = looseBatchNo,
					ManufactureDate = source.ManufactureDate,
					ExpiryDate = source.ExpiryDate,
					QuantityReceived = units,
					QuantityRemaining = units,
					CostPrice = unitCost,
					SalePrice = unitPrice
				};
				_context.Batches.Add(nb);
				await _context.SaveChangesAsync();
				looseBatchId = nb.Id;
			}
			else
			{
				var existingId = existing.Id;
				await _context.Batches.Where(b => b.Id == existingId).ExecuteUpdateAsync(s => s
					.SetProperty(b => b.QuantityRemaining, b => b.QuantityRemaining + units)
					.SetProperty(b => b.QuantityReceived, b => b.QuantityReceived + units));
				looseBatchId = existingId;
			}

			var note = "Opened " + packs + " pack(s) of " + perPack + " for loose selling";
			_context.LogStock(pack.Id, pack.Name, source.Id, source.BatchNo, "BreakPack", -packs, null, note, user);
			_context.LogStock(loose.Id, loose.Name, looseBatchId, looseBatchNo, "BreakPack", units, null, note, user);
			await _context.SaveChangesAsync();
			await _context.AuditAsync(user, "Pack opened", packs + " x " + pack.Name + " -> " + units + " loose units");
			await tx.CommitAsync();

			return Ok(new { looseMedicineId = loose.Id, looseName = loose.Name, units, unitPrice });
		}

		// ------------------------------------------------------------------ helpers

		private async Task<List<CatalogItemDto>> BuildItemsAsync(IQueryable<Medicine> query)
		{
			var today = DateTime.Today;
			var medicines = await query.OrderBy(m => m.Name).ToListAsync();
			var ids = medicines.Select(m => m.Id).ToList();

			// only batches that are not expired can be sold
			var stock = await _context.Batches.AsNoTracking()
				.Where(b => ids.Contains(b.MedicineId) && b.QuantityRemaining > 0 && b.ExpiryDate >= today)
				.GroupBy(b => b.MedicineId)
				.Select(g => new { MedicineId = g.Key, Qty = g.Sum(x => x.QuantityRemaining), Nearest = g.Min(x => x.ExpiryDate) })
				.ToListAsync();
			var stockMap = stock.ToDictionary(x => x.MedicineId, x => x.Qty);
			var nearestMap = stock.ToDictionary(x => x.MedicineId, x => x.Nearest);

			return medicines.Select(m =>
			{
				var qty = stockMap.TryGetValue(m.Id, out var q) ? q : 0;
				return new CatalogItemDto
				{
					Id = m.Id,
					Name = m.Name,
					Description = m.Description,
					Category = m.Category != null ? m.Category.Name : "",
					GenericName = m.GenericName,
					Manufacturer = m.Manufacturer != null ? m.Manufacturer.Name : null,
					Strength = m.Strength,
					DosageForm = m.DosageForm,
					PackSize = m.PackSize,
					Barcode = m.Barcode,
					Price = m.Price,
					RequiresPrescription = m.RequiresPrescription,
					AvailableQuantity = qty,
					InStock = qty > 0,
					NearestExpiry = nearestMap.TryGetValue(m.Id, out var near) ? near : (DateTime?)null
				};
			}).ToList();
		}
	}
}
