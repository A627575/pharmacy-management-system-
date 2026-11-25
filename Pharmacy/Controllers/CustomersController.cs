namespace Pharmacy.Controllers
{
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.MONEY)]
	public class CustomersController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public CustomersController(PharmacyDbContext context)
		{
			_context = context;
		}

		private async Task<Dictionary<int, decimal>> BalancesAsync()
		{
			var rows = await _context.CustomerLedgerEntries.AsNoTracking()
				.GroupBy(e => e.CustomerId)
				.Select(g => new { Id = g.Key, Sum = g.Sum(e => e.Amount) })
				.ToListAsync();
			return rows.ToDictionary(r => r.Id, r => r.Sum);
		}

		// GET api/Customers?search=ali
		[HttpGet]
		public async Task<IActionResult> GetAll([FromQuery] string? search)
		{
			var query = _context.Customers.AsNoTracking().AsQueryable();
			if (!string.IsNullOrWhiteSpace(search))
			{
				var q = search.Trim();
				query = query.Where(c => c.Name.Contains(q) || (c.Phone != null && c.Phone.Contains(q)));
			}
			var list = await query.OrderBy(c => c.Name).Take(300).ToListAsync();
			var balances = await BalancesAsync();
			return Ok(list.Select(c => new
			{
				c.Id,
				c.Name,
				c.Phone,
				c.Address,
				c.CreditLimit,
				Balance = balances.TryGetValue(c.Id, out var b) ? b : 0m
			}));
		}

		// GET api/Customers/refills?minDays=20&maxDays=45
		// Registered customers who bought something between minDays and maxDays ago and have not bought since:
		// a monthly-medicine customer is probably running out, so the shop can remind them.
		[HttpGet("refills")]
		public async Task<IActionResult> Refills([FromQuery] int minDays = 20, [FromQuery] int maxDays = 45)
		{
			if (minDays < 0) minDays = 0;
			if (maxDays > 365) maxDays = 365;
			if (maxDays < minDays) maxDays = minDays;
			var newest = DateTime.Today.AddDays(-minDays).AddDays(1);
			var oldest = DateTime.Today.AddDays(-maxDays);

			var orders = await _context.Orders.AsNoTracking()
				.Include(o => o.Customer)
				.Include(o => o.Items)
				.Where(o => o.CustomerId != null && o.Status != OrderStatus.Cancelled && o.CreatedAt >= oldest)
				.ToListAsync();

			var boughtSince = new HashSet<int>(orders.Where(o => o.CreatedAt >= newest).Select(o => o.CustomerId!.Value));

			var result = orders
				.Where(o => o.CreatedAt < newest && o.Customer != null && !boughtSince.Contains(o.CustomerId!.Value))
				.GroupBy(o => o.CustomerId!.Value)
				.Select(g =>
				{
					var last = g.OrderByDescending(o => o.CreatedAt).First();
					return new
					{
						CustomerId = g.Key,
						Name = last.Customer!.Name,
						Phone = last.Customer.Phone,
						LastBought = last.CreatedAt,
						DaysAgo = (int)(DateTime.Today - last.CreatedAt.Date).TotalDays,
						Medicines = g.SelectMany(o => o.Items).Select(i => i.MedicineName).Distinct().ToList()
					};
				})
				.OrderByDescending(r => r.DaysAgo)
				.ToList();

			return Ok(result);
		}

		// POST api/Customers
		[HttpPost]
		public async Task<IActionResult> Create([FromBody] CustomerInput dto)
		{
			if (string.IsNullOrWhiteSpace(dto.Name)) return BadRequest("Customer name is required.");
			var name = dto.Name.Trim();
			var phone = string.IsNullOrWhiteSpace(dto.Phone) ? null : dto.Phone.Trim();
			if (name.Length > 200 || (phone != null && phone.Length > 30)) return BadRequest("Name or phone is too long.");
			if (dto.CreditLimit.HasValue && dto.CreditLimit.Value < 0) return BadRequest("Credit limit cannot be negative.");
			if (phone != null && await _context.Customers.AnyAsync(c => c.Phone == phone))
				return Conflict("A customer with this phone number already exists.");

			var c = new Customer
			{
				Name = name,
				Phone = phone,
				Address = string.IsNullOrWhiteSpace(dto.Address) ? null : dto.Address.Trim(),
				CreatedAt = DateTime.Now,
				CreditLimit = dto.CreditLimit ?? 0m
			};
			_context.Customers.Add(c);
			await _context.SaveChangesAsync();
			await _context.AuditAsync(User.Identity?.Name, "Customer added", name);
			return Ok(new { c.Id, c.Name, c.Phone, c.Address, c.CreditLimit, Balance = 0m });
		}

		// PUT api/Customers/5
		[HttpPut("{id:int}")]
		public async Task<IActionResult> Update(int id, [FromBody] CustomerInput dto)
		{
			var c = await _context.Customers.FindAsync(id);
			if (c == null) return NotFound("Customer not found.");
			if (string.IsNullOrWhiteSpace(dto.Name)) return BadRequest("Customer name is required.");
			var phone = string.IsNullOrWhiteSpace(dto.Phone) ? null : dto.Phone.Trim();
			if (phone != null && await _context.Customers.AnyAsync(x => x.Phone == phone && x.Id != id))
				return Conflict("Another customer already has this phone number.");
			c.Name = dto.Name.Trim();
			c.Phone = phone;
			c.Address = string.IsNullOrWhiteSpace(dto.Address) ? null : dto.Address.Trim();
			if (dto.CreditLimit.HasValue)
			{
				if (dto.CreditLimit.Value < 0) return BadRequest("Credit limit cannot be negative.");
				c.CreditLimit = dto.CreditLimit.Value;
			}
			await _context.SaveChangesAsync();
			return Ok(new { c.Id, c.Name, c.Phone, c.Address, c.CreditLimit });
		}

		// GET api/Customers/5 : details + ledger (udhaar) + purchase history
		[HttpGet("{id:int}")]
		public async Task<IActionResult> Get(int id)
		{
			var c = await _context.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
			if (c == null) return NotFound("Customer not found.");

			var entries = await _context.CustomerLedgerEntries.AsNoTracking()
				.Where(e => e.CustomerId == id).OrderBy(e => e.At).ThenBy(e => e.Id).ToListAsync();
			decimal running = 0;
			var ledger = entries.Select(e =>
			{
				running += e.Amount;
				return new { e.Id, e.At, e.Type, e.Amount, e.PaymentMethod, e.OrderId, e.Note, e.CreatedBy, Balance = running };
			}).Reverse().ToList();

			var orders = await _context.Orders.AsNoTracking()
				.Where(o => o.CustomerId == id)
				.OrderByDescending(o => o.CreatedAt).Take(50)
				.Select(o => new { o.Id, o.OrderNo, o.CreatedAt, o.TotalAmount, o.Status, Lines = o.Items.Select(i => new { i.MedicineName, i.Quantity }).ToList() })
				.ToListAsync();
			var orderRows = orders.Select(o => new
			{
				o.Id, o.OrderNo, o.CreatedAt, o.TotalAmount,
				Status = o.Status.ToString(),
				Items = o.Lines.Select(i => i.MedicineName + " x" + i.Quantity).ToList()
			}).ToList();

			return Ok(new { c.Id, c.Name, c.Phone, c.Address, Balance = running, Ledger = ledger, Orders = orderRows });
		}

		// POST api/Customers/5/payment : customer pays back part of his udhaar
		[HttpPost("{id:int}/payment")]
		public async Task<IActionResult> ReceivePayment(int id, [FromBody] CustomerPaymentInput dto)
		{
			var c = await _context.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
			if (c == null) return NotFound("Customer not found.");
			var amount = Math.Round(dto.Amount, 2);
			if (amount <= 0) return BadRequest("Enter an amount greater than 0.");

			var balance = await _context.CustomerLedgerEntries.Where(e => e.CustomerId == id).SumAsync(e => (decimal?)e.Amount) ?? 0m;
			if (amount > balance) return BadRequest("This customer only owes " + balance + ".");

			var method = new[] { "Cash", "Card", "BankTransfer" }.Contains(dto.Method) ? dto.Method! : "Cash";
			_context.CustomerLedgerEntries.Add(new CustomerLedgerEntry
			{
				CustomerId = id,
				At = DateTime.Now,
				Type = "Payment",
				Amount = -amount,
				PaymentMethod = method,
				Note = string.IsNullOrWhiteSpace(dto.Note) ? "Payment received" : dto.Note.Trim(),
				CreatedBy = User.Identity?.Name ?? "staff"
			});
			await _context.SaveChangesAsync();
			await _context.AuditAsync(User.Identity?.Name, "Customer payment", c.Name + " paid " + amount + " (" + method + ")");
			return Ok(new { message = "Payment received.", balance = balance - amount });
		}
	}
}
