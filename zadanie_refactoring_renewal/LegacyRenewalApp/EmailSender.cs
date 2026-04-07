using System;

namespace LegacyRenewalApp
{
    public interface IRenewalEmailComposer
    {
        (string Subject, string Body) Compose(Customer customer, string normalizedPlanCode, RenewalInvoice invoice);
    }

    public sealed class RenewalEmailComposer : IRenewalEmailComposer
    {
        public (string Subject, string Body) Compose(Customer customer, string normalizedPlanCode, RenewalInvoice invoice)
        {
            string subject = "Subscription renewal invoice";
            string body =
                $"Hello {customer.FullName}, your renewal for plan {normalizedPlanCode} " +
                $"has been prepared. Final amount: {invoice.FinalAmount:F2}.";
            return (subject, body);
        }
    }

    public interface IRenewalEmailSender
    {
        void SendIfPossible(Customer customer, string normalizedPlanCode, RenewalInvoice invoice);
    }

    public sealed class RenewalEmailSender : IRenewalEmailSender
    {
        private readonly IBillingGateway _billingGateway;
        private readonly IRenewalEmailComposer _composer;

        public RenewalEmailSender(IBillingGateway billingGateway, IRenewalEmailComposer composer)
        {
            _billingGateway = billingGateway ?? throw new ArgumentNullException(nameof(billingGateway));
            _composer = composer ?? throw new ArgumentNullException(nameof(composer));
        }

        public void SendIfPossible(Customer customer, string normalizedPlanCode, RenewalInvoice invoice)
        {
            if (!string.IsNullOrWhiteSpace(customer.Email))
            {
                var (subject, body) = _composer.Compose(customer, normalizedPlanCode, invoice);
                _billingGateway.SendEmail(customer.Email, subject, body);
            }
        }
    }
}

