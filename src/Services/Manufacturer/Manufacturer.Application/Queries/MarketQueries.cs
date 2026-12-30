using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Market;

namespace Manufacturer.Application.Queries
{
    /// <summary>What all manufacturers sold in a period, and which of them sold the most.</summary>
    public class GetMarketSalesQuery : IQuery<SalesFigures>
    {
        public required SalesPeriod Period { get; init; }
    }

    [Logging]
    public class GetMarketSalesQueryHandler : IQueryHandler<GetMarketSalesQuery, SalesFigures>
    {
        private readonly IMarketRepository _marketRepository;

        public GetMarketSalesQueryHandler(IMarketRepository marketRepository)
        {
            _marketRepository = marketRepository;
        }

        public async Task<SalesFigures> Handle(GetMarketSalesQuery query)
        {
            return MarketRanking.OfSales(await _marketRepository.GetSalesAsync(query.Period));
        }
    }

    /// <summary>The manufacturers with the most vehicles in stock now.</summary>
    public class GetMarketStockQuery : IQuery<List<CompanyStock>>
    {
    }

    [Logging]
    public class GetMarketStockQueryHandler : IQueryHandler<GetMarketStockQuery, List<CompanyStock>>
    {
        private readonly IMarketRepository _marketRepository;

        public GetMarketStockQueryHandler(IMarketRepository marketRepository)
        {
            _marketRepository = marketRepository;
        }

        public async Task<List<CompanyStock>> Handle(GetMarketStockQuery query)
        {
            return MarketRanking.OfStock(await _marketRepository.GetStockAsync());
        }
    }
}
