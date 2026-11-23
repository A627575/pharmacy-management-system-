namespace Pharmacy.Dtos
{
	public class SupplierDto
	{
		[Required]
		[MaxLength(200)]
		public string Name { get; set; } = string.Empty;

		[MaxLength(30)]
		public string? Phone { get; set; }

		[MaxLength(300)]
		public string? Address { get; set; }
	}

	public class GoodsReceiptItemDto
	{
		public int MedicineId { get; set; }

		[Required]
		[MaxLength(50)]
		public string BatchNo { get; set; } = string.Empty;

		public DateTime? ManufactureDate { get; set; }
		public DateTime ExpiryDate { get; set; }

		public int Quantity { get; set; }
		public decimal CostPrice { get; set; }
		public decimal SalePrice { get; set; }
	}

	public class CreateGoodsReceiptDto
	{
		public int SupplierId { get; set; }

		// optional: receiving against a purchase order
		public int? PurchaseOrderId { get; set; }

		[MaxLength(50)]
		public string? InvoiceNo { get; set; }

		public List<GoodsReceiptItemDto> Items { get; set; } = new();
	}

	public class GoodsReceiptLineDto
	{
		public int BatchId { get; set; }
		public int MedicineId { get; set; }
		public string MedicineName { get; set; } = string.Empty;
		public string BatchNo { get; set; } = string.Empty;
		public DateTime? ManufactureDate { get; set; }
		public DateTime ExpiryDate { get; set; }
		public int Quantity { get; set; }
		public decimal CostPrice { get; set; }
		public decimal SalePrice { get; set; }
	}

	public class GoodsReceiptDto
	{
		public int Id { get; set; }
		public int SupplierId { get; set; }
		public string SupplierName { get; set; } = string.Empty;
		public string? InvoiceNo { get; set; }
		public DateTime ReceivedDate { get; set; }
		public decimal TotalCost { get; set; }
		public List<GoodsReceiptLineDto> Items { get; set; } = new();
	}

	public class StockItemDto
	{
		public int MedicineId { get; set; }
		public string MedicineName { get; set; } = string.Empty;
		// Quantity that can be sold (batches not expired)
		public int AvailableQuantity { get; set; }
		// Quantity sitting in expired batches
		public int ExpiredQuantity { get; set; }
		public DateTime? NearestExpiry { get; set; }
	}

	public class BatchDto
	{
		public int BatchId { get; set; }
		public int MedicineId { get; set; }
		public int SupplierId { get; set; }
		public string MedicineName { get; set; } = string.Empty;
		public string BatchNo { get; set; } = string.Empty;
		public DateTime ExpiryDate { get; set; }
		public int DaysToExpiry { get; set; }
		public int QuantityRemaining { get; set; }
		public decimal CostPrice { get; set; }
		public decimal SalePrice { get; set; }
	}
}
