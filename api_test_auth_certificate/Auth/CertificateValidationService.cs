using System.Security.Cryptography.X509Certificates;

namespace api_test_auth_certificate.Auth;

public interface ICertificateValidationService
{
    bool ValidateCertificate(X509Certificate2 clientCertificate);
}

public sealed class CertificateValidationService : ICertificateValidationService
{
    private readonly HashSet<string> _allowed;

    public CertificateValidationService(IConfiguration config) =>
        _allowed = config.GetSection("ClientCertificates:AllowedThumbprints")
                         .Get<string[]>()?.ToHashSet(StringComparer.OrdinalIgnoreCase)
                   ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public bool ValidateCertificate(X509Certificate2 cert) => _allowed.Contains(cert.Thumbprint);
}
