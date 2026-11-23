
namespace Pharmacy.Controllers
{
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM)]
	public class SuppliersController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public SuppliersController(PharmacyDbContext context)
		{
			_context = context;
		}

		[HttpGet]
		public async Task<IActionResult> GetAll()
		{
			var suppliers = await _context.Suppliers
				.AsNoTracking()
				.OrderBy(s => s.Name)
				.Select(s => new { s.Id, s.Name, s.Phone, s.Address })
				.ToListAsync();

			return Ok(suppliers);
		}

		[HttpGet("{id}")]
		public async Task<IActionResult> GetById(int id)
		{
			var supplier = await _context.Suppliers
				.AsNoTracking()
				.Where(s => s.Id == id)
				.Select(s => new { s.Id, s.Name, s.Phone, s.Address })
				.FirstOrDefaultAsync();

			if (supplier == null)
				return NotFound("Supplier not found.");

			return Ok(supplier);
		}

		[HttpPost]
		public async Task<IActionResult> Create(SupplierDto dto)
		{
			var supplier = new Supplier
			{
				Name = dto.Name.Trim(),
				Phone = dto.Phone,
				Address = dto.Address
			};

			_context.Suppliers.Add(supplier);
			await _context.SaveChangesAsync();

			return CreatedAtAction(nameof(GetById), new { id = supplier.Id },
				new { supplier.Id, supplier.Name, supplier.Phone, supplier.Address });
		}

		[HttpPut("{id}")]
		public async Task<IActionResult> Update(int id, SupplierDto dto)
		{
			var supplier = await _context.Suppliers.FindAsync(id);
			if (supplier == null)
				return NotFound("Supplier not found.");

			supplier.Name = dto.Name.Trim();
			supplier.Phone = dto.Phone;
			supplier.Address = dto.Address;
			await _context.SaveChangesAsync();

			return Ok(new { supplier.Id, supplier.Name, supplier.Phone, supplier.Address });
		}

		[HttpDelete("{id}")]
		public async Task<IActionResult> Delete(int id)
		{
			var supplier = await _context.Suppliers.FindAsync(id);
			if (supplier == null)
				return NotFound("Supplier not found.");

			var hasReceipts = await _context.GoodsReceipts.AnyAsync(g => g.SupplierId == id);
			if (hasReceipts)
				return Conflict("This supplier has goods receipts and cannot be deleted.");

			_context.Suppliers.Remove(supplier);
			await _context.SaveChangesAsync();

			return Ok("Supplier deleted successfully.");
		}
	}
}
