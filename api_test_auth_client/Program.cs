var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// HttpClient usato per chiamare le API protette SENZA credenziali (vedi GatewayController).
// In DEV accetta il certificato server self-signed delle downstream HTTPS.
builder.Services.AddHttpClient("downstream")
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback =
            HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
    });

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// Nessuna autenticazione: gli endpoint del gateway sono aperti.
app.MapControllers();

app.Run();
