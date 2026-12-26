using Norrsken;
using Orders;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNorrsken(options => options.Language = "sv");
builder.Services.AddSingleton<OrderStore>();

var app = builder.Build();
// Numbers and dates are written as in Swedish, both on the server and in the browser.
app.UseRequestLocalization("sv");
app.UseNorrsken();

app.MapPage("/orders", (OrderStore store) => new OrdersIndex(store.GetOrders()));
app.MapPage("/components", (OrderStore store) => new ComponentsIndex(store.GetCustomers()));

app.Run();
