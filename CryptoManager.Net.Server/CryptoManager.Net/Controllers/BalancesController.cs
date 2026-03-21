using CryptoClients.Net.Interfaces;
using CryptoClients.Net.Models;
using CryptoExchange.Net.Authentication;
using CryptoExchange.Net.SharedApis;
using CryptoManager.Net.Caching;
using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using CryptoManager.Net.Database.Projections;
using CryptoManager.Net.Models.Requests;
using CryptoManager.Net.Models.Response;
using EFCore.BulkExtensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace CryptoManager.Net.Controllers
{
    [ApiController]
    [Route("[controller]")]
    [ResponseCache(Duration = 5, Location = ResponseCacheLocation.Client, VaryByQueryKeys = ["*"])]
    [ServerCache(Duration = 5)]
    public class BalancesController(
        ILogger<BalancesController> logger,
        IExchangeUserClientProvider clientProvider,
        TrackerContext dbContext)
        : ApiController(dbContext)
    {
        private readonly ILogger _logger = logger;

        [HttpGet("exchange")]
        public async Task<ApiResultPaged<IEnumerable<ApiBalance>>> ListExchangeAsync(
            string? query = null,
            string? asset = null,
            string? exchange = null,
            string? orderBy = null,
            OrderDirection? orderDirection = null,
            int page = 1,
            int pageSize = 20)
        {
            var dbQuery = DbContext.UserExchangeBalances(UserId, exchange);
            if (!string.IsNullOrEmpty(query))
                dbQuery = dbQuery.Where(x => EF.Functions.ILike(x.Asset, $"%{query}%"));

            if (!string.IsNullOrEmpty(asset))
                dbQuery = dbQuery.Where(x => x.Asset == asset);

            if (string.IsNullOrEmpty(orderBy))
                orderBy = nameof(ApiBalance.UsdValue);

            Expression<Func<ExchangeBalanceValue, object?>> order = orderBy switch
            {
                nameof(ApiBalance.Available) => balance => balance.Available,
                nameof(ApiBalance.Total) => balance => balance.Total,
                nameof(ApiBalance.UsdValue) => balance => balance.UsdValue,
                nameof(ApiBalance.Exchange) => balance => balance.Exchange,
                nameof(ApiBalance.Asset) => balance => balance.Asset,
                _ => throw new ArgumentException(),
            };

            dbQuery = orderDirection == OrderDirection.Ascending
                ? dbQuery.OrderBy(order)
                : dbQuery.OrderByDescending(order);

            var total = await dbQuery.CountAsync();
            var x = dbQuery.Skip((page - 1) * pageSize).Take(pageSize).ToQueryString();
            var pageData = await dbQuery.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            return ApiResultPaged<IEnumerable<ApiBalance>>.Ok(page, pageSize, total, pageData.Select(y => new ApiBalance
            {
                Exchange = y.Exchange,
                Asset = y.Asset,
                Available = y.Available,
                Total = y.Total,
                UsdValue = y.UsdValue
            }));
        }

        [HttpGet("external")]
        public async Task<ApiResultPaged<IEnumerable<ApiBalance>>> ListExternalAsync(
            string? query = null,
            string? orderBy = null,
            OrderDirection? orderDirection = null,
            int page = 1,
            int pageSize = 20)
        {
            var dbQuery = DbContext.UserExternalBalances(UserId);
            if (!string.IsNullOrEmpty(query))
                dbQuery = dbQuery.Where(x => EF.Functions.ILike(x.Asset, $"%{query}%"));

            if (string.IsNullOrEmpty(orderBy))
                orderBy = nameof(ApiBalance.UsdValue);

            Expression<Func<ExternalBalanceValue, object?>> order = orderBy switch
            {
                nameof(ApiBalance.Total) => balance => balance.Total,
                nameof(ApiBalance.UsdValue) => balance => balance.UsdValue,
                nameof(ApiBalance.Asset) => balance => balance.Asset,
                _ => throw new ArgumentException(),
            };

            dbQuery = orderDirection == OrderDirection.Ascending
                ? dbQuery.OrderBy(order)
                : dbQuery.OrderByDescending(order);

            var total = await dbQuery.CountAsync();
            var x = dbQuery.Skip((page - 1) * pageSize).Take(pageSize).ToQueryString();
            var pageData = await dbQuery.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            return ApiResultPaged<IEnumerable<ApiBalance>>.Ok(page, pageSize, total, pageData.Select(y => new ApiBalance
            {
                Id = y.Id,
                Asset = y.Asset,
                Total = y.Total,
                UsdValue = y.UsdValue
            }));
        }

        [HttpGet("valuation")]
        public async Task<ApiResult<ApiBalanceValuation>> GetValueAsync(string? exchange = null)
        {
            var exchangeValue = await DbContext.UserExchangeBalances(UserId, exchange).SumAsync(x => x.UsdValue);
            var externalValue = await DbContext.UserExternalBalances(UserId).SumAsync(x => x.UsdValue);

            return ApiResult<ApiBalanceValuation>.Ok(new ApiBalanceValuation
            {
                Exchange = exchangeValue,
                External = externalValue,
                Total = externalValue + exchangeValue
            });
        }

        [HttpGet("history")]
        public async Task<ApiResult<IEnumerable<ApiUserHistoryItem>>> GetHistoryAsync(string period)
        {
            List<UserValuation> data;
            switch (period)
            {
                case "1w":
                    {
                        // One week, return one point per day
                        var compareTime = DateTime.UtcNow.AddDays(-8);
                        data = await DbContext.UserValuations
                            .Where(x => x.UserId == UserId && x.Timestamp > compareTime)
                            .OrderBy(x => x.Timestamp)
                            .GroupBy(x => x.Timestamp.Day)
                            .Select(x => x.First())
                            .ToListAsync();
                        break;
                    }
                case "1m":
                    {
                        // One month, return one point per 3 days
                        var compareTime = DateTime.UtcNow.AddDays(-31);
                        var allData = await DbContext.UserValuations
                            .Where(x => x.UserId == UserId && x.Timestamp > compareTime)
                            .GroupBy(x => x.Timestamp.Day)
                            .Select(x => x.First())
                            .ToListAsync();

                        var orderedData = allData.OrderBy(x => x.Timestamp).ToList();

                        data = new List<UserValuation>();
                        for (var i = orderedData.Count - 1; i >= 0; i -= 3)
                            data.Add(orderedData[i]);
                        break;
                    }
                default:
                    {
                        // One year, return one point per month
                        var compareTime = DateTime.UtcNow.AddDays(-366);
                        var allData = await DbContext.UserValuations
                            .Where(x => x.UserId == UserId && x.Timestamp > compareTime)
                            .GroupBy(x => x.Timestamp.Day)
                            .Select(x => x.First())
                            .ToListAsync();

                        var lastMonth = -1;
                        data = [];
                        foreach (var item in allData.OrderBy(x => x.Timestamp))
                        {
                            if (item.Timestamp.Month == lastMonth)
                                continue;

                            data.Add(item);
                            lastMonth = item.Timestamp.Month;
                        }

                        break;
                    }
            }

            return ApiResult<IEnumerable<ApiUserHistoryItem>>.Ok(data.OrderBy(x => x.Timestamp).Select(x => new ApiUserHistoryItem
            {
                Value = x.Value,
                Timestamp = new DateTime(x.Timestamp.Year, x.Timestamp.Month, x.Timestamp.Day, 0, 0, 0, DateTimeKind.Utc)
            }));
        }

        [HttpGet("assets")]
        public async Task<ApiResult<IEnumerable<ApiAssetBalance>>> GetUserAssetsAsync(int amount = 10)
        {
            var dataExchange = await DbContext.UserTotalExchangeAssetBalances(UserId).OrderByDescending(x => x.UsdValue).Take(amount).ToListAsync();
            var dataExternal = await DbContext.UserExternalBalances(UserId).OrderByDescending(x => x.UsdValue).Take(amount).ToListAsync();

            var result = new List<ApiAssetBalance>();
            foreach (var item in dataExchange)
                result.Add(new ApiAssetBalance { Name = item.Asset, Value = item.UsdValue, Price = Math.Round(item.UsdValue / item.Total, 8) });

            foreach (var item in dataExternal)
            {
                var existing = result.SingleOrDefault(x => x.Name == item.Asset);
                if (existing == null)
                {
                    existing = new ApiAssetBalance { Name = item.Asset, Price = Math.Round(item.UsdValue / item.Total, 8) };
                    result.Add(existing);
                }

                existing.Value += item.UsdValue;
            }

            return ApiResult<IEnumerable<ApiAssetBalance>>.Ok(result.OrderByDescending(x => x.Value).Take(amount));
        }

        [HttpPost("external")]
        public async Task<ApiResult> UpdateExternalBalanceAsync([FromBody] UpdateExternalBalanceRequest request)
        {
            var existingBalance = await DbContext.UserExternalBalances.SingleOrDefaultAsync(x => x.UserId == UserId && x.Asset == request.Asset);
            if (existingBalance == null)
            {
                existingBalance = new UserExternalBalance()
                {
                    Id = $"{UserId}-{request.Asset}",
                    Asset = request.Asset,
                    UserId = UserId
                };
                DbContext.UserExternalBalances.Add(existingBalance);
            }

            existingBalance.Total = request.Total;
            await DbContext.SaveChangesAsync();
            return ApiResult.Ok();
        }

        [HttpDelete("external/{id}")]
        public async Task<ApiResult> DeleteExternalBalanceAsync(string id)
        {
            var existingBalance = await DbContext.UserExternalBalances.SingleOrDefaultAsync(x => x.UserId == UserId && x.Id == id);
            if (existingBalance == null)
                return ApiResult.Ok();

            DbContext.UserExternalBalances.Remove(existingBalance);
            await DbContext.SaveChangesAsync();
            return ApiResult.Ok();
        }

        [HttpPost("update")]
        public async Task<ApiResult> UpdateAsync(string? exchange)
        {
            if (!await CheckUserUpdateTopicAsync(UserUpdateType.Balances))
                return ApiResult.Ok();

            var apiKeys = await DbContext.UserApiKeys.Where(x => x.UserId == UserId && !x.Invalid && exchange == null || x.Exchange == exchange).ToListAsync();
            if (!string.IsNullOrEmpty(exchange) && !apiKeys.Any())
                return ApiResult.Error(ApiErrors.NoApiKeyConfigured);

            var environments = apiKeys.ToDictionary(x => x.Exchange, x => x.Environment);
            var credentials = apiKeys.ToDictionary(x => x.Exchange, x => new ApiCredentials(x.Key, x.Secret, x.Pass));
            var client = clientProvider.GetRestClient(UserId.ToString(), new ExchangeCredentials(credentials), environments);

            var balanceResults = await client.GetBalancesAsync(new GetBalancesRequest(SharedAccountType.Spot), apiKeys.Select(x => x.Exchange));

            var dbBalances = new List<UserBalance>();
            foreach (var result in balanceResults.Where(x => x.Success))
            {
                dbBalances.AddRange(result.Data.Select(x => new UserBalance
                {
                    Id = $"{UserId}-{result.Exchange}-{x.Asset}",
                    Exchange = result.Exchange,
                    Asset = x.Asset,
                    Available = x.Available,
                    Total = x.Total,
                    UserId = UserId
                }));
            }

            await DbContext.BulkInsertOrUpdateAsync(dbBalances, new BulkConfig { WithHoldlock = false });
            return ApiResult.Ok();
        }
    }
}