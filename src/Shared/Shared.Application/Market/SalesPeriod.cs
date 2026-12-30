using Shared.Application.Models;

namespace Shared.Application.Market;

/// <summary>
/// One month, one year or all time (no limits), in UTC. A sale is in it from <see cref="From"/> up to,
/// but not including, <see cref="Until"/>.
/// </summary>
public sealed record SalesPeriod(DateTime? From, DateTime? Until)
{
    // @BR-dashboard-006 @BR-dashboard-007
    /// <summary>Without a month it is the whole year, and without a year all time.</summary>
    public static Result<SalesPeriod> Create(int? year, int? month, DateTime utcNow)
    {
        if (year is null)
        {
            return month is null
                ? Result<SalesPeriod>.Ok(new SalesPeriod(null, null))
                : Result<SalesPeriod>.Fail("A month needs a year");
        }

        if (year < 1)
        {
            return Result<SalesPeriod>.Fail("Year must be at least 1");
        }

        if (month is < 1 or > 12)
        {
            return Result<SalesPeriod>.Fail("Month must be between 1 and 12");
        }

        if (year > utcNow.Year || (year == utcNow.Year && month > utcNow.Month))
        {
            return Result<SalesPeriod>.Fail("The period is in the future");
        }

        var from = new DateTime(year.Value, month ?? 1, 1);
        return Result<SalesPeriod>.Ok(new SalesPeriod(from, month is null ? from.AddYears(1) : from.AddMonths(1)));
    }
}
