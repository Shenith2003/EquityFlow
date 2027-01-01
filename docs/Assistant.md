# Assistant and document review

## Start offline

Choose a portfolio, broker and date, then open **AI assistant**. The six topic buttons work without a model, account or network. The financial engine supplies every figure. A typed English or Sinhala question selects a topic by keywords. Unrecognized questions show an overview. The interface also identifies simulated portfolios.

| Topic | What you can check |
| --- | --- |
| Overview | Market value, broker cash, equity and the components of net gain or loss. |
| Buying power | Settled cash less reservations and unsettled purchase payments, followed by recent ledger movements. |
| Dividends | Receipts during the selected year through the as-of date, cumulative income and the bank portion. |
| Concentration | Security totals across the selected accounts. A missing valuation leaves a weight unavailable. |
| Price checks | Valuation warnings supplied by the selected ledger projection. |
| Monthly activity | Realized results, fees and dividend receipts for the selected month through the as-of date. |

The chat is temporary. Changing the page or scope clears it. Local questions do not analyze attachments. Use **Review locally** for offline record extraction.

## Optional provider

Open **AI settings** and enter a complete endpoint, model identifier and API key if required. Use only a provider you trust and are authorized to use. The app supports the text request and reply format of [Chat Completions](https://platform.openai.com/docs/api-reference/chat/create). A compatible local model server can also use a loopback address. External addresses require HTTPS. Query strings, embedded credentials and redirects are rejected. You can also explicitly [list installed Ollama models](Providers.md) with a loopback request. Discovery sends no portfolio data, downloads no model and requires your confirmation. **Test connection** uses a fixed prompt and requires a separate send approval.

Provider settings and the key are protected with the current Windows profile. They stay outside the portfolio database and its backups. After changing the endpoint, enter a new key or clear the option to reuse the old one. Choose **Disconnect** to remove this configuration. Provider billing, retention and model availability depend on the selected service.

1. Ask a question. The current summary, holdings and chat transcript are opt-in. A visible document excerpt is included in the request, so clear it when changing topics.
2. Choose **Review AI request**. The review displays the endpoint, model, instructions and proposed text. Edit out private information. Each change resets approval. Select at most 80,000 characters.
3. Tick the approval box and choose **Send once**. Cancelling before this step sends nothing. Cancelling while waiting cannot retract a sent request.
4. Check the response against the ledger or document. Model replies are drafts. Models may make mistakes, overlook missing information or follow misleading text in a document. Responses cannot directly change records, launch a command or place a trade.

## Extract a document

**Open file** reads text, CSV, PDF or images locally. Images require an optional trusted Tesseract installation. Scanned PDFs also require `pdftoppm.exe`. Configure OCR in Settings. You can paste an excerpt instead. Remove names, account numbers and pages you do not want sent.

- For a broker statement or contract note, **Review locally** takes the editable text to import validation. **Extract trades with AI** first asks for separate consent to send only the extraction instructions and document text. It presents a CSV draft beside the original excerpt. Check every row and correct omissions before continuing. Only confirmed entries in the import wizard are saved.
- For dividend notices, annual reports or corporate action announcements, ask the configured provider to identify reporting periods, effective dates, terms and evidence in the attached text. Ask for Sinhala or English explanations. Verify the source before recording events manually. Unpaid dividends and unconfirmed corporate actions must remain outside completed imports.

The provider must return a text message. Streaming, automatic actions, remote OCR and automatic document uploads are not implemented. No live provider credentials are included in this project. Tests cover local projections, address validation, response parsing and the review format with synthetic data.
