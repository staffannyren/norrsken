using Norrsken;

namespace Orders;

public enum OrderStatus { New, Shipped }

public record OrderRow(int Id, string Customer, decimal Total, OrderStatus Status, DateOnly Placed, string? Note);

[Page("Orders/Index")]
public record OrdersIndex(IReadOnlyList<OrderRow> Orders);

public record Customer(string Id, string Name, string City);

[Page("Components/Index")]
public record ComponentsIndex(IReadOnlyList<Customer> Customers);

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

    private readonly Customer[] _customers =
    [
        new("k1", "Åkessons Bageri", "Luleå"),
        new("k2", "Boda Bygg", "Umeå"),
        new("k3", "Fjäll & Friluft", "Åre"),
        new("k4", "Gävle Glas", "Gävle"),
        new("k5", "Norrlands Trä", "Sundsvall"),
        new("k6", "Norrskenets Café", "Kiruna"),
        new("k7", "Skellefte Skor", "Skellefteå"),
        new("k8", "Östersunds Cykel", "Östersund"),
    ];

    public IReadOnlyList<OrderRow> GetOrders() => _orders;

    public IReadOnlyList<Customer> GetCustomers() => _customers;
}
