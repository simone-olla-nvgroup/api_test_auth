using Microsoft.AspNetCore.Mvc;

namespace api_test_auth_client.Controllers;

[ApiController]
public class GatewayController : ControllerBase
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;
    private readonly ILogger<GatewayController> _logger;

    public GatewayController(
        IHttpClientFactory factory, IConfiguration config, ILogger<GatewayController> logger)
    {
        _http = factory.CreateClient("downstream");
        _config = config;
        _logger = logger;
    }

    // Chiama api_test_auth_1 (API key) SENZA inviare la chiave -> atteso 401.
    [HttpGet("apikey")]
    public Task<IActionResult> ApiKey() =>
        CallWithoutAuth("ApiKey", _config["DownstreamApis:ApiKey"]);

    // Chiama api_test_auth_certificate (mTLS) SENZA certificato -> handshake rifiutato.
    [HttpGet("certificate")]
    public Task<IActionResult> Certificate() =>
        CallWithoutAuth("Certificate", _config["DownstreamApis:Certificate"]);

    // Chiama api_test_auth_both SENZA certificato ne' chiave -> handshake rifiutato.
    [HttpGet("both")]
    public Task<IActionResult> Both() =>
        CallWithoutAuth("Both", _config["DownstreamApis:Both"]);

    private async Task<IActionResult> CallWithoutAuth(string target, string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return Problem($"DownstreamApis:{target} non configurato.", statusCode: 500);
        }

        var url = $"{baseUrl.TrimEnd('/')}/weatherforecast";

        try
        {
            // Nessun header X-Api-Key, nessun certificato client: chiamata "ignorando l'auth".
            using var resp = await _http.GetAsync(url);
            var body = await resp.Content.ReadAsStringAsync();

            return Ok(new GatewayResult(
                Target: target,
                DownstreamUrl: url,
                CredentialsSent: false,
                StatusCode: (int)resp.StatusCode,
                Success: resp.IsSuccessStatusCode,
                Body: Truncate(body),
                Error: null));
        }
        catch (Exception ex)
        {
            // Tipico per le downstream mTLS: l'handshake TLS viene rifiutato (manca il cert client).
            _logger.LogInformation(ex, "Chiamata a {Target} fallita senza credenziali.", target);

            return Ok(new GatewayResult(
                Target: target,
                DownstreamUrl: url,
                CredentialsSent: false,
                StatusCode: null,
                Success: false,
                Body: null,
                Error: ex.GetBaseException().Message));
        }
    }

    private static string? Truncate(string? s) =>
        string.IsNullOrEmpty(s) ? s : (s.Length <= 500 ? s : s[..500] + "…");

    private sealed record GatewayResult(
        string Target,
        string DownstreamUrl,
        bool CredentialsSent,
        int? StatusCode,
        bool Success,
        string? Body,
        string? Error);
}
