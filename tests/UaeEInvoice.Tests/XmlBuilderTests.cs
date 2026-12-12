using System.Xml.Linq;
using UaeEInvoice.Api;

namespace UaeEInvoice.Tests;

public class XmlBuilderTests
{
    private static readonly XNamespace Cbc = PintAeXmlBuilder.Cbc;
    private static readonly XNamespace Cac = PintAeXmlBuilder.Cac;

    private static XDocument Build(InvoiceRequest r) => PintAeXmlBuilder.Build(r, InvoiceCalculator.Calculate(r));

    [Fact]
    public void Invoice_has_pint_ae_header_fields()
    {
        var uuid = Guid.Parse("6f0c1d3e-7a52-4b8e-9b51-3f2a6c9d1e44");
        var root = Build(SampleData.Invoice() with { Uuid = uuid }).Root!;

        Assert.Equal(PintAeXmlBuilder.InvoiceNs + "Invoice", root.Name);
        Assert.Equal("urn:peppol:pint:billing-1@ae-1", root.Element(Cbc + "CustomizationID")!.Value);
        Assert.StartsWith("urn:peppol:bis:billing", root.Element(Cbc + "ProfileID")!.Value);
        Assert.Equal("00000000", root.Element(Cbc + "ProfileExecutionID")!.Value);
        Assert.Equal("INV-2027-0001", root.Element(Cbc + "ID")!.Value);
        Assert.Equal(uuid.ToString(), root.Element(Cbc + "UUID")!.Value);
        Assert.Equal("2027-01-15", root.Element(Cbc + "IssueDate")!.Value);
        Assert.Equal("380", root.Element(Cbc + "InvoiceTypeCode")!.Value);
        Assert.Equal("AED", root.Element(Cbc + "DocumentCurrencyCode")!.Value);
    }

    [Fact]
    public void Mandatory_elements_appear_in_ubl_order()
    {
        var names = Build(SampleData.Invoice()).Root!.Elements().Select(e => e.Name.LocalName).ToList();
        string[] order =
        {
            "CustomizationID", "ProfileID", "ProfileExecutionID", "ID", "UUID", "IssueDate",
            "InvoiceTypeCode", "DocumentCurrencyCode", "AccountingSupplierParty",
            "AccountingCustomerParty", "TaxTotal", "LegalMonetaryTotal", "InvoiceLine"
        };

        var positions = order.Select(n => names.IndexOf(n)).ToList();
        Assert.DoesNotContain(-1, positions);
        Assert.Equal(positions.OrderBy(p => p), positions);
    }

    [Fact]
    public void Seller_has_trn_endpoint_and_address()
    {
        var party = Build(SampleData.Invoice()).Root!
            .Element(Cac + "AccountingSupplierParty")!.Element(Cac + "Party")!;

        var endpoint = party.Element(Cbc + "EndpointID")!;
        Assert.Equal("0235", endpoint.Attribute("schemeID")!.Value);
        Assert.Equal("1001234567", endpoint.Value);
        Assert.Equal("100123456700003",
            party.Element(Cac + "PartyTaxScheme")!.Element(Cbc + "CompanyID")!.Value);
        Assert.Equal("Dubai",
            party.Element(Cac + "PostalAddress")!.Element(Cbc + "CountrySubentity")!.Value);
        Assert.Equal("AE",
            party.Element(Cac + "PostalAddress")!.Element(Cac + "Country")!.Element(Cbc + "IdentificationCode")!.Value);
    }

    [Fact]
    public void Totals_and_tax_subtotals_match_calculation()
    {
        var root = Build(SampleData.Invoice()).Root!;
        var money = root.Element(Cac + "LegalMonetaryTotal")!;
        Assert.Equal("12500.00", money.Element(Cbc + "LineExtensionAmount")!.Value);
        Assert.Equal("13050.00", money.Element(Cbc + "PayableAmount")!.Value);
        Assert.Equal("AED", money.Element(Cbc + "PayableAmount")!.Attribute("currencyID")!.Value);

        var tax = root.Element(Cac + "TaxTotal")!;
        Assert.Equal("550.00", tax.Element(Cbc + "TaxAmount")!.Value);
        var categories = tax.Elements(Cac + "TaxSubtotal")
            .Select(s => s.Element(Cac + "TaxCategory")!.Element(Cbc + "ID")!.Value).ToList();
        Assert.Equal(new[] { "S", "Z" }, categories);
    }

    [Fact]
    public void Lines_carry_quantity_unit_price_and_discount()
    {
        var lines = Build(SampleData.Invoice()).Root!.Elements(Cac + "InvoiceLine").ToList();
        Assert.Equal(3, lines.Count);

        var hosting = lines[1];
        Assert.Equal("MON", hosting.Element(Cbc + "InvoicedQuantity")!.Attribute("unitCode")!.Value);
        Assert.Equal("1000.00", hosting.Element(Cbc + "LineExtensionAmount")!.Value);
        Assert.Equal("200.00", hosting.Element(Cac + "AllowanceCharge")!.Element(Cbc + "Amount")!.Value);
        Assert.Equal("false", hosting.Element(Cac + "AllowanceCharge")!.Element(Cbc + "ChargeIndicator")!.Value);
        Assert.Equal("S", hosting.Element(Cac + "Item")!.Element(Cac + "ClassifiedTaxCategory")!.Element(Cbc + "ID")!.Value);
    }

    [Fact]
    public void Credit_note_uses_381_and_references_original_invoice()
    {
        var req = SampleData.Invoice() with
        {
            Kind = DocumentKind.CreditNote,
            Number = "CN-2027-0001",
            PrecedingInvoiceNumber = "INV-2027-0001",
            PrecedingInvoiceDate = new DateOnly(2027, 1, 15),
            IssueDate = new DateOnly(2027, 1, 20),
            CreditReason = "Hours billed twice",
            Lines = new List<InvoiceLineRequest> { new("Software development services", 4m, "HUR", 250m) }
        };

        var root = Build(req).Root!;
        Assert.Equal(PintAeXmlBuilder.CreditNoteNs + "CreditNote", root.Name);
        Assert.Equal("381", root.Element(Cbc + "CreditNoteTypeCode")!.Value);
        Assert.Equal("INV-2027-0001",
            root.Element(Cac + "BillingReference")!.Element(Cac + "InvoiceDocumentReference")!.Element(Cbc + "ID")!.Value);
        Assert.NotNull(root.Element(Cac + "CreditNoteLine")!.Element(Cbc + "CreditedQuantity"));
        Assert.Equal("1050.00", root.Element(Cac + "LegalMonetaryTotal")!.Element(Cbc + "PayableAmount")!.Value);
    }

    [Fact]
    public void Exempt_category_includes_exemption_reason()
    {
        var req = SampleData.Invoice() with
        {
            Lines = new List<InvoiceLineRequest>
            {
                new("Residential rent", 1m, "MON", 5000m, VatCategory.E, ExemptionReason: "Residential building lease")
            }
        };

        var category = Build(req).Root!.Element(Cac + "TaxTotal")!
            .Element(Cac + "TaxSubtotal")!.Element(Cac + "TaxCategory")!;
        Assert.Equal("E", category.Element(Cbc + "ID")!.Value);
        Assert.Equal("0", category.Element(Cbc + "Percent")!.Value);
        Assert.Equal("Residential building lease", category.Element(Cbc + "TaxExemptionReason")!.Value);
    }
}
