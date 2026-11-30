using Microsoft.VisualStudio.TestTools.UnitTesting;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.Tests
{
    [TestClass]
    public class InvoiceCalculatorTests
    {
        [TestMethod]
        public void ExclusiveTax_DiscountBeforeTax_ComputesExpectedLineTotal()
        {
            var res = InvoiceCalculator.CalculateLine(new LineCalculationInput
            {
                Quantity = 2m,
                UnitPrice = 500m,
                DiscountPercent = 10m,
                TaxRate = 18m
            }, TaxMode.Exclusive, DiscountStage.BeforeTax);

            Assert.AreEqual(1000.00m, res.GrossAmount);
            Assert.AreEqual(100.00m, res.DiscountAmount);
            Assert.AreEqual(900.00m, res.TaxableAmount);
            Assert.AreEqual(162.00m, res.TaxAmount);
            Assert.AreEqual(1062.00m, res.LineTotal);
        }

        [TestMethod]
        public void InclusiveTax_SplitsTaxableAndTaxCorrectly()
        {
            var res = InvoiceCalculator.CalculateLine(new LineCalculationInput
            {
                Quantity = 1m,
                UnitPrice = 118m,
                DiscountPercent = 0m,
                TaxRate = 18m
            }, TaxMode.Inclusive, DiscountStage.BeforeTax);

            Assert.AreEqual(100.00m, res.TaxableAmount);
            Assert.AreEqual(18.00m, res.TaxAmount);
            Assert.AreEqual(118.00m, res.LineTotal);
        }

        [TestMethod]
        public void DecimalQuantityAndZeroQuantity_HandleGracefully()
        {
            var decRes = InvoiceCalculator.CalculateLine(new LineCalculationInput
            {
                Quantity = 1.5m,
                UnitPrice = 250m,
                DiscountPercent = 0m,
                TaxRate = 12m
            }, TaxMode.Exclusive, DiscountStage.BeforeTax);

            Assert.AreEqual(375.00m, decRes.TaxableAmount);
            Assert.AreEqual(45.00m, decRes.TaxAmount);
            Assert.AreEqual(420.00m, decRes.LineTotal);

            var zeroRes = InvoiceCalculator.CalculateLine(new LineCalculationInput
            {
                Quantity = 0m,
                UnitPrice = 250m,
                DiscountPercent = 10m,
                TaxRate = 18m
            }, TaxMode.Exclusive, DiscountStage.BeforeTax);

            Assert.AreEqual(0m, zeroRes.LineTotal);
        }

        [TestMethod]
        public void InvoiceCalculation_AppliesInvoiceDiscountAndRounding()
        {
            var invoice = new Invoice();
            invoice.InvoiceDiscountPercent = 5m;
            invoice.Items.Add(new InvoiceItem
            {
                DescriptionSnapshot = "Part A",
                Quantity = 1m,
                UnitPrice = 100.50m,
                TaxRate = 18m
            });

            var summary = InvoiceCalculator.CalculateInvoice(
                invoice, TaxMode.Exclusive, DiscountStage.BeforeTax, roundGrandTotalToNearestRupee: true);

            // 100.50 + 18.09 tax = 118.59 -> 5% invoice discount = 5.93 -> 112.66 -> rounded 113.00
            Assert.AreEqual(113.00m, summary.GrandTotal);
            Assert.AreEqual(0.34m, summary.RoundingAdjustment);
        }

        [TestMethod]
        public void EstimateCalculation_IncludesPaidServiceInGrandTotal()
        {
            var estimate = new Invoice
            {
                BillType = BillType.Estimate,
                PaidServiceAmount = 500m
            };
            estimate.Items.Add(new InvoiceItem
            {
                DescriptionSnapshot = "Bumper Denting & Painting",
                Quantity = 1m,
                UnitPrice = 2500m,
                TaxRate = 0m
            });

            var summary = InvoiceCalculator.CalculateInvoice(
                estimate, TaxMode.Exclusive, DiscountStage.BeforeTax, roundGrandTotalToNearestRupee: false);

            Assert.AreEqual(2500.00m, summary.Subtotal);
            Assert.AreEqual(0.00m, summary.TaxTotal);
            Assert.AreEqual(3000.00m, summary.GrandTotal);
        }
    }
}
