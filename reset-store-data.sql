/*
  RESET STORE DATA  -  Ali Pharmacy
  ---------------------------------------------------------------------------
  Deletes ALL medicines, stock, bills, returns, customers (udhaar), suppliers,
  purchase orders, expenses, closings and the audit log.
  KEEPS: login users, roles, shop Settings (name, address, tax ...).

  Use it to remove the old test list before importing the new Excel file.
  THIS CANNOT BE UNDONE. Take a backup first (Backup page in the app).

  How to run: open SQL Server Management Studio, connect to
  DESKTOP-P8ARQ45\SQLEXPRESS, open this file, press Execute (F5).
*/
USE [PharmacyDb];
GO

SET NOCOUNT ON;
BEGIN TRY
    BEGIN TRAN;

    -- 1) switch off the foreign keys so tables can be emptied in any order
    EXEC sp_MSforeachtable 'ALTER TABLE ? NOCHECK CONSTRAINT ALL';

    -- 2) empty every store table (not the users / roles / settings tables)
    DECLARE @t nvarchar(300), @sql nvarchar(max);
    DECLARE c CURSOR LOCAL FAST_FORWARD FOR
        SELECT QUOTENAME(s.name) + '.' + QUOTENAME(t.name)
        FROM sys.tables t
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        WHERE t.name NOT LIKE 'AspNet%'
          AND t.name NOT IN ('__EFMigrationsHistory', 'PharmacySettings');
    OPEN c;
    FETCH NEXT FROM c INTO @t;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @sql = N'DELETE FROM ' + @t;
        EXEC (@sql);
        IF OBJECTPROPERTY(OBJECT_ID(@t), 'TableHasIdentity') = 1
            DBCC CHECKIDENT (@t, RESEED, 0) WITH NO_INFOMSGS;   -- numbering starts again from 1
        FETCH NEXT FROM c INTO @t;
    END
    CLOSE c;
    DEALLOCATE c;

    -- 3) switch the foreign keys back on and check them
    EXEC sp_MSforeachtable 'ALTER TABLE ? WITH CHECK CHECK CONSTRAINT ALL';

    COMMIT;
    PRINT 'Done. All store data was removed. Users, roles and settings were kept.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    PRINT 'Nothing was changed. Error: ' + ERROR_MESSAGE();
END CATCH
GO

-- quick check: these should all be 0
SELECT 'medicines' AS TableName, COUNT(*) AS Rows FROM dbo.medicines
UNION ALL SELECT 'Batches', COUNT(*) FROM dbo.Batches
UNION ALL SELECT 'Orders', COUNT(*) FROM dbo.Orders
UNION ALL SELECT 'Customers', COUNT(*) FROM dbo.Customers
UNION ALL SELECT 'Suppliers', COUNT(*) FROM dbo.Suppliers
UNION ALL SELECT 'Users kept', COUNT(*) FROM dbo.AspNetUsers;
GO
