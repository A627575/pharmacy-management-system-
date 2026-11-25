using System.ComponentModel.DataAnnotations.Schema;

namespace Pharmacy.Models
{
	public enum OrderStatus
	{
		Placed = 0,
		Confirmed = 1,
		Delivered = 2,
		Cancelled = 3
	}

	public enum PrescriptionStatus
	{
		NotRequired = 0,
		Pending = 1,
		Approved = 2,
		Rejected = 3
	}

	// A customer order. The printed bill is generated from this record.
	public class Order
	{
		public int Id { get; set; }

		[MaxLength(30)]
		public string OrderNo { get; set; } = string.Empty;

		public string UserId { get; set; } = string.Empty;
		public ApplicationUser User { get; set; } = null!;

		// Snapshot of the customer details at the time of the order.
		[MaxLength(200)]
		public string CustomerName { get; set; } = string.Empty;
		[MaxLength(30)]
		public string? Phone { get; set; }
		[MaxLength(300)]
		public string? DeliveryAddress { get; set; }

		public DateTime CreatedAt { get; set; }
		public OrderStatus Status { get; set; }

		// true = sold at the pharmacy counter by staff (UserId is then the staff member)
		public bool IsWalkIn { get; set; }

		[MaxLength(50)]
		public string PaymentMethod { get; set; } = "Cash on Delivery";

		// Bill amounts: Total = Subtotal - Discount + Tax
		[Column(TypeName = "decimal(18,2)")]
		public decimal Subtotal { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal DiscountAmount { get; set; }

		[Column(TypeName = "decimal(5,2)")]
		public decimal TaxPercent { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal TaxAmount { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal TotalAmount { get; set; }

		// money received at the counter; Total - AmountPaid is added to the customer's ledger (udhaar)
		[Column(TypeName = "decimal(18,2)")]
		public decimal AmountPaid { get; set; }

		// cash/amount the customer actually handed over at the counter (can be more than the bill: the rest is change)
		[Column(TypeName = "decimal(18,2)")]
		public decimal AmountReceived { get; set; }

		// registered customer (needed for partial payment / credit)
		public int? CustomerId { get; set; }
		public Customer? Customer { get; set; }

		public List<SalePayment> Payments { get; set; } = new();

		public PrescriptionStatus PrescriptionStatus { get; set; }
		[MaxLength(260)]
		public string? PrescriptionFile { get; set; }
		[MaxLength(300)]
		public string? PrescriptionNote { get; set; }

		public List<OrderItem> Items { get; set; } = new();
	}

	public class OrderItem
	{
		public int Id { get; set; }

		public int OrderId { get; set; }
		public Order Order { get; set; } = null!;

		public int MedicineId { get; set; }
		public Medicine Medicine { get; set; } = null!;

		[MaxLength(200)]
		public string MedicineName { get; set; } = string.Empty;

		public int Quantity { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal UnitPrice { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal LineTotal { get; set; }

		// how many units were taken back through Sales Returns
		public int ReturnedQuantity { get; set; }

		// Which batches this line was taken from (FEFO). Needed to give stock back on cancel.
		public List<OrderItemBatch> Batches { get; set; } = new();
	}

	public class OrderItemBatch
	{
		public int Id { get; set; }

		public int OrderItemId { get; set; }
		public OrderItem OrderItem { get; set; } = null!;

		public int BatchId { get; set; }
		public Batch Batch { get; set; } = null!;

		[MaxLength(50)]
		public string BatchNo { get; set; } = string.Empty;
		public DateTime ExpiryDate { get; set; }
		public int Quantity { get; set; }

		// units of this allocation that were put back on the shelf by a return
		public int ReturnedQuantity { get; set; }
	}
}
