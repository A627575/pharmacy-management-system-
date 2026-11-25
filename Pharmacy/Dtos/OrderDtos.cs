namespace Pharmacy.Dtos
{
	// multipart/form-data body of POST api/Orders
	public class PlaceOrderForm
	{
		// JSON text, e.g. [{"medicineId":1,"quantity":2}]
		public string ItemsJson { get; set; } = string.Empty;
		public string? DeliveryAddress { get; set; }
		public IFormFile? Prescription { get; set; }
	}

	public class OrderLineInput
	{
		public int MedicineId { get; set; }
		public int Quantity { get; set; }
	}

	// Sale made at the pharmacy counter by staff
	public class CounterSaleDto
	{
		public string? CustomerName { get; set; }
		public string? Phone { get; set; }
		public string? PaymentMethod { get; set; }
		public bool PrescriptionChecked { get; set; }
		// doctor named on the prescription (optional)
		public string? DoctorName { get; set; }
		public int? CustomerId { get; set; }
		public decimal DiscountAmount { get; set; }
		public decimal? TaxPercent { get; set; }
		public List<PaymentInput> Payments { get; set; } = new();
		public List<OrderLineInput> Items { get; set; } = new();
	}

	public class PaymentInput
	{
		public string Method { get; set; } = "Cash";
		public decimal Amount { get; set; }
	}

	public class PaymentDto
	{
		public string Method { get; set; } = string.Empty;
		public decimal Amount { get; set; }
	}

	public class PrescriptionReviewDto
	{
		public bool Approve { get; set; }
		public string? Note { get; set; }
	}

	public class CatalogItemDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = string.Empty;
		public string Description { get; set; } = string.Empty;
		public string Category { get; set; } = string.Empty;
		public string? GenericName { get; set; }
		public string? Manufacturer { get; set; }
		public string? Strength { get; set; }
		public string? DosageForm { get; set; }
		public string? PackSize { get; set; }
		public string? Barcode { get; set; }
		public decimal Price { get; set; }
		public bool RequiresPrescription { get; set; }
		public int AvailableQuantity { get; set; }
		public bool InStock { get; set; }
		// expiry of the batch that will be sold first (null when nothing sellable)
		public DateTime? NearestExpiry { get; set; }
	}

	public class OrderSummaryDto
	{
		public int Id { get; set; }
		public string OrderNo { get; set; } = string.Empty;
		public DateTime CreatedAt { get; set; }
		public string CustomerName { get; set; } = string.Empty;
		public bool IsWalkIn { get; set; }
		public string Status { get; set; } = string.Empty;
		public string PrescriptionStatus { get; set; } = string.Empty;
		public decimal TotalAmount { get; set; }
		public decimal AmountPaid { get; set; }
		// part of this bill that is still unpaid after the customer's later payments (counter credit bills)
		public decimal DueNow { get; set; }
		public string PaymentMethod { get; set; } = string.Empty;
		public int ItemCount { get; set; }
	}

	public class OrderBatchDto
	{
		public string BatchNo { get; set; } = string.Empty;
		public DateTime ExpiryDate { get; set; }
		public int Quantity { get; set; }
	}

	public class OrderItemDto
	{
		public int OrderItemId { get; set; }
		public int MedicineId { get; set; }
		public string MedicineName { get; set; } = string.Empty;
		public int Quantity { get; set; }
		public int ReturnedQuantity { get; set; }
		public decimal UnitPrice { get; set; }
		public decimal LineTotal { get; set; }
		public List<OrderBatchDto> Batches { get; set; } = new();
	}

	public class OrderDetailDto : OrderSummaryDto
	{
		public string? Phone { get; set; }
		public string? DeliveryAddress { get; set; }
		public decimal Subtotal { get; set; }
		public decimal DiscountAmount { get; set; }
		public decimal TaxPercent { get; set; }
		public decimal TaxAmount { get; set; }
		public decimal DueAmount { get; set; }
		// what the customer handed over, and the change given back (0 for old bills)
		public decimal AmountReceived { get; set; }
		public decimal ChangeGiven { get; set; }
		public int? CustomerId { get; set; }
		public bool HasReturns { get; set; }
		public List<PaymentDto> Payments { get; set; } = new();
		public bool HasPrescription { get; set; }
		public string? PrescriptionNote { get; set; }
		public List<OrderItemDto> Items { get; set; } = new();
	}
}
