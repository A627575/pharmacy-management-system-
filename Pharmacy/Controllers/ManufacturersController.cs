namespace Pharmacy.Controllers
{
	// Pharmaceutical companies used by the medicine catalog.
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.STAFF)]
	public class ManufacturersController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public ManufacturersController(PharmacyDbContext context)
		{
			_context = context;
		}

		// GET api/Manufacturers
		[HttpGet]
		public async Task<IActionResult> GetAll()
		{
			var rows = await _context.Manufacturers.AsNoTracking()
				.OrderBy(m => m.Name)
				.Select(m => new { m.Id, m.Name, MedicineCount = _context.medicines.Count(x => x.ManufacturerId == m.Id) })
				.ToListAsync();
			return Ok(rows);
		}

		// POST api/Manufacturers
		[HttpPost]
		[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM)]
		public async Task<IActionResult> Add([FromBody] ManufacturerDto dto)
		{
			var name = dto.Name.Trim();
			if (name.Length == 0) return BadRequest("Name is required.");
			if (await _context.Manufacturers.AnyAsync(m => m.Name.ToLower() == name.ToLower()))
				return Conflict("This company already exists.");

			var entity = new Manufacturer { Name = name };
			_context.Manufacturers.Add(entity);
			await _context.SaveChangesAsync();
			return Ok(new { entity.Id, entity.Name });
		}

		// PUT api/Manufacturers/5
		[HttpPut("{id:int}")]
		[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM)]
		public async Task<IActionResult> Update(int id, [FromBody] ManufacturerDto dto)
		{
			var entity = await _context.Manufacturers.FindAsync(id);
			if (entity == null) return NotFound("Company not found.");

			var name = dto.Name.Trim();
			if (name.Length == 0) return BadRequest("Name is required.");
			if (await _context.Manufacturers.AnyAsync(m => m.Id != id && m.Name.ToLower() == name.ToLower()))
				return Conflict("Another company already has this name.");

			entity.Name = name;
			await _context.SaveChangesAsync();
			return Ok(new { entity.Id, entity.Name });
		}

		// DELETE api/Manufacturers/5
		[HttpDelete("{id:int}")]
		[Authorize(Roles = StaticUserRoles.INVENTORY_TEAM)]
		public async Task<IActionResult> Delete(int id)
		{
			var entity = await _context.Manufacturers.FindAsync(id);
			if (entity == null) return NotFound("Company not found.");

			if (await _context.medicines.AnyAsync(m => m.ManufacturerId == id))
				return Conflict("This company still has medicines in the catalog.");

			_context.Manufacturers.Remove(entity);
			await _context.SaveChangesAsync();
			return Ok();
		}
	}
}
