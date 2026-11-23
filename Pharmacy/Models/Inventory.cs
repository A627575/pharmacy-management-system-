using System.ComponentModel.DataAnnotations.Schema;

namespace Pharmacy.Models
{
	// Every movement of stock: purchase, sale, void, return, adjustment, damage, supplier return.
	public class StockTransaction
	{
		public int Id { get; set; }
		public DateTime At { get; set; }

		public int MedicineId { get; set; }

		[MaxLength(200)]
		public string MedicineName { get; set; } = string.Empty;

		public int? BatchId { get; set; }

		[MaxLength(50)]
		public string? BatchNo { get; set; }

		[MaxLength(30)]
		public string Type { get; set; } = string.Empty;

		// positive = stock in, negative = stock out
		public int Quantity { get; set; }

		[MaxLength(60)]
		public string? Reference { get; set; }

		[MaxLength(300)]
		public string? Note { get; set; }

		[MaxLength(100)]
		public string CreatedBy { get; set; } = string.Empty;
	}

	public class SupplierReturn
	{
		public int Id { get; set; }

		[MaxLength(30)]
		public string ReturnNo { get; set; } = string.Empty;

		public int SupplierId { get; set; }
		public Supplier Supplier { get; set; } = null!;

		public DateTime At { get; set; }

		[MaxLength(300)]
		public string? Reason { get; set; }

		// value of the goods (cost price) that the supplier credits back to us
		[Column(TypeName = "decimal(18,2)")]
		public decimal TotalCredit { get; set; }

		[MaxLength(100)]
		public string CreatedBy { get; set; } = string.Empty;

		public List<SupplierReturnItem> Items { get; set; } = new();
	}

	public class SupplierReturnItem
	{
		public int Id { get; set; }

		public int SupplierReturnId { get; set; }
		public SupplierReturn SupplierReturn { get; set; } = null!;

		public int BatchId { get; set; }
		public Batch Batch { get; set; } = null!;

		public int MedicineId { get; set; }

		[MaxLength(200)]
		public string MedicineName { get; set; } = string.Empty;

		[MaxLength(50)]
		public string BatchNo { get; set; } = string.Empty;

		public int Quantity { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal CostPrice { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal Amount { get; set; }
	}

	public enum PurchaseOrderStatus
	{
		Open = 0,
		PartiallyReceived = 1,
		Received = 2,
		Cancelled = 3
	}

	public class PurchaseOrder
	{
		public int Id { get; set; }

		[MaxLength(30)]
		public string PoNo { get; set; } = string.Empty;

		public int SupplierId { get; set; }
		public Supplier Supplier { get; set; } = null!;

		public DateTime CreatedAt { get; set; }

		[MaxLength(100)]
		public string CreatedBy { get; set; } = string.Empty;

		public DateTime? ExpectedDate { get; set; }

		public PurchaseOrderStatus Status { get; set; }

		[MaxLength(300)]
		public string? Notes { get; set; }

		public List<PurchaseOrderItem> Items { get; set; } = new();
	}

	public class PurchaseOrderItem
	{
		public int Id { get; set; }

		public int PurchaseOrderId { get; set; }
		public PurchaseOrder PurchaseOrder { get; set; } = null!;

		public int MedicineId { get; set; }
		public Medicine Medicine { get; set; } = null!;

		[MaxLength(200)]
		public string MedicineName { get; set; } = string.Empty;

		public int QuantityOrdered { get; set; }
		public int QuantityReceived { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal UnitCost { get; set; }
	}

	// Money paid to a supplier.
	public class SupplierPayment
	{
		public int Id { get; set; }

		public int SupplierId { get; set; }
		public Supplier Supplier { get; set; } = null!;

		public DateTime At { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal Amount { get; set; }

		[MaxLength(30)]
		public string Method { get; set; } = "Cash";

		[MaxLength(300)]
		public string? Note { get; set; }

		[MaxLength(100)]
		public string CreatedBy { get; set; } = string.Empty;
	}
}
