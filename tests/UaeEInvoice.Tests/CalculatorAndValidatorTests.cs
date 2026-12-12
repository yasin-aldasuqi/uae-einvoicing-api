using UaeEInvoice.Api;

namespace UaeEInvoice.Tests;

public class CalculatorTests
{
    [Fact]
    public void Sample_invoice_totals_are_correct()
    {
        var totals = InvoiceCalculator.Calculate(SampleData.Invoice());

        // 40 x 250 = 10,000 ; 1 x 1,200 - 200 = 1,000 ; 5 x 300 = 1,500 (zero rated)
        Assert.Equal(12_500m, totals.LineExtensionAmount);
        Assert.Equal(550m, totals.TaxAmount);          // 5% of 11,000
        Assert.Equal(13_050m, totals.PayableAmount);
    }

    [Fact]
    public void Vat_breakdown_groups_lines_by_category()
    {
        var totals = InvoiceCalculator.Calculate(SampleData.Invoice());

        Assert.Equal(2, totals.Vat.Count);
        var standard = totals.Vat.Single(v => v.Category == VatCategory.S);
        var zero = totals.Vat.Single(v => v.Category == VatCategory.Z);
        Assert.Equal(11_000m, standard.TaxableAmount);
        Assert.Equal(550m, standard.TaxAmount);
        Assert.Equal(1_500m, zero.TaxableAmount);
        Assert.Equal(0m, zero.TaxAmount);
    }

    [Theory]
    [InlineData(0.125, 0.13)]
    [InlineData(0.124, 0.12)]
    [InlineData(2.675, 2.68)]
    public void Rounding_is_half_away_from_zero(double input, double expected)
    {
        Assert.Equal((decimal)expected, InvoiceCalculator.Round((decimal)input));
    }

    [Fact]
    public void Line_amount_rounds_to_two_decimals()
    {
        var req = SampleData.Invoice() with
        {
            Lines = new List<InvoiceLineRequest> { new("Item", 3m, "C62", 3.333m) }
        };

        var totals = InvoiceCalculator.Calculate(req);

        Assert.Equal(10.00m, totals.LineExtensionAmount);
        Assert.Equal(0.50m, totals.TaxAmount);
    }
}

public class ValidatorTests
{
    private static InvoiceRequest Valid() => SampleData.Invoice();

    private static IEnumerable<string> RulesFor(InvoiceRequest r) =>
        InvoiceValidator.Validate(r).Errors.Select(e => e.Rule);

    [Fact]
    public void Sample_invoice_is_valid()
    {
        var result = InvoiceValidator.Validate(Valid());
        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(e => e.Message)));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("200123456700003")]
    [InlineData("10012345670000A")]
    public void Invalid_seller_trn_is_rejected(string trn)
    {
        var r = Valid() with { Seller = Valid().Seller with { Trn = trn } };
        Assert.Contains("AE-11", RulesFor(r));
    }

    [Fact]
    public void Same_trn_for_seller_and_buyer_is_rejected()
    {
        var r = Valid() with { Buyer = Valid().Buyer with { Trn = Valid().Seller.Trn } };
        Assert.Contains("AE-12", RulesFor(r));
    }

    [Fact]
    public void Unknown_emirate_is_rejected()
    {
        var seller = Valid().Seller with { Address = Valid().Seller.Address with { Emirate = "Doha" } };
        Assert.Contains("AE-14", RulesFor(Valid() with { Seller = seller }));
    }

    [Fact]
    public void Invoice_without_lines_is_rejected()
    {
        Assert.Contains("AE-20", RulesFor(Valid() with { Lines = new List<InvoiceLineRequest>() }));
    }

    [Fact]
    public void Zero_quantity_and_bad_unit_code_are_rejected()
    {
        var r = Valid() with { Lines = new List<InvoiceLineRequest> { new("Item", 0m, "XYZ", 10m) } };
        var rules = RulesFor(r).ToList();
        Assert.Contains("AE-22", rules);
        Assert.Contains("AE-25", rules);
    }

    [Fact]
    public void Discount_larger_than_gross_is_rejected()
    {
        var r = Valid() with { Lines = new List<InvoiceLineRequest> { new("Item", 1m, "C62", 100m, Discount: 150m) } };
        Assert.Contains("AE-24", RulesFor(r));
    }

    [Fact]
    public void Exempt_line_requires_reason()
    {
        var r = Valid() with { Lines = new List<InvoiceLineRequest> { new("Residential rent", 1m, "MON", 5000m, VatCategory.E) } };
        Assert.Contains("AE-26", RulesFor(r));

        var fixedReq = Valid() with
        {
            Lines = new List<InvoiceLineRequest> { new("Residential rent", 1m, "MON", 5000m, VatCategory.E, ExemptionReason: "Residential building lease") }
        };
        Assert.DoesNotContain("AE-26", RulesFor(fixedReq));
    }

    [Fact]
    public void Due_date_before_issue_date_is_rejected()
    {
        var r = Valid() with { DueDate = Valid().IssueDate.AddDays(-1) };
        Assert.Contains("AE-03", RulesFor(r));
    }

    [Fact]
    public void Credit_note_needs_reference_and_reason()
    {
        var r = Valid() with { Kind = DocumentKind.CreditNote, Number = "CN-0001" };
        var rules = RulesFor(r).ToList();
        Assert.Contains("AE-30", rules);
        Assert.Contains("AE-31", rules);
        Assert.Contains("AE-33", rules);
    }

    [Fact]
    public void Credit_note_cannot_reference_a_future_invoice()
    {
        var r = Valid() with
        {
            Kind = DocumentKind.CreditNote,
            Number = "CN-0001",
            PrecedingInvoiceNumber = "INV-2027-0001",
            PrecedingInvoiceDate = Valid().IssueDate.AddDays(3),
            CreditReason = "Returned goods"
        };
        Assert.Contains("AE-32", RulesFor(r));
    }

    [Fact]
    public void Free_invoice_is_rejected()
    {
        var r = Valid() with { Lines = new List<InvoiceLineRequest> { new("Free sample", 1m, "C62", 0m) } };
        Assert.Contains("AE-40", RulesFor(r));
    }
}
