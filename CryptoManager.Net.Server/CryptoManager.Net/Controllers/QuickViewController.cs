using CryptoExchange.Net.Objects.Errors;
using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using CryptoManager.Net.Models.Response;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CryptoManager.Net.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class QuickViewController(ILogger<QuickViewController> logger, IConfiguration config, TrackerContext dbContext)
        : ApiController(dbContext)
    {
        private readonly ILogger _logger = logger;
        private readonly int _maxSymbols = config.GetValue<int?>("MaxQuickViewSymbols") ?? 8;

        [HttpGet]
        public async Task<ApiResult<IEnumerable<string>>> ListAsync()
        {
            var result = await DbContext.UserQuickViewConfigurations.Where(x => x.UserId == UserId).AsNoTracking().ToListAsync();
            return ApiResult<IEnumerable<string>>.Ok(result.Select(x => x.SymbolId));
        }

        [HttpPost]
        public async Task<ApiResult> AddSymbolAsync([FromBody] ApiQuickViewConfig request)
        {
            var currentCount = await DbContext.UserQuickViewConfigurations.Where(x => x.UserId == UserId).CountAsync();
            if (currentCount >= _maxSymbols)
                return ApiResult.Error(ErrorType.Unknown, null, "Too many symbols");

            DbContext.Add(new UserQuickViewConfiguration
            {
                SymbolId = request.Symbol,
                UserId = UserId
            });

            await DbContext.SaveChangesAsync();

            return ApiResult.Ok();
        }


        [HttpDelete("{symbolId}")]
        public async Task<ApiResult> RemoveSymbolAsync(string symbolId)
        {
            var config = await DbContext.UserQuickViewConfigurations.SingleOrDefaultAsync(x => x.UserId == UserId && x.SymbolId == symbolId);
            if (config == null)
                return ApiResult.Ok();

            DbContext.UserQuickViewConfigurations.Remove(config);
            await DbContext.SaveChangesAsync();

            return ApiResult.Ok();
        }
    }
}
