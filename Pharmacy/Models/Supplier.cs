namespace Pharmacy.Models
{
	public class Supplier
	{
		public int Id { get; set; }

		[Required]
		[MaxLength(200)]
		public string Name { get; set; } = string.Empty;

		[MaxLength(30)]
		public string? Phone { get; set; }

		[MaxLength(300)]
		public string? Address { get; set; }

		public List<GoodsReceipt> GoodsReceipts { get; set; } = new();
	}
}
