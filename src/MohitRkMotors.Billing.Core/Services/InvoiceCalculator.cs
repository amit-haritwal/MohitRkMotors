using System;
using System.Collections.Generic;
using System.Linq;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.Core.Services
{
    public static class InvoiceCalculator
    {
        public static LineCalculationResult CalculateLine(
            LineCalculationInput input,
            TaxMode taxMode,
            DiscountStage discountStage)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));

            var qty = Math.Max(0m, input.Quantity);
            var price = Math.Max(0m, input.UnitPrice);
            var discPct = ClampPercent(input.DiscountPercent);
            var taxRate = Math.Max(0m, input.TaxRate);

            var gross = RoundCurrency(qty * price);
            decimal discountAmt;
            decimal taxableAmt;
            decimal taxAmt;
            decimal lineTotal;

            if (taxMode == TaxMode.Exclusive)
            {
                if (discountStage == DiscountStage.BeforeTax)
                {
                    discountAmt = RoundCurrency(gross * (discPct / 100m));
                    taxableAmt = RoundCurrency(gross - discountAmt);
                    taxAmt = RoundCurrency(taxableAmt * (taxRate / 100m));
                    lineTotal = RoundCurrency(taxableAmt + taxAmt);
                }
                else
                {
                    // Discount applied after tax on gross+tax
                    taxableAmt = gross;
                    taxAmt = RoundCurrency(taxableAmt * (taxRate / 100m));
                    var preDiscountTotal = RoundCurrency(taxableAmt + taxAmt);
                    discountAmt = RoundCurrency(preDiscountTotal * (discPct / 100m));
                    lineTotal = RoundCurrency(preDiscountTotal - discountAmt);
                }
            }
            else
            {
                // Tax-inclusive unit price
                var divisor = 1m + (taxRate / 100m);
                if (discountStage == DiscountStage.BeforeTax)
                {
                    discountAmt = RoundCurrency(gross * (discPct / 100m));
                    lineTotal = RoundCurrency(gross - discountAmt);
                    taxableAmt = divisor > 0m ? RoundCurrency(lineTotal / divisor) : lineTotal;
                    taxAmt = RoundCurrency(lineTotal - taxableAmt);
                }
                else
                {
                    var baseTaxable = divisor > 0m ? RoundCurrency(gross / divisor) : gross;
                    taxAmt = RoundCurrency(gross - baseTaxable);
                    discountAmt = RoundCurrency(gross * (discPct / 100m));
                    lineTotal = RoundCurrency(gross - discountAmt);
                    taxableAmt = baseTaxable;
                }
            }

            return new LineCalculationResult
            {
                GrossAmount = gross,
                DiscountAmount = discountAmt,
                TaxableAmount = taxableAmt,
                TaxAmount = taxAmt,
                LineTotal = lineTotal
            };
        }

        public static InvoiceCalculationSummary CalculateInvoice(
            Invoice invoice,
            TaxMode taxMode,
            DiscountStage discountStage,
            bool roundGrandTotalToNearestRupee)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));

            var summary = new InvoiceCalculationSummary();
            var taxGroups = new Dictionary<decimal, TaxBreakdownItem>();

            decimal subtotal = 0m;
            decimal lineDiscountTotal = 0m;
            decimal taxableTotal = 0m;
            decimal taxTotal = 0m;
            decimal linesTotalSum = 0m;

            foreach (var item in invoice.Items)
            {
                var lineResult = CalculateLine(new LineCalculationInput
                {
                    Quantity = item.Quantity,
                    UnitPrice = item.UnitPrice,
                    DiscountPercent = item.DiscountPercent,
                    TaxRate = item.TaxRate
                }, taxMode, discountStage);

                item.DiscountAmount = lineResult.DiscountAmount;
                item.TaxAmount = lineResult.TaxAmount;
                item.LineTotal = lineResult.LineTotal;

                subtotal += lineResult.GrossAmount;
                lineDiscountTotal += lineResult.DiscountAmount;
                taxableTotal += lineResult.TaxableAmount;
                taxTotal += lineResult.TaxAmount;
                linesTotalSum += lineResult.LineTotal;

                if (!taxGroups.TryGetValue(item.TaxRate, out var grp))
                {
                    grp = new TaxBreakdownItem { TaxRate = item.TaxRate };
                    taxGroups[item.TaxRate] = grp;
                }
                grp.TaxableAmount += lineResult.TaxableAmount;
                grp.TaxAmount += lineResult.TaxAmount;
            }

            var invDiscPct = ClampPercent(invoice.InvoiceDiscountPercent);
            var invDiscAmt = invDiscPct > 0m
                ? RoundCurrency(linesTotalSum * (invDiscPct / 100m))
                : RoundCurrency(Math.Max(0m, invoice.InvoiceDiscountAmount));

            if (invDiscAmt > linesTotalSum)
                invDiscAmt = linesTotalSum;

            var paidService = RoundCurrency(Math.Max(0m, invoice.PaidServiceAmount));
            var preRoundingGrand = RoundCurrency(linesTotalSum - invDiscAmt + paidService);
            var grandTotal = roundGrandTotalToNearestRupee
                ? Math.Round(preRoundingGrand, 0, MidpointRounding.AwayFromZero)
                : preRoundingGrand;

            summary.Subtotal = RoundCurrency(subtotal);
            summary.LineDiscountTotal = RoundCurrency(lineDiscountTotal);
            summary.InvoiceDiscountAmount = invDiscAmt;
            summary.DiscountTotal = RoundCurrency(lineDiscountTotal + invDiscAmt);
            summary.TaxableTotal = RoundCurrency(taxableTotal);
            summary.TaxTotal = RoundCurrency(taxTotal);
            summary.RoundingAdjustment = RoundCurrency(grandTotal - preRoundingGrand);
            summary.GrandTotal = grandTotal;
            summary.TaxBreakdown = taxGroups.Values.OrderBy(g => g.TaxRate).ToList();

            invoice.Subtotal = summary.Subtotal;
            invoice.InvoiceDiscountAmount = summary.InvoiceDiscountAmount;
            invoice.DiscountTotal = summary.DiscountTotal;
            invoice.TaxTotal = summary.TaxTotal;
            invoice.GrandTotal = summary.GrandTotal;
            invoice.BalanceDue = Math.Max(0m, RoundCurrency(invoice.GrandTotal - invoice.AmountPaid));

            return summary;
        }

        public static decimal RoundCurrency(decimal value)
            => Math.Round(value, 2, MidpointRounding.AwayFromZero);

        private static decimal ClampPercent(decimal pct)
        {
            if (pct < 0m) return 0m;
            if (pct > 100m) return 100m;
            return pct;
        }
    }
}
