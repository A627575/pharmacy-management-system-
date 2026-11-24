# Putting the system in a pharmacy (deployment guide)

Two ways. Way A is the simplest and costs nothing monthly.

## Way A - one computer in the shop is the server

1. **Build** (on your own computer): double-click `publish.bat`. It creates the folder `PharmacyApp`.
2. **On the shop computer** install:
   - .NET 8 **ASP.NET Core Runtime** (Hosting Bundle)
   - **SQL Server Express** (free)
3. Copy the folder `PharmacyApp` to the shop computer, for example `C:\PharmacyApp`.
4. Open `C:\PharmacyApp\appsettings.json` and set:
   - `ConnectionStrings:DefaultConnection` - for the local Express: `Server=.\SQLEXPRESS;Database=PharmacyDb;Trusted_Connection=True;TrustServerCertificate=true;`
   - `JWT:Secret` - your own long random text (40+ characters). **Different for every shop.**
   - `JWT:ValidIssuer` and `JWT:ValidAudience` - for example `http://localhost:5000`
5. Double-click `start-pharmacy.bat`. The first start creates the database and all tables by itself.
6. Create the first Admin account (Register on the login page, then give it the Admin role in the database once, or ask your developer).
7. On other computers of the shop open `http://<server-pc-ip>:5000` (for example `http://192.168.1.10:5000`).
   - Give the server PC a fixed IP address.
   - Allow port 5000 in Windows Firewall:
     `netsh advfirewall firewall add rule name="Pharmacy" dir=in action=allow protocol=TCP localport=5000`
8. To start the system automatically: put a shortcut of `start-pharmacy.bat` in `shell:startup`.

## Way B - on the internet (hosting)

1. Take a Windows hosting that supports **.NET 8 and SQL Server** (for example SmarterASP.NET or Azure App Service + Azure SQL).
2. Create an empty database there and put its connection string in `appsettings.json`.
3. Publish `PharmacyApp` (FTP / Web Deploy from Visual Studio).
4. Attach a domain and **turn on HTTPS**.
5. Ask the hosting company to keep daily database backups.

## Backups

- Admin: **Settings > Database backup > Backup now**.
- The application also backs up automatically every day at 23:00 while it is running.
  Options in `appsettings.json` (all optional):
  ```json
  "Backup": { "Folder": "D:\\PharmacyBackups", "CopyTo": "E:\\UsbBackup", "Daily": true, "DailyAt": "23:00", "KeepDays": 14 }
  ```
  - `Folder` - where the `.bak` file is written (a folder the SQL Server service can write to; if empty SQL Server's own Backup folder is used).
  - `CopyTo` - a second copy, for example a USB drive.
- `backup-now.bat` takes a backup even when the application is not running.
- **Restore:** SQL Server Management Studio > right-click Databases > Restore Database > Device > choose the `.bak` file.
- Always keep a copy of the backups **outside** the shop computer.

## Before you hand over

- Change `JWT:Secret` (every shop gets its own).
- Delete test users and test bills; start with an empty database.
- Import the shop's medicines: Medicine Catalog > **Import from Excel**.
- Opening stock: fill Expiry, Qty (and Batch, Cost) in the same Excel file.
- Staff password: each user can change his own password with the key icon at the bottom of the sidebar.
- After 5 wrong passwords an account is locked for 5 minutes.
- Login lasts 12 hours (change with `JWT:ExpiryHours`).
