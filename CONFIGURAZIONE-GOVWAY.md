# Configurare le 3 API su GovWay (erogazioni con auth sul connettore)

Questa guida spiega come pubblicare su **GovWay** le tre API di test (`api_test_auth_1`,
`api_test_auth_certificate`, `api_test_auth_both`) in modo che **sia GovWay a chiamarle**,
fornendo lui le credenziali richieste da ciascun backend. Il client (il tuo gateway, o un
comune onboardato) chiama GovWay **senza** conoscere le credenziali del backend.

> Ambiente di riferimento: `https://govway.omegadev.it`, soggetto **`NVGroup`**, profilo
> **`APIGateway`** (lo stesso usato dal servizio di onboarding).

---

## 1. Architettura

```
            (auth in INGRESSO)                 (auth in USCITA, sul connettore)
 Client  ───────────────────────►  GovWay  ──────────────────────────────────►  Backend API
 (gateway / comune)   Controllo      (NVGroup)     X-Api-Key / mTLS / entrambi
                       Accessi
```

GovWay gestisce **due livelli di autenticazione indipendenti**:

1. **In ingresso** (`Controllo Accessi` dell'erogazione): come il *client* si autentica verso
   GovWay (api-key, https/mTLS, oppure nessuna per i test).
2. **In uscita** (`Connettore` dell'erogazione): come *GovWay* si autentica verso il *backend*.
   È qui che mettiamo le credenziali specifiche di ognuna delle 3 API.

I due livelli **non** devono coincidere: il client può chiamare GovWay in api-key e GovWay
chiamare il backend in mTLS, ecc.

---

## 2. ⚠️ Prerequisito decisivo: raggiungibilità del backend

GovWay (`govway.omegadev.it`) è **remoto**: **non può raggiungere `localhost`**. Gli URL
`http://localhost:5274`, `https://localhost:7302`, `https://localhost:7303` del README valgono
solo per test locali del gateway .NET.

Perché GovWay possa invocare le 3 API, il **connettore deve puntare a un URL raggiungibile dal
server GovWay**. Scegli una di queste opzioni:

- **Deploy** delle 3 API su un host raggiungibile da GovWay (VM/k8s/dominio pubblico).
- **Stessa rete** di GovWay (se hai accesso all'infrastruttura omegadev).
- **Tunnel per i test** (es. `cloudflared tunnel` o `ngrok http`) che espone i tuoi servizi
  locali su un URL pubblico HTTPS.

Nel resto della guida userò il placeholder **`https://<BACKEND-HOST>`** per l'endpoint
raggiungibile da GovWay. Sostituiscilo con l'URL reale.

> I backend mTLS (`certificate`, `both`) espongono HTTPS con **certificato server self-signed**
> (`dotnet dev-certs`). GovWay dovrà fidarsene (import nel truststore del connettore) **oppure**
> disabilitare la verifica del certificato server (solo test — vedi §5).

---

## 3. Mappa: API → erogazione → autenticazione

| API backend | Path erogazione su GovWay | Auth in USCITA (connettore → backend) | Materiale necessario |
|---|---|---|---|
| `api_test_auth_1` | `/govway/NVGroup/WeatherApiKey/v1/...` | Header **`X-Api-Key`** | valore api-key |
| `api_test_auth_certificate` | `/govway/NVGroup/WeatherCert/v1/...` | **mTLS** (cert client) | `client.pfx` + password |
| `api_test_auth_both` | `/govway/NVGroup/WeatherBoth/v1/...` | **mTLS + header `X-Api-Key`** | `client.pfx` + api-key |

(I nomi `WeatherApiKey/WeatherCert/WeatherBoth` sono a tua scelta: diventano il segmento di path.)

### Credenziali (dal README del progetto)
- **API key**: header `X-Api-Key: dev-super-secret-key-change-me`
- **Certificato client**: `client.pfx`, password `devpass`, thumbprint
  `39608938A245962576143ED48741E038B632D878`

> **Punto chiave sull'mTLS**: i backend `certificate`/`both` validano il certificato client per
> **thumbprint** (allow-list `AllowedThumbprints`). Quindi GovWay deve presentare **proprio**
> `client.pfx` (il cui thumbprint è già in allow-list). In alternativa genera un cert nuovo per
> GovWay e aggiungi il suo thumbprint a `AllowedThumbprints` dei due backend.

---

## 4. Passi comuni (per ognuna delle 3 API)

In `govwayConsole` (`https://govway.omegadev.it/govwayConsole`):

### 4.1 Registra l'API
**Registro → API → Aggiungi** (o lo step "API" del wizard di erogazione):
- **Profilo**: API Gateway · **Soggetto erogatore**: `NVGroup`
- **Nome / Versione**: es. `WeatherApiKey` / `1`
- **Interfaccia**: carica un OpenAPI. Le 3 API hanno la stessa superficie (`GET /weatherforecast`);
  puoi esportarlo dall'app .NET (endpoint `/openapi/v1.json`) o usare questo minimale:

```yaml
openapi: 3.0.3
info: { title: WeatherForecast, version: "1" }
paths:
  /weatherforecast:
    get:
      operationId: getWeatherForecast
      responses:
        "200": { description: OK }
```

### 4.2 Crea l'Erogazione
**Erogazioni → Aggiungi** → seleziona l'API appena registrata. Definisci il **Connettore**
(passo §4.3) e poi il **Controllo Accessi** in ingresso (§6).

### 4.3 Connettore verso il backend
Nel connettore imposta:
- **Endpoint**: `https://<BACKEND-HOST>` (la base; GovWay accoda il path dell'operazione
  `/weatherforecast`). Per l'API key è `http(s)://<BACKEND-HOST>`.
- L'**autenticazione in uscita** specifica per ogni API → §5.

---

## 5. Configurazione dell'auth in uscita, per API

### API 1 — `api_test_auth_1` (header X-Api-Key)

Il backend vuole l'header `X-Api-Key`. Lo si inietta con una **Trasformazione di richiesta**.

1. Connettore: tipo `http`/`https`, endpoint `https://<BACKEND-HOST>`.
2. Erogazione → **Trasformazioni** → nuova regola → **Richiesta** → **Header**:
   - azione **set** (aggiungi/sostituisci), nome `X-Api-Key`,
     valore `dev-super-secret-key-change-me`.
3. (HTTPS self-signed) se il backend è in HTTPS, vedi nota truststore in fondo a §5.

Risultato: GovWay inoltra `GET https://<BACKEND-HOST>/weatherforecast` con l'header `X-Api-Key`.

### API 2 — `api_test_auth_certificate` (mTLS)

Il backend richiede il **certificato client** nell'handshake TLS. Si configura
l'**autenticazione HTTPS del connettore** con il keystore client.

1. Connettore: tipo **`https`**, endpoint `https://<BACKEND-HOST>`.
2. Abilita **Autenticazione https → Client** e configura il **keystore**:
   - **Tipo**: `PKCS12`
   - **File**: carica `client.pfx` (o path sul server GovWay)
   - **Password keystore**: `devpass` · **Password chiave**: `devpass`
   - **Alias**: l'alias della chiave nel pfx (vedi comando sotto)
3. **Autenticazione https → Server** (verifica del cert del backend):
   - in produzione: importa la CA/cert del backend nel **truststore**;
   - in test (cert server self-signed): disabilita la verifica / hostname verification.

Per scoprire l'alias dentro `client.pfx`:
```bash
openssl pkcs12 -in client.pfx -nokeys -info -passin pass:devpass 2>/dev/null | grep -i friendlyName
# in alternativa:  keytool -list -v -keystore client.pfx -storetype PKCS12 -storepass devpass
```

### API 3 — `api_test_auth_both` (mTLS + X-Api-Key)

Combina i due: keystore client sul connettore (come API 2) **e** header `X-Api-Key` via
trasformazione (come API 1).

1. Connettore `https` + **Autenticazione https → Client** con `client.pfx` (§ API 2).
2. **Trasformazioni → Richiesta → Header**: `X-Api-Key = dev-super-secret-key-change-me` (§ API 1).
3. Truststore server come sopra.

> **Truststore (HTTPS self-signed) — vale per API 2 e 3.** I backend usano un cert server
> `dotnet dev-certs` non attendibile. Per i test: nel connettore https disabilita la verifica del
> certificato server e dell'hostname. Per la produzione: importa il certificato/CA del backend
> nel truststore del connettore e tieni la verifica attiva.

---

## 6. Controllo Accessi in ingresso (client → GovWay)

Indipendente dall'auth in uscita. Per ogni erogazione, in **Configurazione → Controllo Accessi**:

- **Per i test**: puoi lasciarlo **disabilitato** (accesso anonimo) — comodo per verificare
  subito il giro verso il backend.
- **Consigliato**: proteggi anche l'ingresso, es. **api-key** con un applicativo dedicato
  autorizzato (stesso schema usato per la management API: `Autenticazione Trasporto = api-key`,
  `Autorizzazione` puntuale per applicativo). Ricorda che con "Nomi Standard OAS3" attivo l'header
  atteso è **`X-API-KEY`**.

> Se queste 3 API diventano erogazioni "di servizio" sottoscrivibili dai comuni, l'autorizzazione
> in ingresso è proprio quella che il tuo servizio di onboarding configura via API
> (`.../controllo-accessi/autorizzazione/applicativi`).

---

## 7. Verifica (curl verso GovWay)

Dopo aver pubblicato le erogazioni, il client chiama **GovWay** (non i backend) e **non** invia
le credenziali del backend: le mette GovWay.

```bash
# Se il Controllo Accessi in ingresso è disabilitato (test):
curl -i "https://govway.omegadev.it/govway/NVGroup/WeatherApiKey/v1/weatherforecast?profilo=APIGateway"
curl -i "https://govway.omegadev.it/govway/NVGroup/WeatherCert/v1/weatherforecast?profilo=APIGateway"
curl -i "https://govway.omegadev.it/govway/NVGroup/WeatherBoth/v1/weatherforecast?profilo=APIGateway"
# Atteso: 200, con il JSON del weatherforecast del backend.

# Se l'ingresso è protetto in api-key:
curl -i -H "X-API-KEY: <chiave-applicativo>" \
  "https://govway.omegadev.it/govway/NVGroup/WeatherApiKey/v1/weatherforecast?profilo=APIGateway"
```

Esito atteso:
- **200** ⇒ GovWay ha aggiunto correttamente le credenziali verso il backend.
- **502 / errore connettore** ⇒ backend non raggiungibile (vedi §2) o handshake mTLS/truststore.
- **401/403 dal backend inoltrato** ⇒ credenziale in uscita errata (api-key sbagliata, alias/keystore
  errato, thumbprint non in allow-list).

---

## 8. Checklist rapida

- [ ] Le 3 API sono deployate su un host **raggiungibile da GovWay** (non localhost) — §2
- [ ] `client.pfx` disponibile + alias noto; thumbprint in `AllowedThumbprints` dei backend — §3/§5
- [ ] API registrate con OpenAPI (`GET /weatherforecast`) — §4.1
- [ ] **WeatherApiKey**: connettore + trasformazione header `X-Api-Key` — §5/API 1
- [ ] **WeatherCert**: connettore https + keystore client `client.pfx` + truststore — §5/API 2
- [ ] **WeatherBoth**: keystore client **+** header `X-Api-Key` — §5/API 3
- [ ] Controllo Accessi in ingresso scelto per ciascuna (anonimo per test / api-key) — §6
- [ ] Verifica curl verso GovWay = 200 — §7

---

## Riferimenti documentazione GovWay

- [Connettori](https://govway.org/documentazione/console/avanzate/connettori/index.html)
- [Autenticazione Https del connettore (keystore client/server)](https://govway.org/documentazione/console/avanzate/connettori/https.html)
- [Keystore e informazioni confidenziali](https://govway.org/documentazione/console/introduzione/info_confidenziali/keystore.html)
- [Registrazione dell'erogazione](https://govway.org/documentazione/console/profiloApiGateway/erogazione.html)
- [Controllo Accessi — Autenticazione del trasporto (ingresso)](https://govway.org/documentazione/console/profiloApiGateway/controlloAccessi/autenticazione.html)
