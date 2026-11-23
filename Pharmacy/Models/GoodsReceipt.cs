using System.ComponentModel.DataAnnotations.Schema;

namespace Pharmacy.Models
{
	// GRN (Goods Received Note): one delivery from one supplier.
	public class GoodsReceipt
	{
		public int Id { get; set; }

		public int SupplierId { get; set; }
		public Supplier Supplier { get; set; } = null!;

		// optional: the purchase order this delivery belongs to
		public int? PurchaseOrderId { get; set; }
		public PurchaseOrder? PurchaseOrder { get; set; }

		[MaxLength(50)]
		public string? InvoiceNo { get; set; }

		public DateTime ReceivedDate { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal TotalCost { get; set; }

		// Every line of the GRN creates one Batch.
		public List<Batch> Batches { get; set; } = new();
	}
}
