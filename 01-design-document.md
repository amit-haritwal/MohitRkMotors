# Design Document --- Windows Billing & Invoice Management Software

## 1. Product Overview

A Windows desktop application for creating invoices, saving invoice
history, and retrieving previously issued bills using customer, vehicle,
or invoice details.

## 2. Primary Users

-   Billing operator / cashier
-   Owner or administrator

## 3. Main Navigation

Keep the home screen limited to three primary actions: 1. **New
Invoice** --- create, calculate, preview, and save a bill. 2. **Invoice
History** --- browse all saved invoices. 3. **Search Invoice** --- find
an invoice by invoice number, vehicle number, customer name, or phone
number.

Secondary actions (Items, Customers, Settings, Backup) can sit in a
compact sidebar or settings menu.

## 4. Screen Designs

### 4.1 Home Screen

-   Application name and business identity
-   Three large action buttons: New Invoice, Invoice History, Search
    Invoice
-   Small summary area: invoices today, total billed today, latest
    invoice number
-   Clear status indicator for database and backup status

### 4.2 New Invoice Screen

**Header** - Business details and invoice number - Invoice date and time

**Customer / Vehicle Details** - Customer name - Phone number - Vehicle
registration number - Optional address, GSTIN, and notes

**Item Entry** - Barcode / QR scan input - Item search by name or item
code - Item list with columns: item code, description, quantity, unit,
rate, discount, tax, line total - Add, edit, and remove item controls

**Totals** - Subtotal - Discount - Tax breakdown - Grand total - Amount
paid and balance due, if payment tracking is enabled

**Actions** - Save Invoice - Preview / Print - Save and New - Cancel

### 4.3 Invoice History Screen

-   Table of saved invoices
-   Columns: invoice number, date, customer, phone, vehicle number,
    total
-   Filters for date range and payment status (if enabled)
-   Open, print, and export actions
-   Pagination or virtualized rows for large histories

### 4.4 Search Screen

-   One search field with selectable search type, or a universal search
    field
-   Search by:
    -   Invoice number
    -   Vehicle registration number
    -   Customer phone number
    -   Customer name
-   Results show matching invoices with date, customer, vehicle, and
    total
-   Selecting a result opens the saved invoice in read-only view, with
    print and export options

### 4.5 Item Catalogue Screen

-   Add / edit / deactivate items
-   Item name, unique SKU/item code, barcode value, optional QR value
-   Unit, selling price, tax rate, and optional stock quantity
-   Import items from CSV or Excel template
-   Detect duplicate item codes and invalid rows before import

### 4.6 Settings Screen

-   Business name, address, contact details, logo
-   Invoice prefix and numbering sequence
-   Currency, date format, paper size, printer selection
-   Tax configuration
-   Backup location and backup/restore controls
-   User access / password settings if required

## 5. Visual Design Principles

-   Windows-native desktop layout; optimized for mouse and keyboard
-   Simple, high-contrast interface with readable text
-   Fast invoice entry with minimal navigation
-   Keyboard-first workflow: Tab navigation, Enter to confirm, Escape to
    close
-   Keep destructive actions (delete, restore, reset) behind
    confirmation
-   Use consistent status messages for saved, printed, failed, and
    backup operations

## 6. Invoice Output Design

The final invoice must follow the client's supplied bill screenshot as
the visual reference.

Required output elements to confirm from the reference: - Business
header, logo, address, and contact details - Invoice number and date -
Customer and vehicle details - Item rows and quantity/rate/amount
columns - Discount, tax, subtotal, and final amount - Payment mode /
amount in words / terms, if shown - Signature, stamp, footer, and
legal/tax identifiers, if shown

**Important:** Do not finalize invoice dimensions, field labels, tax
presentation, or print spacing until the sample bill screenshot is
reviewed.

## 7. Print and Export

-   Print to installed Windows printers
-   Print preview before printing
-   Support the paper size shown in the reference bill (A4, A5, or
    thermal, to be confirmed)
-   Export invoice as PDF
-   Reprint an existing invoice without changing its stored data

## 8. Responsive Layout

-   Support common Windows desktop resolutions
-   Tables should resize sensibly; important columns must remain visible
-   Invoice entry should not require horizontal scrolling at the target
    screen size

## 9. Design Deliverables

-   Screen wireframes
-   Final invoice template matching the supplied screenshot
-   UI component and typography specification
-   Print preview specification
