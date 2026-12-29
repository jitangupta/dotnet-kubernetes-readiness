namespace Orders.Api;

public class PaymentsClient(HttpClient http)
{
    public async Task PayAsync(int orderId, decimal amount)
    {
        var response = await http.PostAsJsonAsync("/payments", new { orderId, amount });
        response.EnsureSuccessStatusCode();
    }
}
