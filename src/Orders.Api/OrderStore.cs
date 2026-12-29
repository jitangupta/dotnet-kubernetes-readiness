using Dapper;
using Microsoft.Data.SqlClient;

namespace Orders.Api;

public record EmailCount(int OrderId, int Emails);

public class OrderStore(IConfiguration config)
{
    private SqlConnection Connect() => new(config.GetConnectionString("Shop"));

    public async Task<int> CreateAsync(string product, decimal amount)
    {
        await using var db = Connect();
        return await db.ExecuteScalarAsync<int>(
            "INSERT INTO Orders (Product, Amount) OUTPUT INSERTED.Id VALUES (@product, @amount)",
            new { product, amount });
    }

    public async Task MarkPaidAsync(int orderId)
    {
        await using var db = Connect();
        await db.ExecuteAsync("UPDATE Orders SET PaidAt = SYSUTCDATETIME() WHERE Id = @orderId", new { orderId });
    }

    /// <summary>
    /// Finds one order that needs a confirmation email and claims it in the same statement, so two pods
    /// can never claim the same order. READPAST makes other pods skip the locked row instead of waiting.
    /// If a pod dies after claiming, another pod may claim the order again after 5 minutes.
    /// </summary>
    public async Task<int?> ClaimNextUnconfirmedAsync()
    {
        await using var db = Connect();
        return await db.QuerySingleOrDefaultAsync<int?>(
            """
            WITH NextOrder AS (
                SELECT TOP (1) Id, ConfirmationClaimedAt
                FROM Orders WITH (UPDLOCK, ROWLOCK, READPAST)
                WHERE PaidAt IS NOT NULL
                  AND ConfirmationSentAt IS NULL
                  AND (ConfirmationClaimedAt IS NULL
                       OR ConfirmationClaimedAt < DATEADD(MINUTE, -5, SYSUTCDATETIME()))
                ORDER BY Id
            )
            UPDATE NextOrder SET ConfirmationClaimedAt = SYSUTCDATETIME()
            OUTPUT INSERTED.Id
            """);
    }

    public async Task MarkConfirmedAsync(int orderId)
    {
        await using var db = Connect();
        await db.ExecuteAsync(
            "UPDATE Orders SET ConfirmationSentAt = SYSUTCDATETIME() WHERE Id = @orderId", new { orderId });
    }

    /// <summary>Stands in for the email provider: one row is one email in a customer's inbox.</summary>
    public async Task RecordEmailAsync(int orderId)
    {
        await using var db = Connect();
        await db.ExecuteAsync("INSERT INTO SentEmails (OrderId) VALUES (@orderId)", new { orderId });
    }

    public async Task<IEnumerable<EmailCount>> EmailCountsAsync(string product)
    {
        await using var db = Connect();
        return await db.QueryAsync<EmailCount>(
            """
            SELECT o.Id AS OrderId, COUNT(e.Id) AS Emails
            FROM Orders o LEFT JOIN SentEmails e ON e.OrderId = o.Id
            WHERE o.Product = @product
            GROUP BY o.Id ORDER BY o.Id
            """, new { product });
    }
}
