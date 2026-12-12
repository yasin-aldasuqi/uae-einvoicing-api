# UAE E-Invoicing API (PINT AE)

![CI](https://github.com/yasin-aldasuqi/uae-einvoicing-api/actions/workflows/ci.yml/badge.svg)

An ASP.NET Core (.NET 10) REST API that validates invoice data against UAE e-invoicing rules and generates **PINT AE** XML invoices and credit notes (UBL 2.1), the format used by the UAE's Peppol-based e-invoicing framework.

The UAE Ministry of Finance is rolling out mandatory B2B and B2G e-invoicing in phases from 2027 (a voluntary pilot opened in July 2026). Invoices are exchanged as structured PINT AE XML through Accredited Service Providers (ASPs) over the Peppol network. This project covers the part every business system needs before that step: turning its invoice data into a correct, validated PINT AE document.

> **Scope.** This is a portfolio project. It implements the document structure and a practical subset of the PINT AE business rules. It is not an Accredited Service Provider, does not run the official Schematron, and does not transmit invoices over Peppol.

## Features

- **PINT AE XML generation**: `Invoice` (type 380) and `CreditNote` (type 381) with the mandatory header fields: `CustomizationID` (`urn:peppol:pint:billing-1@ae-1`), `ProfileID`, `ProfileExecutionID` (transaction-type flags), `UUID`, issue date, currency, seller and buyer, tax total, monetary totals and lines.
- **UAE parties**: TRN in `PartyTaxScheme`, Peppol endpoint with scheme `0235` (10-digit TIN), emirate as `CountrySubentity`.
- **VAT engine**: standard rate (S, 5%), zero rated (Z), exempt (E) and out of scope (O), with a VAT breakdown per category, line discounts, and 2-decimal rounding half away from zero.
- **Validation with rule codes**: TRN format, distinct seller and buyer, the seven emirates, UN/ECE unit codes, quantities, discounts, exemption reasons, due dates, and credit-note references. Errors come back as `{ rule, field, message }`.
- **No duplicate invoices**: an invoice number can be issued only once per seller TRN, so a retried request returns `409 Conflict` instead of a second invoice.
- **Demo page** at `/` to edit the JSON, validate it and see the generated XML.
- **Automated tests** (xUnit + `WebApplicationFactory`) and a GitHub Actions CI pipeline.

## Endpoints

| Method | Path | Description |
|---|---|---|
| GET | `/api/invoices/sample` | A sample invoice request |
| POST | `/api/invoices/validate` | Validate a request and return the calculated totals |
| POST | `/api/invoices/xml` | Validate and return the PINT AE XML |
| POST | `/api/invoices` | Issue an invoice (rejects duplicate numbers per seller) |
| GET | `/api/invoices/{uuid}` | Get an issued invoice |
| GET | `/api/invoices/{uuid}/xml` | Download the issued invoice as XML |
| GET | `/health` | Health check |

## Example

```http
POST /api/invoices/xml
Content-Type: application/json

{
  "number": "INV-2027-0001",
  "issueDate": "2027-01-15",
  "dueDate": "2027-02-14",
  "seller": { "name": "Desert Code Solutions LLC", "trn": "100123456700003",
              "address": { "street": "Sheikh Zayed Road", "city": "Dubai", "emirate": "Dubai" } },
  "buyer":  { "name": "Gulf Retail Trading LLC", "trn": "100987654300003",
              "address": { "street": "Corniche Street", "city": "Abu Dhabi", "emirate": "Abu Dhabi" } },
  "lines": [
    { "description": "Software development services", "quantity": 40, "unitCode": "HUR", "unitPrice": 250 },
    { "description": "Cloud hosting (monthly)", "quantity": 1, "unitCode": "MON", "unitPrice": 1200, "discount": 200 },
    { "description": "Export consulting", "quantity": 5, "unitCode": "HUR", "unitPrice": 300, "vatCategory": "Z" }
  ]
}
```

Result: AED 12,500.00 net, AED 550.00 VAT (5% on the AED 11,000.00 standard-rated amount), AED 13,050.00 payable, returned as a PINT AE XML invoice. The parties and TRNs are made up.

## Run locally

```bash
dotnet run --project src/UaeEInvoice.Api
# open http://localhost:5000 (or the port shown in the console)

dotnet test tests/UaeEInvoice.Tests
```

## Tech

ASP.NET Core Minimal APIs (.NET 10) · System.Xml.Linq · System.Text.Json · xUnit · Microsoft.AspNetCore.Mvc.Testing · GitHub Actions

## References

- [PINT AE Billing specification (OpenPeppol)](https://docs.peppol.eu/poac/ae/pint-ae/bis/)
- [PINT AE invoice syntax](https://docs.peppol.eu/poac/ae/pint-ae/trn-invoice/)

Built by [Yaseen Aldasuqi](https://yasin-aldasuqi.github.io/portfolio/).
