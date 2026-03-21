using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using Microsoft.EntityFrameworkCore;

namespace CryptoManager.Net.Auth
{
    public class AuthService(TrackerContext context, JwtService jwtService)
    {
        public async Task<RefreshToken> CreateRefreshTokenAsync(int userId)
        {
            var expired = await context.RefreshTokens.Where(x => x.UserId == userId && x.ExpireTime < DateTime.UtcNow).ToListAsync();

            var token = jwtService.CreateRefreshToken(userId);
            context.RefreshTokens.Add(token);
            if (expired.Any())
                context.RefreshTokens.RemoveRange(expired);
            await context.SaveChangesAsync();
            return token;
        }

        public async Task<RefreshToken> RefreshRefreshTokenAsync(int tokenId)
        {
            var dbToken = await context.RefreshTokens.SingleAsync(x => x.Id == tokenId);
            jwtService.RefreshRefreshToken(dbToken);
            await context.SaveChangesAsync();
            return dbToken;
        }
    }
}
