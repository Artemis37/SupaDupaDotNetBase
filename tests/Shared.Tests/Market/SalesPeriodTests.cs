using Shared.Application.Market;

namespace Shared.Tests.Market;

[TestFixture]
public class SalesPeriodTests
{
    // 1 January 2027 at 05:00 in Hanoi. In UTC it is still 2026.
    private static readonly DateTime Now = new(2026, 12, 31, 22, 0, 0, DateTimeKind.Utc);

    // @BR-dashboard-007
    [Test]
    public void A_month_runs_until_the_first_moment_of_the_next_one()
    {
        var november = SalesPeriod.Create(2026, 11, Now).Value;
        var december = SalesPeriod.Create(2026, 12, Now).Value;

        Assert.That(november, Is.EqualTo(new SalesPeriod(new DateTime(2026, 11, 1), new DateTime(2026, 12, 1))));
        Assert.That(december, Is.EqualTo(new SalesPeriod(new DateTime(2026, 12, 1), new DateTime(2027, 1, 1))));
    }

    // @BR-dashboard-006
    [Test]
    public void A_year_without_a_month_is_the_whole_year()
    {
        var period = SalesPeriod.Create(2025, null, Now).Value;

        Assert.That(period, Is.EqualTo(new SalesPeriod(new DateTime(2025, 1, 1), new DateTime(2026, 1, 1))));
    }

    // @BR-dashboard-006
    [Test]
    public void Without_a_year_the_period_is_all_time()
    {
        Assert.That(SalesPeriod.Create(null, null, Now).Value, Is.EqualTo(new SalesPeriod(null, null)));
    }

    // @BR-dashboard-006
    [TestCase(2027, 1, "future")]
    [TestCase(2027, null, "future")]
    [TestCase(10_000, null, "future")]
    [TestCase(2026, 13, "Month")]
    [TestCase(2026, 0, "Month")]
    [TestCase(0, null, "Year")]
    [TestCase(-1, 5, "Year")]
    [TestCase(null, 5, "year")]
    public void A_period_that_does_not_exist_is_refused(int? year, int? month, string reason)
    {
        var period = SalesPeriod.Create(year, month, Now);

        Assert.That(period.IsFailure, Is.True);
        Assert.That(period.Error, Does.Contain(reason));
    }
}
