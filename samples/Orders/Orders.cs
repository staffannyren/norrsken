using Norrsken;

namespace Orders;

public enum OrderStatus { New, Shipped }

public record OrderRow(int Id, string Customer, decimal Total, OrderStatus Status, DateOnly Placed, string? Note);

[Page("Orders/Index")]
public record OrdersIndex(IReadOnlyList<OrderRow> Orders);

/// <summary>Stands in for a database.</summary>
public class OrderStore
{
    private readonly OrderRow[] _orders =
    [
        new(1, "Åkessons Bageri", 1250.50m, OrderStatus.Shipped, new(2026, 12, 1), "Lämnas vid lastkajen"),
        new(2, "Fjäll & Friluft", 8990m, OrderStatus.Shipped, new(2026, 12, 4), null),
        new(3, "Norrlands Trä", 430m, OrderStatus.New, new(2026, 12, 15), "Ring före leverans"),
        new(4, "Östersunds Cykel", 2199m, OrderStatus.New, new(2026, 12, 18), null),
    ];

    public IReadOnlyList<OrderRow> GetOrders() => _orders;
}
