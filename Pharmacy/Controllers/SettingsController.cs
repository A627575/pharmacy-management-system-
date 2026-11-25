namespace Pharmacy.Controllers
{
	[Route("api/[controller]")]
	[ApiController]
	public class SettingsController : ControllerBase
	{
		private readonly PharmacyDbContext _context;

		public SettingsController(PharmacyDbContext context)
		{
			_context = context;
		}

		// GET api/Settings/public : shop name for the login page
		[HttpGet("public")]
		[AllowAnonymous]
		public async Task<IActionResult> GetPublic()
		{
			var s = await _context.GetSettingsAsync();
			return Ok(new { s.ShopName });
		}

		[HttpGet]
		[Authorize(Roles = StaticUserRoles.STAFF)]
		public async Task<IActionResult> Get()
		{
			return Ok(await _context.GetSettingsAsync());
		}

		[HttpPut]
		[Authorize(Roles = StaticUserRoles.ADMIN)]
		public async Task<IActionResult> Update([FromBody] SettingsInput dto)
		{
			if (string.IsNullOrWhiteSpace(dto.ShopName)) return BadRequest("Shop name is required.");
			if (dto.TaxPercent < 0 || dto.TaxPercent > 100) return BadRequest("Tax must be between 0 and 100.");
			if (dto.LowStockThreshold < 0 || dto.ExpiryAlertDays < 1) return BadRequest("Low stock limit and expiry days are not valid.");

			var s = await _context.GetSettingsAsync();
			s.ShopName = dto.ShopName.Trim();
			s.Address = string.IsNullOrWhiteSpace(dto.Address) ? null : dto.Address.Trim();
			s.Phone = string.IsNullOrWhiteSpace(dto.Phone) ? null : dto.Phone.Trim();
			s.TaxPercent = Math.Round(dto.TaxPercent, 2);
			s.LowStockThreshold = dto.LowStockThreshold;
			s.ExpiryAlertDays = dto.ExpiryAlertDays;
			s.ReceiptFooter = string.IsNullOrWhiteSpace(dto.ReceiptFooter) ? null : dto.ReceiptFooter.Trim();
			s.PaymentInfo = string.IsNullOrWhiteSpace(dto.PaymentInfo) ? null : dto.PaymentInfo.Trim();
			if (s.PaymentInfo != null && s.PaymentInfo.Length > 500) s.PaymentInfo = s.PaymentInfo.Substring(0, 500);
			await _context.SaveChangesAsync();
			await _context.AuditAsync(User.Identity?.Name, "Settings changed", s.ShopName + ", tax " + s.TaxPercent + "%");
			return Ok(s);
		}
	}
}
