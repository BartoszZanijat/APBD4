using System;

namespace LegacyRenewalApp
{
    public class SubscriptionRenewalService
    {
        private readonly IRenewalInputValidator _validator;
        private readonly IPlanCodeNormalizer _planCodeNormalizer;
        private readonly IPaymentMethodNormalizer _paymentMethodNormalizer;
        private readonly ICustomerRepository _customerRepository;
        private readonly ISubscriptionPlanRepository _planRepository;
        private readonly IBaseAmountCalculator _baseAmountCalculator;
        private readonly IDiscountCalculator _discountCalculator;
        private readonly ISubtotalPolicy _subtotalPolicy;
        private readonly ISupportFeeCalculator _supportFeeCalculator;
        private readonly IPaymentFeeCalculator _paymentFeeCalculator;
        private readonly ITaxRateProvider _taxRateProvider;
        private readonly ITaxCalculator _taxCalculator;
        private readonly IInvoiceMinimumPolicy _invoiceMinimumPolicy;
        private readonly IRenewalInvoiceFactory _invoiceFactory;
        private readonly IBillingGateway _billingGateway;
        private readonly IRenewalEmailSender _emailSender;
        private readonly IClock _clock;

        public SubscriptionRenewalService()
            : this(CreateDefaultDependencies())
        {
        }

        internal SubscriptionRenewalService(RenewalServiceDependencies deps)
        {
            if (deps is null) throw new ArgumentNullException(nameof(deps));

            _validator = deps.Validator;
            _planCodeNormalizer = deps.PlanCodeNormalizer;
            _paymentMethodNormalizer = deps.PaymentMethodNormalizer;
            _customerRepository = deps.CustomerRepository;
            _planRepository = deps.PlanRepository;
            _baseAmountCalculator = deps.BaseAmountCalculator;
            _discountCalculator = deps.DiscountCalculator;
            _subtotalPolicy = deps.SubtotalPolicy;
            _supportFeeCalculator = deps.SupportFeeCalculator;
            _paymentFeeCalculator = deps.PaymentFeeCalculator;
            _taxRateProvider = deps.TaxRateProvider;
            _taxCalculator = deps.TaxCalculator;
            _invoiceMinimumPolicy = deps.InvoiceMinimumPolicy;
            _invoiceFactory = deps.InvoiceFactory;
            _billingGateway = deps.BillingGateway;
            _emailSender = deps.EmailSender;
            _clock = deps.Clock;
        }

        public RenewalInvoice CreateRenewalInvoice(
            int customerId,
            string planCode,
            int seatCount,
            string paymentMethod,
            bool includePremiumSupport,
            bool useLoyaltyPoints)
        {
            _validator.Validate(customerId, planCode, seatCount, paymentMethod);

            string normalizedPlanCode = _planCodeNormalizer.Normalize(planCode);
            string normalizedPaymentMethod = _paymentMethodNormalizer.Normalize(paymentMethod);

            var customer = _customerRepository.GetById(customerId);
            var plan = _planRepository.GetByCode(normalizedPlanCode);

            if (!customer.IsActive)
            {
                throw new InvalidOperationException("Inactive customers cannot renew subscriptions");
            }

            var notes = new NotesBuilder();

            decimal baseAmount = _baseAmountCalculator.Calculate(plan, seatCount);
            decimal discountAmount = _discountCalculator.Calculate(customer, plan, seatCount, baseAmount, useLoyaltyPoints, notes);

            decimal subtotalAfterDiscount = baseAmount - discountAmount;
            subtotalAfterDiscount = _subtotalPolicy.EnforceMinimum(subtotalAfterDiscount, notes);

            decimal supportFee = _supportFeeCalculator.Calculate(normalizedPlanCode, includePremiumSupport, notes);
            decimal paymentFee = _paymentFeeCalculator.Calculate(normalizedPaymentMethod, subtotalAfterDiscount + supportFee, notes);

            decimal taxRate = _taxRateProvider.GetTaxRateFor(customer);
            decimal taxBase = subtotalAfterDiscount + supportFee + paymentFee;
            decimal taxAmount = _taxCalculator.Calculate(taxBase, taxRate);
            decimal finalAmount = taxBase + taxAmount;
            finalAmount = _invoiceMinimumPolicy.EnforceMinimum(finalAmount, notes);

            var money = new MoneyBreakdown(
                BaseAmount: baseAmount,
                DiscountAmount: discountAmount,
                SubtotalAfterDiscount: subtotalAfterDiscount,
                SupportFee: supportFee,
                PaymentFee: paymentFee,
                TaxAmount: taxAmount,
                FinalAmount: finalAmount);

            DateTime invoiceNumberTime = _clock.UtcNow;
            DateTime generatedAt = _clock.UtcNow;
            var invoice = _invoiceFactory.Create(
                customerId,
                customer,
                normalizedPlanCode,
                normalizedPaymentMethod,
                seatCount,
                money,
                notes.BuildTrimmed(),
                invoiceNumberUtc: invoiceNumberTime,
                generatedAtUtc: generatedAt);

            _billingGateway.SaveInvoice(invoice);
            _emailSender.SendIfPossible(customer, normalizedPlanCode, invoice);

            return invoice;
        }

        internal sealed class RenewalServiceDependencies
        {
            public required IRenewalInputValidator Validator { get; init; }
            public required IPlanCodeNormalizer PlanCodeNormalizer { get; init; }
            public required IPaymentMethodNormalizer PaymentMethodNormalizer { get; init; }
            public required ICustomerRepository CustomerRepository { get; init; }
            public required ISubscriptionPlanRepository PlanRepository { get; init; }
            public required IBaseAmountCalculator BaseAmountCalculator { get; init; }
            public required IDiscountCalculator DiscountCalculator { get; init; }
            public required ISubtotalPolicy SubtotalPolicy { get; init; }
            public required ISupportFeeCalculator SupportFeeCalculator { get; init; }
            public required IPaymentFeeCalculator PaymentFeeCalculator { get; init; }
            public required ITaxRateProvider TaxRateProvider { get; init; }
            public required ITaxCalculator TaxCalculator { get; init; }
            public required IInvoiceMinimumPolicy InvoiceMinimumPolicy { get; init; }
            public required IRenewalInvoiceFactory InvoiceFactory { get; init; }
            public required IBillingGateway BillingGateway { get; init; }
            public required IRenewalEmailSender EmailSender { get; init; }
            public required IClock Clock { get; init; }
        }

        private static RenewalServiceDependencies CreateDefaultDependencies()
        {
            var validator = new RenewalInputValidator();
            var normalizer = new UpperTrimNormalizer();

            var customerRepository = new CustomerRepositoryAdapter(new CustomerRepository());
            var planRepository = new SubscriptionPlanRepositoryAdapter(new SubscriptionPlanRepository());

            var baseAmountCalculator = new BaseAmountCalculator();

            var discountRules = new IDiscountRule[]
            {
                new SegmentDiscountRule(),
                new TenureDiscountRule(),
                new SeatCountDiscountRule()
            };

            var discountCalculator = new DiscountCalculator(discountRules, new LoyaltyPointsDiscount());
            var subtotalPolicy = new MinimumDiscountedSubtotalPolicy(300m);

            var supportFeeCalculator = new SupportFeeCalculator();

            var paymentStrategies = new IPaymentFeeStrategy[]
            {
                new CardPaymentFeeStrategy(),
                new BankTransferPaymentFeeStrategy(),
                new PaypalPaymentFeeStrategy(),
                new InvoicePaymentFeeStrategy()
            };

            var paymentFeeCalculator = new PaymentFeeCalculator(paymentStrategies);

            var taxRateProvider = new CountryTaxRateProvider();
            var taxCalculator = new TaxCalculator();
            var invoiceMinimumPolicy = new MinimumInvoiceAmountPolicy(500m);

            var invoiceFactory = new RenewalInvoiceFactory();

            var billingGateway = new LegacyBillingGatewayAdapter();
            var emailSender = new RenewalEmailSender(billingGateway, new RenewalEmailComposer());

            var clock = new SystemClock();

            return new RenewalServiceDependencies
            {
                Validator = validator,
                PlanCodeNormalizer = normalizer,
                PaymentMethodNormalizer = normalizer,
                CustomerRepository = customerRepository,
                PlanRepository = planRepository,
                BaseAmountCalculator = baseAmountCalculator,
                DiscountCalculator = discountCalculator,
                SubtotalPolicy = subtotalPolicy,
                SupportFeeCalculator = supportFeeCalculator,
                PaymentFeeCalculator = paymentFeeCalculator,
                TaxRateProvider = taxRateProvider,
                TaxCalculator = taxCalculator,
                InvoiceMinimumPolicy = invoiceMinimumPolicy,
                InvoiceFactory = invoiceFactory,
                BillingGateway = billingGateway,
                EmailSender = emailSender,
                Clock = clock
            };
        }
    }
}
