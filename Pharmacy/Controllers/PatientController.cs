namespace Pharmacy.Controllers
{
	// Online shop customers (people who registered themselves on the website). Admin only.
	// These are different from counter customers (the udhaar list in Customer Ledger).
	[Route("api/[controller]")]
	[ApiController]
	[Authorize(Roles = StaticUserRoles.ADMIN)]
	public class PatientController : ControllerBase
	{
		private readonly UserManager<ApplicationUser> _userManager;
		private readonly PharmacyDbContext _context;

		public PatientController(UserManager<ApplicationUser> userManager, PharmacyDbContext context)
		{
			_userManager = userManager;
			_context = context;
		}

		private static bool IsBlocked(ApplicationUser u) => u.LockoutEnd != null && u.LockoutEnd > DateTimeOffset.UtcNow;

		// GET api/Patient : all online customers, with how many orders each has placed
		[HttpGet]
		public async Task<IActionResult> GetAllPatients()
		{
			var users = await _userManager.GetUsersInRoleAsync(StaticUserRoles.PATIENT);
			var orderCounts = await _context.Orders.AsNoTracking()
				.GroupBy(o => o.UserId)
				.Select(g => new { UserId = g.Key, Count = g.Count() })
				.ToListAsync();
			var countById = orderCounts.ToDictionary(x => x.UserId, x => x.Count);

			var rows = users.OrderBy(u => u.UserName).Select(u => new
			{
				u.UserName,
				u.FirstName,
				u.LastName,
				u.Email,
				u.Phone,
				u.Address,
				Orders = countById.TryGetValue(u.Id, out var n) ? n : 0,
				IsBlocked = IsBlocked(u)
			}).ToList();
			return Ok(rows);
		}

		private async Task<(ApplicationUser? user, IActionResult? error)> FindPatientAsync(string username)
		{
			var user = await _userManager.FindByNameAsync(username);
			if (user == null) return (null, NotFound("Customer not found."));
			if (!await _userManager.IsInRoleAsync(user, StaticUserRoles.PATIENT))
				return (null, BadRequest("This account is not an online customer."));
			return (user, null);
		}

		// POST api/Patient/{username}/block : the customer can no longer log in (orders stay in the records)
		[HttpPost("{username}/block")]
		public async Task<IActionResult> Block(string username)
		{
			var (user, error) = await FindPatientAsync(username);
			if (error != null) return error;
			await _userManager.SetLockoutEnabledAsync(user!, true);
			await _userManager.SetLockoutEndDateAsync(user!, DateTimeOffset.MaxValue);
			await _context.AuditAsync(User.Identity?.Name, "Online customer blocked", user!.UserName ?? "");
			return Ok("Customer blocked.");
		}

		// POST api/Patient/{username}/unblock
		[HttpPost("{username}/unblock")]
		public async Task<IActionResult> Unblock(string username)
		{
			var (user, error) = await FindPatientAsync(username);
			if (error != null) return error;
			await _userManager.SetLockoutEndDateAsync(user!, null);
			await _context.AuditAsync(User.Identity?.Name, "Online customer unblocked", user!.UserName ?? "");
			return Ok("Customer unblocked.");
		}

		// DELETE api/Patient/{username} : only possible while the customer has no orders
		[HttpDelete("{username}")]
		public async Task<IActionResult> DeletePatient(string username)
		{
			var (user, error) = await FindPatientAsync(username);
			if (error != null) return error;

			var orders = await _context.Orders.CountAsync(o => o.UserId == user!.Id);
			if (orders > 0)
				return BadRequest("This customer has " + orders + (orders == 1 ? " order" : " orders") + " in the records, so the account cannot be deleted. Use Block instead.");

			var result = await _userManager.DeleteAsync(user!);
			if (!result.Succeeded) return BadRequest("The account could not be deleted.");
			await _context.AuditAsync(User.Identity?.Name, "Online customer deleted", username);
			return Ok("Customer deleted.");
		}
	}
}
