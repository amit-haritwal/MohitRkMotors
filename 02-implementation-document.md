# Implementation Document --- Windows Billing & Invoice Management Software

## 1. Recommended Technical Approach

Build a Windows desktop application that works locally without requiring
an internet connection.

**Suggested stack** - Desktop framework: .NET 8 with WPF - Language:
C# - Local database: SQLite - Data access: Entity Framework Core or
parameterized SQL - Invoice PDF: a .NET PDF library - Printing: Windows
print subsystem - Barcode / QR: USB scanner input first; camera scanning
only if explicitly required

This stack is suitable for a Windows-only application and supports local
data storage and printing.

## 2. High-Level Architecture

-   **Presentation layer:** WPF screens and reusable UI controls
-   **Application layer:** invoice, search, catalogue, import, print,
    and backup services
-   **Data layer:** SQLite database and repository/data-access code
-   **Output layer:** invoice PDF generation and Windows printing
-   **Device input:** barcode/QR scanner input

Keep business calculations outside the UI so they can be tested
independently.

## 3. Core Database Tables

### 3.1 Customers

-   CustomerId (primary key)
-   Name
-   Phone
-   Address
-   GSTIN (nullable)
-   CreatedAt

### 3.2 Vehicles

-   VehicleId (primary key)
-   CustomerId (nullable relationship)
-   RegistrationNumber
-   MakeModel (optional)

A customer may have multiple vehicles. If the business does not need
vehicle-to-customer history, vehicle details can instead be stored
directly on each invoice.

### 3.3 Items

-   ItemId (primary key)
-   ItemCode / SKU (unique)
-   Name
-   BarcodeValue (unique where present)
-   QRValue (optional)
-   Unit
-   SellingPrice
-   TaxRate
-   IsActive
-   CreatedAt
-   UpdatedAt

### 3.4 Invoices

-   InvoiceId (primary key)
-   InvoiceNumber (unique)
-   InvoiceDate
-   CustomerId (nullable, if walk-in customers are allowed)
-   CustomerNameSnapshot
-   CustomerPhoneSnapshot
-   VehicleNumberSnapshot
-   Subtotal
-   DiscountTotal
-   TaxTotal
-   GrandTotal
-   AmountPaid (optional)
-   BalanceDue (optional)
-   Notes
-   CreatedAt
-   UpdatedAt
-   Status (e.g. Draft, Final)

Store customer and vehicle values as invoice-time snapshots. This
preserves what appeared on the original bill if customer records are
edited later.

### 3.5 InvoiceItems

-   InvoiceItemId (primary key)
-   InvoiceId (foreign key)
-   ItemId (nullable, to preserve manually entered or later-deactivated
    items)
-   ItemCodeSnapshot
-   DescriptionSnapshot
-   Quantity
-   Unit
-   UnitPrice
-   Discount
-   TaxRate
-   LineTotal

### 3.6 Payments (optional)

-   PaymentId
-   InvoiceId
-   PaymentDate
-   Amount
-   PaymentMode
-   Reference / Notes

### 3.7 AppSettings

-   SettingKey
-   SettingValue

### 3.8 AuditEvents (recommended)

-   EventId
-   Timestamp
-   User (if accounts are enabled)
-   Action
-   EntityType
-   EntityId
-   Details

## 4. Main Workflows

### 4.1 Create Invoice

1.  Generate the next invoice number safely.
2.  Enter or select customer and vehicle details.
3.  Scan or search for an item.
4.  Resolve the scanned value against item barcode / QR / SKU.
5.  Add item to invoice; allow quantity and price adjustment according
    to permissions.
6.  Calculate line totals, discounts, tax, and grand total.
7.  Validate required fields and totals.
8.  Save invoice and invoice items in one database transaction.
9.  Generate print/PDF output from the saved invoice.
10. Show a clear save/print result.

### 4.2 Search Invoice

-   Normalize phone numbers and vehicle registration values for
    matching.
-   Support exact invoice-number search.
-   Support partial customer-name, phone, and vehicle-number search.
-   Use indexed database columns for common searches.
-   Return results ordered by invoice date descending.
-   Open selected invoice in read-only mode by default.

### 4.3 Invoice History

-   Query invoices with date filters and pagination.
-   Open, print, and export stored invoices.
-   Do not silently overwrite a finalized invoice.
-   If corrections are required, define an explicit
    edit/cancel/credit-note policy with the client.

### 4.4 Import Item Catalogue

1.  Provide a downloadable CSV/XLSX template.
2.  Let the operator select a file.
3.  Validate required columns and data types.
4.  Preview valid and invalid rows.
5.  Report duplicate SKU/barcode values.
6.  Let the operator choose update-existing or skip-duplicates behavior.
7.  Import inside a transaction and provide an import summary.

### 4.5 Barcode / QR Scanning

-   Initial recommended method: USB scanner configured as keyboard
    input.
-   Focus the scan input; scanner sends the code followed by Enter.
-   Search barcode value, QR value, and SKU.
-   If found, add the item to the invoice.
-   If not found, show "Item not found" and allow catalogue creation if
    permitted.
-   Confirm scanner compatibility and whether codes are 1D barcodes, QR
    codes, or both.
-   Camera-based scanning is a separate scope item and should only be
    added if needed.

## 5. Calculation Rules

-   Use decimal types for all currency calculations; never use
    floating-point types for money.
-   Define rounding precision and rounding stage with the client.
-   Define whether discount is per item, invoice-wide, or both.
-   Define tax-inclusive vs tax-exclusive item prices.
-   Define whether tax is calculated before or after discount.
-   Display tax components as required by the client's tax setup.
-   Recalculate totals on every relevant change and verify again before
    saving.

## 6. Invoice Numbering

-   Use a configurable prefix and sequential number.
-   Enforce a unique database constraint.
-   Generate and save the number within a transaction to prevent
    duplicates.
-   Confirm whether numbering resets by financial year and the required
    format.

## 7. Local Storage and Backup

-   Store the SQLite database in an application data directory, not
    inside the installation folder.
-   Keep generated PDFs in a configurable invoices folder if the client
    wants permanent PDF copies.
-   Provide manual backup and restore.
-   Recommend automatic daily backup to a second local drive or external
    drive.
-   Include database integrity checks and a restore test.
-   Do not claim that local-only storage protects against disk failure;
    external backup is necessary.

## 8. Security and Reliability

-   Use Windows file permissions for the application data directory.
-   Add application login/PIN only if the client requires operator-level
    access.
-   Never store plain-text passwords.
-   Use database transactions for invoice saves and imports.
-   Log application errors without logging unnecessary customer personal
    data.
-   Confirm whether the PC is shared by multiple Windows users.
-   Define a safe process for application updates that preserves the
    database.

## 9. Testing Plan

-   Invoice calculations: discounts, tax, rounding, zero quantity,
    decimal quantity
-   Invoice numbering: sequential values, concurrent save attempts, year
    change
-   Search: exact and partial matches, different phone/vehicle formats
-   History: large record counts, date filters, reprint
-   Catalogue import: valid file, malformed file, duplicate codes, empty
    rows
-   Scanner: supported barcode and QR formats, unknown code, repeated
    scan
-   Printing: target printer, paper size, margins, long item
    descriptions
-   Backup: backup, restore, missing file, corrupted backup
-   Offline operation: all core functions without internet
-   Upgrade: install a new version without losing existing data

## 10. Build and Deployment

-   Build a signed Windows installer (MSIX or setup executable, based on
    deployment needs).
-   Install prerequisites if required.
-   Create database and default settings on first launch.
-   Include a sample/demo mode only if requested.
-   Provide a versioned update process and a database migration
    strategy.
-   Deliver installer, source code (if included in contract), user
    guide, and backup instructions.

## 11. Suggested Development Sequence

1.  Confirm sample bill and business rules.
2.  Finalize screens and invoice print layout.
3.  Create database schema and migrations.
4.  Build item catalogue and import.
5.  Build invoice entry and calculation engine.
6.  Build save, history, and search.
7.  Build PDF and printer output.
8.  Add barcode/QR scanner support.
9.  Add backup/restore and settings.
10. Test with client data and deploy.

## 12. Scope Decisions Required Before Fixed Quotation

-   One PC or multiple PCs sharing the same data?
-   Windows version and target hardware?
-   Exact invoice paper size and printer model?
-   GST/tax rules and required invoice fields?
-   Payment tracking required?
-   Stock/inventory quantity tracking required?
-   USB scanner only or camera scanning too?
-   CSV, Excel, or both for item import?
-   Can finalized invoices be edited, or only cancelled/reissued?
-   Is customer login / operator login required?
