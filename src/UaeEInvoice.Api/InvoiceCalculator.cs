namespace UaeEInvoice.Api;

/// <summary>
/// Calculates line amounts, the VAT breakdown per category and the document totals.
/// Amounts are rounded to 2 decimals (half away from zero) at line and breakdown level.
/// </summary>
public static class InvoiceCalculator
{
    public const decimal StandardRate = 5m;

    public static decimal RateFor(VatCategory category) =>
        category == VatCategory.S ? StandardRate : 0m;

    public static decimal Round(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static InvoiceTotals Calculate(InvoiceRequest request)
    {
        var lines = request.Lines
            .Select((line, index) => new CalculatedLine(
                Id: index + 1,
                Source: line,
                NetAmount: Round(line.Quantity * line.UnitPrice - line.Discount),
                VatRate: RateFor(line.VatCategory)))
            .ToList();

        var vat = lines
            .GroupBy(l => (l.Source.VatCategory, l.VatRate))
            .OrderBy(g => g.Key.VatCategory)
            .Select(g =>
            {
                var taxable = g.Sum(l => l.NetAmount);
                return new VatBreakdown(
                    Category: g.Key.VatCategory,
                    Rate: g.Key.VatRate,
                    TaxableAmount: taxable,
                    TaxAmount: Round(taxable * g.Key.VatRate / 100m),
                    ExemptionReason: g.Select(l => l.Source.ExemptionReason).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r)));
            })
            .ToList();

        var lineTotal = lines.Sum(l => l.NetAmount);
        var taxTotal = vat.Sum(v => v.TaxAmount);
        var inclusive = lineTotal + taxTotal;

        return new InvoiceTotals(
            Lines: lines,
            Vat: vat,
            LineExtensionAmount: lineTotal,
            TaxExclusiveAmount: lineTotal,
            TaxAmount: taxTotal,
            TaxInclusiveAmount: inclusive,
            PayableAmount: inclusive);
    }
}
