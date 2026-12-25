using Norrsken;
using Orders;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNorrsken(options => options.Language = "sv");
builder.Services.AddSingleton<OrderStore>();

var app = builder.Build();
app.UseNorrsken();

app.MapPage("/orders", (OrderStore store) => new OrdersIndex(store.GetOrders()));

app.Run();
