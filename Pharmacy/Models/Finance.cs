using System.ComponentModel.DataAnnotations.Schema;

namespace Pharmacy.Models
{
	public class Expense
	{
		public int Id { get; set; }
		public DateTime At { get; set; }

		[MaxLength(100)]
		public string Category { get; set; } = string.Empty;

		[Column(TypeName = "decimal(18,2)")]
		public decimal Amount { get; set; }

		[MaxLength(30)]
		public string PaymentMethod { get; set; } = "Cash";

		[MaxLength(300)]
		public string? Note { get; set; }

		[MaxLength(100)]
		public string CreatedBy { get; set; } = string.Empty;
	}

	// End-of-day cash register closing.
	[Index(nameof(Date), IsUnique = true)]
	public class DailyClosing
	{
		public int Id { get; set; }
		public DateTime Date { get; set; }

		public int Bills { get; set; }

		[Column(TypeName = "decimal(18,2)")] public decimal TotalSales { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal CashSales { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal CardSales { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal BankSales { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal CreditSales { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal CustomerPaymentsCash { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal CashRefunds { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal SupplierPaymentsCash { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal ExpensesCash { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal ExpectedCash { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal CountedCash { get; set; }
		[Column(TypeName = "decimal(18,2)")] public decimal Difference { get; set; }

		[MaxLength(300)]
		public string? Note { get; set; }

		[MaxLength(100)]
		public string ClosedBy { get; set; } = string.Empty;

		public DateTime ClosedAt { get; set; }
	}

	// One row only: shop details, default tax and alert limits.
	public class PharmacySetting
	{
		public int Id { get; set; }

		[MaxLength(200)]
		public string ShopName { get; set; } = "Ali Pharmacy";

		[MaxLength(300)]
		public string? Address { get; set; }

		[MaxLength(50)]
		public string? Phone { get; set; }

		[Column(TypeName = "decimal(5,2)")]
		public decimal TaxPercent { get; set; }

		public int LowStockThreshold { get; set; } = 10;
		public int ExpiryAlertDays { get; set; } = 90;

		[MaxLength(300)]
		public string? ReceiptFooter { get; set; }

		// how customers can pay the shop from home (JazzCash / Easypaisa / bank account), added to payment reminders
		[MaxLength(500)]
		public string? PaymentInfo { get; set; }
	}
}
