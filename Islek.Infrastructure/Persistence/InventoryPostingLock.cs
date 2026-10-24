using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Persistence;

internal static class InventoryPostingLock
{
    public static Task AcquireAsync(IslekDbContext db, Guid tenantId, CancellationToken ct)
    {
        // Keep the original receipt lock key: purchases and sales must share it across app instances.
        var key = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes($"islek:goods-receipts:{tenantId:D}")));
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", ct);
    }
}
