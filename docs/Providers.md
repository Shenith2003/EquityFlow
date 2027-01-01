# Market files and optional providers

## Work entirely offline

The first run has no configured price service or model. In **CSE market**, use **Price** to enter a dated observation or **Import prices** for CSV and Excel. **Open JSON snapshot** accepts an authorized local UTF-8 file in the same format as the optional feed. It works without an API key or network. JSON files supply market observations and notices only. They cannot create trades or apply a corporate action.

Review the source, requested timestamps, duplicate count and notice links before selecting **Import market data**. The review includes only additions. A closing price already stored under the same symbol and timestamp is retained. Two different rows with the same symbol and time in a single snapshot cause validation to fail so neither can be silently selected. Cancel to discard the preview. Historical quotes are shared across portfolios, including simulations.

The following example demonstrates structure with a synthetic instrument. Keep test prices outside personal books.

```json
{
  "source": "Synthetic data for testing",
  "status": "Delayed",
  "prices": [
    { "code": "TEST", "date": "2024-01-15T14:30:00", "close": 10.12,
      "open": 10.10, "high": 10.20, "low": 10.00, "volume": 30,
      "marketCap": 100000, "name": "Test company", "sector": "Test", "class": "Voting" }
  ],
  "announcements": []
}
```

Use one currency and local exchange time consistently. An explicit UTC or offset timestamp converts to the computer's local time. The device's time zone therefore affects the trading day shown. Feed submissions require a named source and at least one dated positive price. Missing optional numeric fields remain unavailable. The app rejects future dates, inconsistent price ranges, negative volume and negative capitalization. ASPI and S&P SL20 are recognized benchmark names. A notice uses code, title, date, type, HTTPS url and optional summary.

## Check an authorized feed

Only set this up when you have an appropriate market data source. The app has no preconfigured live CSE subscription. **Settings → Price feed** accepts a complete HTTPS URL. HTTP is limited to a loopback adapter on the same computer. A token, when required, belongs in the protected bearer field. A stored token cannot silently follow an edited URL.

1. Choose **Test without saving** to request one snapshot and inspect the additions. This requires a confirmation, sends no holdings or trades and leaves the stored configuration and price history unchanged.
2. Choose **Save** to retain your endpoint separately under your Windows profile. With **Automatic updates** set to Off, only **Refresh** initiates a price update. To clear an existing integration choose **Use offline mode** and save.
3. If enabled, automatic checks require EquityFlow to be open and unlocked. The server request has a 20-second timeout, a 12 MB response limit and no redirects. After failures the retry delay grows from five to ten, twenty, forty and then sixty minutes. Successful refresh resets it. Manual refresh is available during a delay.
4. Online observations are marked cached. Data imported from a file is marked imported. Provider status is descriptive. Always check the source and timestamp before using a price. An error does not remove existing quotes.

## Local and optional external AI

Portfolio summaries, cash explanations, concentration, price checks, monthly activity and dividend questions work in **AI assistant** without a configured model. **Review locally** stages supported statement text for human review. No questions or documents are sent automatically.

For an already installed Ollama model, start your local instance separately. Choose **Settings → AI provider → Find local Ollama models**. Confirm a single query to `http://127.0.0.1:11434/api/tags`. It sends no key or portfolio data. A stopped server and a running server with no models produce different messages. Choosing a model fills the loopback Chat Completions URL and clears the prior key in the form. No model is installed or downloaded. Known remote model entries are filtered, but you should independently verify the service and model run locally and keep cloud features disabled if required.

For a different compatible service, enter its exact model and endpoint. **Test connection** opens the same approval screen as ordinary requests. It uses only fixed test text and the selected provider configuration. Test traffic may incur charges at a paid service. A reply of READY confirms the basic request/response path. A different reply or missing-model response requires review. Testing does not save the candidate configuration. **Disconnect** removes the existing connection and stored key. See [assistant privacy and document review](Assistant.md) before sending any financial information.

## Verification scope

The automated provider suite uses a one-request loopback server, a disposable UTF-8 file and synthetic identifiers. It tests both HTTP clients, precision, response and URL validation, redirect handling, retry timing, model listing, missing-model responses and key-free test prompts. A separate run against a local Ollama executable in an isolated, cloud-disabled environment returned an empty model list and HTTP 404 for a missing synthetic model. No generation, external provider, account or live CSE price source was tested.
