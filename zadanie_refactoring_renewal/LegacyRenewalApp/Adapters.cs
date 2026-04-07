using System;

namespace LegacyRenewalApp
{
    public sealed class CustomerRepositoryAdapter : ICustomerRepository
    {
        private readonly CustomerRepository _inner;

        public CustomerRepositoryAdapter(CustomerRepository inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        public Customer GetById(int customerId) => _inner.GetById(customerId);
    }

    public sealed class SubscriptionPlanRepositoryAdapter : ISubscriptionPlanRepository
    {
        private readonly SubscriptionPlanRepository _inner;

        public SubscriptionPlanRepositoryAdapter(SubscriptionPlanRepository inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        public SubscriptionPlan GetByCode(string code) => _inner.GetByCode(code);
    }

    public sealed class LegacyBillingGatewayAdapter : IBillingGateway
    {
        public void SaveInvoice(RenewalInvoice invoice) => LegacyBillingGateway.SaveInvoice(invoice);
        public void SendEmail(string email, string subject, string body) => LegacyBillingGateway.SendEmail(email, subject, body);
    }

    public sealed class SystemClock : IClock
    {
        public DateTime UtcNow => DateTime.UtcNow;
    }
}

