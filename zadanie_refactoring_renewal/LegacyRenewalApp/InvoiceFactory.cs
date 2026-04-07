using System;

namespace LegacyRenewalApp
{
    public interface IRenewalInvoiceFactory
    {
        RenewalInvoice Create(
            int customerId,
            Customer customer,
            string normalizedPlanCode,
            string normalizedPaymentMethod,
            int seatCount,
            MoneyBreakdown money,
            string notes,
            DateTime invoiceNumberUtc,
            DateTime generatedAtUtc);
    }

    public sealed class RenewalInvoiceFactory : IRenewalInvoiceFactory
    {
        public RenewalInvoice Create(
            int customerId,
            Customer customer,
            string normalizedPlanCode,
            string normalizedPaymentMethod,
            int seatCount,
            MoneyBreakdown money,
            string notes,
            DateTime invoiceNumberUtc,
            DateTime generatedAtUtc)
        {
            if (customer is null) throw new ArgumentNullException(nameof(customer));

            return new RenewalInvoice
            {
                InvoiceNumber = $"INV-{invoiceNumberUtc:yyyyMMdd}-{customerId}-{normalizedPlanCode}",
                CustomerName = customer.FullName,
                PlanCode = normalizedPlanCode,
                PaymentMethod = normalizedPaymentMethod,
                SeatCount = seatCount,
                BaseAmount = RoundMoney(money.BaseAmount),
                DiscountAmount = RoundMoney(money.DiscountAmount),
                SupportFee = RoundMoney(money.SupportFee),
                PaymentFee = RoundMoney(money.PaymentFee),
                TaxAmount = RoundMoney(money.TaxAmount),
                FinalAmount = RoundMoney(money.FinalAmount),
                Notes = notes,
                GeneratedAt = generatedAtUtc
            };
        }

        private static decimal RoundMoney(decimal value) =>
            Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}

