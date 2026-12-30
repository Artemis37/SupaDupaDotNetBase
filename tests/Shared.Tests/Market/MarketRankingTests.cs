using Shared.Application.Market;

namespace Shared.Tests.Market;

[TestFixture]
public class MarketRankingTests
{
    // @BR-dashboard-005
    [Test]
    public void The_total_covers_every_company_and_the_ranking_the_first_five()
    {
        var companies = Enumerable.Range(1, 8).Select(i => new CompanySales($"Company {i}", i, i * 1_000m));

        var figures = MarketRanking.OfSales(companies);

        Assert.That((figures.VehiclesSold, figures.SalesValue), Is.EqualTo((36, 36_000m)));
        Assert.That(figures.Top.Select(c => c.VehiclesSold), Is.EqualTo(new[] { 8, 7, 6, 5, 4 }));
    }

    // @BR-dashboard-008
    [Test]
    public void Vehicles_decide_first_then_the_sales_value_then_the_name()
    {
        var figures = MarketRanking.OfSales(new[]
        {
            new CompanySales("Few but expensive", 10, 500_000m),
            new CompanySales("beta", 12, 300_000m),
            new CompanySales("Alpha", 12, 300_000m),
            new CompanySales("Zeta", 12, 310_000m)
        });

        Assert.That(figures.Top.Select(c => c.Name), Is.EqualTo(new[] { "Zeta", "Alpha", "beta", "Few but expensive" }));
    }

    // @BR-dashboard-008
    [Test]
    public void A_tie_at_the_end_does_not_make_the_ranking_longer()
    {
        var companies = Enumerable.Range(1, 6).Select(i => new CompanySales($"Company {i}", 1, 1_000m));

        Assert.That(MarketRanking.OfSales(companies).Top, Has.Count.EqualTo(5));
    }

    // @BR-dashboard-009
    [Test]
    public void Without_sales_the_totals_are_zero_and_the_ranking_is_empty()
    {
        var figures = MarketRanking.OfSales(Array.Empty<CompanySales>());

        Assert.That((figures.VehiclesSold, figures.SalesValue), Is.EqualTo((0, 0m)));
        Assert.That(figures.Top, Is.Empty);
    }

    // @BR-dashboard-013
    [Test]
    public void Stock_is_ranked_by_vehicles_and_then_by_name()
    {
        var top = MarketRanking.OfStock(new[]
        {
            new CompanyStock("Beta", 20),
            new CompanyStock("Alpha", 20),
            new CompanyStock("Gamma", 30),
            new CompanyStock("D", 3),
            new CompanyStock("E", 2),
            new CompanyStock("F", 1)
        });

        Assert.That(top.Select(c => c.Name), Is.EqualTo(new[] { "Gamma", "Alpha", "Beta", "D", "E" }));
    }
}
