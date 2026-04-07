using System;
using System.Collections.Generic;

namespace LegacyRenewalApp
{
    public readonly record struct MoneyBreakdown(
        decimal BaseAmount,
        decimal DiscountAmount,
        decimal SubtotalAfterDiscount,
        decimal SupportFee,
        decimal PaymentFee,
        decimal TaxAmount,
        decimal FinalAmount);

    public interface IRenewalInputValidator
    {
        void Validate(int customerId, string planCode, int seatCount, string paymentMethod);
    }

    public sealed class RenewalInputValidator : IRenewalInputValidator
    {
        public void Validate(int customerId, string planCode, int seatCount, string paymentMethod)
        {
            if (customerId <= 0)
            {
                throw new ArgumentException("Customer id must be positive");
            }

            if (string.IsNullOrWhiteSpace(planCode))
            {
                throw new ArgumentException("Plan code is required");
            }

            if (seatCount <= 0)
            {
                throw new ArgumentException("Seat count must be positive");
            }

            if (string.IsNullOrWhiteSpace(paymentMethod))
            {
                throw new ArgumentException("Payment method is required");
            }
        }
    }

    public interface IPlanCodeNormalizer
    {
        string Normalize(string planCode);
    }

    public interface IPaymentMethodNormalizer
    {
        string Normalize(string paymentMethod);
    }

    public sealed class UpperTrimNormalizer : IPlanCodeNormalizer, IPaymentMethodNormalizer
    {
        public string Normalize(string value) => value.Trim().ToUpperInvariant();
    }

    public interface IBaseAmountCalculator
    {
        decimal Calculate(SubscriptionPlan plan, int seatCount);
    }

    public sealed class BaseAmountCalculator : IBaseAmountCalculator
    {
        public decimal Calculate(SubscriptionPlan plan, int seatCount)
        {
            if (plan is null) throw new ArgumentNullException(nameof(plan));
            return (plan.MonthlyPricePerSeat * seatCount * 12m) + plan.SetupFee;
        }
    }

    public interface IDiscountRule
    {
        void Apply(Customer customer, SubscriptionPlan plan, int seatCount, decimal baseAmount, DiscountContext context);
    }

    public sealed class DiscountContext
    {
        public DiscountContext(NotesBuilder notes)
        {
            Notes = notes ?? throw new ArgumentNullException(nameof(notes));
        }

        public decimal DiscountAmount { get; private set; }
        public NotesBuilder Notes { get; }

        public void AddDiscount(decimal amount, string note)
        {
            DiscountAmount += amount;
            Notes.Add(note);
        }
    }

    public sealed class SegmentDiscountRule : IDiscountRule
    {
        public void Apply(Customer customer, SubscriptionPlan plan, int seatCount, decimal baseAmount, DiscountContext context)
        {
            if (customer.Segment == "Silver")
            {
                context.AddDiscount(baseAmount * 0.05m, "silver discount; ");
            }
            else if (customer.Segment == "Gold")
            {
                context.AddDiscount(baseAmount * 0.10m, "gold discount; ");
            }
            else if (customer.Segment == "Platinum")
            {
                context.AddDiscount(baseAmount * 0.15m, "platinum discount; ");
            }
            else if (customer.Segment == "Education" && plan.IsEducationEligible)
            {
                context.AddDiscount(baseAmount * 0.20m, "education discount; ");
            }
        }
    }

    public sealed class TenureDiscountRule : IDiscountRule
    {
        public void Apply(Customer customer, SubscriptionPlan plan, int seatCount, decimal baseAmount, DiscountContext context)
        {
            if (customer.YearsWithCompany >= 5)
            {
                context.AddDiscount(baseAmount * 0.07m, "long-term loyalty discount; ");
            }
            else if (customer.YearsWithCompany >= 2)
            {
                context.AddDiscount(baseAmount * 0.03m, "basic loyalty discount; ");
            }
        }
    }

    public sealed class SeatCountDiscountRule : IDiscountRule
    {
        public void Apply(Customer customer, SubscriptionPlan plan, int seatCount, decimal baseAmount, DiscountContext context)
        {
            if (seatCount >= 50)
            {
                context.AddDiscount(baseAmount * 0.12m, "large team discount; ");
            }
            else if (seatCount >= 20)
            {
                context.AddDiscount(baseAmount * 0.08m, "medium team discount; ");
            }
            else if (seatCount >= 10)
            {
                context.AddDiscount(baseAmount * 0.04m, "small team discount; ");
            }
        }
    }

    public interface ILoyaltyPointsDiscount
    {
        void Apply(Customer customer, bool useLoyaltyPoints, DiscountContext context);
    }

    public sealed class LoyaltyPointsDiscount : ILoyaltyPointsDiscount
    {
        public void Apply(Customer customer, bool useLoyaltyPoints, DiscountContext context)
        {
            if (useLoyaltyPoints && customer.LoyaltyPoints > 0)
            {
                int pointsToUse = customer.LoyaltyPoints > 200 ? 200 : customer.LoyaltyPoints;
                context.AddDiscount(pointsToUse, $"loyalty points used: {pointsToUse}; ");
            }
        }
    }

    public interface IDiscountCalculator
    {
        decimal Calculate(Customer customer, SubscriptionPlan plan, int seatCount, decimal baseAmount, bool useLoyaltyPoints, NotesBuilder notes);
    }

    public sealed class DiscountCalculator : IDiscountCalculator
    {
        private readonly IReadOnlyList<IDiscountRule> _rules;
        private readonly ILoyaltyPointsDiscount _loyalty;

        public DiscountCalculator(IReadOnlyList<IDiscountRule> rules, ILoyaltyPointsDiscount loyalty)
        {
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _loyalty = loyalty ?? throw new ArgumentNullException(nameof(loyalty));
        }

        public decimal Calculate(Customer customer, SubscriptionPlan plan, int seatCount, decimal baseAmount, bool useLoyaltyPoints, NotesBuilder notes)
        {
            if (customer is null) throw new ArgumentNullException(nameof(customer));
            if (plan is null) throw new ArgumentNullException(nameof(plan));
            if (notes is null) throw new ArgumentNullException(nameof(notes));

            var ctx = new DiscountContext(notes);

            foreach (var rule in _rules)
            {
                rule.Apply(customer, plan, seatCount, baseAmount, ctx);
            }

            _loyalty.Apply(customer, useLoyaltyPoints, ctx);
            return ctx.DiscountAmount;
        }
    }

    public interface ISubtotalPolicy
    {
        decimal EnforceMinimum(decimal subtotalAfterDiscount, NotesBuilder notes);
    }

    public sealed class MinimumDiscountedSubtotalPolicy : ISubtotalPolicy
    {
        private readonly decimal _minimum;

        public MinimumDiscountedSubtotalPolicy(decimal minimum)
        {
            _minimum = minimum;
        }

        public decimal EnforceMinimum(decimal subtotalAfterDiscount, NotesBuilder notes)
        {
            if (notes is null) throw new ArgumentNullException(nameof(notes));

            if (subtotalAfterDiscount < _minimum)
            {
                notes.Add("minimum discounted subtotal applied; ");
                return _minimum;
            }

            return subtotalAfterDiscount;
        }
    }

    public interface ISupportFeeCalculator
    {
        decimal Calculate(string normalizedPlanCode, bool includePremiumSupport, NotesBuilder notes);
    }

    public sealed class SupportFeeCalculator : ISupportFeeCalculator
    {
        public decimal Calculate(string normalizedPlanCode, bool includePremiumSupport, NotesBuilder notes)
        {
            if (notes is null) throw new ArgumentNullException(nameof(notes));

            decimal supportFee = 0m;
            if (includePremiumSupport)
            {
                if (normalizedPlanCode == "START")
                {
                    supportFee = 250m;
                }
                else if (normalizedPlanCode == "PRO")
                {
                    supportFee = 400m;
                }
                else if (normalizedPlanCode == "ENTERPRISE")
                {
                    supportFee = 700m;
                }

                notes.Add("premium support included; ");
            }

            return supportFee;
        }
    }

    public interface IPaymentFeeStrategy
    {
        bool CanHandle(string normalizedPaymentMethod);
        decimal Calculate(decimal amountBase, NotesBuilder notes);
    }

    public sealed class CardPaymentFeeStrategy : IPaymentFeeStrategy
    {
        public bool CanHandle(string normalizedPaymentMethod) => normalizedPaymentMethod == "CARD";

        public decimal Calculate(decimal amountBase, NotesBuilder notes)
        {
            notes.Add("card payment fee; ");
            return amountBase * 0.02m;
        }
    }

    public sealed class BankTransferPaymentFeeStrategy : IPaymentFeeStrategy
    {
        public bool CanHandle(string normalizedPaymentMethod) => normalizedPaymentMethod == "BANK_TRANSFER";

        public decimal Calculate(decimal amountBase, NotesBuilder notes)
        {
            notes.Add("bank transfer fee; ");
            return amountBase * 0.01m;
        }
    }

    public sealed class PaypalPaymentFeeStrategy : IPaymentFeeStrategy
    {
        public bool CanHandle(string normalizedPaymentMethod) => normalizedPaymentMethod == "PAYPAL";

        public decimal Calculate(decimal amountBase, NotesBuilder notes)
        {
            notes.Add("paypal fee; ");
            return amountBase * 0.035m;
        }
    }

    public sealed class InvoicePaymentFeeStrategy : IPaymentFeeStrategy
    {
        public bool CanHandle(string normalizedPaymentMethod) => normalizedPaymentMethod == "INVOICE";

        public decimal Calculate(decimal amountBase, NotesBuilder notes)
        {
            notes.Add("invoice payment; ");
            return 0m;
        }
    }

    public interface IPaymentFeeCalculator
    {
        decimal Calculate(string normalizedPaymentMethod, decimal subtotalAfterDiscountPlusSupport, NotesBuilder notes);
    }

    public sealed class PaymentFeeCalculator : IPaymentFeeCalculator
    {
        private readonly IReadOnlyList<IPaymentFeeStrategy> _strategies;

        public PaymentFeeCalculator(IReadOnlyList<IPaymentFeeStrategy> strategies)
        {
            _strategies = strategies ?? throw new ArgumentNullException(nameof(strategies));
        }

        public decimal Calculate(string normalizedPaymentMethod, decimal subtotalAfterDiscountPlusSupport, NotesBuilder notes)
        {
            if (notes is null) throw new ArgumentNullException(nameof(notes));

            foreach (var s in _strategies)
            {
                if (s.CanHandle(normalizedPaymentMethod))
                {
                    return s.Calculate(subtotalAfterDiscountPlusSupport, notes);
                }
            }

            throw new ArgumentException("Unsupported payment method");
        }
    }

    public interface ITaxRateProvider
    {
        decimal GetTaxRateFor(Customer customer);
    }

    public sealed class CountryTaxRateProvider : ITaxRateProvider
    {
        public decimal GetTaxRateFor(Customer customer)
        {
            decimal taxRate = 0.20m;
            if (customer.Country == "Poland")
            {
                taxRate = 0.23m;
            }
            else if (customer.Country == "Germany")
            {
                taxRate = 0.19m;
            }
            else if (customer.Country == "Czech Republic")
            {
                taxRate = 0.21m;
            }
            else if (customer.Country == "Norway")
            {
                taxRate = 0.25m;
            }

            return taxRate;
        }
    }

    public interface ITaxCalculator
    {
        decimal Calculate(decimal taxBase, decimal taxRate);
    }

    public sealed class TaxCalculator : ITaxCalculator
    {
        public decimal Calculate(decimal taxBase, decimal taxRate) => taxBase * taxRate;
    }

    public interface IInvoiceMinimumPolicy
    {
        decimal EnforceMinimum(decimal finalAmount, NotesBuilder notes);
    }

    public sealed class MinimumInvoiceAmountPolicy : IInvoiceMinimumPolicy
    {
        private readonly decimal _minimum;

        public MinimumInvoiceAmountPolicy(decimal minimum)
        {
            _minimum = minimum;
        }

        public decimal EnforceMinimum(decimal finalAmount, NotesBuilder notes)
        {
            if (notes is null) throw new ArgumentNullException(nameof(notes));

            if (finalAmount < _minimum)
            {
                notes.Add("minimum invoice amount applied; ");
                return _minimum;
            }

            return finalAmount;
        }
    }
}

