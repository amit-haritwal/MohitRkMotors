using System;
using System.Collections.Generic;
using System.Linq;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.Core.Services
{
    public static class InsuranceQuotationCalculator
    {
        public static void Calculate(InsuranceQuotation quote)
        {
            if (quote == null) throw new ArgumentNullException(nameof(quote));
            if (quote.Items == null) quote.Items = new List<InsuranceQuotationItem>();

            decimal partsSum = 0m;
            decimal openFitSum = 0m;
            decimal dentCutSum = 0m;
            decimal paintingSum = 0m;

            for (var i = 0; i < quote.Items.Count; i++)
            {
                var item = quote.Items[i];
                item.SerialNo = i + 1;
                item.Quantity = Math.Max(0m, item.Quantity);
                item.PartRate = Math.Max(0m, item.PartRate);
                item.PartsAmount = Math.Max(0m, InvoiceCalculator.RoundCurrency(item.PartsAmount));
                if (item.PartsAmount == 0m && item.Quantity > 0m && item.PartRate > 0m)
                {
                    item.PartsAmount = InvoiceCalculator.RoundCurrency(item.Quantity * item.PartRate);
                }

                item.OpeningFittingAmount = Math.Max(0m, InvoiceCalculator.RoundCurrency(item.OpeningFittingAmount));
                item.DentingCuttingAmount = Math.Max(0m, InvoiceCalculator.RoundCurrency(item.DentingCuttingAmount));
                item.PaintingAmount = Math.Max(0m, InvoiceCalculator.RoundCurrency(item.PaintingAmount));

                item.LineTotal = InvoiceCalculator.RoundCurrency(
                    item.PartsAmount + item.OpeningFittingAmount + item.DentingCuttingAmount + item.PaintingAmount);

                partsSum += item.PartsAmount;
                openFitSum += item.OpeningFittingAmount;
                dentCutSum += item.DentingCuttingAmount;
                paintingSum += item.PaintingAmount;
            }

            quote.PartsTotal = InvoiceCalculator.RoundCurrency(partsSum);
            quote.OpenFitTotal = InvoiceCalculator.RoundCurrency(openFitSum);
            quote.DentCutTotal = InvoiceCalculator.RoundCurrency(dentCutSum);
            quote.PaintingTotal = InvoiceCalculator.RoundCurrency(paintingSum);
            quote.LabourTotal = InvoiceCalculator.RoundCurrency(openFitSum + dentCutSum + paintingSum);

            if (quote.IncludeGst)
            {
                var pRate = Math.Max(0m, quote.PartsGstRate);
                var lRate = Math.Max(0m, quote.LabourGstRate);
                quote.PartsGstAmount = InvoiceCalculator.RoundCurrency(quote.PartsTotal * pRate / 100m);
                quote.LabourGstAmount = InvoiceCalculator.RoundCurrency(quote.LabourTotal * lRate / 100m);
            }
            else
            {
                quote.PartsGstAmount = 0m;
                quote.LabourGstAmount = 0m;
            }

            quote.GrandTotal = InvoiceCalculator.RoundCurrency(
                quote.PartsTotal + quote.LabourTotal + quote.PartsGstAmount + quote.LabourGstAmount);
        }

        /// <summary>
        /// Builds an unsaved Invoice draft from a quotation (parts items + combined labour as PaidServiceAmount)
        /// without automatically persisting or affecting billing numbers or reports.
        /// </summary>
        public static Invoice ConvertToInvoiceDraft(InsuranceQuotation quote, BusinessSettings settings)
        {
            if (quote == null) throw new ArgumentNullException(nameof(quote));
            if (settings == null) settings = new BusinessSettings();

            Calculate(quote);

            var billType = quote.IncludeGst ? BillType.TaxInvoice : settings.DefaultBillType;
            var insDetails = string.Join(" | ", new[]
            {
                string.IsNullOrWhiteSpace(quote.InsuranceCompany) ? null : $"Ins: {quote.InsuranceCompany.Trim()}",
                string.IsNullOrWhiteSpace(quote.PolicyNumber) ? null : $"Policy: {quote.PolicyNumber.Trim()}",
                string.IsNullOrWhiteSpace(quote.ClaimNumber) ? null : $"Claim: {quote.ClaimNumber.Trim()}"
            }.Where(x => !string.IsNullOrWhiteSpace(x)));

            var chassisEng = string.Join(" / ", new[]
            {
                string.IsNullOrWhiteSpace(quote.ChassisNumber) ? null : quote.ChassisNumber.Trim(),
                string.IsNullOrWhiteSpace(quote.EngineNumber) ? null : quote.EngineNumber.Trim()
            }.Where(x => !string.IsNullOrWhiteSpace(x)));

            var inv = new Invoice
            {
                BillType = billType,
                InvoiceDate = DateTime.Today,
                CustomerId = quote.CustomerId,
                CustomerNameSnapshot = quote.CustomerName ?? string.Empty,
                CustomerPhoneSnapshot = !string.IsNullOrWhiteSpace(quote.Mobile) ? quote.Mobile : (quote.Phone ?? string.Empty),
                CustomerAddressSnapshot = quote.Address ?? string.Empty,
                VehicleNumberSnapshot = quote.VehicleRegNumber ?? string.Empty,
                VehicleNameSnapshot = quote.VehicleModel ?? string.Empty,
                KilometersSnapshot = quote.Kilometers ?? string.Empty,
                ChassisOrEngineNumber = chassisEng,
                InsuranceOrShipToDetails = insDetails,
                JobCardNumber = string.IsNullOrWhiteSpace(quote.QuotationNumber) ? string.Empty : $"QT-{quote.QuotationNumber}",
                PaidServiceAmount = quote.LabourTotal,
                PaidServiceTaxRate = quote.IncludeGst ? quote.LabourGstRate : 0m,
                Notes = string.IsNullOrWhiteSpace(quote.Notes)
                    ? $"Converted from Insurance Quotation #{quote.QuotationNumber}"
                    : quote.Notes,
                PlaceOfSupply = settings.BusinessStateCodeAndName
            };

            foreach (var qItem in quote.Items)
            {
                if (qItem.PartsAmount <= 0m && qItem.PartRate <= 0m)
                    continue; // Pure labour rows are already summed cleanly into PaidServiceAmount

                var qty = qItem.Quantity > 0m ? qItem.Quantity : 1m;
                var rate = qItem.PartRate > 0m
                    ? qItem.PartRate
                    : InvoiceCalculator.RoundCurrency(qItem.PartsAmount / qty);

                inv.Items.Add(new InvoiceItem
                {
                    ItemId = qItem.ItemId,
                    DescriptionSnapshot = qItem.Particulars ?? string.Empty,
                    Quantity = qty,
                    Unit = "Pcs",
                    UnitPrice = rate,
                    TaxRate = quote.IncludeGst ? quote.PartsGstRate : 0m
                });
            }

            return inv;
        }
    }
}
