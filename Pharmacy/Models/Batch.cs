using System.ComponentModel.DataAnnotations.Schema;

namespace Pharmacy.Models
{
	// Stock is kept per batch (batch no + expiry date).
	[Index(nameof(MedicineId), nameof(BatchNo), IsUnique = true)]
	public class Batch
	{
		public int Id { get; set; }

		public int MedicineId { get; set; }
		public Medicine Medicine { get; set; } = null!;

		public int GoodsReceiptId { get; set; }
		public GoodsReceipt GoodsReceipt { get; set; } = null!;

		[Required]
		[MaxLength(50)]
		public string BatchNo { get; set; } = string.Empty;

		public DateTime? ManufactureDate { get; set; }
		public DateTime ExpiryDate { get; set; }

		public int QuantityReceived { get; set; }
		public int QuantityRemaining { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal CostPrice { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal SalePrice { get; set; }
	}
}
