namespace Shared.Application.Market;

/// <summary>What one company sold in a period.</summary>
public sealed record CompanySales(string Name, int VehiclesSold, decimal SalesValue);

/// <summary>What one company has in stock.</summary>
public sealed record CompanyStock(string Name, int VehiclesInStock);

/// <summary>The sales of all companies together, and of the ones that sold the most vehicles.</summary>
public sealed record SalesFigures(int VehiclesSold, decimal SalesValue, IReadOnlyList<CompanySales> Top);

// @ADR-dashboard-003 @ADR-dashboard-004
/// <summary>Ranks agencies and manufacturers by the same rules. Expects only companies that have something to count.</summary>
public static class MarketRanking
{
    public const int Size = 5;

    // @BR-dashboard-005 @BR-dashboard-008 @BR-dashboard-009
    public static SalesFigures OfSales(IEnumerable<CompanySales> companies)
    {
        var all = companies.ToList();
        var top = all
            .OrderByDescending(c => c.VehiclesSold)
            .ThenByDescending(c => c.SalesValue)
            .ThenBy(c => c.Name, StringComparer.InvariantCultureIgnoreCase)
            .Take(Size)
            .ToList();

        return new SalesFigures(all.Sum(c => c.VehiclesSold), all.Sum(c => c.SalesValue), top);
    }

    // @BR-dashboard-013
    public static List<CompanyStock> OfStock(IEnumerable<CompanyStock> companies)
    {
        return companies
            .OrderByDescending(c => c.VehiclesInStock)
            .ThenBy(c => c.Name, StringComparer.InvariantCultureIgnoreCase)
            .Take(Size)
            .ToList();
    }
}
