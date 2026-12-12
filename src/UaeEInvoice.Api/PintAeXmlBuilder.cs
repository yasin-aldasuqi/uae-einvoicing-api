using System.Globalization;
using System.Xml.Linq;

namespace UaeEInvoice.Api;

/// <summary>
/// Builds a UBL 2.1 Invoice or CreditNote that follows the structure of the
/// PINT AE Billing specification (Peppol International Invoice, UAE).
/// </summary>
public static class PintAeXmlBuilder
{
    public const string CustomizationId = "urn:peppol:pint:billing-1@ae-1";
    public const string ProfileId = "urn:peppol:bis:billing";

    /// <summary>Eight transaction-type flags; all zero means a standard tax invoice.</summary>
    public const string StandardTransactionFlags = "00000000";

    public static readonly XNamespace InvoiceNs = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    public static readonly XNamespace CreditNoteNs = "urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2";
    public static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    public static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";

    public static XDocument Build(InvoiceRequest r, InvoiceTotals totals)
    {
        var isCredit = r.Kind == DocumentKind.CreditNote;
        var root = isCredit ? CreditNoteNs + "CreditNote" : InvoiceNs + "Invoice";
        var currency = r.Currency;
        var uuid = (r.Uuid ?? Guid.NewGuid()).ToString();

        var doc = new XElement(root,
            new XAttribute(XNamespace.Xmlns + "cac", Cac),
            new XAttribute(XNamespace.Xmlns + "cbc", Cbc),
            E("CustomizationID", CustomizationId),
            E("ProfileID", ProfileId),
            E("ProfileExecutionID", StandardTransactionFlags),
            E("ID", r.Number),
            E("UUID", uuid),
            E("IssueDate", Date(r.IssueDate)),
            r.DueDate is { } due && !isCredit ? E("DueDate", Date(due)) : null,
            E(isCredit ? "CreditNoteTypeCode" : "InvoiceTypeCode", isCredit ? "381" : "380"),
            isCredit && !string.IsNullOrWhiteSpace(r.CreditReason) ? E("Note", r.CreditReason!) : null,
            E("DocumentCurrencyCode", currency),
            string.IsNullOrWhiteSpace(r.BuyerReference) ? null : E("BuyerReference", r.BuyerReference!),
            isCredit
                ? new XElement(Cac + "BillingReference",
                    new XElement(Cac + "InvoiceDocumentReference",
                        E("ID", r.PrecedingInvoiceNumber!),
                        r.PrecedingInvoiceDate is { } pd ? E("IssueDate", Date(pd)) : null))
                : null,
            PartyElement("AccountingSupplierParty", r.Seller),
            PartyElement("AccountingCustomerParty", r.Buyer),
            !isCredit && r.DueDate is { } dd
                ? new XElement(Cac + "PaymentTerms", E("Note", $"Payment due by {Date(dd)}"))
                : null,
            TaxTotal(totals, currency),
            new XElement(Cac + "LegalMonetaryTotal",
                Amount("LineExtensionAmount", totals.LineExtensionAmount, currency),
                Amount("TaxExclusiveAmount", totals.TaxExclusiveAmount, currency),
                Amount("TaxInclusiveAmount", totals.TaxInclusiveAmount, currency),
                Amount("PayableAmount", totals.PayableAmount, currency)),
            totals.Lines.Select(l => LineElement(l, currency, isCredit)));

        return new XDocument(new XDeclaration("1.0", "UTF-8", null), doc);
    }

    private static XElement PartyElement(string name, Party p) =>
        new(Cac + name,
            new XElement(Cac + "Party",
                new XElement(Cbc + "EndpointID", new XAttribute("schemeID", "0235"), Tin(p.Trn)),
                new XElement(Cac + "PostalAddress",
                    E("StreetName", p.Address.Street),
                    E("CityName", p.Address.City),
                    E("CountrySubentity", p.Address.Emirate),
                    new XElement(Cac + "Country", E("IdentificationCode", p.Address.CountryCode))),
                new XElement(Cac + "PartyTaxScheme",
                    E("CompanyID", p.Trn),
                    new XElement(Cac + "TaxScheme", E("ID", "VAT"))),
                new XElement(Cac + "PartyLegalEntity",
                    E("RegistrationName", p.Name)),
                string.IsNullOrWhiteSpace(p.Email)
                    ? null
                    : new XElement(Cac + "Contact", E("ElectronicMail", p.Email!))));

    private static XElement TaxTotal(InvoiceTotals t, string currency) =>
        new(Cac + "TaxTotal",
            Amount("TaxAmount", t.TaxAmount, currency),
            t.Vat.Select(v => new XElement(Cac + "TaxSubtotal",
                Amount("TaxableAmount", v.TaxableAmount, currency),
                Amount("TaxAmount", v.TaxAmount, currency),
                TaxCategory("TaxCategory", v.Category, v.Rate, v.ExemptionReason))));

    private static XElement LineElement(CalculatedLine l, string currency, bool isCredit)
    {
        var s = l.Source;
        return new XElement(Cac + (isCredit ? "CreditNoteLine" : "InvoiceLine"),
            E("ID", l.Id.ToString(CultureInfo.InvariantCulture)),
            new XElement(Cbc + (isCredit ? "CreditedQuantity" : "InvoicedQuantity"),
                new XAttribute("unitCode", s.UnitCode), Num(s.Quantity)),
            Amount("LineExtensionAmount", l.NetAmount, currency),
            s.Discount > 0
                ? new XElement(Cac + "AllowanceCharge",
                    E("ChargeIndicator", "false"),
                    E("AllowanceChargeReason", "Discount"),
                    Amount("Amount", s.Discount, currency))
                : null,
            new XElement(Cac + "Item",
                E("Name", s.Description),
                TaxCategory("ClassifiedTaxCategory", s.VatCategory, l.VatRate, null)),
            new XElement(Cac + "Price",
                Amount("PriceAmount", s.UnitPrice, currency)));
    }

    private static XElement TaxCategory(string name, VatCategory category, decimal rate, string? reason) =>
        new(Cac + name,
            E("ID", category.ToString()),
            E("Percent", Num(rate)),
            category is VatCategory.E or VatCategory.O && !string.IsNullOrWhiteSpace(reason)
                ? E("TaxExemptionReason", reason!)
                : null,
            new XElement(Cac + "TaxScheme", E("ID", "VAT")));

    /// <summary>The Peppol endpoint for the UAE (scheme 0235) uses the 10-digit TIN, the first 10 digits of the TRN.</summary>
    public static string Tin(string trn) => trn.Length >= 10 ? trn[..10] : trn;

    private static XElement E(string name, string value) => new(Cbc + name, value);

    private static XElement Amount(string name, decimal value, string currency) =>
        new(Cbc + name, new XAttribute("currencyID", currency), Money(value));

    private static string Money(decimal v) => InvoiceCalculator.Round(v).ToString("0.00", CultureInfo.InvariantCulture);

    private static string Num(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Date(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
