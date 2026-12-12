namespace UaeEInvoice.Api;

/// <summary>Invoice (380) or credit note (381).</summary>
public enum DocumentKind
{
    Invoice,
    CreditNote
}

/// <summary>
/// UAE VAT category codes used in PINT AE.
/// S = standard rate (5%), Z = zero rated, E = exempt, O = outside the scope of VAT.
/// </summary>
public enum VatCategory
{
    S,
    Z,
    E,
    O
}

public sealed record Address(
    string Street,
    string City,
    string Emirate,
    string CountryCode = "AE");

public sealed record Party(
    string Name,
    string Trn,
    Address Address,
    string? Email = null);

public sealed record InvoiceLineRequest(
    string Description,
    decimal Quantity,
    string UnitCode,
    decimal UnitPrice,
    VatCategory VatCategory = VatCategory.S,
    decimal Discount = 0m,
    string? ExemptionReason = null);

public sealed record InvoiceRequest(
    string Number,
    DateOnly IssueDate,
    Party Seller,
    Party Buyer,
    IReadOnlyList<InvoiceLineRequest> Lines,
    DocumentKind Kind = DocumentKind.Invoice,
    string Currency = "AED",
    DateOnly? DueDate = null,
    string? BuyerReference = null,
    string? PrecedingInvoiceNumber = null,
    DateOnly? PrecedingInvoiceDate = null,
    string? CreditReason = null,
    Guid? Uuid = null);

public sealed record CalculatedLine(
    int Id,
    InvoiceLineRequest Source,
    decimal NetAmount,
    decimal VatRate);

public sealed record VatBreakdown(
    VatCategory Category,
    decimal Rate,
    decimal TaxableAmount,
    decimal TaxAmount,
    string? ExemptionReason);

public sealed record InvoiceTotals(
    IReadOnlyList<CalculatedLine> Lines,
    IReadOnlyList<VatBreakdown> Vat,
    decimal LineExtensionAmount,
    decimal TaxExclusiveAmount,
    decimal TaxAmount,
    decimal TaxInclusiveAmount,
    decimal PayableAmount);

public sealed record ValidationIssue(string Rule, string Field, string Message);

public sealed record ValidationResult(IReadOnlyList<ValidationIssue> Errors)
{
    public bool IsValid => Errors.Count == 0;
}
