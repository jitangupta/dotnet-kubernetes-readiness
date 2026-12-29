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

    public async Task<IReadOnlyList<int>> GetUnconfirmedAsync()
    {
        await using var db = Connect();
        return (await db.QueryAsync<int>(
            "SELECT TOP (10) Id FROM Orders WHERE PaidAt IS NOT NULL AND ConfirmationSentAt IS NULL ORDER BY Id")).AsList();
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
