using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using api_test_auth_certificate.Auth;
using Microsoft.AspNetCore.Authentication.Certificate;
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
builder.Services.AddAuthorization();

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
