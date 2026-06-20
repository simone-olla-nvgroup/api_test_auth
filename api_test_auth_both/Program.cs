using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using api_test_auth_both.Auth;
using Microsoft.AspNetCore.Authentication.Certificate;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Server.Kestrel.Https;

var builder = WebApplication.CreateBuilder(args);

// Kestrel deve richiedere il certificato client durante l'handshake TLS.
builder.WebHost.ConfigureKestrel(o =>
    o.ConfigureHttpsDefaults(https =>
    {
        https.ClientCertificateMode = ClientCertificateMode.RequireCertificate;
        // Accetta il cert client a livello TLS (anche self-signed): la fiducia
        // effettiva (thumbprint allow-list) è verificata dall'auth handler.
        https.AllowAnyClientCertificate();
    }));

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddSingleton<ICertificateValidationService, CertificateValidationService>();

// Schema di autenticazione: il certificato client (livello TLS).
builder.Services.AddAuthentication(CertificateAuthenticationDefaults.AuthenticationScheme)
    .AddCertificate(options =>
    {
        // Impostazioni DEV per un certificato client self-signed.
        options.AllowedCertificateTypes = CertificateTypes.All; // accetta self-signed
        options.RevocationMode = X509RevocationMode.NoCheck;     // niente CRL/OCSP

        // options.ValidateCertificateUse = false; // se il cert non ha la EKU Client Authentication

        options.Events = new CertificateAuthenticationEvents
        {
            OnCertificateValidated = ctx =>
            {
                var svc = ctx.HttpContext.RequestServices
                    .GetRequiredService<ICertificateValidationService>();
                if (svc.ValidateCertificate(ctx.ClientCertificate))
                {
                    ctx.Principal = new ClaimsPrincipal(new ClaimsIdentity(
                        new[] { new Claim(ClaimTypes.Name, ctx.ClientCertificate.Subject) },
                        ctx.Scheme.Name));
                    ctx.Success();
                }
                else
                {
                    ctx.Fail("Untrusted client certificate.");
                }

                return Task.CompletedTask;
            }
        };
    });

// L'API key viene verificata come requisito di autorizzazione (livello applicativo).
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IAuthorizationHandler, ApiKeyRequirementHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("CertAndApiKey", policy =>
    {
        policy.RequireAuthenticatedUser();               // certificato client valido
        policy.AddRequirements(new ApiKeyRequirement());  // + X-Api-Key valida
    });
    // [Authorize] senza policy applica comunque "entrambi".
    options.DefaultPolicy = options.GetPolicy("CertAndApiKey")!;
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
