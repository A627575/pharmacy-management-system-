# Ali Pharmacy - Counter POS & Pharmacy Management System

A pharmacy management system for a real medical store, built as a final-year university project. It is a **counter-only point of sale**: staff sell medicines over the counter, and the system tracks stock by batch and expiry, customers' credit (udhaar), purchasing, returns and daily finances.

Built on top of the open-source project [andrewayyman/Pharmacy-Managment-System](https://github.com/andrewayyman/Pharmacy-Managment-System), then reworked into a counter POS with billing, inventory, purchasing and finance modules.

## Features

- **Counter POS:** search medicines, add to bill, discount, tax %, cash / card / bank transfer / split payments, change calculation, printable bill
- **Customers & udhaar (credit):** customer list, running balance, ledger, receive payments
- **Sales returns:** return medicines from a bill, refund reduces customer udhaar first
- **Medicine catalog:** medicines, categories, companies (manufacturers), prescription flag
- **Stock by batch:** batch number, mfg/expiry date, cost and sale price, FEFO (first-expiry-first-out) selling
- **Purchasing:** suppliers, purchase orders, goods receipts (GRN), supplier returns, supplier accounts and payments
- **Inventory control:** stock adjustment (damaged / expired / correction), stock movement log, low-stock and expiry alerts
- **Finance:** expenses, daily closing, reports (sales, profit, top medicines, stock value, low stock, expiry) with CSV export
- **Roles:** Admin, Pharmacist, Cashier, Inventory Manager, Accountant, each with its own menu and permissions
- **Audit log** of important actions, **settings** (shop name, tax, thresholds)
- Simple responsive web UI served by the API itself (no separate frontend build)

## Tech stack

- ASP.NET Core 8 Web API
- Entity Framework Core 8 with SQL Server
- ASP.NET Identity + JWT authentication
- Vanilla JavaScript single-page UI (`Pharmacy/wwwroot`)

## Getting started

1. Install the .NET 8 SDK and SQL Server (or SQL Server Express).
2. Edit `Pharmacy/appsettings.json`:
   - `ConnectionStrings:DefaultConnection` - your SQL Server instance
   - `JWT:Secret` - a long random secret of your own
3. Run the project:
   ```
   cd Pharmacy
   dotnet run
   ```
   Database migrations are applied automatically at startup.
4. Open `https://localhost:44322/` in the browser and log in with the Admin account.

## Roles

| Role | Can do |
|---|---|
| Admin | Everything |
| Pharmacist | Sales, stock, returns, reports |
| Cashier | Counter sales, customers, daily closing |
| Inventory Manager | Medicines, purchasing, stock |
| Accountant | Reports, expenses, supplier payments |

## Project structure

```
Pharmacy/
  Controllers/   API endpoints
  Models/        Entities
  Dtos/          Request / response models
  Context/       EF Core DbContext
  Migrations/    Database migrations
  wwwroot/       Web UI (index.html, css, js)
```
