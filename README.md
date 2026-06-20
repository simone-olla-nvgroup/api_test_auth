# api_test_auth

Soluzione di esempio con **tre API minimali identiche nella superficie** (stesso endpoint
`GET /weatherforecast`, template ASP.NET Core Web API basato su controller, .NET 10), ognuna
con un **meccanismo di autenticazione diverso**, più un quarto progetto **gateway**
(`api_test_auth_client`) che le chiama *senza* credenziali per dimostrarne il blocco.

| Progetto | Autenticazione | Porta locale (http/https) | Porta Docker (host) |
|---|---|---|---|
| `api_test_auth_1` | **API key** (header `X-Api-Key`) | 5274 / 7208 | `http://localhost:5274` |
| `api_test_auth_certificate` | **Certificato client (mTLS)** | 5302 / 7302 | `https://localhost:7302` |
| `api_test_auth_both` | **Certificato client + API key** | 5303 / 7303 | `https://localhost:7303` |
| `api_test_auth_client` | **Nessuna** (gateway verso le altre 3, senza credenziali) | 5304 / 7304 | `http://localhost:5304` |

---

## Prerequisiti

- [.NET SDK 10.0](https://dotnet.microsoft.com/download) (testato con 10.0.301)
- (opzionale) [Docker Desktop](https://www.docker.com/) con Docker Compose v2 — per eseguire i tre progetti insieme in container

---

## Autenticazione: come funziona

### 1. API key — `api_test_auth_1`
Custom `AuthenticationHandler` (`Auth/ApiKeyAuthenticationHandler.cs`) che confronta a tempo
costante l'header `X-Api-Key` con il valore in `appsettings.json`:

```json
"ApiKey": "dev-super-secret-key-change-me"
```
Header mancante o errato ⇒ **401 Unauthorized**.

### 2. Certificato client (mTLS) — `api_test_auth_certificate`
Pacchetto `Microsoft.AspNetCore.Authentication.Certificate`. Kestrel richiede il certificato
durante l'handshake TLS (`ClientCertificateMode.RequireCertificate` + `AllowAnyClientCertificate()`);
la fiducia effettiva è data dall'**allow-list di thumbprint** validata nell'handler
(`Auth/CertificateValidationService.cs`):

```json
"ClientCertificates": {
  "AllowedThumbprints": [ "39608938A245962576143ED48741E038B632D878" ]
}
```
Nessun certificato ⇒ handshake rifiutato. Certificato non in allow-list ⇒ **403 Forbidden**.

### 3. Certificato + API key — `api_test_auth_both`
Lo schema certificato a livello TLS **più** l'API key come requisito di autorizzazione
(`Auth/ApiKeyRequirement.cs`) in una policy `CertAndApiKey` impostata come `DefaultPolicy`.
Servono **entrambi**: manca il certificato ⇒ handshake rifiutato; manca/errata la key ⇒ **403**.

### 4. Gateway senza credenziali — `api_test_auth_client`
Espone tre endpoint **aperti** (nessuna autenticazione), ciascuno dei quali chiama una delle
API protette **senza inviare credenziali** (`Controllers/GatewayController.cs`). Serve a
dimostrare il blocco: la risposta del gateway riporta l'esito della chiamata downstream.

| Endpoint gateway | Chiama | Esito atteso downstream |
|---|---|---|
| `GET /apikey` | `api_test_auth_1` (senza `X-Api-Key`) | **401** |
| `GET /certificate` | `api_test_auth_certificate` (senza cert) | handshake rifiutato |
| `GET /both` | `api_test_auth_both` (senza cert né key) | handshake rifiutato |

Il gateway risponde sempre **200** con un payload diagnostico, es.:
```json
{ "target": "ApiKey", "downstreamUrl": "...", "credentialsSent": false,
  "statusCode": 401, "success": false, "body": "", "error": null }
```
Gli URL delle API downstream sono in `appsettings.json` sotto `DownstreamApis` (sovrascrivibili
con le env `DownstreamApis__ApiKey`, `DownstreamApis__Certificate`, `DownstreamApis__Both`).
In DEV il gateway accetta il certificato server self-signed delle downstream HTTPS.

---

## Certificati (setup una tantum)

### Certificato client (per i progetti `certificate` e `both`)
Genera un certificato self-signed con EKU *Client Authentication* e prendine il thumbprint:

```powershell
$c = New-SelfSignedCertificate -Subject "CN=dev-client" `
  -CertStoreLocation Cert:\CurrentUser\My -KeyExportPolicy Exportable `
  -KeyUsage DigitalSignature -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.2")
$c.Thumbprint                                   # <-- incollalo in AllowedThumbprints
Export-PfxCertificate -Cert $c -FilePath client.pfx `
  -Password (ConvertTo-SecureString "devpass" -Force -AsPlainText)
```

> Inserisci il thumbprint ottenuto in `AllowedThumbprints` dentro gli `appsettings.json` di
> `api_test_auth_certificate` e `api_test_auth_both`. Il certificato attualmente configurato ha
> thumbprint `39608938A245962576143ED48741E038B632D878`.

### Certificato server HTTPS (solo per Docker)
I container con certificato espongono HTTPS e hanno bisogno di un cert server:

```powershell
dotnet dev-certs https -ep ./certs/aspnetcore.pfx -p devpass
```

---

## Esecuzione locale (senza Docker)

Ogni progetto si avvia separatamente. I due con certificato usano il profilo **https**:

```powershell
# 1) API key (HTTP)
dotnet run --project api_test_auth_1 --launch-profile http
#    -> http://localhost:5274

# 2) Certificato (HTTPS / mTLS)
dotnet run --project api_test_auth_certificate --launch-profile https
#    -> https://localhost:7302

# 3) Certificato + API key (HTTPS / mTLS)
dotnet run --project api_test_auth_both --launch-profile https
#    -> https://localhost:7303

# 4) Gateway senza credenziali (HTTP)
dotnet run --project api_test_auth_client --launch-profile http
#    -> http://localhost:5304
```

> I progetti con certificato vanno eseguiti via Kestrel (`dotnet run`), **non** IIS Express,
> altrimenti la configurazione `ConfigureHttpsDefaults` viene ignorata.
>
> Il gateway (`api_test_auth_client`) usa di default gli URL `localhost:5274/7302/7303`: perché
> i suoi endpoint restituiscano qualcosa di sensato, le tre API devono essere in esecuzione.

---

## Esecuzione con Docker (tutti e tre insieme)

```powershell
# una tantum: cert server (vedi sopra)
dotnet dev-certs https -ep ./certs/aspnetcore.pfx -p devpass

# build + avvio dei tre servizi
docker compose up --build

# stop e rimozione
docker compose down
```

Mappatura porte: `api-apikey` → 5274, `api-certificate` → 7302, `api-both` → 7303,
`api-client` → 5304. In Docker il gateway raggiunge le downstream tramite i service name
della rete compose (`http://api-apikey:8080`, `https://api-certificate:8443`,
`https://api-both:8443`), già configurati nel `docker-compose.yml`.
La password del cert server è configurabile con la variabile d'ambiente `HTTPS_CERT_PASSWORD`
(default `devpass`).

---

## Test degli endpoint

### API key (`curl`, HTTP)
```bash
curl -i http://localhost:5274/weatherforecast                                                  # 401
curl -i -H "X-Api-Key: dev-super-secret-key-change-me" http://localhost:5274/weatherforecast   # 200
```

### Certificato / Both (`curl`, HTTPS con cert client)
`curl` con backend OpenSSL usa certificato e chiave in formato PEM. Convertili dal `.pfx`:

```bash
openssl pkcs12 -in client.pfx -clcerts -nokeys  -out client.crt -passin pass:devpass
openssl pkcs12 -in client.pfx -nocerts  -nodes  -out client.key -passin pass:devpass
```

```bash
# certificate (-k: ignora il cert server self-signed)
curl -i -k --cert client.crt --key client.key https://localhost:7302/weatherforecast          # 200
curl -i -k https://localhost:7302/weatherforecast                                              # handshake rifiutato

# both
curl -i -k --cert client.crt --key client.key \
  -H "X-Api-Key: dev-super-secret-key-change-me" https://localhost:7303/weatherforecast        # 200
curl -i -k --cert client.crt --key client.key https://localhost:7303/weatherforecast           # 403 (manca key)
```

### Certificato / Both (PowerShell)
Su Windows PowerShell il certificato client si carica dallo store. Nota: il callback di bypass
del cert server **deve** essere un delegato compilato (uno script block PowerShell fallisce sul
thread TLS perché privo di runspace):

```powershell
Add-Type -AssemblyName System.Net.Http
Add-Type @"
using System; using System.Net; using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
public static class SslBypass {
    public static void Enable() {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        ServicePointManager.ServerCertificateValidationCallback =
            delegate(object s, X509Certificate c, X509Chain ch, SslPolicyErrors e) { return true; };
    }
}
"@
[SslBypass]::Enable()

$cert = Get-Item "Cert:\CurrentUser\My\39608938A245962576143ED48741E038B632D878"
$h = New-Object System.Net.Http.HttpClientHandler
$h.ClientCertificateOptions = [System.Net.Http.ClientCertificateOption]::Manual
[void]$h.ClientCertificates.Add($cert)
$cli = New-Object System.Net.Http.HttpClient($h)
$cli.DefaultRequestHeaders.Add("X-Api-Key", "dev-super-secret-key-change-me")  # solo per 'both'

$cli.GetAsync("https://localhost:7302/weatherforecast").Result.StatusCode      # OK
```

### Gateway senza credenziali (`curl`, HTTP)
Nessuna credenziale lato chiamante: il gateway chiama le downstream e riporta l'esito.
```bash
curl -s http://localhost:5304/apikey       # downstream 401
curl -s http://localhost:5304/certificate  # handshake rifiutato (error nel payload)
curl -s http://localhost:5304/both         # handshake rifiutato (error nel payload)
```

---

## Comportamento atteso (riepilogo)

| Scenario | api_test_auth_1 | api_test_auth_certificate | api_test_auth_both |
|---|---|---|---|
| Nessuna credenziale | 401 | handshake rifiutato | handshake rifiutato |
| Solo API key valida | **200** | handshake rifiutato | handshake rifiutato (manca cert) |
| Solo certificato valido | n/d | **200** | 403 (manca key) |
| Certificato non in allow-list | n/d | 403 | 403 |
| Certificato + API key validi | n/d | n/d | **200** |

> Nota: l'autenticazione tramite certificato fallita restituisce **403** (non 401): l'handshake
> TLS è già concluso quando l'auth handler viene eseguito.

---

## Note di sicurezza

I valori in `appsettings.json` (API key, password dei `.pfx`, certificati self-signed) sono
**solo per sviluppo/test**. In produzione usa user-secrets, variabili d'ambiente o un secret
store (es. Azure Key Vault), certificati emessi da una CA attendibile e abilita il controllo di
revoca (`RevocationMode`).
