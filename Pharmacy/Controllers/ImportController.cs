using System.Globalization;

namespace Pharmacy.Controllers
{
	// Bulk import of medicines (and optionally opening stock) from a CSV file saved from Excel.
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM)]
	public class ImportController : ControllerBase
	{
		private const int MaxRows = 5000;
		private const int MaxErrors = 100;

		private readonly PharmacyDbContext _context;

		public ImportController(PharmacyDbContext context)
		{
			_context = context;
		}

		private sealed class Row
		{
			public int Line;
			public string Name = "";
			public string? Generic, Company, Category, Strength, Form, Pack, Barcode, BatchNo;
			public decimal? Price, SalePrice, Cost;
			public bool Rx;
			public int Qty;
			public DateTime? Expiry, Mfg;
			public Medicine? Med;
		}

		// POST api/Import/medicines
		[HttpPost("medicines")]
		public async Task<IActionResult> Medicines([FromBody] ImportCsvDto dto)
		{
			if (dto == null || string.IsNullOrWhiteSpace(dto.Csv))
				return BadRequest("The file is empty.");

			var table = ParseCsv(dto.Csv);
			if (table.Count < 2)
				return BadRequest("The file needs a header line and at least one medicine row.");
			if (table.Count - 1 > MaxRows)
				return BadRequest("Too many rows. Import at most " + MaxRows + " rows at a time.");

			// ---- find the columns by their (flexible) names
			var header = table[0].Select(Norm).ToList();
			int Col(params string[] names)
			{
				foreach (var n in names)
				{
					var i = header.IndexOf(n);
					if (i >= 0) return i;
				}
				return -1;
			}
			var cName = Col("name", "medicine", "medicinename", "product", "item", "itemname");
			var cGeneric = Col("generic", "genericname", "salt", "formula");
			var cCompany = Col("company", "manufacturer", "maker");
			var cCategory = Col("category", "group");
			var cStrength = Col("strength");
			var cForm = Col("form", "dosageform");
			var cPack = Col("packsize", "pack");
			var cBarcode = Col("barcode");
			var cPrice = Col("price", "mrp", "rate");
			var cRx = Col("prescription", "rx", "requiresprescription");
			var cBatch = Col("batchno", "batch", "batchnumber");
			var cExpiry = Col("expiry", "expirydate", "exp");
			var cMfg = Col("mfg", "mfgdate", "manufacturedate");
			var cQty = Col("qty", "quantity", "stock");
			var cCost = Col("cost", "costprice", "purchaseprice");
			var cSale = Col("saleprice", "sellingprice");

			if (cName < 0)
				return BadRequest("The file needs a column named Name.");

			string? Get(List<string> r, int c) => c >= 0 && c < r.Count && !string.IsNullOrWhiteSpace(r[c]) ? r[c].Trim() : null;

			var result = new ImportResultDto();
			void Err(int line, string msg)
			{
				result.RowsWithErrors++;
				if (result.Errors.Count < MaxErrors) result.Errors.Add("Row " + line + ": " + msg);
			}

			// ---- read rows
			var rows = new List<Row>();
			for (var i = 1; i < table.Count; i++)
			{
				var r = table[i];
				var line = i + 1;
				var name = Get(r, cName);
				if (name == null)
				{
					if (r.Any(x => !string.IsNullOrWhiteSpace(x))) Err(line, "Name is missing.");
					continue;
				}

				var row = new Row
				{
					Line = line,
					Name = Cut(name, 200)!,
					Generic = Cut(Get(r, cGeneric), 200),
					Company = Cut(Get(r, cCompany), 200),
					Category = Get(r, cCategory),
					Strength = Cut(Get(r, cStrength), 50),
					Form = Cut(Get(r, cForm), 50),
					Pack = Cut(Get(r, cPack), 50),
					Barcode = Cut(Get(r, cBarcode), 50),
					BatchNo = Cut(Get(r, cBatch), 50)
				};

				var rxText = (Get(r, cRx) ?? "").ToLowerInvariant();
				row.Rx = rxText is "yes" or "y" or "true" or "1" or "rx" or "required";

				var priceText = Get(r, cPrice);
				if (priceText != null)
				{
					if (!TryDecimal(priceText, out var p) || p < 0) { Err(line, "Price '" + priceText + "' is not a valid number."); continue; }
					row.Price = p;
				}
				var saleText = Get(r, cSale);
				if (saleText != null && TryDecimal(saleText, out var sp) && sp >= 0) row.SalePrice = sp;
				var costText = Get(r, cCost);
				if (costText != null && TryDecimal(costText, out var cp) && cp >= 0) row.Cost = cp;

				var qtyText = Get(r, cQty);
				if (qtyText != null)
				{
					if (!TryDecimal(qtyText, out var q) || q < 0 || q != Math.Floor(q)) { Err(line, "Qty '" + qtyText + "' must be a whole number."); continue; }
					row.Qty = (int)q;
				}

				var expText = Get(r, cExpiry);
				if (expText != null)
				{
					if (!TryDate(expText, true, out var ex)) { Err(line, "Expiry '" + expText + "' is not a valid date (use dd/mm/yyyy or mm/yyyy)."); continue; }
					row.Expiry = ex;
				}
				var mfgText = Get(r, cMfg);
				if (mfgText != null && TryDate(mfgText, false, out var mf)) row.Mfg = mf;

				if (row.Qty > 0 && row.Expiry == null) { Err(line, "Qty is given but Expiry is missing."); continue; }

				rows.Add(row);
			}

			if (rows.Count == 0)
			{
				result.Errors.Insert(0, "No valid rows to import.");
				return Ok(result);
			}

			await using var tx = await _context.Database.BeginTransactionAsync();

			// ---- existing data (case-insensitive)
			var categories = (await _context.Categories.ToListAsync())
				.GroupBy(c => c.Name.Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First());
			var companies = (await _context.Manufacturers.ToListAsync())
				.GroupBy(c => c.Name.Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First());
			var existing = (await _context.medicines.ToListAsync())
				.GroupBy(m => Key(m.Name, m.Strength)).ToDictionary(g => g.Key, g => g.First());
			var barcodes = new HashSet<string>(
				(await _context.medicines.Where(m => m.Barcode != null).Select(m => m.Barcode!).ToListAsync()),
				StringComparer.OrdinalIgnoreCase);

			// ---- medicines, categories, companies
			foreach (var row in rows)
			{
				var key = Key(row.Name, row.Strength);
				if (existing.TryGetValue(key, out var found))
				{
					row.Med = found;
					result.MedicinesExisting++;
					continue;
				}

				if (row.Price == null) { Err(row.Line, "Price is missing for a new medicine."); continue; }

				var catName = row.Category ?? "General";
				var catKey = catName.Trim().ToLowerInvariant();
				if (!categories.TryGetValue(catKey, out var cat))
				{
					cat = new Category { Name = Cut(catName, 100)! };
					_context.Categories.Add(cat);
					categories[catKey] = cat;
				}

				Manufacturer? comp = null;
				if (row.Company != null)
				{
					var ck = row.Company.Trim().ToLowerInvariant();
					if (!companies.TryGetValue(ck, out comp))
					{
						comp = new Manufacturer { Name = row.Company };
						_context.Manufacturers.Add(comp);
						companies[ck] = comp;
					}
				}

				string? barcode = row.Barcode;
				if (barcode != null && !barcodes.Add(barcode)) barcode = null; // already used by another medicine

				var med = new Medicine
				{
					Name = row.Name,
					Description = ((row.Generic ?? "") + (row.Strength == null ? "" : " " + row.Strength)).Trim(),
					Price = row.Price.Value,
					RequiresPrescription = row.Rx,
					GenericName = row.Generic,
					Strength = row.Strength,
					DosageForm = row.Form,
					PackSize = row.Pack,
					Barcode = barcode,
					IsActive = true,
					Category = cat,
					Manufacturer = comp
				};
				_context.medicines.Add(med);
				existing[key] = med;
				row.Med = med;
				result.MedicinesAdded++;
			}

			await _context.SaveChangesAsync();

			// ---- opening stock (one goods receipt for the whole file)
			var stockRows = rows.Where(r => r.Med != null && r.Qty > 0 && r.Expiry != null).ToList();
			if (stockRows.Count > 0)
			{
				var supplier = await _context.Suppliers.FirstOrDefaultAsync(s => s.Name == "Opening Stock");
				if (supplier == null)
				{
					supplier = new Supplier { Name = "Opening Stock" };
					_context.Suppliers.Add(supplier);
					await _context.SaveChangesAsync();
				}

				var receipt = new GoodsReceipt
				{
					SupplierId = supplier.Id,
					InvoiceNo = "OPENING",
					ReceivedDate = DateTime.Now
				};
				var usedBatches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				var existingBatches = (await _context.Batches.Select(b => new { b.MedicineId, b.BatchNo }).ToListAsync())
					.Select(b => b.MedicineId + "|" + b.BatchNo)
					.ToHashSet(StringComparer.OrdinalIgnoreCase);
				var batchRows = new List<(Row row, Batch batch)>();
				decimal total = 0;

				foreach (var row in stockRows)
				{
					var batchNo = row.BatchNo ?? ("OPEN-" + row.Expiry!.Value.ToString("yyyyMM"));
					var bk = row.Med!.Id + "|" + batchNo;
					if (existingBatches.Contains(bk) || !usedBatches.Add(bk))
					{
						Err(row.Line, "Batch '" + batchNo + "' already exists for " + row.Name + ".");
						continue;
					}
					var cost = row.Cost ?? 0;
					var batch = new Batch
					{
						MedicineId = row.Med.Id,
						BatchNo = batchNo,
						ManufactureDate = row.Mfg,
						ExpiryDate = row.Expiry!.Value,
						QuantityReceived = row.Qty,
						QuantityRemaining = row.Qty,
						CostPrice = cost,
						SalePrice = row.SalePrice ?? row.Med.Price
					};
					receipt.Batches.Add(batch);
					batchRows.Add((row, batch));
					total += cost * row.Qty;
				}

				if (receipt.Batches.Count > 0)
				{
					receipt.TotalCost = total;
					_context.GoodsReceipts.Add(receipt);
					await _context.SaveChangesAsync();

					foreach (var (row, batch) in batchRows)
						_context.LogStock(row.Med!.Id, row.Med.Name, batch.Id, batch.BatchNo, "Purchase", batch.QuantityReceived,
							"GRN-" + receipt.Id, "Opening stock import", User.Identity?.Name);
					result.BatchesAdded = receipt.Batches.Count;
				}
			}

			await _context.AuditAsync(User.Identity?.Name, "Medicines imported",
				result.MedicinesAdded + " added, " + result.MedicinesExisting + " existing, " + result.BatchesAdded + " batches");
			await _context.SaveChangesAsync();
			await tx.CommitAsync();

			return Ok(result);
		}

		// ------------------------------------------------------------------ helpers

		private static string Key(string name, string? strength) =>
			name.Trim().ToLowerInvariant() + "|" + (strength ?? "").Trim().ToLowerInvariant();

		private static string Norm(string h) =>
			new string((h ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

		private static string? Cut(string? s, int max) =>
			s == null ? null : (s.Length > max ? s.Substring(0, max) : s);

		private static bool TryDecimal(string s, out decimal value) =>
			decimal.TryParse(s.Replace(",", "").Replace("Rs", "", StringComparison.OrdinalIgnoreCase).Trim(),
				NumberStyles.Number, CultureInfo.InvariantCulture, out value);

		private static readonly string[] DayFormats =
		{
			"yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "dd.MM.yyyy", "d.M.yyyy",
			"dd-MMM-yyyy", "d-MMM-yyyy", "dd-MMM-yy", "d-MMM-yy", "dd MMM yyyy", "d MMM yyyy", "dd/MM/yy", "d/M/yy"
		};
		private static readonly string[] MonthFormats =
		{
			"MM/yyyy", "M/yyyy", "yyyy-MM", "MMM-yyyy", "MMM yyyy", "MMM/yyyy", "MM-yyyy", "M-yyyy", "MMM-yy", "MM/yy", "M/yy"
		};

		// a month-only expiry (e.g. 12/2026) means the last day of that month
		private static bool TryDate(string s, bool monthEnd, out DateTime date)
		{
			s = s.Trim();
			if (DateTime.TryParseExact(s, DayFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return true;
			if (DateTime.TryParseExact(s, MonthFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var m))
			{
				date = monthEnd ? new DateTime(m.Year, m.Month, DateTime.DaysInMonth(m.Year, m.Month)) : new DateTime(m.Year, m.Month, 1);
				return true;
			}
			return false;
		}

		// small CSV reader: quotes, commas inside quotes, ; or tab separated, UTF-8 BOM
		private static List<List<string>> ParseCsv(string text)
		{
			if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);

			var firstLine = text.Split('\n')[0];
			var delim = ',';
			if (firstLine.Count(c => c == '\t') > firstLine.Count(c => c == ',')) delim = '\t';
			else if (firstLine.Count(c => c == ';') > firstLine.Count(c => c == ',')) delim = ';';

			var rows = new List<List<string>>();
			var row = new List<string>();
			var cell = new StringBuilder();
			var inQuotes = false;

			for (var i = 0; i < text.Length; i++)
			{
				var ch = text[i];
				if (inQuotes)
				{
					if (ch == '"')
					{
						if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
						else inQuotes = false;
					}
					else cell.Append(ch);
				}
				else if (ch == '"') inQuotes = true;
				else if (ch == delim) { row.Add(cell.ToString()); cell.Clear(); }
				else if (ch == '\r') { /* ignore */ }
				else if (ch == '\n')
				{
					row.Add(cell.ToString()); cell.Clear();
					if (row.Any(x => x.Length > 0)) rows.Add(row);
					row = new List<string>();
				}
				else cell.Append(ch);
			}
			row.Add(cell.ToString());
			if (row.Any(x => x.Length > 0)) rows.Add(row);
			return rows;
		}
	}
}
