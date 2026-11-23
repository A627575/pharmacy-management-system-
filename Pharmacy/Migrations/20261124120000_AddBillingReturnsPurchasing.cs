using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Pharmacy.Context;

#nullable disable

namespace Pharmacy.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(PharmacyDbContext))]
    [Migration("20261124120000_AddBillingReturnsPurchasing")]
    public partial class AddBillingReturnsPurchasing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Customers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Customers", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "CustomerLedgerEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    PaymentMethod = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    OrderId = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerLedgerEntries", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "PurchaseOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PoNo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SupplierId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ExpectedDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrders", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "PurchaseOrderItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PurchaseOrderId = table.Column<int>(type: "int", nullable: false),
                    MedicineId = table.Column<int>(type: "int", nullable: false),
                    MedicineName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    QuantityOrdered = table.Column<int>(type: "int", nullable: false),
                    QuantityReceived = table.Column<int>(type: "int", nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrderItems", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "SupplierPayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SupplierId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Method = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierPayments", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "SupplierReturns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReturnNo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SupplierId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    TotalCredit = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierReturns", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "SupplierReturnItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SupplierReturnId = table.Column<int>(type: "int", nullable: false),
                    BatchId = table.Column<int>(type: "int", nullable: false),
                    MedicineId = table.Column<int>(type: "int", nullable: false),
                    MedicineName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    BatchNo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    CostPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierReturnItems", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "SalePayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    Method = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    PaidAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalePayments", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "SaleReturns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReturnNo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Restocked = table.Column<bool>(type: "bit", nullable: false),
                    RefundAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CashRefund = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    LedgerAdjustment = table.Column<decimal>(type: "decimal(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleReturns", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "SaleReturnItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SaleReturnId = table.Column<int>(type: "int", nullable: false),
                    OrderItemId = table.Column<int>(type: "int", nullable: false),
                    MedicineId = table.Column<int>(type: "int", nullable: false),
                    MedicineName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    RefundAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleReturnItems", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "StockTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MedicineId = table.Column<int>(type: "int", nullable: false),
                    MedicineName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    BatchId = table.Column<int>(type: "int", nullable: true),
                    BatchNo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockTransactions", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "Expenses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    PaymentMethod = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Expenses", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "DailyClosings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Bills = table.Column<int>(type: "int", nullable: false),
                    TotalSales = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CashSales = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CardSales = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    BankSales = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CreditSales = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CustomerPaymentsCash = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CashRefunds = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    SupplierPaymentsCash = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ExpensesCash = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ExpectedCash = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CountedCash = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Difference = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ClosedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyClosings", x => x.Id);
                });
            
            migrationBuilder.CreateTable(
                name: "PharmacySettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ShopName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Phone = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    TaxPercent = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                    LowStockThreshold = table.Column<int>(type: "int", nullable: false),
                    ExpiryAlertDays = table.Column<int>(type: "int", nullable: false),
                    ReceiptFooter = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PharmacySettings", x => x.Id);
                });
            
            migrationBuilder.AddColumn<decimal>(name: "Subtotal", table: "Orders", type: "decimal(18,2)", nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>(name: "DiscountAmount", table: "Orders", type: "decimal(18,2)", nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>(name: "TaxPercent", table: "Orders", type: "decimal(5,2)", nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>(name: "TaxAmount", table: "Orders", type: "decimal(18,2)", nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>(name: "AmountPaid", table: "Orders", type: "decimal(18,2)", nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<int>(name: "CustomerId", table: "Orders", type: "int", nullable: true);
            migrationBuilder.AddColumn<int>(name: "ReturnedQuantity", table: "OrderItems", type: "int", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "ReturnedQuantity", table: "OrderItemBatches", type: "int", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "PurchaseOrderId", table: "GoodsReceipts", type: "int", nullable: true);
            

            migrationBuilder.CreateIndex(name: "IX_CustomerLedgerEntries_CustomerId", table: "CustomerLedgerEntries", column: "CustomerId");
            migrationBuilder.AddForeignKey(name: "FK_CustomerLedgerEntries_Customers_CustomerId", table: "CustomerLedgerEntries", column: "CustomerId", principalTable: "Customers", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.CreateIndex(name: "IX_PurchaseOrders_SupplierId", table: "PurchaseOrders", column: "SupplierId");
            migrationBuilder.AddForeignKey(name: "FK_PurchaseOrders_Suppliers_SupplierId", table: "PurchaseOrders", column: "SupplierId", principalTable: "Suppliers", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.CreateIndex(name: "IX_PurchaseOrderItems_PurchaseOrderId", table: "PurchaseOrderItems", column: "PurchaseOrderId");
            migrationBuilder.AddForeignKey(name: "FK_PurchaseOrderItems_PurchaseOrders_PurchaseOrderId", table: "PurchaseOrderItems", column: "PurchaseOrderId", principalTable: "PurchaseOrders", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            migrationBuilder.CreateIndex(name: "IX_PurchaseOrderItems_MedicineId", table: "PurchaseOrderItems", column: "MedicineId");
            migrationBuilder.AddForeignKey(name: "FK_PurchaseOrderItems_medicines_MedicineId", table: "PurchaseOrderItems", column: "MedicineId", principalTable: "medicines", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.CreateIndex(name: "IX_SupplierPayments_SupplierId", table: "SupplierPayments", column: "SupplierId");
            migrationBuilder.AddForeignKey(name: "FK_SupplierPayments_Suppliers_SupplierId", table: "SupplierPayments", column: "SupplierId", principalTable: "Suppliers", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.CreateIndex(name: "IX_SupplierReturns_SupplierId", table: "SupplierReturns", column: "SupplierId");
            migrationBuilder.AddForeignKey(name: "FK_SupplierReturns_Suppliers_SupplierId", table: "SupplierReturns", column: "SupplierId", principalTable: "Suppliers", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.CreateIndex(name: "IX_SupplierReturnItems_SupplierReturnId", table: "SupplierReturnItems", column: "SupplierReturnId");
            migrationBuilder.AddForeignKey(name: "FK_SupplierReturnItems_SupplierReturns_SupplierReturnId", table: "SupplierReturnItems", column: "SupplierReturnId", principalTable: "SupplierReturns", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            migrationBuilder.CreateIndex(name: "IX_SupplierReturnItems_BatchId", table: "SupplierReturnItems", column: "BatchId");
            migrationBuilder.AddForeignKey(name: "FK_SupplierReturnItems_Batches_BatchId", table: "SupplierReturnItems", column: "BatchId", principalTable: "Batches", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.CreateIndex(name: "IX_SalePayments_OrderId", table: "SalePayments", column: "OrderId");
            migrationBuilder.AddForeignKey(name: "FK_SalePayments_Orders_OrderId", table: "SalePayments", column: "OrderId", principalTable: "Orders", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            migrationBuilder.CreateIndex(name: "IX_SaleReturns_OrderId", table: "SaleReturns", column: "OrderId");
            migrationBuilder.AddForeignKey(name: "FK_SaleReturns_Orders_OrderId", table: "SaleReturns", column: "OrderId", principalTable: "Orders", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.CreateIndex(name: "IX_SaleReturnItems_SaleReturnId", table: "SaleReturnItems", column: "SaleReturnId");
            migrationBuilder.AddForeignKey(name: "FK_SaleReturnItems_SaleReturns_SaleReturnId", table: "SaleReturnItems", column: "SaleReturnId", principalTable: "SaleReturns", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            migrationBuilder.CreateIndex(name: "IX_SaleReturnItems_OrderItemId", table: "SaleReturnItems", column: "OrderItemId");
            migrationBuilder.AddForeignKey(name: "FK_SaleReturnItems_OrderItems_OrderItemId", table: "SaleReturnItems", column: "OrderItemId", principalTable: "OrderItems", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.CreateIndex(name: "IX_DailyClosings_Date", table: "DailyClosings", column: "Date", unique: true);
            migrationBuilder.CreateIndex(name: "IX_Orders_CustomerId", table: "Orders", column: "CustomerId");
            migrationBuilder.AddForeignKey(name: "FK_Orders_Customers_CustomerId", table: "Orders", column: "CustomerId", principalTable: "Customers", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.CreateIndex(name: "IX_GoodsReceipts_PurchaseOrderId", table: "GoodsReceipts", column: "PurchaseOrderId");
            migrationBuilder.AddForeignKey(name: "FK_GoodsReceipts_PurchaseOrders_PurchaseOrderId", table: "GoodsReceipts", column: "PurchaseOrderId", principalTable: "PurchaseOrders", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_Orders_Customers_CustomerId", table: "Orders");
            migrationBuilder.DropIndex(name: "IX_Orders_CustomerId", table: "Orders");
            migrationBuilder.DropForeignKey(name: "FK_GoodsReceipts_PurchaseOrders_PurchaseOrderId", table: "GoodsReceipts");
            migrationBuilder.DropIndex(name: "IX_GoodsReceipts_PurchaseOrderId", table: "GoodsReceipts");

            migrationBuilder.DropTable(name: "PharmacySettings");
            migrationBuilder.DropTable(name: "DailyClosings");
            migrationBuilder.DropTable(name: "Expenses");
            migrationBuilder.DropTable(name: "StockTransactions");
            migrationBuilder.DropTable(name: "SaleReturnItems");
            migrationBuilder.DropTable(name: "SaleReturns");
            migrationBuilder.DropTable(name: "SalePayments");
            migrationBuilder.DropTable(name: "SupplierReturnItems");
            migrationBuilder.DropTable(name: "SupplierReturns");
            migrationBuilder.DropTable(name: "SupplierPayments");
            migrationBuilder.DropTable(name: "PurchaseOrderItems");
            migrationBuilder.DropTable(name: "PurchaseOrders");
            migrationBuilder.DropTable(name: "CustomerLedgerEntries");
            migrationBuilder.DropTable(name: "Customers");
            migrationBuilder.DropColumn(name: "CustomerId", table: "Orders");
            migrationBuilder.DropColumn(name: "AmountPaid", table: "Orders");
            migrationBuilder.DropColumn(name: "TaxAmount", table: "Orders");
            migrationBuilder.DropColumn(name: "TaxPercent", table: "Orders");
            migrationBuilder.DropColumn(name: "DiscountAmount", table: "Orders");
            migrationBuilder.DropColumn(name: "Subtotal", table: "Orders");
            migrationBuilder.DropColumn(name: "ReturnedQuantity", table: "OrderItems");
            migrationBuilder.DropColumn(name: "ReturnedQuantity", table: "OrderItemBatches");
            migrationBuilder.DropColumn(name: "PurchaseOrderId", table: "GoodsReceipts");
        }
    }
}
