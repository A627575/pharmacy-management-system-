namespace Pharmacy.Context
{
	public class PharmacyDbContext :IdentityDbContext<ApplicationUser>
	{
		public PharmacyDbContext(DbContextOptions<PharmacyDbContext> options) : base(options)
		{
		}

		public DbSet<Medicine> medicines { get; set; }
		public DbSet<Request> requests { get; set; }
		public DbSet<SearchHistory> searchHistory { get; set; }

		public DbSet<Category> Categories { get; set; }
		public DbSet<Manufacturer> Manufacturers { get; set; }

		// Stock module
		public DbSet<Supplier> Suppliers { get; set; }
		public DbSet<GoodsReceipt> GoodsReceipts { get; set; }
		public DbSet<Batch> Batches { get; set; }

		// Orders module
		public DbSet<Order> Orders { get; set; }
		public DbSet<OrderItem> OrderItems { get; set; }
		public DbSet<OrderItemBatch> OrderItemBatches { get; set; }

		// Audit trail
		public DbSet<AuditLog> AuditLogs { get; set; }

		// Customers, payments, returns
		public DbSet<Customer> Customers { get; set; }
		public DbSet<CustomerLedgerEntry> CustomerLedgerEntries { get; set; }
		public DbSet<SalePayment> SalePayments { get; set; }
		public DbSet<SaleReturn> SaleReturns { get; set; }
		public DbSet<SaleReturnItem> SaleReturnItems { get; set; }

		// Inventory movements, purchasing
		public DbSet<StockTransaction> StockTransactions { get; set; }
		public DbSet<SupplierReturn> SupplierReturns { get; set; }
		public DbSet<SupplierReturnItem> SupplierReturnItems { get; set; }
		public DbSet<PurchaseOrder> PurchaseOrders { get; set; }
		public DbSet<PurchaseOrderItem> PurchaseOrderItems { get; set; }
		public DbSet<SupplierPayment> SupplierPayments { get; set; }

		// Finance and settings
		public DbSet<Expense> Expenses { get; set; }
		public DbSet<DailyClosing> DailyClosings { get; set; }
		public DbSet<PharmacySetting> PharmacySettings { get; set; }
	}	
}
