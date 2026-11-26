using System.Text.Json;

namespace Pharmacy.Controllers
{
	[Route("api/[controller]")]
	[ApiController]
	[Authorize]
	public class OrdersController : ControllerBase
	{
		private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".pdf" };
		private const long MaxPrescriptionBytes = 5 * 1024 * 1024;

		private readonly PharmacyDbContext _context;
		private readonly IWebHostEnvironment _env;
		private readonly IConfiguration _cfg;

		public OrdersController(PharmacyDbContext context, IWebHostEnvironment env, IConfiguration cfg)
		{
			_context = context;
			_env = env;
			_cfg = cfg;
		}

		private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
		private bool IsManager => User.IsInRole(StaticUserRoles.ADMIN) || User.IsInRole(StaticUserRoles.PHARMACIST);
		private bool IsStaff => IsManager || User.IsInRole(StaticUserRoles.CASHIER) || User.IsInRole(StaticUserRoles.INVENTORY) || User.IsInRole(StaticUserRoles.ACCOUNTANT);
		private string PrescriptionFolder => Path.Combine(_env.ContentRootPath, "PrescriptionFiles");

		// ------------------------------------------------------------------ place an order (customer)

		// POST api/Orders  (multipart/form-data: itemsJson, deliveryAddress, prescription)
		[HttpPost]
		[Authorize(Roles = StaticUserRoles.PATIENT)]
		[Consumes("multipart/form-data")]
		public async Task<IActionResult> PlaceOrder([FromForm] PlaceOrderForm form)
		{
			List<OrderLineInput>? lines;
			try
			{
				lines = JsonSerializer.Deserialize<List<OrderLineInput>>(
					form.ItemsJson ?? string.Empty,
					new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
			}
			catch (JsonException)
			{
				return BadRequest("Invalid order items.");
			}

			if (lines == null || lines.Count == 0)
				return BadRequest("Your cart is empty.");
			if (lines.Any(l => l.Quantity < 1 || l.Quantity > 1000))
				return BadRequest("Quantity must be between 1 and 1000.");

			// the same medicine twice in the cart becomes one line
			var wanted = lines
				.GroupBy(l => l.MedicineId)
				.Select(g => new OrderLineInput { MedicineId = g.Key, Quantity = g.Sum(x => x.Quantity) })
				.ToList();
			var ids = wanted.Select(w => w.MedicineId).ToList();

			var medicines = await _context.medicines.AsNoTracking()
				.Where(m => ids.Contains(m.Id))
				.ToListAsync();
			if (medicines.Count != ids.Count)
				return BadRequest("One or more medicines do not exist.");

			// prescription rules
			var needsRx = medicines.Where(m => m.RequiresPrescription).ToList();
			var extension = string.Empty;
			if (needsRx.Count > 0)
			{
				if (form.Prescription == null || form.Prescription.Length == 0)
					return BadRequest("A prescription is required for: " + string.Join(", ", needsRx.Select(m => m.Name)) + ".");

				extension = Path.GetExtension(form.Prescription.FileName).ToLowerInvariant();
				if (!AllowedExtensions.Contains(extension))
					return BadRequest("Prescription must be a JPG, PNG or PDF file.");
				if (form.Prescription.Length > MaxPrescriptionBytes)
					return BadRequest("Prescription file is too large (maximum 5 MB).");
			}

			var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == CurrentUserId);
			if (user == null)
				return Unauthorized();

			var address = string.IsNullOrWhiteSpace(form.DeliveryAddress) ? user.Address : form.DeliveryAddress.Trim();
			if (address != null && address.Length > 300) address = address.Substring(0, 300);

			string? savedFile = null;

			await using var tx = await _context.Database.BeginTransactionAsync();
			try
			{
				var order = new Order
				{
					UserId = user.Id,
					CustomerName = (user.FirstName + " " + user.LastName).Trim(),
					Phone = user.Phone,
					DeliveryAddress = address,
					CreatedAt = DateTime.Now,
					Status = OrderStatus.Placed,
					PaymentMethod = "Cash on Delivery",
					PrescriptionStatus = PrescriptionStatus.NotRequired
				};

				var allocation = await AllocateAndDeductAsync(wanted, medicines);
				if (allocation.Error != null)
				{
					await tx.RollbackAsync();
					return Conflict(allocation.Error);
				}
				order.Items.AddRange(allocation.Items);

				if (needsRx.Count > 0)
				{
					Directory.CreateDirectory(PrescriptionFolder);
					savedFile = Guid.NewGuid().ToString("N") + extension;
					using (var fs = new FileStream(Path.Combine(PrescriptionFolder, savedFile), FileMode.Create))
					{
						await form.Prescription!.CopyToAsync(fs);
					}
					order.PrescriptionFile = savedFile;
					order.PrescriptionStatus = PrescriptionStatus.Pending;
				}

				order.TotalAmount = order.Items.Sum(i => i.LineTotal);

				_context.Orders.Add(order);
				await _context.SaveChangesAsync();

				order.OrderNo = "ORD-" + order.Id.ToString("D6");
				await _context.SaveChangesAsync();

				await tx.CommitAsync();
				return Created("api/Orders/" + order.Id, ToDetail(order));
			}
			catch
			{
				if (savedFile != null)
				{
					try { System.IO.File.Delete(Path.Combine(PrescriptionFolder, savedFile)); } catch { /* ignore */ }
				}
				throw;
			}
		}

		// ------------------------------------------------------------------ counter sale (staff)

		// POST api/Orders/counter : a customer is standing at the pharmacy, staff makes the bill
		[HttpPost("counter")]
		[Authorize(Roles = StaticUserRoles.SELLERS)]
		public async Task<IActionResult> CounterSale([FromBody] CounterSaleDto dto)
		{
			if (dto.Items == null || dto.Items.Count == 0)
				return BadRequest("Add at least one medicine.");
			if (dto.Items.Any(l => l.Quantity < 1 || l.Quantity > 1000))
				return BadRequest("Quantity must be between 1 and 1000.");

			Customer? customer = null;
			if (dto.CustomerId.HasValue)
			{
				customer = await _context.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == dto.CustomerId.Value);
				if (customer == null) return BadRequest("Selected customer was not found.");
			}

			var customerName = customer?.Name ?? (string.IsNullOrWhiteSpace(dto.CustomerName) ? "Walk-in Customer" : dto.CustomerName.Trim());
			if (customerName.Length > 200) customerName = customerName.Substring(0, 200);
			var phone = customer?.Phone ?? (string.IsNullOrWhiteSpace(dto.Phone) ? null : dto.Phone.Trim());
			if (phone != null && phone.Length > 30) phone = phone.Substring(0, 30);

			var wanted = dto.Items
				.GroupBy(l => l.MedicineId)
				.Select(g => new OrderLineInput { MedicineId = g.Key, Quantity = g.Sum(x => x.Quantity) })
				.ToList();
			var ids = wanted.Select(w => w.MedicineId).ToList();

			var medicines = await _context.medicines.AsNoTracking()
				.Where(m => ids.Contains(m.Id))
				.ToListAsync();
			if (medicines.Count != ids.Count)
				return BadRequest("One or more medicines do not exist.");

			var needsRx = medicines.Where(m => m.RequiresPrescription).ToList();
			if (needsRx.Count > 0 && !dto.PrescriptionChecked)
				return BadRequest("Prescription needed for: " + string.Join(", ", needsRx.Select(m => m.Name)) +
					". Ask for the prescription and tick 'Prescription checked'.");

			var staff = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == CurrentUserId);
			if (staff == null)
				return Unauthorized();

			var doctorName = string.IsNullOrWhiteSpace(dto.DoctorName) ? null : dto.DoctorName.Trim();
			if (doctorName != null && doctorName.Length > 100) doctorName = doctorName.Substring(0, 100);

			var settings = await _context.GetSettingsAsync();
			var taxPercent = dto.TaxPercent ?? settings.TaxPercent;
			if (taxPercent < 0 || taxPercent > 100)
				return BadRequest("Tax must be between 0 and 100 percent.");

			// ---- payments
			var allowedMethods = new[] { "Cash", "Card", "BankTransfer" };
			var payments = (dto.Payments ?? new List<PaymentInput>())
				.Where(p => p.Amount > 0)
				.Select(p => new PaymentInput { Method = allowedMethods.Contains(p.Method) ? p.Method : "Cash", Amount = Math.Round(p.Amount, 2) })
				.ToList();

			await using var tx = await _context.Database.BeginTransactionAsync();

			var allocation = await AllocateAndDeductAsync(wanted, medicines);
			if (allocation.Error != null)
			{
				await tx.RollbackAsync();
				return Conflict(allocation.Error);
			}

			var subtotal = allocation.Items.Sum(i => i.LineTotal);
			var discount = Math.Round(dto.DiscountAmount, 2);
			if (discount < 0 || discount > subtotal)
			{
				await tx.RollbackAsync();
				return BadRequest("Discount must be between 0 and the bill subtotal.");
			}

			// a cashier may give only a small discount; a bigger one needs the pharmacist or admin
			// (change the limit in appsettings.json -> "Discount": { "CashierMaxPercent": 5 })
			if (discount > 0 && !IsManager)
			{
				var maxPercent = decimal.TryParse(_cfg["Discount:CashierMaxPercent"], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var mp) ? mp : 5m;
				if (discount > Math.Round(subtotal * maxPercent / 100m, 2))
				{
					await tx.RollbackAsync();
					return BadRequest("Discount is more than " + maxPercent + "% of the bill. Only the pharmacist or admin can give a bigger discount.");
				}
			}
			var tax = Math.Round((subtotal - discount) * taxPercent / 100m, 2);
			var total = subtotal - discount + tax;

			// no payment lines: "Credit" means the whole bill is udhaar, anything else is a full cash sale
			if (payments.Count == 0 && dto.PaymentMethod != "Credit")
			{
				var legacy = dto.PaymentMethod == "Card" ? "Card" : "Cash";
				payments.Add(new PaymentInput { Method = legacy, Amount = total });
			}

			var paid = payments.Sum(p => p.Amount);
			var tendered = paid; // what the customer handed over, before change is taken out
			if (paid > total)
			{
				// customer gave more than the bill: the extra is returned as change from cash
				var excess = paid - total;
				var cash = payments.FirstOrDefault(p => p.Method == "Cash");
				if (cash == null || cash.Amount < excess)
				{
					await tx.RollbackAsync();
					return BadRequest("Payment is more than the bill total.");
				}
				cash.Amount -= excess;
				paid = total;
				payments = payments.Where(p => p.Amount > 0).ToList();
			}
			var due = total - paid;
			if (due > 0 && customer == null)
			{
				await tx.RollbackAsync();
				return BadRequest("Part payment needs a registered customer (select or add one). Paid " + paid + " of " + total + ".");
			}
			if (due > 0 && customer != null && customer.CreditLimit > 0)
			{
				var owedNow = await _context.CustomerLedgerEntries
					.Where(e => e.CustomerId == customer.Id)
					.SumAsync(e => (decimal?)e.Amount) ?? 0m;
				if (owedNow + due > customer.CreditLimit)
				{
					await tx.RollbackAsync();
					return BadRequest("Credit limit exceeded for " + customer.Name + ": limit " + customer.CreditLimit +
						", already owes " + owedNow + ", this bill adds " + due + ". Take more cash or raise the limit.");
				}
			}

			var order = new Order
			{
				UserId = staff.Id,
				CustomerName = customerName,
				Phone = phone,
				CustomerId = customer?.Id,
				DeliveryAddress = null,
				CreatedAt = DateTime.Now,
				Status = OrderStatus.Delivered,
				IsWalkIn = true,
				PaymentMethod = payments.Count == 0 ? "Credit" : string.Join("+", payments.Select(p => p.Method).Distinct()),
				PrescriptionStatus = needsRx.Count > 0 ? PrescriptionStatus.Approved : PrescriptionStatus.NotRequired,
				PrescriptionNote = (needsRx.Count > 0 || doctorName != null)
					? "Checked at the counter by " + staff.UserName + (doctorName != null ? " | Doctor: " + doctorName : "")
					: null,
				Items = allocation.Items,
				Subtotal = subtotal,
				DiscountAmount = discount,
				TaxPercent = taxPercent,
				TaxAmount = tax,
				TotalAmount = total,
				AmountPaid = paid,
				AmountReceived = tendered,
				Payments = payments.Select(p => new SalePayment { Method = p.Method, Amount = p.Amount, PaidAt = DateTime.Now }).ToList()
			};

			_context.Orders.Add(order);
			await _context.SaveChangesAsync();

			order.OrderNo = "BILL-" + order.Id.ToString("D6");

			foreach (var item in order.Items)
				foreach (var b in item.Batches)
					_context.LogStock(item.MedicineId, item.MedicineName, b.BatchId, b.BatchNo, "Sale", -b.Quantity, order.OrderNo, null, staff.UserName);

			if (due > 0 && customer != null)
			{
				_context.CustomerLedgerEntries.Add(new CustomerLedgerEntry
				{
					CustomerId = customer.Id,
					At = DateTime.Now,
					Type = "Sale",
					Amount = due,
					OrderId = order.Id,
					Note = order.OrderNo + " (credit)",
					CreatedBy = staff.UserName ?? "staff"
				});
			}
			await _context.SaveChangesAsync();

			await tx.CommitAsync();
			await _context.AuditAsync(User.Identity?.Name, "Counter sale", order.OrderNo + " for " + customerName + ", total " + order.TotalAmount + (due > 0 ? ", due " + due : ""));

			var saved = await _context.Orders.AsNoTracking()
				.Include(o => o.Payments)
				.Include(o => o.Items).ThenInclude(i => i.Batches)
				.FirstAsync(o => o.Id == order.Id);
			return Created("api/Orders/" + order.Id, ToDetail(saved));
		}

		// ------------------------------------------------------------------ lists

		// GET api/Orders/my : the logged-in customer's orders
		[HttpGet("my")]
		[Authorize(Roles = StaticUserRoles.PATIENT)]
		public async Task<IActionResult> MyOrders()
		{
			var uid = CurrentUserId;
			var orders = await _context.Orders.AsNoTracking()
				.Include(o => o.Items).Include(o => o.Payments)
				.Where(o => o.UserId == uid)
				.OrderByDescending(o => o.CreatedAt)
				.ToListAsync();
			return Ok(orders.Select(ToSummary));
		}

		// GET api/Orders?status=Placed : every order (admin)
		[HttpGet]
		[Authorize(Roles = StaticUserRoles.STAFF)]
		public async Task<IActionResult> AllOrders([FromQuery] string? status)
		{
			var query = _context.Orders.AsNoTracking().Include(o => o.Items).Include(o => o.Payments).AsQueryable();
			if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<OrderStatus>(status, true, out var parsed))
				query = query.Where(o => o.Status == parsed);

			var orders = await query.OrderByDescending(o => o.CreatedAt).ToListAsync();
			var stillDue = await StillDueAsync(orders.Where(o => o.CustomerId != null && o.IsWalkIn).Select(o => o.CustomerId!.Value));
			return Ok(orders.Select(o =>
			{
				var s = ToSummary(o);
				s.DueNow = stillDue.TryGetValue(o.Id, out var d) ? d : 0m;
				return s;
			}));
		}

		// GET api/Orders/5 : the bill
		[HttpGet("{id:int}")]
		public async Task<IActionResult> GetOrder(int id)
		{
			var order = await _context.Orders.AsNoTracking()
				.Include(o => o.Payments)
				.Include(o => o.Items).ThenInclude(i => i.Batches)
				.FirstOrDefaultAsync(o => o.Id == id);

			if (order == null || (!IsStaff && order.UserId != CurrentUserId))
				return NotFound("Order not found.");

			var detail = ToDetail(order);
			if (order.IsWalkIn && order.CustomerId != null && detail.DueAmount > 0)
			{
				var stillDue = await StillDueAsync(new[] { order.CustomerId.Value });
				detail.DueAmount = stillDue.TryGetValue(order.Id, out var d) ? d : 0m;
			}
			detail.HasReturns = await _context.SaleReturns.AnyAsync(r => r.OrderId == id);
			return Ok(detail);
		}

		// GET api/Orders/5/prescription : the uploaded prescription file
		[HttpGet("{id:int}/prescription")]
		public async Task<IActionResult> GetPrescription(int id)
		{
			var order = await _context.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);
			if (order == null || (!IsStaff && order.UserId != CurrentUserId))
				return NotFound("Order not found.");
			if (string.IsNullOrEmpty(order.PrescriptionFile))
				return NotFound("This order has no prescription.");

			var path = Path.Combine(PrescriptionFolder, Path.GetFileName(order.PrescriptionFile));
			if (!System.IO.File.Exists(path))
				return NotFound("Prescription file is missing.");

			var ext = Path.GetExtension(path).ToLowerInvariant();
			var contentType = ext == ".png" ? "image/png" : ext == ".pdf" ? "application/pdf" : "image/jpeg";
			return PhysicalFile(path, contentType);
		}

		// ------------------------------------------------------------------ status changes

		// POST api/Orders/5/cancel : customer (only while Placed) or admin (Placed / Confirmed)
		[HttpPost("{id:int}/cancel")]
		public async Task<IActionResult> Cancel(int id)
		{
			var order = await _context.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);
			if (order == null || (!IsManager && order.UserId != CurrentUserId))
				return NotFound("Order not found.");

			var allowed = IsManager
				? (order.IsWalkIn
					? new[] { OrderStatus.Placed, OrderStatus.Confirmed, OrderStatus.Delivered }
					: new[] { OrderStatus.Placed, OrderStatus.Confirmed })
				: new[] { OrderStatus.Placed };

			if (!allowed.Contains(order.Status))
				return Conflict("This order can no longer be cancelled (status: " + order.Status + ").");

			if (await _context.SaleReturns.AnyAsync(r => r.OrderId == id))
				return Conflict("This bill already has a return, so it cannot be voided.");

			var done = await CancelAndRestoreStockAsync(id, allowed, null, false);
			if (!done)
				return Conflict("The order status has just changed. Please refresh.");

			await _context.AuditAsync(User.Identity?.Name, order.IsWalkIn ? "Sale voided" : "Order cancelled", order.OrderNo + " (" + order.Status + ")");

			return Ok(new { message = "Order cancelled and stock restored." });
		}

		// POST api/Orders/5/confirm (admin)
		[HttpPost("{id:int}/confirm")]
		[Authorize(Roles = StaticUserRoles.MANAGERS)]
		public async Task<IActionResult> Confirm(int id)
		{
			var order = await _context.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);
			if (order == null) return NotFound("Order not found.");
			if (order.Status != OrderStatus.Placed)
				return Conflict("Only a Placed order can be confirmed (status: " + order.Status + ").");
			if (order.PrescriptionStatus == PrescriptionStatus.Pending)
				return Conflict("Verify the prescription first (approve or reject it).");

			var rows = await _context.Orders
				.Where(o => o.Id == id && o.Status == OrderStatus.Placed && o.PrescriptionStatus != PrescriptionStatus.Pending)
				.ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Confirmed));
			if (rows == 0) return Conflict("The order has just changed. Please refresh.");
			await _context.AuditAsync(User.Identity?.Name, "Order confirmed", order.OrderNo);

			return Ok(new { message = "Order confirmed." });
		}

		// POST api/Orders/5/deliver (admin)
		[HttpPost("{id:int}/deliver")]
		[Authorize(Roles = StaticUserRoles.MANAGERS)]
		public async Task<IActionResult> Deliver(int id)
		{
			var order = await _context.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);
			if (order == null) return NotFound("Order not found.");
			if (order.Status != OrderStatus.Confirmed)
				return Conflict("Only a Confirmed order can be delivered (status: " + order.Status + ").");

			var rows = await _context.Orders
				.Where(o => o.Id == id && o.Status == OrderStatus.Confirmed)
				.ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Delivered));
			if (rows == 0) return Conflict("The order has just changed. Please refresh.");

			return Ok(new { message = "Order marked as delivered." });
		}

		// POST api/Orders/5/prescription/review (admin) : approve, or reject (which cancels the order)
		[HttpPost("{id:int}/prescription/review")]
		[Authorize(Roles = StaticUserRoles.MANAGERS)]
		public async Task<IActionResult> ReviewPrescription(int id, [FromBody] PrescriptionReviewDto dto)
		{
			var order = await _context.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);
			if (order == null) return NotFound("Order not found.");
			if (order.Status != OrderStatus.Placed || order.PrescriptionStatus != PrescriptionStatus.Pending)
				return Conflict("This order has no prescription waiting for review.");

			var note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim();
			if (note != null && note.Length > 300) note = note.Substring(0, 300);

			if (dto.Approve)
			{
				var rows = await _context.Orders
					.Where(o => o.Id == id && o.Status == OrderStatus.Placed && o.PrescriptionStatus == PrescriptionStatus.Pending)
					.ExecuteUpdateAsync(s => s
						.SetProperty(o => o.PrescriptionStatus, PrescriptionStatus.Approved)
						.SetProperty(o => o.PrescriptionNote, note));
				if (rows == 0) return Conflict("The order has just changed. Please refresh.");
				await _context.AuditAsync(User.Identity?.Name, "Prescription approved", order.OrderNo);
				return Ok(new { message = "Prescription approved." });
			}

			var cancelled = await CancelAndRestoreStockAsync(
				id, new[] { OrderStatus.Placed }, note ?? "Prescription rejected.", true);
			if (!cancelled) return Conflict("The order has just changed. Please refresh.");
			await _context.AuditAsync(User.Identity?.Name, "Prescription rejected", order.OrderNo + ": " + (note ?? ""));
			return Ok(new { message = "Prescription rejected. Order cancelled and stock restored." });
		}

		// ------------------------------------------------------------------ helpers

		// Marks the order Cancelled and gives the stock back to the same batches it was taken from.
		private async Task<bool> CancelAndRestoreStockAsync(int id, OrderStatus[] fromStatuses, string? rejectNote, bool prescriptionRejected)
		{
			await using var tx = await _context.Database.BeginTransactionAsync();

			var rows = await _context.Orders
				.Where(o => o.Id == id && fromStatuses.Contains(o.Status))
				.ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));
			if (rows == 0)
			{
				await tx.RollbackAsync();
				return false;
			}

			if (prescriptionRejected)
			{
				await _context.Orders
					.Where(o => o.Id == id)
					.ExecuteUpdateAsync(s => s
						.SetProperty(o => o.PrescriptionStatus, PrescriptionStatus.Rejected)
						.SetProperty(o => o.PrescriptionNote, rejectNote));
			}

			var allocations = await _context.OrderItemBatches.AsNoTracking()
				.Include(a => a.OrderItem)
				.Where(a => a.OrderItem.OrderId == id)
				.ToListAsync();

			var cancelled = await _context.Orders.AsNoTracking().FirstAsync(o => o.Id == id);

			foreach (var a in allocations)
			{
				var batchId = a.BatchId;
				var qty = a.Quantity;
				await _context.Batches
					.Where(b => b.Id == batchId)
					.ExecuteUpdateAsync(s => s.SetProperty(b => b.QuantityRemaining, b => b.QuantityRemaining + qty));

				if (cancelled.IsWalkIn)
					_context.LogStock(a.OrderItem.MedicineId, a.OrderItem.MedicineName, a.BatchId, a.BatchNo, "Void", qty, cancelled.OrderNo, "Sale voided", User.Identity?.Name);
			}

			// a voided credit sale: the customer no longer owes it
			if (cancelled.IsWalkIn && cancelled.CustomerId.HasValue)
			{
				var owed = await _context.CustomerLedgerEntries
					.Where(e => e.OrderId == id && e.Type == "Sale")
					.SumAsync(e => (decimal?)e.Amount) ?? 0m;
				if (owed > 0)
				{
					_context.CustomerLedgerEntries.Add(new CustomerLedgerEntry
					{
						CustomerId = cancelled.CustomerId.Value,
						At = DateTime.Now,
						Type = "Return",
						Amount = -owed,
						OrderId = id,
						Note = cancelled.OrderNo + " voided",
						CreatedBy = User.Identity?.Name ?? "staff"
					});
				}
			}
			await _context.SaveChangesAsync();

			await tx.CommitAsync();
			return true;
		}

		// FEFO allocation + atomic stock deduction. The caller must already have a transaction open
		// and must roll it back when Error is not null.
		private async Task<(List<OrderItem> Items, string? Error)> AllocateAndDeductAsync(
			List<OrderLineInput> wanted, List<Medicine> medicines)
		{
			var today = DateTime.Today;
			var items = new List<OrderItem>();
			var shortages = new List<string>();
			var deductions = new List<(int BatchId, int Take)>();

			foreach (var w in wanted)
			{
				var med = medicines.First(m => m.Id == w.MedicineId);

				// the batch that expires first is sold first; expired batches are never sold
				var batches = await _context.Batches.AsNoTracking()
					.Where(b => b.MedicineId == med.Id && b.QuantityRemaining > 0 && b.ExpiryDate >= today)
					.OrderBy(b => b.ExpiryDate).ThenBy(b => b.Id)
					.ToListAsync();

				var available = batches.Sum(b => b.QuantityRemaining);
				if (available < w.Quantity)
				{
					shortages.Add(available == 0
						? med.Name + " is out of stock."
						: med.Name + ": only " + available + " available, you asked for " + w.Quantity + ".");
					continue;
				}

				var item = new OrderItem
				{
					MedicineId = med.Id,
					MedicineName = med.Name,
					Quantity = w.Quantity,
					UnitPrice = med.Price,
					LineTotal = med.Price * w.Quantity
				};

				var left = w.Quantity;
				foreach (var b in batches)
				{
					if (left == 0) break;
					var take = Math.Min(left, b.QuantityRemaining);
					item.Batches.Add(new OrderItemBatch
					{
						BatchId = b.Id,
						BatchNo = b.BatchNo,
						ExpiryDate = b.ExpiryDate,
						Quantity = take
					});
					deductions.Add((b.Id, take));
					left -= take;
				}
				items.Add(item);
			}

			if (shortages.Count > 0)
				return (items, string.Join(" ", shortages));

			// each update only succeeds if enough quantity is still there (no overselling)
			foreach (var d in deductions)
			{
				var batchId = d.BatchId;
				var take = d.Take;
				var rows = await _context.Batches
					.Where(b => b.Id == batchId && b.QuantityRemaining >= take)
					.ExecuteUpdateAsync(s => s.SetProperty(b => b.QuantityRemaining, b => b.QuantityRemaining - take));
				if (rows == 0)
					return (items, "Stock has just changed. Please check the items and try again.");
			}

			return (items, null);
		}

		// Customer payments are saved in the ledger, not on a bill. To show which bills are still unpaid, the
		// customer's current balance is matched against his credit bills newest-first (so the oldest get cleared first).
		private async Task<Dictionary<int, decimal>> StillDueAsync(IEnumerable<int> customerIds)
		{
			var result = new Dictionary<int, decimal>();
			var ids = customerIds.Distinct().ToList();
			if (ids.Count == 0) return result;

			var balances = await _context.CustomerLedgerEntries.AsNoTracking()
				.Where(e => ids.Contains(e.CustomerId))
				.GroupBy(e => e.CustomerId)
				.Select(g => new { Id = g.Key, Sum = g.Sum(x => x.Amount) })
				.ToListAsync();

			var bills = await _context.Orders.AsNoTracking()
				.Where(o => o.CustomerId != null && ids.Contains(o.CustomerId.Value) && o.IsWalkIn && o.Status != OrderStatus.Cancelled)
				.ToListAsync();

			foreach (var b in balances)
			{
				var remaining = b.Sum > 0 ? b.Sum : 0m;
				var credit = bills
					.Where(o => o.CustomerId == b.Id && o.TotalAmount > PaidOf(o))
					.OrderByDescending(o => o.CreatedAt);
				foreach (var o in credit)
				{
					var due = o.TotalAmount - PaidOf(o);
					var take = due < remaining ? due : remaining;
					result[o.Id] = take;
					remaining -= take;
				}
			}
			return result;
		}

		private static OrderSummaryDto ToSummary(Order o) => new OrderSummaryDto
		{
			Id = o.Id,
			OrderNo = o.OrderNo,
			CreatedAt = o.CreatedAt,
			CustomerName = o.CustomerName,
			IsWalkIn = o.IsWalkIn,
			Status = o.Status.ToString(),
			PrescriptionStatus = o.PrescriptionStatus.ToString(),
			TotalAmount = o.TotalAmount,
			AmountPaid = PaidOf(o),
			PaymentMethod = MethodOf(o),
			ItemCount = o.Items.Count
		};

		// old bills (made before discounts/credit existed) have no Subtotal: treat counter bills as fully paid
		private static decimal PaidOf(Order o) => o.Subtotal == 0 && o.AmountPaid == 0 && o.IsWalkIn ? o.TotalAmount : o.AmountPaid;

		private static string MethodOf(Order o) => o.Payments != null && o.Payments.Count > 0
			? string.Join("+", o.Payments.Select(p => p.Method).Distinct())
			: o.PaymentMethod;

		private static OrderDetailDto ToDetail(Order o) => new OrderDetailDto
		{
			Id = o.Id,
			OrderNo = o.OrderNo,
			CreatedAt = o.CreatedAt,
			CustomerName = o.CustomerName,
			IsWalkIn = o.IsWalkIn,
			Status = o.Status.ToString(),
			PrescriptionStatus = o.PrescriptionStatus.ToString(),
			TotalAmount = o.TotalAmount,
			AmountPaid = PaidOf(o),
			PaymentMethod = MethodOf(o),
			ItemCount = o.Items.Count,
			Subtotal = o.Subtotal > 0 ? o.Subtotal : o.Items.Sum(i => i.LineTotal),
			DiscountAmount = o.DiscountAmount,
			TaxPercent = o.TaxPercent,
			TaxAmount = o.TaxAmount,
			DueAmount = o.IsWalkIn ? o.TotalAmount - PaidOf(o) : 0,
			AmountReceived = o.AmountReceived,
			ChangeGiven = o.IsWalkIn && o.AmountReceived > PaidOf(o) ? o.AmountReceived - PaidOf(o) : 0,
			CustomerId = o.CustomerId,
			Payments = o.Payments == null ? new List<PaymentDto>() : o.Payments.Select(p => new PaymentDto { Method = p.Method, Amount = p.Amount }).ToList(),
			Phone = o.Phone,
			DeliveryAddress = o.DeliveryAddress,
			HasPrescription = !string.IsNullOrEmpty(o.PrescriptionFile),
			PrescriptionNote = o.PrescriptionNote,
			Items = o.Items.Select(i => new OrderItemDto
			{
				OrderItemId = i.Id,
				ReturnedQuantity = i.ReturnedQuantity,
				MedicineId = i.MedicineId,
				MedicineName = i.MedicineName,
				Quantity = i.Quantity,
				UnitPrice = i.UnitPrice,
				LineTotal = i.LineTotal,
				Batches = i.Batches.Select(b => new OrderBatchDto
				{
					BatchNo = b.BatchNo,
					ExpiryDate = b.ExpiryDate,
					Quantity = b.Quantity
				}).ToList()
			}).ToList()
		};
	}
}
