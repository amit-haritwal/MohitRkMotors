# R. K. Motors Billing — Operator User Guide

## 1. Launching & First-Time Setup
1. Double-click **Mohit RK Motors Billing** on your Desktop or Start Menu.
2. On first launch, the local SQLite database is created automatically inside `%LocalAppData%\MohitRkMotors\Data\billing.db` (no internet required).
3. Open **Settings** from the left sidebar to configure:
   - Business Name, Tagline, Address, Phone, GSTIN, and Logo
   - **Estimate Series:** Optional prefix (blank by default), starting bill number (`11562`), and FY reset toggle
   - **GST Tax Invoice Series:** Prefix (`RKM`), starting sequence (`1`), and FY reset (`RKM/26-27/0001`)
   - Tax Mode (`Tax Exclusive` or `Tax Inclusive`), Discount stage, Default Tax %, Rounding
   - Paper Size (`A4`, `A5`, `Thermal 80mm`, `Thermal 58mm`) and Default Printer
   - Phase 2 toggles: **Stock Tracking** and **Automatic Daily Backup** (plus optional single startup PIN lock)

## 2. Creating Bills (Estimate vs. GST Tax Invoice)
- On **New Invoice**, pick **Estimate (Non-GST)** or **GST Tax Invoice** from the **Bill Variant** dropdown.
- **Paid Service** is added to the item subtotal (`G.Total = Total + Paid Service`).
- Enter `M/s.`, `Mob.`, `Veh. No.`, `K. M.`, and `Veh. Name`.

## 3. Keyboard Shortcuts
- `Ctrl + N`: Open **New Invoice**
- `Ctrl + H`: Open **Invoice History**
- `Ctrl + F`: Open **Search Invoice**
- `Tab` / `Enter` / `Escape`: Fast field navigation, scan/search confirm, and close/back

## 4. USB Barcode / QR Scanner Setup
1. Connect your USB scanner in **Keyboard Wedge / HID** mode with **Enter / CR suffix** enabled.
2. Focus **Barcode / QR Scan (Press Enter)** on **New Invoice** and scan; repeated scans increment quantity.

## 5. Payments, Customer Ledger, Credit Notes & Reports
- Open any saved bill to **Record Payment**, **Share WhatsApp / Email** (exports PDF + opens message), **Cancel Bill**, or **Issue Credit Note**.
- Use **Customers & Ledger** to inspect customer balances and export **Customer Statement PDF**.
- Use **Sales & GST Reports** to generate Bills, GST Tax Slab (CGST/SGST), and Item-Wise Sales reports and export to **Excel (.xlsx)** or **PDF**.

- Bills cannot be deleted. Use **Edit Bill** to correct one, or **Cancel Bill** to void it.
- Every edit keeps the earlier bill. Open the bill and click **Old Versions** to view, print, or export any of them.

## 6. Backup & External Drive Safety
- Go to **Backup & Restore** to run a manual integrity-checked backup or enable **Automatic Daily Backup** in Settings.
- **Important:** Regularly copy a backup to a USB pendrive or external hard drive so your records remain safe if the PC's hard drive fails.
