namespace Pharmacy.Controllers
{
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.ADMIN)]
	public class AuditController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public AuditController(PharmacyDbContext context)
		{
			_context = context;
		}

		// GET api/Audit?search=void&take=200
		[HttpGet]
		public async Task<IActionResult> Get([FromQuery] string? search, [FromQuery] int take = 200)
		{
			if (take < 1) take = 1;
			if (take > 1000) take = 1000;

			var query = _context.AuditLogs.AsNoTracking().AsQueryable();
			if (!string.IsNullOrWhiteSpace(search))
			{
				var s = search.Trim();
				query = query.Where(a => a.UserName.Contains(s) || a.Action.Contains(s) || a.Details.Contains(s));
			}

			var rows = await query.OrderByDescending(a => a.At).ThenByDescending(a => a.Id).Take(take).ToListAsync();
			return Ok(rows);
		}
	}
}
