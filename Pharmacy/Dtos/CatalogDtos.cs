namespace Pharmacy.Dtos
{
	public class ManufacturerDto
	{
		[Required]
		[MaxLength(200)]
		public string Name { get; set; } = string.Empty;
	}

	public class SeedResultDto
	{
		public int Added { get; set; }
		public int Skipped { get; set; }
	}
}
