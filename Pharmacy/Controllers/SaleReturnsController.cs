namespace Pharmacy.Controllers
{
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.STAFF)]
	public class SaleReturnsController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public SaleReturnsController(PharmacyDbContext context)
		{
			_context = context;
		}

		// GET api/SaleReturns
		[HttpGet]
		public async Task<IActionResult> GetAll([FromQuery] int? orderId)
		{
			var query = _context.SaleReturns.AsNoTracking().Include(r => r.Items).Include(r => r.Order).AsQueryable();
			if (orderId.HasValue) query = query.Where(r => r.OrderId == orderId.Value);
			var list = await query.OrderByDescending(r => r.At).Take(300).ToListAsync();
			return Ok(list.Select(r => new
			{
				r.Id,
				r.ReturnNo,
				r.OrderId,
				OrderNo = r.Order.OrderNo,
				CustomerName = r.Order.CustomerName,
				r.At,
				r.CreatedBy,
				r.Reason,
				r.Restocked,
				r.RefundAmount,
				r.CashRefund,
				r.LedgerAdjustment,
				Items = r.Items.Select(i => new { i.MedicineName, i.Quantity, i.UnitPrice, i.RefundAmount })
			}));
		}

		// POST api/SaleReturns : customer brings medicine back
		[HttpPost]
		[Authorize(Roles = StaticUserRoles.MANAGERS)]
		public async Task<IActionResult> Create([FromBody] SaleReturnInput dto)
		{
			if (dto.Items == null || dto.Items.Count == 0 || dto.Items.All(i => i.Quantity <= 0))
				return BadRequest("Choose at least one item and quantity to return.");
			if (dto.Items.Any(i => i.Quantity < 0)) return BadRequest("Quantity cannot be negative.");

			var order = await _context.Orders.AsNoTracking()
				.Include(o => o.Items).ThenInclude(i => i.Batches)
				.FirstOrDefaultAsync(o => o.Id == dto.OrderId);
			if (order == null) return NotFound("Bill not found.");
			if (!order.IsWalkIn || order.Status != OrderStatus.Delivered)
				return BadRequest("Only completed counter bills can be returned.");

			var lines = dto.Items.Where(i => i.Quantity > 0)
				.GroupBy(i => i.OrderItemId)
				.Select(g => new ReturnLineInput { OrderItemId = g.Key, Quantity = g.Sum(x => x.Quantity) }).ToList();

			var user = User.Identity?.Name ?? "staff";
			var factor = order.Subtotal > 0 ? order.TotalAmount / order.Subtotal : 1m;

			await using var tx = await _context.Database.BeginTransactionAsync();

			var ret = new SaleReturn
			{
				OrderId = order.Id,
				At = DateTime.Now,
				CreatedBy = user,
				Reason = string.IsNullOrWhiteSpace(dto.Reason) ? null : (dto.Reason.Trim().Length > 300 ? dto.Reason.Trim().Substring(0, 300) : dto.Reason.Trim()),
				Restocked = dto.Restock
			};

			foreach (var l in lines)
			{
				var item = order.Items.FirstOrDefault(i => i.Id == l.OrderItemId);
				if (item == null)
				{
					await tx.RollbackAsync();
					return BadRequest("An item does not belong to this bill.");
				}
				var itemId = item.Id;
				var qty = l.Quantity;
				var rows = await _context.OrderItems
					.Where(i => i.Id == itemId && i.Quantity - i.ReturnedQuantity >= qty)
					.ExecuteUpdateAsync(s => s.SetProperty(i => i.ReturnedQuantity, i => i.ReturnedQuantity + qty));
				if (rows == 0)
				{
					await tx.RollbackAsync();
					return Conflict(item.MedicineName + ": cannot return " + qty + " (already returned or more than sold).");
				}

				// give the units back to the batches they were sold from
				var left = qty;
				foreach (var a in item.Batches.OrderBy(b => b.Id))
				{
					if (left == 0) break;
					var room = a.Quantity - a.ReturnedQuantity;
					if (room <= 0) continue;
					var give = Math.Min(left, room);
					var allocId = a.Id;
					var batchId = a.BatchId;
					await _context.OrderItemBatches.Where(x => x.Id == allocId)
						.ExecuteUpdateAsync(s => s.SetProperty(x => x.ReturnedQuantity, x => x.ReturnedQuantity + give));
					if (dto.Restock)
					{
						await _context.Batches.Where(b => b.Id == batchId)
							.ExecuteUpdateAsync(s => s.SetProperty(b => b.QuantityRemaining, b => b.QuantityRemaining + give));
						_context.LogStock(item.MedicineId, item.MedicineName, a.BatchId, a.BatchNo, "Return", give, order.OrderNo, ret.Reason, user);
					}
					else
					{
						_context.LogStock(item.MedicineId, item.MedicineName, a.BatchId, a.BatchNo, "ReturnWrittenOff", 0, order.OrderNo, "Returned damaged/expired, not restocked (" + give + ")", user);
					}
					left -= give;
				}

				var refund = Math.Round(item.UnitPrice * qty * factor, 2);
				ret.Items.Add(new SaleReturnItem
				{
					OrderItemId = item.Id,
					MedicineId = item.MedicineId,
					MedicineName = item.MedicineName,
					Quantity = qty,
					UnitPrice = item.UnitPrice,
					RefundAmount = refund
				});
			}

			ret.RefundAmount = ret.Items.Sum(i => i.RefundAmount);

			// first reduce what the customer still owes, the rest is paid back in cash
			decimal ledgerAdj = 0;
			if (order.CustomerId.HasValue)
			{
				var owed = await _context.CustomerLedgerEntries
					.Where(e => e.CustomerId == order.CustomerId.Value)
					.SumAsync(e => (decimal?)e.Amount) ?? 0m;
				ledgerAdj = Math.Max(0, Math.Min(ret.RefundAmount, owed));
			}
			ret.LedgerAdjustment = ledgerAdj;
			ret.CashRefund = ret.RefundAmount - ledgerAdj;

			_context.SaleReturns.Add(ret);
			await _context.SaveChangesAsync();
			ret.ReturnNo = "RET-" + ret.Id.ToString("D6");

			if (ledgerAdj > 0)
			{
				_context.CustomerLedgerEntries.Add(new CustomerLedgerEntry
				{
					CustomerId = order.CustomerId!.Value,
					At = DateTime.Now,
					Type = "Return",
					Amount = -ledgerAdj,
					OrderId = order.Id,
					Note = ret.ReturnNo + " against " + order.OrderNo,
					CreatedBy = user
				});
			}
			await _context.SaveChangesAsync();
			await tx.CommitAsync();

			await _context.AuditAsync(user, "Sales return", ret.ReturnNo + " on " + order.OrderNo + ", refund " + ret.RefundAmount + (dto.Restock ? "" : " (not restocked)"));
			return Ok(new { ret.Id, ret.ReturnNo, ret.RefundAmount, ret.CashRefund, ret.LedgerAdjustment, message = "Return saved." });
		}
	}
}
