# Feature Document --- Windows Billing & Invoice Management Software

## 1. Core Features

### F-01: Dashboard

-   Show New Invoice, Invoice History, and Search Invoice as primary
    actions.
-   Show today's invoice count and billed total.
-   Show latest invoice number.
-   Show database / backup status.

### F-02: Create Invoice

-   Create a new invoice with a unique invoice number.
-   Enter customer name and phone number.
-   Enter vehicle registration number.
-   Add multiple line items.
-   Enter quantity, rate, discount, and applicable tax.
-   Calculate subtotal, tax, and final amount.
-   Save invoice locally.
-   Preview and print invoice.
-   Export invoice as PDF.

### F-03: Item Catalogue

-   Add, edit, and deactivate items.
-   Store item name, item code, unit, price, tax rate, barcode, and
    optional QR value.
-   Search catalogue by name, item code, barcode, or QR value.
-   Prevent duplicate unique item codes and barcode values.

### F-04: Item Import

-   Import item catalogue from CSV and/or Excel.
-   Provide a standard import template.
-   Validate rows before importing.
-   Preview import results.
-   Identify duplicate and invalid records.
-   Provide update-existing and skip-duplicate options.

### F-05: Barcode and QR Input

-   Accept input from compatible USB barcode scanners.
-   Resolve scanned code to an item.
-   Add matched item to the current invoice.
-   Show a clear error for unknown codes.
-   Support QR scanning only after confirming scanner output and
    required QR format.
-   Camera-based scanning is optional and not part of the minimum
    release unless agreed.

### F-06: Invoice History

-   List all saved invoices.
-   Display invoice number, date, customer, phone, vehicle number, and
    total.
-   Filter by date range.
-   Open a saved invoice.
-   Reprint or export a saved invoice.
-   Preserve the original invoice details for historical viewing.

### F-07: Invoice Search

-   Search by invoice number.
-   Search by vehicle registration number.
-   Search by customer phone number.
-   Search by customer name.
-   Support partial matches where appropriate.
-   Display matching invoices and allow the operator to open the
    selected bill.

### F-08: Invoice Preview and Output

-   Match the client's supplied bill design.
-   Preview before printing.
-   Print to an installed Windows printer.
-   Export to PDF.
-   Support the agreed paper size and printer configuration.
-   Reprint historical invoices.

### F-09: Business Settings

-   Configure business name, address, contact details, and logo.
-   Configure invoice prefix and numbering.
-   Configure currency, date format, tax settings, and paper size.
-   Select default printer.
-   Configure backup location.

### F-10: Backup and Restore

-   Create manual database backup.
-   Configure automatic backup if included in agreed scope.
-   Restore from a selected backup with confirmation.
-   Display backup date and result.
-   Recommend external-drive backup.

## 2. Optional Features (Separate Scope)

-   Inventory / stock quantity tracking
-   Low-stock alerts
-   Multiple payment entries and payment modes
-   Customer account ledger and outstanding balance
-   Multiple users and role-based permissions
-   Multiple branches or PCs sharing a central database
-   Camera-based barcode / QR scanning
-   WhatsApp or email invoice sharing
-   Sales reports and tax reports
-   Customer statement export
-   Excel/PDF report export
-   Credit notes, returns, and invoice cancellation workflow
-   Cloud backup or cloud synchronization

## 3. Minimum Viable Product (MVP)

The first usable release should include: 1. Dashboard with the three
main actions. 2. Item catalogue with manual item creation. 3. CSV/Excel
item import (choose the agreed format). 4. USB barcode scanner input. 5.
Invoice creation and automatic calculations. 6. Local invoice storage.
7. Invoice history. 8. Search by invoice number, vehicle number, phone
number, and customer name. 9. Invoice preview, print, and PDF export.
10. Manual backup and restore.

## 4. Acceptance Criteria

-   The application launches and works without an internet connection.
-   An operator can create and save an invoice.
-   Every saved invoice has a unique invoice number.
-   Invoice totals match the agreed tax and rounding rules.
-   An operator can find an invoice using each agreed search field.
-   Opening an old invoice displays the original saved item
    descriptions, prices, customer details, and totals.
-   A supported scanner can add a catalogue item to an invoice.
-   Catalogue import reports successful, skipped, and invalid rows.
-   An invoice can be previewed, printed, and exported as PDF.
-   A backup can be created and restored successfully.
-   Installing an application update does not delete existing invoice
    data.

## 5. Out of Scope Unless Added to Contract

-   Online hosting or web application
-   Multi-location synchronization
-   Mobile application
-   Payment gateway integration
-   E-invoicing / government portal integration
-   Automatic GST filing
-   Hardware procurement
-   Custom camera scanning hardware
-   Data migration from an existing billing system

## 6. Client Inputs Required

-   Screenshot/photo of the final bill format
-   Business name, address, logo, and contact details
-   Required invoice fields and tax identifiers
-   Sample item catalogue file
-   Sample barcode / QR codes and scanner model, if available
-   Printer model and paper size
-   Windows version and target PC details
-   Invoice numbering format and financial-year reset rule
-   Tax, discount, and rounding rules
-   Whether stock, payments, user accounts, or multiple PCs are required

## 7. Release Definition

**Release 1:** MVP features, tested on the client's target Windows PC
and printer.

**Release 2 (optional):** Approved enhancements such as stock
management, reports, multi-user access, or cloud synchronization.
