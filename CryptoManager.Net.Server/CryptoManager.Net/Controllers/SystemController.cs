using CryptoClients.Net.Interfaces;
using CryptoManager.Net.Caching;
using CryptoManager.Net.Database;
using CryptoManager.Net.Models.Response;
using CryptoManager.Net.Websockets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CryptoManager.Net.Controllers;

[Route("[controller]")]
[ResponseCache(Duration = 10, VaryByQueryKeys = ["*"])]
public class SystemController(
    ILogger<SystemController> logger,
    TrackerContext context,
    IExchangeSocketClient socketClient,
    WebsocketManager websocketManager)
    : ApiController(context)
{
    private readonly ILogger _logger = logger;

    [HttpGet()]
    [AllowAnonymous]
    [ServerCache(Duration = 10)]
    public async Task<ApiResult<ApiSystemStatus>> GetSystemStatsAsync()
    {
        return ApiResult<ApiSystemStatus>.Ok(new ApiSystemStatus
        {
            IncomingKbps = socketClient.IncomingKbps,

            Exchanges = await DbContext.Symbols.Select(x => x.Exchange).Distinct().CountAsync(),
            Symbols = await DbContext.Symbols.CountAsync(),
            Assets = await DbContext.Symbols.Select(x => x.BaseAsset).Distinct().CountAsync(),

            WebsocketConnections = websocketManager.ConnectionCount,
            UserSubscriptions = websocketManager.UserConnectionCount,
            TickerConnections = websocketManager.TickerConnectionCount,
            TickerSubscriptions = websocketManager.TickerSubscriptionCount,
            TradeConnections = websocketManager.TradeConnectionCount,
            TradeSubscriptions = websocketManager.TradeSubscriptionCount,
            OrderBookConnections = websocketManager.OrderBookConnectionCount,
            OrderBookSubscriptions = websocketManager.OrderBookSubscriptionCount,
        });
    }
}
