using Stoa.Api.Domain;

namespace Stoa.Api.Infrastructure;

public interface IBankingRailClient
{
    bool Settle(Payment payment, bool simulateFailure);
}

// Simulated External Banking rail (like Stripe) with a failure switch for live demo.

public sealed class MockBankingRailClient : IBankingRailClient
{
    public bool Settle(Payment payment, bool simulateFailure)
    {
        if(simulateFailure || payment.Amount.Amount == 999m)
        {
            return false;
        }
        return true;
    }
}