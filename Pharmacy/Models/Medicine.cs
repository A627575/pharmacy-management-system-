namespace Pharmacy.Models
{
	// One row of the central medicine catalog. Having a medicine here does NOT mean it is in stock:
	// stock lives in Batches (received through Goods Receipts).
	[Index(nameof(Barcode), IsUnique = true)]
	public class Medicine
	{
		public int Id { get; set; }
		public string Name { get; set; }
		public string Description { get; set; }
		public decimal Price { get; set; }

		// customer must show a prescription to buy this medicine
		public bool RequiresPrescription { get; set; }

		// ---- catalog details
		[MaxLength(200)]
		public string? GenericName { get; set; }

		public int? ManufacturerId { get; set; }
		public Manufacturer? Manufacturer { get; set; }

		[MaxLength(50)]
		public string? Strength { get; set; }

		[MaxLength(50)]
		public string? DosageForm { get; set; }

		[MaxLength(50)]
		public string? PackSize { get; set; }

		[MaxLength(50)]
		public string? Barcode { get; set; }

		// inactive medicines stay in the catalog but cannot be sold
		public bool IsActive { get; set; } = true;

		// one to many with category
		public int CategoryId { get; set; } // FK
		public Category Category { get; set; } // Navigation property

		// many to many with request
		public List<Request> Requests { get; set; }
	}
}
