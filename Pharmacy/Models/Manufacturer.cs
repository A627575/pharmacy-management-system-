namespace Pharmacy.Models
{
	// Pharmaceutical company (GSK, Abbott, Getz, ...)
	[Index(nameof(Name), IsUnique = true)]
	public class Manufacturer
	{
		public int Id { get; set; }

		[Required]
		[MaxLength(200)]
		public string Name { get; set; } = string.Empty;
	}
}
