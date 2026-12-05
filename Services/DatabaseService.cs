using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using QuickPos.Components;

namespace QuickPos.Services;

/// <summary>
/// Local SQLite database service storing Products, Bills, and BillItems in %LOCALAPPDATA%\QuickPOS\quickpos.db.
/// All tables start completely empty.
/// </summary>
public static class DatabaseService
{
    private static readonly string DbDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "QuickPOS");

    private static readonly string DbPath = Path.Combine(DbDirectory, "quickpos.db");
    private static readonly string ConnectionString = $"Data Source={DbPath}";
    private static bool _initialized;

    public static void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        Directory.CreateDirectory(DbDirectory);

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS Products (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Code TEXT NOT NULL,
                Name TEXT NOT NULL,
                Alias TEXT NOT NULL DEFAULT '',
                Stock REAL NOT NULL DEFAULT 0,
                Rate REAL NOT NULL DEFAULT 0,
                Gst TEXT NOT NULL DEFAULT '8%'
            );

            CREATE TABLE IF NOT EXISTS Bills (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                BillNo TEXT NOT NULL,
                Prefix TEXT NOT NULL,
                BillDate TEXT NOT NULL,
                Amount REAL NOT NULL,
                CustCode TEXT NOT NULL DEFAULT '',
                Customer TEXT NOT NULL DEFAULT '',
                User TEXT NOT NULL DEFAULT 'SALES',
                PrintStatus TEXT NOT NULL DEFAULT 'No',
                TenderType TEXT NOT NULL DEFAULT 'Cash',
                Rrn TEXT NOT NULL DEFAULT '',
                IsReturn INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS BillItems (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                BillId INTEGER NOT NULL,
                Code TEXT NOT NULL,
                Item TEXT NOT NULL,
                Rate REAL NOT NULL,
                Qty INTEGER NOT NULL,
                DiscPct REAL NOT NULL DEFAULT 0,
                ReturnedQty INTEGER NOT NULL DEFAULT 0,
                FOREIGN KEY(BillId) REFERENCES Bills(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS Customers (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Phone TEXT NOT NULL UNIQUE,
                Name TEXT NOT NULL,
                CustCode TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS PurchaseInvoices (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                GrnNo TEXT NOT NULL,
                GrnDate TEXT NOT NULL,
                InvoiceNo TEXT NOT NULL DEFAULT '',
                Distributor TEXT NOT NULL DEFAULT '',
                Amount REAL NOT NULL DEFAULT 0,
                Narration TEXT NOT NULL DEFAULT '',
                CreatedAt TEXT NOT NULL DEFAULT (datetime('now'))
            );

            CREATE TABLE IF NOT EXISTS PurchaseItems (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                PurchaseId INTEGER NOT NULL,
                Code TEXT NOT NULL,
                Name TEXT NOT NULL,
                Qty INTEGER NOT NULL DEFAULT 0,
                Free INTEGER NOT NULL DEFAULT 0,
                PurRate REAL NOT NULL DEFAULT 0,
                NetAmt REAL NOT NULL DEFAULT 0,
                FOREIGN KEY (PurchaseId) REFERENCES PurchaseInvoices(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS Distributors (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Code TEXT NOT NULL UNIQUE,
                Name TEXT NOT NULL,
                Address TEXT NOT NULL DEFAULT '',
                Phone TEXT NOT NULL DEFAULT '',
                GstNo TEXT NOT NULL DEFAULT '',
                DistType TEXT NOT NULL DEFAULT 'Local',
                CreditDays INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS Sizes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL UNIQUE
            );

            CREATE TABLE IF NOT EXISTS Brands (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL UNIQUE
            );

            CREATE TABLE IF NOT EXISTS Styles (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL UNIQUE
            );

            CREATE TABLE IF NOT EXISTS ItemMaster (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Code TEXT NOT NULL,
                Name TEXT NOT NULL,
                Alias TEXT NOT NULL DEFAULT '',
                Rate REAL NOT NULL DEFAULT 0,
                Gst TEXT NOT NULL DEFAULT '5%',
                Barcode TEXT NOT NULL DEFAULT '',
                Size TEXT NOT NULL DEFAULT '',
                HsnCode TEXT NOT NULL DEFAULT '',
                Brand TEXT NOT NULL DEFAULT '',
                Style TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS CreditNotes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ReturnBillNo TEXT NOT NULL,
                CustCode TEXT NOT NULL DEFAULT '',
                CustomerName TEXT NOT NULL DEFAULT '',
                CustomerPhone TEXT NOT NULL DEFAULT '',
                Amount REAL NOT NULL,
                UsedAmount REAL NOT NULL DEFAULT 0,
                CreatedDate TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS CreditNoteRedemptions (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                CreditNoteId INTEGER NOT NULL,
                ReturnBillNo TEXT NOT NULL,
                SalesBillNo TEXT NOT NULL,
                Amount REAL NOT NULL,
                RedeemedDate TEXT NOT NULL
            );
        ";
        cmd.ExecuteNonQuery();

        // Safe migration for existing DBs created before ReturnedQty was added
        try
        {
            using var alterCmd = conn.CreateCommand();
            alterCmd.CommandText = "ALTER TABLE BillItems ADD COLUMN ReturnedQty INTEGER NOT NULL DEFAULT 0;";
            alterCmd.ExecuteNonQuery();
        }
        catch { }

        // Safe migrations for extended Distributor Master fields
        string[] distAlterCols =
        [
            "ALTER TABLE Distributors ADD COLUMN ShortName TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN Location TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN Landmark TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN City TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN State TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN Country TEXT NOT NULL DEFAULT 'India';",
            "ALTER TABLE Distributors ADD COLUMN PinCode TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN TelOffice TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN Email TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN Fax TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN CurrencyName TEXT NOT NULL DEFAULT 'INR';",
            "ALTER TABLE Distributors ADD COLUMN TelRes TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN DistributorId TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN Area TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN BarcodeAlias TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN ContactPerson TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN PanNo TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN GstRegType TEXT NOT NULL DEFAULT 'Regular';",
            "ALTER TABLE Distributors ADD COLUMN OrderDays TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Distributors ADD COLUMN Comments TEXT NOT NULL DEFAULT '';"
        ];
        foreach (string sql in distAlterCols)
        {
            try
            {
                using var alterDist = conn.CreateCommand();
                alterDist.CommandText = sql;
                alterDist.ExecuteNonQuery();
            }
            catch { }
        }

        string[] productAndPurchaseAlterCols =
        [
            "ALTER TABLE Products ADD COLUMN Barcode TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Products ADD COLUMN Size TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Products ADD COLUMN HsnCode TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Products ADD COLUMN Brand TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Products ADD COLUMN Style TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE PurchaseItems ADD COLUMN Barcode TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE PurchaseItems ADD COLUMN Size TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE PurchaseItems ADD COLUMN HsnCode TEXT NOT NULL DEFAULT '';"
        ];
        foreach (string sql in productAndPurchaseAlterCols)
        {
            try
            {
                using var alterCmd2 = conn.CreateCommand();
                alterCmd2.CommandText = sql;
                alterCmd2.ExecuteNonQuery();
            }
            catch { }
        }

        string[] customerAlterCols =
        [
            "ALTER TABLE Customers ADD COLUMN Address TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Customers ADD COLUMN Email TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Customers ADD COLUMN CustomerType TEXT NOT NULL DEFAULT 'Retail';",
            "ALTER TABLE Customers ADD COLUMN GstNo TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Customers ADD COLUMN PanNo TEXT NOT NULL DEFAULT '';",
            "ALTER TABLE Customers ADD COLUMN CreditLimit REAL NOT NULL DEFAULT 0;",
            "ALTER TABLE Customers ADD COLUMN CreditDays INTEGER NOT NULL DEFAULT 0;",
            "ALTER TABLE Customers ADD COLUMN Comments TEXT NOT NULL DEFAULT '';"
        ];
        foreach (string sql in customerAlterCols)
        {
            try
            {
                using var alterCust = conn.CreateCommand();
                alterCust.CommandText = sql;
                alterCust.ExecuteNonQuery();
            }
            catch { }
        }
    }

    public static (string Phone, string Name, string CustCode)? GetCustomerByPhone(string phone)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Phone, Name, CustCode FROM Customers WHERE Phone = $phone LIMIT 1;";
        cmd.Parameters.AddWithValue("$phone", phone.Trim());

        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            return (reader.GetString(0), reader.GetString(1), reader.GetString(2));
        }
        return null;
    }

    public static string UpsertCustomer(string phone, string name)
    {
        EnsureInitialized();
        phone = phone.Trim();
        name = name.Trim();

        var existing = GetCustomerByPhone(phone);
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        if (existing.HasValue)
        {
            using var updateCmd = conn.CreateCommand();
            updateCmd.CommandText = "UPDATE Customers SET Name = $name WHERE Phone = $phone;";
            updateCmd.Parameters.AddWithValue("$name", name);
            updateCmd.Parameters.AddWithValue("$phone", phone);
            updateCmd.ExecuteNonQuery();
            return existing.Value.CustCode;
        }

        using var countCmd = conn.CreateCommand();
        countCmd.CommandText = "SELECT COUNT(*) FROM Customers;";
        long count = (long)(countCmd.ExecuteScalar() ?? 0L);
        string custCode = (count + 1).ToString();

        using var insertCmd = conn.CreateCommand();
        insertCmd.CommandText = @"
            INSERT INTO Customers (Phone, Name, CustCode)
            VALUES ($phone, $name, $custCode);";
        insertCmd.Parameters.AddWithValue("$phone", phone);
        insertCmd.Parameters.AddWithValue("$name", name);
        insertCmd.Parameters.AddWithValue("$custCode", custCode);
        insertCmd.ExecuteNonQuery();

        return custCode;
    }

    public static List<CustomerRecord> GetCustomers()
    {
        EnsureInitialized();
        var list = new List<CustomerRecord>();

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT Id, CustCode, Name, Phone, Address, Email, CustomerType, GstNo, PanNo, CreditLimit, CreditDays, Comments
            FROM Customers
            ORDER BY Name COLLATE NOCASE ASC;";
        using var reader = cmd.ExecuteReader();

        int sno = 1;
        while (reader.Read())
        {
            list.Add(new CustomerRecord
            {
                Sno = sno++,
                Id = reader.GetInt32(0),
                CustCode = reader.GetString(1),
                Name = reader.GetString(2),
                Phone = reader.GetString(3),
                Address = reader.GetString(4),
                Email = reader.GetString(5),
                CustomerType = reader.GetString(6),
                GstNo = reader.GetString(7),
                PanNo = reader.GetString(8),
                CreditLimit = Convert.ToDecimal(reader.GetDouble(9)),
                CreditDays = reader.GetInt32(10),
                Comments = reader.GetString(11)
            });
        }
        return list;
    }

    public static string GetNextCustomerCode()
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT IFNULL(MAX(Id), 0) + 1 FROM Customers;";
        int next = Convert.ToInt32(cmd.ExecuteScalar() ?? 1);
        return $"C{next:D3}";
    }

    public static void SaveCustomerMaster(CustomerRecord c)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();

        if (c.Id <= 0)
        {
            cmd.CommandText = @"
                INSERT INTO Customers (CustCode, Name, Phone, Address, Email, CustomerType, GstNo, PanNo, CreditLimit, CreditDays, Comments)
                VALUES ($custCode, $name, $phone, $address, $email, $customerType, $gstNo, $panNo, $creditLimit, $creditDays, $comments);";
        }
        else
        {
            cmd.CommandText = @"
                UPDATE Customers
                SET CustCode = $custCode,
                    Name = $name,
                    Phone = $phone,
                    Address = $address,
                    Email = $email,
                    CustomerType = $customerType,
                    GstNo = $gstNo,
                    PanNo = $panNo,
                    CreditLimit = $creditLimit,
                    CreditDays = $creditDays,
                    Comments = $comments
                WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$id", c.Id);
        }

        cmd.Parameters.AddWithValue("$custCode", c.CustCode.Trim());
        cmd.Parameters.AddWithValue("$name", c.Name.Trim());
        cmd.Parameters.AddWithValue("$phone", c.Phone.Trim());
        cmd.Parameters.AddWithValue("$address", c.Address.Trim());
        cmd.Parameters.AddWithValue("$email", c.Email.Trim());
        cmd.Parameters.AddWithValue("$customerType", string.IsNullOrWhiteSpace(c.CustomerType) ? "Retail" : c.CustomerType.Trim());
        cmd.Parameters.AddWithValue("$gstNo", c.GstNo.Trim());
        cmd.Parameters.AddWithValue("$panNo", c.PanNo.Trim());
        cmd.Parameters.AddWithValue("$creditLimit", (double)Math.Max(0m, c.CreditLimit));
        cmd.Parameters.AddWithValue("$creditDays", Math.Max(0, c.CreditDays));
        cmd.Parameters.AddWithValue("$comments", c.Comments.Trim());
        cmd.ExecuteNonQuery();
    }

    public static bool CustomerHasTransactions(string custCode, string customerName)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COUNT(*)
            FROM Bills
            WHERE ($custCode <> '' AND CustCode = $custCode COLLATE NOCASE)
               OR ($name <> '' AND Customer = $name COLLATE NOCASE);";
        cmd.Parameters.AddWithValue("$custCode", custCode.Trim());
        cmd.Parameters.AddWithValue("$name", customerName.Trim());
        long count = (long)(cmd.ExecuteScalar() ?? 0L);
        return count > 0;
    }

    public static void DeleteCustomer(int id)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Customers WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public static List<ProductItem> GetProducts()
    {
        EnsureInitialized();
        var list = new List<ProductItem>();

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Code, Name, Alias, Stock, Rate, Gst, Barcode, Size, HsnCode, Brand, Style FROM Products ORDER BY Id ASC;";
        using var reader = cmd.ExecuteReader();

        int sno = 1;
        while (reader.Read())
        {
            list.Add(new ProductItem
            {
                Sno = sno++,
                Code = reader.GetString(0),
                Name = reader.GetString(1),
                Alias = reader.GetString(2),
                Stock = (decimal)reader.GetDouble(3),
                Rate = (decimal)reader.GetDouble(4),
                Gst = reader.GetString(5),
                Barcode = reader.GetString(6),
                Size = reader.GetString(7),
                HsnCode = reader.GetString(8),
                Brand = reader.GetString(9),
                Style = reader.GetString(10)
            });
        }
        return list;
    }

    public static ProductItem? GetProductByBarcodeOrCode(string codeOrBarcode)
    {
        EnsureInitialized();
        string q = codeOrBarcode.Trim();
        if (string.IsNullOrEmpty(q)) return null;

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT Code, Name, Alias, Stock, Rate, Gst, Barcode, Size, HsnCode, Brand, Style
            FROM Products
            WHERE Barcode = $q COLLATE NOCASE
               OR Code = $q COLLATE NOCASE
               OR Alias = $q COLLATE NOCASE
            LIMIT 1;";
        cmd.Parameters.AddWithValue("$q", q);
        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            return new ProductItem
            {
                Sno = 1,
                Code = reader.GetString(0),
                Name = reader.GetString(1),
                Alias = reader.GetString(2),
                Stock = (decimal)reader.GetDouble(3),
                Rate = (decimal)reader.GetDouble(4),
                Gst = reader.GetString(5),
                Barcode = reader.GetString(6),
                Size = reader.GetString(7),
                HsnCode = reader.GetString(8),
                Brand = reader.GetString(9),
                Style = reader.GetString(10)
            };
        }
        return null;
    }

    public static string GetNextProductCode()
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT MAX(c) FROM (
                SELECT IFNULL(MAX(Id), 0) + 101 AS c FROM Products
                UNION ALL
                SELECT IFNULL(MAX(Id), 0) + 101 AS c FROM ItemMaster
            );";
        var next = Convert.ToInt32(cmd.ExecuteScalar() ?? 101);
        return next.ToString();
    }

    public static string GetNextInternalBarcode()
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT MAX(c) FROM (
                SELECT IFNULL(MAX(Id), 0) + 1 AS c FROM Products
                UNION ALL
                SELECT IFNULL(MAX(Id), 0) + 1 AS c FROM ItemMaster
            );";
        int next = Convert.ToInt32(cmd.ExecuteScalar() ?? 1);
        string candidate = $"20{next:D4}";

        // Ensure uniqueness across both ItemMaster and Products
        while (true)
        {
            using var chk = conn.CreateCommand();
            chk.CommandText = @"
                SELECT (SELECT COUNT(*) FROM Products WHERE Barcode = $b)
                     + (SELECT COUNT(*) FROM ItemMaster WHERE Barcode = $b);";
            chk.Parameters.AddWithValue("$b", candidate);
            long exists = (long)(chk.ExecuteScalar() ?? 0L);
            if (exists == 0) return candidate;
            next++;
            candidate = $"20{next:D4}";
        }
    }

    public static List<ProductItem> GetItemMaster()
    {
        EnsureInitialized();
        var list = new List<ProductItem>();

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT m.Code, m.Name, m.Alias, IFNULL(p.Stock, 0), IFNULL(p.Rate, m.Rate), m.Gst,
                   m.Barcode, m.Size, m.HsnCode, m.Brand, m.Style
            FROM ItemMaster m
            LEFT JOIN Products p ON p.Code = m.Code
            ORDER BY m.Id ASC;";
        using var reader = cmd.ExecuteReader();

        int sno = 1;
        while (reader.Read())
        {
            list.Add(new ProductItem
            {
                Sno = sno++,
                Code = reader.GetString(0),
                Name = reader.GetString(1),
                Alias = reader.GetString(2),
                Stock = (decimal)reader.GetDouble(3),
                Rate = (decimal)reader.GetDouble(4),
                Gst = reader.GetString(5),
                Barcode = reader.GetString(6),
                Size = reader.GetString(7),
                HsnCode = reader.GetString(8),
                Brand = reader.GetString(9),
                Style = reader.GetString(10)
            });
        }
        return list;
    }

    public static ProductItem? GetItemMasterByBarcodeOrCode(string codeOrBarcode)
    {
        EnsureInitialized();
        string q = codeOrBarcode.Trim();
        if (string.IsNullOrEmpty(q)) return null;

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT m.Code, m.Name, m.Alias, IFNULL(p.Stock, 0), IFNULL(p.Rate, m.Rate), m.Gst,
                   m.Barcode, m.Size, m.HsnCode, m.Brand, m.Style
            FROM ItemMaster m
            LEFT JOIN Products p ON p.Code = m.Code
            WHERE m.Barcode = $q COLLATE NOCASE
               OR m.Code = $q COLLATE NOCASE
               OR m.Alias = $q COLLATE NOCASE
            LIMIT 1;";
        cmd.Parameters.AddWithValue("$q", q);
        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            return new ProductItem
            {
                Sno = 1,
                Code = reader.GetString(0),
                Name = reader.GetString(1),
                Alias = reader.GetString(2),
                Stock = (decimal)reader.GetDouble(3),
                Rate = (decimal)reader.GetDouble(4),
                Gst = reader.GetString(5),
                Barcode = reader.GetString(6),
                Size = reader.GetString(7),
                HsnCode = reader.GetString(8),
                Brand = reader.GetString(9),
                Style = reader.GetString(10)
            };
        }

        return GetProductByBarcodeOrCode(q);
    }

    public static void AddItemMaster(
        string code,
        string name,
        string alias,
        decimal rate,
        string gst = "5%",
        string barcode = "",
        string size = "",
        string hsnCode = "",
        string brand = "",
        string style = "")
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO ItemMaster (Code, Name, Alias, Rate, Gst, Barcode, Size, HsnCode, Brand, Style)
            VALUES ($code, $name, $alias, $rate, $gst, $barcode, $size, $hsnCode, $brand, $style);";
        cmd.Parameters.AddWithValue("$code", code);
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$alias", alias);
        cmd.Parameters.AddWithValue("$rate", (double)rate);
        cmd.Parameters.AddWithValue("$gst", gst);
        cmd.Parameters.AddWithValue("$barcode", barcode.Trim());
        cmd.Parameters.AddWithValue("$size", size.Trim());
        cmd.Parameters.AddWithValue("$hsnCode", hsnCode.Trim());
        cmd.Parameters.AddWithValue("$brand", brand.Trim());
        cmd.Parameters.AddWithValue("$style", style.Trim());
        cmd.ExecuteNonQuery();
    }

    public static void AddProduct(
        string code,
        string name,
        string alias,
        decimal stock,
        decimal rate,
        string gst = "8%",
        string barcode = "",
        string size = "",
        string hsnCode = "",
        string brand = "",
        string style = "")
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO Products (Code, Name, Alias, Stock, Rate, Gst, Barcode, Size, HsnCode, Brand, Style)
            VALUES ($code, $name, $alias, $stock, $rate, $gst, $barcode, $size, $hsnCode, $brand, $style);";
        cmd.Parameters.AddWithValue("$code", code);
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$alias", alias);
        cmd.Parameters.AddWithValue("$stock", (double)stock);
        cmd.Parameters.AddWithValue("$rate", (double)rate);
        cmd.Parameters.AddWithValue("$gst", gst);
        cmd.Parameters.AddWithValue("$barcode", barcode.Trim());
        cmd.Parameters.AddWithValue("$size", size.Trim());
        cmd.Parameters.AddWithValue("$hsnCode", hsnCode.Trim());
        cmd.Parameters.AddWithValue("$brand", brand.Trim());
        cmd.Parameters.AddWithValue("$style", style.Trim());
        cmd.ExecuteNonQuery();
    }

    public static void DeductStock(string code, int qty)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE Products
            SET Stock = CASE WHEN Stock - $qty < 0 THEN 0 ELSE Stock - $qty END
            WHERE Code = $code;";
        cmd.Parameters.AddWithValue("$qty", qty);
        cmd.Parameters.AddWithValue("$code", code);
        cmd.ExecuteNonQuery();
    }

    public static void RestoreStock(string code, int qty)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE Products
            SET Stock = Stock + $qty
            WHERE Code = $code;";
        cmd.Parameters.AddWithValue("$qty", qty);
        cmd.Parameters.AddWithValue("$code", code);
        cmd.ExecuteNonQuery();
    }

    public static int GetNextBillNumberByPrefix(string prefix)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Bills WHERE Prefix = $prefix;";
        cmd.Parameters.AddWithValue("$prefix", prefix);
        long count = (long)(cmd.ExecuteScalar() ?? 0L);
        return (int)count + 1;
    }

    public static int GetNextSalesBillNumber()
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Bills WHERE IsReturn = 0;";
        long count = (long)(cmd.ExecuteScalar() ?? 0L);
        return (int)count + 1;
    }

    public static int GetNextReturnBillNumber()
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Bills WHERE IsReturn = 1;";
        long count = (long)(cmd.ExecuteScalar() ?? 0L);
        return (int)count + 1;
    }

    public static List<SavedBillRecord> GetBills(int limit = 50)
    {
        EnsureInitialized();
        var bills = new List<SavedBillRecord>();
        var byId = new Dictionary<long, SavedBillRecord>();

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
                SELECT Id, BillNo, Prefix, BillDate, Amount, CustCode, Customer, User, PrintStatus, IsReturn
                FROM Bills
                ORDER BY Id DESC
                LIMIT $limit;";
            cmd.Parameters.AddWithValue("$limit", limit);

            using var reader = cmd.ExecuteReader();
            int sno = 1;
            while (reader.Read())
            {
                long id = reader.GetInt64(0);
                var rec = new SavedBillRecord
                {
                    Sno = sno++,
                    BillNo = reader.GetString(1),
                    Prefix = reader.GetString(2),
                    Date = reader.GetString(3),
                    Amount = (decimal)reader.GetDouble(4),
                    CustCode = reader.GetString(5),
                    Customer = reader.GetString(6),
                    User = reader.GetString(7),
                    Print = reader.GetString(8),
                    IsReturn = reader.GetInt32(9) == 1
                };
                bills.Add(rec);
                byId[id] = rec;
            }
        }

        if (byId.Count > 0)
        {
            using var itemCmd = conn.CreateCommand();
            string ids = string.Join(",", byId.Keys);
            itemCmd.CommandText = $"SELECT BillId, Code, Item, Rate, Qty, DiscPct, ReturnedQty FROM BillItems WHERE BillId IN ({ids});";
            using var reader = itemCmd.ExecuteReader();
            while (reader.Read())
            {
                long billId = reader.GetInt64(0);
                if (byId.TryGetValue(billId, out var rec))
                {
                    rec.Items.Add(new SavedBillItem
                    {
                        Code = reader.GetString(1),
                        Item = reader.GetString(2),
                        Rate = (decimal)reader.GetDouble(3),
                        Qty = reader.GetInt32(4),
                        DiscPct = (decimal)reader.GetDouble(5),
                        ReturnedQty = reader.GetInt32(6)
                    });
                }
            }
        }

        return bills;
    }

    public static void MarkItemsReturned(string originalBillNo, IEnumerable<(string Code, int Qty)> returnedItems)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        long billId = 0;
        using (var findCmd = conn.CreateCommand())
        {
            findCmd.Transaction = tx;
            findCmd.CommandText = "SELECT Id FROM Bills WHERE BillNo = $billNo AND IsReturn = 0 ORDER BY Id DESC LIMIT 1;";
            findCmd.Parameters.AddWithValue("$billNo", originalBillNo);
            var scalar = findCmd.ExecuteScalar();
            if (scalar != null && scalar != DBNull.Value)
                billId = (long)scalar;
        }

        if (billId > 0)
        {
            foreach (var (code, qty) in returnedItems)
            {
                using var updCmd = conn.CreateCommand();
                updCmd.Transaction = tx;
                updCmd.CommandText = @"
                    UPDATE BillItems
                    SET ReturnedQty = MIN(Qty, ReturnedQty + $qty)
                    WHERE BillId = $billId AND Code = $code;";
                updCmd.Parameters.AddWithValue("$qty", qty);
                updCmd.Parameters.AddWithValue("$billId", billId);
                updCmd.Parameters.AddWithValue("$code", code);
                updCmd.ExecuteNonQuery();
            }
        }

        tx.Commit();
    }

    public static void AddBill(
        string billNo,
        string prefix,
        string date,
        decimal amount,
        string custCode,
        string customer,
        bool printed,
        string tenderType,
        string rrn,
        bool isReturn,
        IEnumerable<SavedBillItem> items)
    {
        EnsureInitialized();

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        long billId;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO Bills (BillNo, Prefix, BillDate, Amount, CustCode, Customer, User, PrintStatus, TenderType, Rrn, IsReturn)
                VALUES ($billNo, $prefix, $date, $amount, $custCode, $customer, 'SALES', $printStatus, $tenderType, $rrn, $isReturn);
                SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$billNo", billNo);
            cmd.Parameters.AddWithValue("$prefix", prefix);
            cmd.Parameters.AddWithValue("$date", date);
            cmd.Parameters.AddWithValue("$amount", (double)amount);
            cmd.Parameters.AddWithValue("$custCode", custCode);
            cmd.Parameters.AddWithValue("$customer", customer);
            cmd.Parameters.AddWithValue("$printStatus", printed ? "Yes" : "No");
            cmd.Parameters.AddWithValue("$tenderType", tenderType);
            cmd.Parameters.AddWithValue("$rrn", rrn);
            cmd.Parameters.AddWithValue("$isReturn", isReturn ? 1 : 0);
            billId = (long)(cmd.ExecuteScalar() ?? 0L);
        }

        foreach (var it in items)
        {
            using var itemCmd = conn.CreateCommand();
            itemCmd.Transaction = tx;
            itemCmd.CommandText = @"
                INSERT INTO BillItems (BillId, Code, Item, Rate, Qty, DiscPct)
                VALUES ($billId, $code, $item, $rate, $qty, $discPct);";
            itemCmd.Parameters.AddWithValue("$billId", billId);
            itemCmd.Parameters.AddWithValue("$code", it.Code);
            itemCmd.Parameters.AddWithValue("$item", it.Item);
            itemCmd.Parameters.AddWithValue("$rate", (double)it.Rate);
            itemCmd.Parameters.AddWithValue("$qty", it.Qty);
            itemCmd.Parameters.AddWithValue("$discPct", (double)it.DiscPct);
            itemCmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public static int GetNextPurchaseGrnNo()
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT IFNULL(MAX(Id), 0) + 1 FROM PurchaseInvoices;";
        var val = cmd.ExecuteScalar();
        return val != null ? Convert.ToInt32(val) : 1;
    }

    public static void SavePurchaseInvoice(
        string grnNo,
        string grnDate,
        string invoiceNo,
        string distributor,
        decimal amount,
        string narration,
        IEnumerable<(string Code, string Name, int Qty, int Free, decimal PurRate, decimal NetAmt, string Barcode, string Size, string HsnCode, decimal Selling, string Gst)> items)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        long purchaseId;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO PurchaseInvoices (GrnNo, GrnDate, InvoiceNo, Distributor, Amount, Narration)
                VALUES ($grnNo, $grnDate, $invoiceNo, $distributor, $amount, $narration);
                SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$grnNo", grnNo);
            cmd.Parameters.AddWithValue("$grnDate", grnDate);
            cmd.Parameters.AddWithValue("$invoiceNo", invoiceNo);
            cmd.Parameters.AddWithValue("$distributor", distributor);
            cmd.Parameters.AddWithValue("$amount", (double)amount);
            cmd.Parameters.AddWithValue("$narration", narration);
            purchaseId = (long)(cmd.ExecuteScalar() ?? 0L);
        }

        foreach (var it in items)
        {
            using (var itemCmd = conn.CreateCommand())
            {
                itemCmd.Transaction = tx;
                itemCmd.CommandText = @"
                    INSERT INTO PurchaseItems (PurchaseId, Code, Name, Qty, Free, PurRate, NetAmt, Barcode, Size, HsnCode)
                    VALUES ($purchaseId, $code, $name, $qty, $free, $purRate, $netAmt, $barcode, $size, $hsnCode);";
                itemCmd.Parameters.AddWithValue("$purchaseId", purchaseId);
                itemCmd.Parameters.AddWithValue("$code", it.Code);
                itemCmd.Parameters.AddWithValue("$name", it.Name);
                itemCmd.Parameters.AddWithValue("$qty", it.Qty);
                itemCmd.Parameters.AddWithValue("$free", it.Free);
                itemCmd.Parameters.AddWithValue("$purRate", (double)it.PurRate);
                itemCmd.Parameters.AddWithValue("$netAmt", (double)it.NetAmt);
                itemCmd.Parameters.AddWithValue("$barcode", it.Barcode);
                itemCmd.Parameters.AddWithValue("$size", it.Size);
                itemCmd.Parameters.AddWithValue("$hsnCode", it.HsnCode);
                itemCmd.ExecuteNonQuery();
            }

            int addStock = Math.Max(0, it.Qty + it.Free);
            long existsInProducts;
            using (var chkCmd = conn.CreateCommand())
            {
                chkCmd.Transaction = tx;
                chkCmd.CommandText = "SELECT COUNT(*) FROM Products WHERE Code = $code;";
                chkCmd.Parameters.AddWithValue("$code", it.Code);
                existsInProducts = (long)(chkCmd.ExecuteScalar() ?? 0L);
            }

            if (existsInProducts > 0)
            {
                using var stockCmd = conn.CreateCommand();
                stockCmd.Transaction = tx;
                stockCmd.CommandText = @"
                    UPDATE Products
                    SET Stock = Stock + $addQty,
                        Rate = CASE WHEN $selling > 0 THEN $selling ELSE Rate END
                    WHERE Code = $code;";
                stockCmd.Parameters.AddWithValue("$addQty", addStock);
                stockCmd.Parameters.AddWithValue("$selling", (double)it.Selling);
                stockCmd.Parameters.AddWithValue("$code", it.Code);
                stockCmd.ExecuteNonQuery();
            }
            else
            {
                // Copy item metadata from ItemMaster (if present) and insert into Products only when Purchase is saved
                string alias = string.IsNullOrWhiteSpace(it.Size) ? it.Barcode : $"{it.Size}-{it.Barcode}";
                string brand = string.Empty;
                string style = string.Empty;
                using (var metaCmd = conn.CreateCommand())
                {
                    metaCmd.Transaction = tx;
                    metaCmd.CommandText = "SELECT Alias, Brand, Style FROM ItemMaster WHERE Code = $code LIMIT 1;";
                    metaCmd.Parameters.AddWithValue("$code", it.Code);
                    using var mr = metaCmd.ExecuteReader();
                    if (mr.Read())
                    {
                        alias = mr.GetString(0);
                        brand = mr.GetString(1);
                        style = mr.GetString(2);
                    }
                }

                using var insProdCmd = conn.CreateCommand();
                insProdCmd.Transaction = tx;
                insProdCmd.CommandText = @"
                    INSERT INTO Products (Code, Name, Alias, Stock, Rate, Gst, Barcode, Size, HsnCode, Brand, Style)
                    VALUES ($code, $name, $alias, $stock, $rate, $gst, $barcode, $size, $hsnCode, $brand, $style);";
                insProdCmd.Parameters.AddWithValue("$code", it.Code);
                insProdCmd.Parameters.AddWithValue("$name", it.Name);
                insProdCmd.Parameters.AddWithValue("$alias", alias);
                insProdCmd.Parameters.AddWithValue("$stock", (double)addStock);
                insProdCmd.Parameters.AddWithValue("$rate", (double)it.Selling);
                insProdCmd.Parameters.AddWithValue("$gst", string.IsNullOrWhiteSpace(it.Gst) ? "5%" : it.Gst);
                insProdCmd.Parameters.AddWithValue("$barcode", it.Barcode);
                insProdCmd.Parameters.AddWithValue("$size", it.Size);
                insProdCmd.Parameters.AddWithValue("$hsnCode", it.HsnCode);
                insProdCmd.Parameters.AddWithValue("$brand", brand);
                insProdCmd.Parameters.AddWithValue("$style", style);
                insProdCmd.ExecuteNonQuery();
            }
        }

        tx.Commit();
    }

    public static List<(string GrnNo, string Date, string Distributor, decimal Amount)> GetRecentPurchases(int limit = 20)
    {
        EnsureInitialized();
        var list = new List<(string GrnNo, string Date, string Distributor, decimal Amount)>();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT GrnNo, GrnDate, Distributor, Amount
            FROM PurchaseInvoices
            ORDER BY Id DESC
            LIMIT $limit;";
        cmd.Parameters.AddWithValue("$limit", limit);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add((
                r.GetString(0),
                r.GetString(1),
                r.GetString(2),
                Convert.ToDecimal(r.GetDouble(3))
            ));
        }
        return list;
    }

    public sealed class DistributorRecord
    {
        public int Sno { get; set; }
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ShortName { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string Landmark { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string State { get; set; } = string.Empty;
        public string Country { get; set; } = "India";
        public string PinCode { get; set; } = string.Empty;
        public string TelOffice { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Fax { get; set; } = string.Empty;
        public string GstNo { get; set; } = string.Empty;
        public string DistType { get; set; } = "None";
        public string CurrencyName { get; set; } = "INR";
        public string TelRes { get; set; } = string.Empty;
        public string DistributorId { get; set; } = string.Empty;
        public string Area { get; set; } = string.Empty;
        public string BarcodeAlias { get; set; } = string.Empty;
        public string ContactPerson { get; set; } = string.Empty;
        public string PanNo { get; set; } = string.Empty;
        public string GstRegType { get; set; } = "Regular";
        public string OrderDays { get; set; } = string.Empty;
        public string Comments { get; set; } = string.Empty;
        public int CreditDays { get; set; }
    }

    public static string GetNextDistributorCode()
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT IFNULL(MAX(Id), 0) + 1 FROM Distributors;";
        var next = Convert.ToInt32(cmd.ExecuteScalar() ?? 1);
        return $"D{next:D3}";
    }

    public static List<DistributorRecord> GetDistributors(string search = "")
    {
        EnsureInitialized();
        var list = new List<DistributorRecord>();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        const string cols = @"
            Id, Code, Name, Address, Phone, GstNo, DistType, CreditDays,
            ShortName, Location, Landmark, City, State, Country, PinCode,
            TelOffice, Email, Fax, CurrencyName, TelRes, DistributorId,
            Area, BarcodeAlias, ContactPerson, PanNo, GstRegType, OrderDays, Comments";

        if (string.IsNullOrWhiteSpace(search))
        {
            cmd.CommandText = $"SELECT {cols} FROM Distributors ORDER BY Name COLLATE NOCASE ASC, Id ASC;";
        }
        else
        {
            cmd.CommandText = $@"
                SELECT {cols}
                FROM Distributors
                WHERE Code LIKE $q OR Name LIKE $q OR ShortName LIKE $q OR Phone LIKE $q OR City LIKE $q OR Area LIKE $q OR GstNo LIKE $q
                ORDER BY Name COLLATE NOCASE ASC, Id ASC;";
            cmd.Parameters.AddWithValue("$q", $"%{search.Trim()}%");
        }

        using var r = cmd.ExecuteReader();
        int sno = 1;
        while (r.Read())
        {
            list.Add(new DistributorRecord
            {
                Sno = sno++,
                Id = r.GetInt32(0),
                Code = r.GetString(1),
                Name = r.GetString(2),
                Address = r.GetString(3),
                Phone = r.GetString(4),
                GstNo = r.GetString(5),
                DistType = r.GetString(6),
                CreditDays = r.GetInt32(7),
                ShortName = r.GetString(8),
                Location = r.GetString(9),
                Landmark = r.GetString(10),
                City = r.GetString(11),
                State = r.GetString(12),
                Country = r.GetString(13),
                PinCode = r.GetString(14),
                TelOffice = r.GetString(15),
                Email = r.GetString(16),
                Fax = r.GetString(17),
                CurrencyName = r.GetString(18),
                TelRes = r.GetString(19),
                DistributorId = r.GetString(20),
                Area = r.GetString(21),
                BarcodeAlias = r.GetString(22),
                ContactPerson = r.GetString(23),
                PanNo = r.GetString(24),
                GstRegType = r.GetString(25),
                OrderDays = r.GetString(26),
                Comments = r.GetString(27)
            });
        }
        return list;
    }

    public static void SaveDistributor(DistributorRecord d)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();

        if (d.Id <= 0)
        {
            cmd.CommandText = @"
                INSERT INTO Distributors (
                    Code, Name, Address, Phone, GstNo, DistType, CreditDays,
                    ShortName, Location, Landmark, City, State, Country, PinCode,
                    TelOffice, Email, Fax, CurrencyName, TelRes, DistributorId,
                    Area, BarcodeAlias, ContactPerson, PanNo, GstRegType, OrderDays, Comments
                ) VALUES (
                    $code, $name, $address, $phone, $gstNo, $distType, $creditDays,
                    $shortName, $location, $landmark, $city, $state, $country, $pinCode,
                    $telOffice, $email, $fax, $currencyName, $telRes, $distributorId,
                    $area, $barcodeAlias, $contactPerson, $panNo, $gstRegType, $orderDays, $comments
                );";
        }
        else
        {
            cmd.CommandText = @"
                UPDATE Distributors
                SET Code = $code,
                    Name = $name,
                    Address = $address,
                    Phone = $phone,
                    GstNo = $gstNo,
                    DistType = $distType,
                    CreditDays = $creditDays,
                    ShortName = $shortName,
                    Location = $location,
                    Landmark = $landmark,
                    City = $city,
                    State = $state,
                    Country = $country,
                    PinCode = $pinCode,
                    TelOffice = $telOffice,
                    Email = $email,
                    Fax = $fax,
                    CurrencyName = $currencyName,
                    TelRes = $telRes,
                    DistributorId = $distributorId,
                    Area = $area,
                    BarcodeAlias = $barcodeAlias,
                    ContactPerson = $contactPerson,
                    PanNo = $panNo,
                    GstRegType = $gstRegType,
                    OrderDays = $orderDays,
                    Comments = $comments
                WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$id", d.Id);
        }

        cmd.Parameters.AddWithValue("$code", d.Code.Trim());
        cmd.Parameters.AddWithValue("$name", d.Name.Trim());
        cmd.Parameters.AddWithValue("$address", d.Address.Trim());
        cmd.Parameters.AddWithValue("$phone", d.Phone.Trim());
        cmd.Parameters.AddWithValue("$gstNo", d.GstNo.Trim());
        cmd.Parameters.AddWithValue("$distType", string.IsNullOrWhiteSpace(d.DistType) ? "None" : d.DistType.Trim());
        cmd.Parameters.AddWithValue("$creditDays", Math.Max(0, d.CreditDays));
        cmd.Parameters.AddWithValue("$shortName", d.ShortName.Trim());
        cmd.Parameters.AddWithValue("$location", d.Location.Trim());
        cmd.Parameters.AddWithValue("$landmark", d.Landmark.Trim());
        cmd.Parameters.AddWithValue("$city", d.City.Trim());
        cmd.Parameters.AddWithValue("$state", d.State.Trim());
        cmd.Parameters.AddWithValue("$country", string.IsNullOrWhiteSpace(d.Country) ? "India" : d.Country.Trim());
        cmd.Parameters.AddWithValue("$pinCode", d.PinCode.Trim());
        cmd.Parameters.AddWithValue("$telOffice", d.TelOffice.Trim());
        cmd.Parameters.AddWithValue("$email", d.Email.Trim());
        cmd.Parameters.AddWithValue("$fax", d.Fax.Trim());
        cmd.Parameters.AddWithValue("$currencyName", string.IsNullOrWhiteSpace(d.CurrencyName) ? "INR" : d.CurrencyName.Trim());
        cmd.Parameters.AddWithValue("$telRes", d.TelRes.Trim());
        cmd.Parameters.AddWithValue("$distributorId", d.DistributorId.Trim());
        cmd.Parameters.AddWithValue("$area", d.Area.Trim());
        cmd.Parameters.AddWithValue("$barcodeAlias", d.BarcodeAlias.Trim());
        cmd.Parameters.AddWithValue("$contactPerson", d.ContactPerson.Trim());
        cmd.Parameters.AddWithValue("$panNo", d.PanNo.Trim());
        cmd.Parameters.AddWithValue("$gstRegType", string.IsNullOrWhiteSpace(d.GstRegType) ? "Regular" : d.GstRegType.Trim());
        cmd.Parameters.AddWithValue("$orderDays", d.OrderDays.Trim());
        cmd.Parameters.AddWithValue("$comments", d.Comments.Trim());
        cmd.ExecuteNonQuery();
    }

    public static void DeleteDistributor(int id)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Distributors WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public static List<string> GetMasterNames(string tableName)
    {
        EnsureInitialized();
        string safeTable = tableName switch
        {
            "Sizes" => "Sizes",
            "Brands" => "Brands",
            "Styles" => "Styles",
            _ => throw new ArgumentException("Invalid master table", nameof(tableName))
        };

        var list = new List<string>();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT Name FROM {safeTable} ORDER BY Name COLLATE NOCASE ASC;";
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(r.GetString(0));
        return list;
    }

    public static void AddMasterName(string tableName, string name)
    {
        string clean = name.Trim();
        if (string.IsNullOrEmpty(clean)) return;

        EnsureInitialized();
        string safeTable = tableName switch
        {
            "Sizes" => "Sizes",
            "Brands" => "Brands",
            "Styles" => "Styles",
            _ => throw new ArgumentException("Invalid master table", nameof(tableName))
        };

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"INSERT OR IGNORE INTO {safeTable} (Name) VALUES ($name);";
        cmd.Parameters.AddWithValue("$name", clean);
        cmd.ExecuteNonQuery();
    }

    public sealed class SalesReportSummary
    {
        public string ReportDateText { get; set; } = string.Empty;
        public decimal TodaySales { get; set; }
        public decimal MonthSales { get; set; }
        public decimal CashReceived { get; set; }
        public decimal ReceivableCredit { get; set; }
        public decimal SalesReturn { get; set; }
        public decimal ReturnAdjusted { get; set; }
        public int CancelledBillsCount { get; set; }
        public int BillsSoldCount { get; set; }
        public decimal NetSales => TodaySales - SalesReturn;
        public decimal MarginOnNetSale { get; set; }
        public decimal CashLocal { get; set; }
        public decimal WalletLocal { get; set; }
        public decimal AdvanceAdjusted { get; set; }
        public decimal DueBillAmt { get; set; }
        public decimal SalesReturnCash { get; set; }
    }

    public static SalesReportSummary GetSalesReportSummary(DateTime reportDate)
    {
        EnsureInitialized();
        var summary = new SalesReportSummary
        {
            ReportDateText = reportDate.ToString("dd/MM/yyyy")
        };

        string dayStr = reportDate.ToString("dd/MM/yyyy");
        string monthSuffix = $"/{reportDate:MM/yyyy}";

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT BillDate, Amount, TenderType, IsReturn FROM Bills;";
        using var r = cmd.ExecuteReader();

        while (r.Read())
        {
            string bDate = r.GetString(0);
            decimal amt = Convert.ToDecimal(r.GetDouble(1));
            string tender = r.IsDBNull(2) ? string.Empty : r.GetString(2);
            bool isReturn = r.GetInt32(3) == 1;

            bool isSameDay = string.Equals(bDate, dayStr, StringComparison.OrdinalIgnoreCase);
            bool isSameMonth = bDate.EndsWith(monthSuffix, StringComparison.OrdinalIgnoreCase);

            if (!isReturn && isSameMonth)
                summary.MonthSales += amt;

            if (!isSameDay) continue;

            if (isReturn)
            {
                summary.SalesReturn += amt;
                if (!tender.Contains("Credit Note", StringComparison.OrdinalIgnoreCase))
                    summary.SalesReturnCash += amt;
            }
            else
            {
                summary.TodaySales += amt;
                summary.BillsSoldCount++;

                if (tender.Contains("Cash", StringComparison.OrdinalIgnoreCase))
                {
                    summary.CashReceived += amt;
                    summary.CashLocal += amt;
                }
                else if (tender.Contains("Credit", StringComparison.OrdinalIgnoreCase))
                {
                    summary.ReceivableCredit += amt;
                    summary.DueBillAmt += amt;
                }
                else
                {
                    summary.WalletLocal += amt;
                }
            }
        }

        using var adjCmd = conn.CreateCommand();
        adjCmd.CommandText = "SELECT COALESCE(SUM(Amount), 0) FROM CreditNoteRedemptions WHERE RedeemedDate = $day;";
        adjCmd.Parameters.AddWithValue("$day", dayStr);
        summary.ReturnAdjusted = Convert.ToDecimal(Convert.ToDouble(adjCmd.ExecuteScalar() ?? 0));

        return summary;
    }

    public static void CreateCreditNote(string returnBillNo, string custCode, string customerName, string customerPhone, decimal amount)
    {
        if (amount <= 0m) return;
        EnsureInitialized();

        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        // If phone wasn't passed, try resolving from Customers by CustCode or Name
        string resolvedPhone = customerPhone.Trim();
        if (string.IsNullOrEmpty(resolvedPhone) && (!string.IsNullOrWhiteSpace(custCode) || !string.IsNullOrWhiteSpace(customerName)))
        {
            using var lookup = conn.CreateCommand();
            lookup.CommandText = @"
                SELECT Phone FROM Customers
                WHERE ($code <> '' AND CustCode = $code)
                   OR ($name <> '' AND LOWER(Name) = LOWER($name))
                LIMIT 1;";
            lookup.Parameters.AddWithValue("$code", custCode.Trim());
            lookup.Parameters.AddWithValue("$name", customerName.Trim());
            var found = lookup.ExecuteScalar()?.ToString();
            if (!string.IsNullOrWhiteSpace(found))
                resolvedPhone = found.Trim();
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO CreditNotes (ReturnBillNo, CustCode, CustomerName, CustomerPhone, Amount, UsedAmount, CreatedDate)
            VALUES ($rtn, $code, $name, $phone, $amt, 0, $dt);";
        cmd.Parameters.AddWithValue("$rtn", returnBillNo.Trim());
        cmd.Parameters.AddWithValue("$code", custCode.Trim());
        cmd.Parameters.AddWithValue("$name", customerName.Trim());
        cmd.Parameters.AddWithValue("$phone", resolvedPhone);
        cmd.Parameters.AddWithValue("$amt", (double)amount);
        cmd.Parameters.AddWithValue("$dt", DateTime.Today.ToString("dd/MM/yyyy"));
        cmd.ExecuteNonQuery();
    }

    public static decimal GetAvailableCreditTotal(string custCode, string customerPhone, string customerName)
    {
        string phone = customerPhone.Trim();
        string code = custCode.Trim();
        string name = customerName.Trim();
        if (string.IsNullOrEmpty(phone) && string.IsNullOrEmpty(code) && string.IsNullOrEmpty(name))
            return 0m;

        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COALESCE(SUM(Amount - UsedAmount), 0)
            FROM CreditNotes
            WHERE (Amount - UsedAmount) > 0.009
              AND (
                    ($phone <> '' AND CustomerPhone = $phone)
                 OR ($code <> '' AND CustCode = $code)
                 OR ($phone = '' AND $code = '' AND $name <> '' AND LOWER(CustomerName) = LOWER($name))
              );";
        cmd.Parameters.AddWithValue("$phone", phone);
        cmd.Parameters.AddWithValue("$code", code);
        cmd.Parameters.AddWithValue("$name", name);
        return Math.Round(Convert.ToDecimal(Convert.ToDouble(cmd.ExecuteScalar() ?? 0)), 2);
    }

    public static decimal ApplyCreditNotes(string custCode, string customerPhone, string customerName, decimal amountToUse, string salesBillNo)
    {
        if (amountToUse <= 0m) return 0m;
        string phone = customerPhone.Trim();
        string code = custCode.Trim();
        string name = customerName.Trim();
        if (string.IsNullOrEmpty(phone) && string.IsNullOrEmpty(code) && string.IsNullOrEmpty(name))
            return 0m;

        EnsureInitialized();
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        var openNotes = new List<(long Id, string RtnNo, decimal Remaining)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
                SELECT Id, ReturnBillNo, (Amount - UsedAmount) AS Rem
                FROM CreditNotes
                WHERE (Amount - UsedAmount) > 0.009
                  AND (
                        ($phone <> '' AND CustomerPhone = $phone)
                     OR ($code <> '' AND CustCode = $code)
                     OR ($phone = '' AND $code = '' AND $name <> '' AND LOWER(CustomerName) = LOWER($name))
                  )
                ORDER BY Id ASC;";
            cmd.Parameters.AddWithValue("$phone", phone);
            cmd.Parameters.AddWithValue("$code", code);
            cmd.Parameters.AddWithValue("$name", name);

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                openNotes.Add((r.GetInt64(0), r.GetString(1), Convert.ToDecimal(r.GetDouble(2))));
            }
        }

        decimal remainingToApply = amountToUse;
        decimal appliedTotal = 0m;
        string today = DateTime.Today.ToString("dd/MM/yyyy");

        foreach (var note in openNotes)
        {
            if (remainingToApply <= 0m) break;
            decimal take = Math.Min(remainingToApply, note.Remaining);
            if (take <= 0m) continue;

            using (var upd = conn.CreateCommand())
            {
                upd.Transaction = tx;
                upd.CommandText = "UPDATE CreditNotes SET UsedAmount = UsedAmount + $take WHERE Id = $id;";
                upd.Parameters.AddWithValue("$take", (double)take);
                upd.Parameters.AddWithValue("$id", note.Id);
                upd.ExecuteNonQuery();
            }

            using (var ins = conn.CreateCommand())
            {
                ins.Transaction = tx;
                ins.CommandText = @"
                    INSERT INTO CreditNoteRedemptions (CreditNoteId, ReturnBillNo, SalesBillNo, Amount, RedeemedDate)
                    VALUES ($cid, $rtn, $bno, $amt, $dt);";
                ins.Parameters.AddWithValue("$cid", note.Id);
                ins.Parameters.AddWithValue("$rtn", note.RtnNo);
                ins.Parameters.AddWithValue("$bno", salesBillNo);
                ins.Parameters.AddWithValue("$amt", (double)take);
                ins.Parameters.AddWithValue("$dt", today);
                ins.ExecuteNonQuery();
            }

            remainingToApply -= take;
            appliedTotal += take;
        }

        tx.Commit();
        return Math.Round(appliedTotal, 2);
    }
}
