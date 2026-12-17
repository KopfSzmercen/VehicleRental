using Shouldly;
using VehicleRental.Rentals.Domain;
using VehicleRental.Rentals.Domain.Payments;
using VehicleRental.Rentals.Infrastructure.Payments;

namespace VehicleTests.Tests.Unit.Rentals.Infrastructure;

public class FakePaymentGatewayTests
{
    // The drawn balance is at most 200 USD, so 201 USD is always declined and 0 USD always succeeds.
    private static readonly Money MoreThanAnyBalance = new(201, Currency.USD);
    private static readonly Money Nothing = new(0, Currency.USD);

    [Fact]
    public async Task GetBalanceAsync_ShouldReturnUsdBalanceBetweenZeroAnd200()
    {
        var gateway = new FakePaymentGateway();

        for (var i = 0; i < 1000; i++)
        {
            var balance = await gateway.GetBalanceAsync(Guid.NewGuid());

            balance.Currency.ShouldBe(Currency.USD);
            balance.Amount.ShouldBeInRange(0, 200);
        }
    }

    [Fact]
    public async Task ChargeAsync_WhenAmountExceedsAnyBalance_ShouldBeDeclined()
    {
        var gateway = new FakePaymentGateway();

        (await gateway.ChargeAsync(Guid.NewGuid(), MoreThanAnyBalance, Guid.NewGuid()))
            .ShouldBe(ChargeResult.Declined);
    }

    [Fact]
    public async Task ChargeAsync_AfterDeclinedCharge_ShouldAllowRetryWithTheSameKey()
    {
        var gateway = new FakePaymentGateway();
        var idempotencyKey = Guid.NewGuid();

        (await gateway.ChargeAsync(Guid.NewGuid(), MoreThanAnyBalance, idempotencyKey))
            .ShouldBe(ChargeResult.Declined);

        (await gateway.ChargeAsync(Guid.NewGuid(), Nothing, idempotencyKey))
            .ShouldBe(ChargeResult.Succeeded);
    }

    [Fact]
    public async Task ChargeAsync_WhenKeyAlreadySucceeded_ShouldSucceedWithoutDrawingABalance()
    {
        var gateway = new FakePaymentGateway();
        var idempotencyKey = Guid.NewGuid();

        (await gateway.ChargeAsync(Guid.NewGuid(), Nothing, idempotencyKey))
            .ShouldBe(ChargeResult.Succeeded);

        (await gateway.ChargeAsync(Guid.NewGuid(), MoreThanAnyBalance, idempotencyKey))
            .ShouldBe(ChargeResult.Succeeded);
    }
}
