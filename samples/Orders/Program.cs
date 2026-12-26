using System.Text.Json;
using System.Text.Json.Serialization;
using Norrsken;
using Orders;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNorrsken(options => options.Language = "sv");
builder.Services.AddNorrskenV8();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddSingleton<OrderStore>();

var app = builder.Build();
app.UseNorrsken();

app.MapPage("/orders", (OrderStore store) => new OrdersIndex(store.GetOrders()));
app.MapPage("/components", (OrderStore store) => new ComponentsIndex(store.GetCustomers()));

app.Run();
