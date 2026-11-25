using System.ComponentModel.DataAnnotations.Schema;

namespace Pharmacy.Models
{
	// A regular customer of the pharmacy (needed for udhaar / credit).
	public class Customer
	{
		public int Id { get; set; }

		[Required]
		[MaxLength(200)]
		public string Name { get; set; } = string.Empty;

		[MaxLength(30)]
		public string? Phone { get; set; }

		[MaxLength(300)]
		public string? Address { get; set; }

		public DateTime CreatedAt { get; set; }

		// most udhaar (credit) this customer may owe at one time; 0 = no limit
		[Column(TypeName = "decimal(18,2)")]
		public decimal CreditLimit { get; set; }
	}

	// Positive amount = customer owes more (credit sale). Negative = customer paid or returned goods.
	public class CustomerLedgerEntry
	{
		public int Id { get; set; }

		public int CustomerId { get; set; }
		public Customer Customer { get; set; } = null!;

		public DateTime At { get; set; }

		[MaxLength(20)]
		public string Type { get; set; } = string.Empty; // Sale, Payment, Return

		[Column(TypeName = "decimal(18,2)")]
		public decimal Amount { get; set; }

		[MaxLength(30)]
		public string? PaymentMethod { get; set; }

		public int? OrderId { get; set; }

		[MaxLength(300)]
		public string? Note { get; set; }

		[MaxLength(100)]
		public string CreatedBy { get; set; } = string.Empty;
	}

	// One payment line of a sale (a sale can be paid by cash + card, etc.).
	public class SalePayment
	{
		public int Id { get; set; }

		public int OrderId { get; set; }
		public Order Order { get; set; } = null!;

		[MaxLength(30)]
		public string Method { get; set; } = "Cash"; // Cash, Card, BankTransfer

		[Column(TypeName = "decimal(18,2)")]
		public decimal Amount { get; set; }

		public DateTime PaidAt { get; set; }
	}

	public class SaleReturn
	{
		public int Id { get; set; }

		[MaxLength(30)]
		public string ReturnNo { get; set; } = string.Empty;

		public int OrderId { get; set; }
		public Order Order { get; set; } = null!;

		public DateTime At { get; set; }

		[MaxLength(100)]
		public string CreatedBy { get; set; } = string.Empty;

		[MaxLength(300)]
		public string? Reason { get; set; }

		// false = damaged / expired goods that were NOT put back into stock
		public bool Restocked { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal RefundAmount { get; set; }

		// part of the refund paid back in cash
		[Column(TypeName = "decimal(18,2)")]
		public decimal CashRefund { get; set; }

		// part of the refund that reduced the customer's udhaar
		[Column(TypeName = "decimal(18,2)")]
		public decimal LedgerAdjustment { get; set; }

		public List<SaleReturnItem> Items { get; set; } = new();
	}

	public class SaleReturnItem
	{
		public int Id { get; set; }

		public int SaleReturnId { get; set; }
		public SaleReturn SaleReturn { get; set; } = null!;

		public int OrderItemId { get; set; }
		public OrderItem OrderItem { get; set; } = null!;

		public int MedicineId { get; set; }

		[MaxLength(200)]
		public string MedicineName { get; set; } = string.Empty;

		public int Quantity { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal UnitPrice { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal RefundAmount { get; set; }
	}
}
