namespace Pharmacy.Dtos
{
	public class MedicineDto
	{
		public string Name { get; set; }
		public string Description { get; set; }
		public decimal Price { get; set; }
		public bool RequiresPrescription { get; set; }

		public int CategoryId { get; set; } // FK

		// catalog details
		public string? GenericName { get; set; }
		public int? ManufacturerId { get; set; }
		public string? Strength { get; set; }
		public string? DosageForm { get; set; }
		public string? PackSize { get; set; }
		public string? Barcode { get; set; }
		public bool IsActive { get; set; } = true;
	}
}
