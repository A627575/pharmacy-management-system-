namespace Pharmacy.Dtos
{
	public class CustomerInput
	{
		public string Name { get; set; } = string.Empty;
		public string? Phone { get; set; }
		public string? Address { get; set; }
		// null = leave unchanged (on edit) / no limit (on create); 0 = no limit
		public decimal? CreditLimit { get; set; }
	}

	public class CustomerPaymentInput
	{
		public decimal Amount { get; set; }
		public string? Method { get; set; }
		public string? Note { get; set; }
	}

	public class ReturnLineInput
	{
		public int OrderItemId { get; set; }
		public int Quantity { get; set; }
	}

	public class SaleReturnInput
	{
		public int OrderId { get; set; }
		public string? Reason { get; set; }
		// true = goods are good and go back on the shelf; false = damaged/expired, written off
		public bool Restock { get; set; } = true;
		public List<ReturnLineInput> Items { get; set; } = new();
	}

	// open packs (strips) so single tablets can be sold
	public class BreakPackInput
	{
		public int Packs { get; set; } = 1;
		public int UnitsPerPack { get; set; }
		public decimal? LoosePrice { get; set; }
	}

	public class StockAdjustInput
	{
		public int BatchId { get; set; }
		public int QuantityChange { get; set; }
		public string Type { get; set; } = "Adjustment"; // Adjustment, Damaged, Expired
		public string? Note { get; set; }
	}

	public class SupplierReturnLineInput
	{
		public int BatchId { get; set; }
		public int Quantity { get; set; }
	}

	public class SupplierReturnInput
	{
		public int SupplierId { get; set; }
		public string? Reason { get; set; }
		public List<SupplierReturnLineInput> Items { get; set; } = new();
	}

	public class PurchaseOrderLineInput
	{
		public int MedicineId { get; set; }
		public int Quantity { get; set; }
		public decimal UnitCost { get; set; }
	}

	public class PurchaseOrderInput
	{
		public int SupplierId { get; set; }
		public DateTime? ExpectedDate { get; set; }
		public string? Notes { get; set; }
		public List<PurchaseOrderLineInput> Items { get; set; } = new();
	}

	public class SupplierPaymentInput
	{
		public decimal Amount { get; set; }
		public string? Method { get; set; }
		public string? Note { get; set; }
	}

	public class ExpenseInput
	{
		public string Category { get; set; } = string.Empty;
		public decimal Amount { get; set; }
		public string? PaymentMethod { get; set; }
		public string? Note { get; set; }
		public DateTime? At { get; set; }
	}

	public class ClosingInput
	{
		public DateTime Date { get; set; }
		public decimal CountedCash { get; set; }
		public string? Note { get; set; }
	}

	public class SettingsInput
	{
		public string ShopName { get; set; } = string.Empty;
		public string? Address { get; set; }
		public string? Phone { get; set; }
		public decimal TaxPercent { get; set; }
		public int LowStockThreshold { get; set; }
		public int ExpiryAlertDays { get; set; }
		public string? ReceiptFooter { get; set; }
		public string? PaymentInfo { get; set; }
	}
}
