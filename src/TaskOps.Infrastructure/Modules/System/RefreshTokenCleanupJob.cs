using Microsoft.EntityFrameworkCore;
using TaskOps.Application.Modules.System;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Infrastructure.Modules.System;

internal sealed class RefreshTokenCleanupJob(
    TaskOpsDbContext dbContext,
    TimeProvider timeProvider) : IRefreshTokenCleanupJob
{
    public async Task RunAsync()
    {
        var now = timeProvider.GetUtcNow();

        await dbContext.RefreshTokens
            .Where(refreshToken => refreshToken.ExpiresAt <= now)
            .ExecuteDeleteAsync();
    }
}
