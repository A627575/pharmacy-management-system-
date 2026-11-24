
namespace Pharmacy.Controllers
{
	[Route("api/[controller]")]
	[ApiController]
	public class AuthController : ControllerBase
	{
		private readonly UserManager<ApplicationUser> _userManager;
		private readonly RoleManager<IdentityRole> _roleManager;
		private readonly IConfiguration _configuration;
		private readonly PharmacyDbContext _context;
		public AuthController(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager, IConfiguration configuration, PharmacyDbContext context)
		{
			_userManager = userManager;
			_roleManager = roleManager;
			_configuration = configuration;
			_context = context;
		}

		private static readonly string[] StaffRoles =
			{ StaticUserRoles.ADMIN, StaticUserRoles.PHARMACIST, StaticUserRoles.CASHIER, StaticUserRoles.INVENTORY, StaticUserRoles.ACCOUNTANT };

		// Roles are also created automatically when the application starts.
		[HttpPost]
		[Route("seed-roles")]
		[Authorize(Roles = StaticUserRoles.ADMIN)]
		public async Task<IActionResult> SeedRoles()
		{
			var wanted = new[] { StaticUserRoles.ADMIN, StaticUserRoles.PATIENT, StaticUserRoles.PHARMACIST, StaticUserRoles.CASHIER, StaticUserRoles.INVENTORY, StaticUserRoles.ACCOUNTANT };
			foreach (var role in wanted)
			{
				if (!await _roleManager.RoleExistsAsync(role))
					await _roleManager.CreateAsync(new IdentityRole(role));
			}
			return Ok("Roles are ready");
		}

		[HttpPost]
		[Route("register")]
		public async Task<IActionResult> Register([FromBody] RegisterDto registerDto)
		{
			var isExistsUser = await _userManager.FindByNameAsync(registerDto.UserName);

			if (isExistsUser != null)
				return BadRequest("username Already Exist");



			ApplicationUser newUser = new ApplicationUser()
			{
				FirstName = registerDto.FirstName,
				LastName = registerDto.LastName,	
				Email = registerDto.Email,
				UserName = registerDto.UserName,
				Address = registerDto.Address,
				Phone = registerDto.Phone,
				SecurityStamp = Guid.NewGuid().ToString(),
			};

			var createUserResult = await _userManager.CreateAsync(newUser, registerDto.Password);

			if (!createUserResult.Succeeded)
			{
				var errorString = "User Creation Failed Beacause: ";
				foreach (var error in createUserResult.Errors)
				{
					errorString += " # " + error.Description;
				}
				return BadRequest(errorString);

			}

			// Add a Default USER Role to all users
			await _userManager.AddToRoleAsync(newUser, StaticUserRoles.PATIENT);

			return Ok("User Created Successfully");

		}

		[HttpPost]
		[Route("Make-Admin")]
		[Authorize(Roles = StaticUserRoles.ADMIN)]
		public async Task<IActionResult> MakeAdmin(UpdatePermissionDto updatePermissionDto)
		{
			var user = await _userManager.FindByNameAsync(updatePermissionDto.UserName);

			if (user is null)
				return BadRequest("Invalid UserName!!!!");

			await _userManager.AddToRoleAsync(user, StaticUserRoles.ADMIN);
			await _userManager.RemoveFromRoleAsync(user, StaticUserRoles.PATIENT);

			return Ok("User is Admin now");
		}


		// ------------------------------------------------------------------ staff management (admin only)

		// GET api/Auth/staff
		[HttpGet("staff")]
		[Authorize(Roles = StaticUserRoles.ADMIN)]
		public async Task<IActionResult> GetStaff()
		{
			var result = new List<StaffDto>();
			foreach (var role in StaffRoles)
			{
				var users = await _userManager.GetUsersInRoleAsync(role);
				foreach (var u in users)
				{
					result.Add(new StaffDto
					{
						UserName = u.UserName ?? "",
						FullName = ((u.FirstName ?? "") + " " + (u.LastName ?? "")).Trim(),
						Email = u.Email,
						Phone = u.Phone,
						Role = role,
						IsDisabled = await _userManager.IsLockedOutAsync(u)
					});
				}
			}
			return Ok(result.OrderBy(r => r.Role).ThenBy(r => r.UserName));
		}

		// POST api/Auth/staff
		[HttpPost("staff")]
		[Authorize(Roles = StaticUserRoles.ADMIN)]
		public async Task<IActionResult> CreateStaff([FromBody] CreateStaffDto dto)
		{
			var role = (dto.Role ?? "").Trim().ToUpperInvariant();
			if (!StaffRoles.Contains(role))
				return BadRequest("Role must be ADMIN, PHARMACIST, CASHIER, INVENTORY or ACCOUNTANT.");

			if (await _userManager.FindByNameAsync(dto.UserName) != null)
				return BadRequest("Username already exists.");

			var user = new ApplicationUser
			{
				FirstName = dto.FirstName.Trim(),
				LastName = dto.LastName.Trim(),
				UserName = dto.UserName.Trim(),
				Email = dto.Email.Trim(),
				Phone = string.IsNullOrWhiteSpace(dto.Phone) ? "-" : dto.Phone.Trim(),
				Address = string.IsNullOrWhiteSpace(dto.Address) ? "-" : dto.Address.Trim(),
				SecurityStamp = Guid.NewGuid().ToString(),
			};

			var created = await _userManager.CreateAsync(user, dto.Password);
			if (!created.Succeeded)
				return BadRequest("Could not create user: " + string.Join(" # ", created.Errors.Select(e => e.Description)));

			await _userManager.AddToRoleAsync(user, role);
			await _context.AuditAsync(User.Identity?.Name, "Staff created", user.UserName + " as " + role);
			return Ok("Staff account created.");
		}

		// POST api/Auth/staff/{userName}/disable
		[HttpPost("staff/{userName}/disable")]
		[Authorize(Roles = StaticUserRoles.ADMIN)]
		public async Task<IActionResult> DisableStaff(string userName)
		{
			var user = await _userManager.FindByNameAsync(userName);
			if (user == null) return NotFound("User not found.");
			if (string.Equals(user.UserName, User.Identity?.Name, StringComparison.OrdinalIgnoreCase))
				return BadRequest("You cannot disable your own account.");

			await _userManager.SetLockoutEnabledAsync(user, true);
			await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
			await _context.AuditAsync(User.Identity?.Name, "Staff disabled", user.UserName ?? "");
			return Ok("Account disabled.");
		}

		// POST api/Auth/staff/{userName}/enable
		[HttpPost("staff/{userName}/enable")]
		[Authorize(Roles = StaticUserRoles.ADMIN)]
		public async Task<IActionResult> EnableStaff(string userName)
		{
			var user = await _userManager.FindByNameAsync(userName);
			if (user == null) return NotFound("User not found.");

			await _userManager.SetLockoutEndDateAsync(user, null);
			await _context.AuditAsync(User.Identity?.Name, "Staff enabled", user.UserName ?? "");
			return Ok("Account enabled.");
		}

		// POST api/Auth/change-password : any logged-in user changes his own password
		[HttpPost("change-password")]
		[Authorize]
		public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto dto)
		{
			var user = await _userManager.FindByNameAsync(User.Identity?.Name ?? "");
			if (user == null) return NotFound("User not found.");

			var result = await _userManager.ChangePasswordAsync(user, dto.CurrentPassword, dto.NewPassword);
			if (!result.Succeeded)
				return BadRequest(string.Join(" # ", result.Errors.Select(e => e.Description)));

			await _context.AuditAsync(User.Identity?.Name, "Password changed", user.UserName ?? "");
			return Ok("Password changed.");
		}

		// POST api/Auth/staff/{userName}/reset-password
		[HttpPost("staff/{userName}/reset-password")]
		[Authorize(Roles = StaticUserRoles.ADMIN)]
		public async Task<IActionResult> ResetStaffPassword(string userName, [FromBody] ResetPasswordDto dto)
		{
			var user = await _userManager.FindByNameAsync(userName);
			if (user == null) return NotFound("User not found.");

			await _userManager.RemovePasswordAsync(user);
			var result = await _userManager.AddPasswordAsync(user, dto.NewPassword);
			if (!result.Succeeded)
				return BadRequest(string.Join(" # ", result.Errors.Select(e => e.Description)));

			await _context.AuditAsync(User.Identity?.Name, "Password reset", user.UserName ?? "");
			return Ok("Password changed.");
		}

		[HttpPost]
		[Route("login")]
		public async Task<IActionResult> LoginAsync(LoginDto loginDto)
		{
			var user = await _userManager.FindByNameAsync(loginDto.UserName);

			if (user is null)
				return Unauthorized("Invalid Credentials");

			if (await _userManager.IsLockedOutAsync(user))
			{
				var until = user.LockoutEnd;
				if (until.HasValue && until.Value < DateTimeOffset.UtcNow.AddYears(1))
				{
					var mins = Math.Max(1, (int)Math.Ceiling((until.Value - DateTimeOffset.UtcNow).TotalMinutes));
					return Unauthorized("Too many wrong passwords. Try again in " + mins + " minute(s).");
				}
				return Unauthorized("This account is disabled. Contact the administrator.");
			}

			var isPasswordCorrect = await _userManager.CheckPasswordAsync(user, loginDto.Password);

			if (!isPasswordCorrect)
			{
				// too many wrong passwords lock the account for a few minutes (see Lockout settings in Program.cs)
				await _userManager.AccessFailedAsync(user);
				return Unauthorized("Invalid Credentials");
			}

			await _userManager.ResetAccessFailedCountAsync(user);

			var userRoles = await _userManager.GetRolesAsync(user);
			var authClaims = new List<Claim>
	{
		new Claim(ClaimTypes.Name, user.UserName),
		new Claim(ClaimTypes.NameIdentifier, user.Id),
		new Claim("JWTID", Guid.NewGuid().ToString()),
		new Claim("FirstName", user.FirstName ?? ""),
		new Claim("LastName", user.LastName ?? ""),
		new Claim("Addres", user.Address ?? ""),
		new Claim("Phone", user.Phone ?? ""),
	};

			// Add role ID to claims
			foreach (var userRole in userRoles)
			{
				authClaims.Add(new Claim(ClaimTypes.Role, userRole));
				var role = await _roleManager.FindByNameAsync(userRole);
				if (role != null)
				{
					authClaims.Add(new Claim("RoleId", role.Id)); // Add RoleId claim
				}
			}

			var token = GenerateNewJsonWebToken(authClaims);

			return Ok(new { Token = token, Roles = userRoles }); // Return token and roles
		}


		private string GenerateNewJsonWebToken(List<Claim> claims)
		{
			var authSecret = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration["JWT:Secret"]));

			var tokenObject = new JwtSecurityToken(
					issuer: _configuration["JWT:ValidIssuer"],
					audience: _configuration["JWT:ValidAudience"],
					expires: DateTime.Now.AddHours(double.TryParse(_configuration["JWT:ExpiryHours"], out var hrs) && hrs > 0 ? hrs : 12),
					claims: claims,
					signingCredentials: new SigningCredentials(authSecret, SecurityAlgorithms.HmacSha256)
				);

			string token = new JwtSecurityTokenHandler().WriteToken(tokenObject);

			return token;

		}
	}
}
