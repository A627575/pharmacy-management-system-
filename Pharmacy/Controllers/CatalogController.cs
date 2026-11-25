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

		// POST api/Catalog/seed-sample : adds a small curated medicine list (skips what already exists)
		[HttpPost("seed-sample")]
		[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM)]
		public async Task<IActionResult> SeedSample()
		{
			var added = 0;
			var skipped = 0;

			foreach (var row in SampleCatalog)
			{
				var exists = await _context.medicines.AnyAsync(m =>
					m.Name.ToLower() == row.Name.ToLower() && (m.Strength ?? "").ToLower() == (row.Strength ?? "").ToLower());
				if (exists) { skipped++; continue; }

				var category = await _context.Categories.FirstOrDefaultAsync(c => c.Name.ToLower() == row.Category.ToLower());
				if (category == null)
				{
					category = new Category { Name = row.Category };
					_context.Categories.Add(category);
					await _context.SaveChangesAsync();
				}

				var company = await _context.Manufacturers.FirstOrDefaultAsync(m => m.Name.ToLower() == row.Company.ToLower());
				if (company == null)
				{
					company = new Manufacturer { Name = row.Company };
					_context.Manufacturers.Add(company);
					await _context.SaveChangesAsync();
				}

				_context.medicines.Add(new Medicine
				{
					Name = row.Name,
					Description = row.Generic + (string.IsNullOrEmpty(row.Strength) ? "" : " " + row.Strength),
					Price = row.Price,
					RequiresPrescription = row.Rx,
					GenericName = row.Generic,
					ManufacturerId = company.Id,
					Strength = row.Strength,
					DosageForm = row.Form,
					PackSize = row.Pack,
					IsActive = true,
					CategoryId = category.CategoryId
				});
				await _context.SaveChangesAsync();
				added++;
			}

			await _context.AuditAsync(User.Identity?.Name, "Sample catalog imported", added + " added, " + skipped + " already existed");
			return Ok(new SeedResultDto { Added = added, Skipped = skipped });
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

		private record SampleRow(string Name, string Generic, string Company, string? Strength, string Form, string Pack, string Category, bool Rx, decimal Price);

		// Example data for demo and testing. Prices are only samples: edit them in the catalog.
		private static readonly SampleRow[] SampleCatalog =
		{
			new("Panadol 500mg", "Paracetamol", "GSK", "500mg", "Tablet", "10 tablets", "Painkillers", false, 40),
			new("Calpol 120mg/5ml", "Paracetamol", "GSK", "120mg/5ml", "Syrup", "60 ml", "Painkillers", false, 150),
			new("Brufen 400mg", "Ibuprofen", "Abbott", "400mg", "Tablet", "10 tablets", "Painkillers", false, 120),
			new("Disprin 300mg", "Aspirin", "Reckitt", "300mg", "Tablet", "10 tablets", "Painkillers", false, 35),
			new("Voltral 50mg", "Diclofenac", "Novartis", "50mg", "Tablet", "20 tablets", "Painkillers", false, 180),
			new("Arinac Forte", "Ibuprofen + Pseudoephedrine", "Abbott", null, "Tablet", "10 tablets", "Cold & Flu", false, 70),
			new("Augmentin 625mg", "Amoxicillin + Clavulanic acid", "GSK", "625mg", "Tablet", "6 tablets", "Antibiotics", true, 650),
			new("Amoxil 500mg", "Amoxicillin", "GSK", "500mg", "Capsule", "12 capsules", "Antibiotics", true, 280),
			new("Flagyl 400mg", "Metronidazole", "Sanofi", "400mg", "Tablet", "20 tablets", "Antibiotics", true, 150),
			new("Ciproxin 500mg", "Ciprofloxacin", "Bayer", "500mg", "Tablet", "10 tablets", "Antibiotics", true, 520),
			new("Zithromax 500mg", "Azithromycin", "Pfizer", "500mg", "Tablet", "3 tablets", "Antibiotics", true, 700),
			new("Rigix 10mg", "Cetirizine", "Getz Pharma", "10mg", "Tablet", "10 tablets", "Antihistamines", false, 90),
			new("Claritin 10mg", "Loratadine", "Bayer", "10mg", "Tablet", "10 tablets", "Antihistamines", false, 180),
			new("Risek 40mg", "Omeprazole", "Getz Pharma", "40mg", "Capsule", "14 capsules", "Antacids", false, 340),
			new("Nexium 20mg", "Esomeprazole", "AstraZeneca", "20mg", "Tablet", "14 tablets", "Antacids", false, 480),
			new("Gaviscon Liquid", "Sodium alginate + Sodium bicarbonate", "Reckitt", null, "Syrup", "150 ml", "Antacids", false, 420),
			new("Glucophage 500mg", "Metformin", "Merck", "500mg", "Tablet", "20 tablets", "Diabetes", true, 120),
			new("Amaryl 2mg", "Glimepiride", "Sanofi", "2mg", "Tablet", "30 tablets", "Diabetes", true, 600),
			new("Norvasc 5mg", "Amlodipine", "Pfizer", "5mg", "Tablet", "10 tablets", "Heart & BP", true, 210),
			new("Concor 5mg", "Bisoprolol", "Merck", "5mg", "Tablet", "10 tablets", "Heart & BP", true, 250),
			new("Lipitor 20mg", "Atorvastatin", "Pfizer", "20mg", "Tablet", "10 tablets", "Heart & BP", true, 450),
			new("Ventolin Inhaler 100mcg", "Salbutamol", "GSK", "100mcg", "Inhaler", "200 doses", "Respiratory", true, 450),
			new("Surbex Z", "Multivitamin + Zinc", "Abbott", null, "Tablet", "30 tablets", "Vitamins", false, 350),
			new("Neurobion", "Vitamin B complex", "Merck", null, "Tablet", "30 tablets", "Vitamins", false, 300),
			new("Betadine Solution", "Povidone iodine", "Mundipharma", "10%", "Solution", "120 ml", "First Aid", false, 280),
		};
	}
}
