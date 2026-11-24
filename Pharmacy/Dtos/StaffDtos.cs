namespace Pharmacy.Dtos
{
	public class CreateStaffDto
	{
		[Required] public string FirstName { get; set; } = string.Empty;
		[Required] public string LastName { get; set; } = string.Empty;
		[Required] public string UserName { get; set; } = string.Empty;
		[Required][EmailAddress] public string Email { get; set; } = string.Empty;
		[Required] public string Password { get; set; } = string.Empty;
		public string? Phone { get; set; }
		public string? Address { get; set; }
		[Required] public string Role { get; set; } = string.Empty;
	}

	public class StaffDto
	{
		public string UserName { get; set; } = string.Empty;
		public string FullName { get; set; } = string.Empty;
		public string? Email { get; set; }
		public string? Phone { get; set; }
		public string Role { get; set; } = string.Empty;
		public bool IsDisabled { get; set; }
	}

	public class ChangePasswordDto
	{
		[Required] public string CurrentPassword { get; set; } = string.Empty;
		[Required] public string NewPassword { get; set; } = string.Empty;
	}

	public class ResetPasswordDto
	{
		[Required] public string NewPassword { get; set; } = string.Empty;
	}
}
