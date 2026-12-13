// Application entry point and Minimal API composition root.
using Stoa.Api.Api;
using Stoa.Api.Infrastructure;
using System.Text.Json.Serialization;
var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Payments") ?? "Data Source=stoa.db";
builder.Services.AddSingleton(_ => new SqliteEventStore(connectionString));
builder.Services.AddSingleton<IEventStore>(sp => sp.GetRequiredService<SqliteEventStore>());
builder.Services.AddSingleton<PaymentReadStore>();
builder.Services.AddSingleton<IBankingRailClient, MockBankingRailClient>();
builder.Services.AddSingleton<PaymentSettlementSaga>();
builder.Services.AddSingleton<IPaymentStore, EventSourcedPaymentStore>();
builder.Services.ConfigureHttpJsonOptions(options => 
     options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.Services.GetRequiredService<PaymentReadStore>();
app.MapPaymentEndpoints();
app.Run();

public partial class Program;

