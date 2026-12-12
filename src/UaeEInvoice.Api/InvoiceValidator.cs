using System.Text.RegularExpressions;

namespace UaeEInvoice.Api;

/// <summary>
/// Business-rule validation for a subset of the PINT AE Billing rules,
/// run on the request before the UBL XML is generated.
/// </summary>
public static partial class InvoiceValidator
{
    private static readonly HashSet<string> Emirates = new(StringComparer.OrdinalIgnoreCase)
    {
        "Abu Dhabi", "Dubai", "Sharjah", "Ajman", "Umm Al Quwain", "Ras Al Khaimah", "Fujairah"
    };

    // UN/ECE Recommendation 20 unit codes accepted by this service (a practical subset).
    private static readonly HashSet<string> UnitCodes = new(StringComparer.Ordinal)
    {
        "C62", "H87", "EA", "HUR", "DAY", "MON", "KGM", "LTR", "MTR", "SET"
    };

    [GeneratedRegex(@"^1\d{14}$")]
    private static partial Regex TrnPattern();

    [GeneratedRegex(@"^[A-Z]{3}$")]
    private static partial Regex CurrencyPattern();

    public static ValidationResult Validate(InvoiceRequest r)
    {
        var errors = new List<ValidationIssue>();
        void Add(string rule, string field, string message) => errors.Add(new(rule, field, message));

        if (string.IsNullOrWhiteSpace(r.Number))
            Add("AE-01", "number", "Invoice number is required.");

        if (r.IssueDate == default)
            Add("AE-02", "issueDate", "Issue date is required.");

        if (r.DueDate is { } due && due < r.IssueDate)
            Add("AE-03", "dueDate", "Due date cannot be before the issue date.");

        if (!CurrencyPattern().IsMatch(r.Currency ?? ""))
            Add("AE-04", "currency", "Currency must be an ISO 4217 code such as AED.");

        ValidateParty(r.Seller, "seller", errors);
        ValidateParty(r.Buyer, "buyer", errors);

        if (r.Seller is not null && r.Buyer is not null && r.Seller.Trn == r.Buyer.Trn)
            Add("AE-12", "buyer.trn", "Seller and buyer cannot have the same TRN.");

        if (r.Lines is null || r.Lines.Count == 0)
        {
            Add("AE-20", "lines", "An invoice must have at least one line.");
        }
        else
        {
            for (var i = 0; i < r.Lines.Count; i++)
                ValidateLine(r.Lines[i], $"lines[{i}]", errors);
        }

        if (r.Kind == DocumentKind.CreditNote)
        {
            if (string.IsNullOrWhiteSpace(r.PrecedingInvoiceNumber))
                Add("AE-30", "precedingInvoiceNumber", "A credit note must reference the original invoice number.");
            if (r.PrecedingInvoiceDate is null)
                Add("AE-31", "precedingInvoiceDate", "A credit note must reference the original invoice date.");
            else if (r.PrecedingInvoiceDate > r.IssueDate)
                Add("AE-32", "precedingInvoiceDate", "The original invoice cannot be dated after the credit note.");
            if (string.IsNullOrWhiteSpace(r.CreditReason))
                Add("AE-33", "creditReason", "A credit note must state the reason for the credit.");
        }

        if (errors.Count == 0)
        {
            var totals = InvoiceCalculator.Calculate(r);
            if (totals.PayableAmount <= 0)
                Add("AE-40", "lines", "The amount due must be greater than zero.");
        }

        return new ValidationResult(errors);
    }

    private static void ValidateParty(Party? p, string prefix, List<ValidationIssue> errors)
    {
        if (p is null)
        {
            errors.Add(new("AE-10", prefix, $"{prefix} is required."));
            return;
        }

        if (string.IsNullOrWhiteSpace(p.Name))
            errors.Add(new("AE-10", $"{prefix}.name", "Registered name is required."));

        if (!TrnPattern().IsMatch(p.Trn ?? ""))
            errors.Add(new("AE-11", $"{prefix}.trn", "TRN must be 15 digits and start with 1."));

        if (p.Address is null)
        {
            errors.Add(new("AE-13", $"{prefix}.address", "Address is required."));
            return;
        }

        if (string.IsNullOrWhiteSpace(p.Address.City))
            errors.Add(new("AE-13", $"{prefix}.address.city", "City is required."));

        if (p.Address.CountryCode == "AE" && !Emirates.Contains(p.Address.Emirate ?? ""))
            errors.Add(new("AE-14", $"{prefix}.address.emirate", "Emirate must be one of the seven UAE emirates."));
    }

    private static void ValidateLine(InvoiceLineRequest l, string prefix, List<ValidationIssue> errors)
    {
        if (string.IsNullOrWhiteSpace(l.Description))
            errors.Add(new("AE-21", $"{prefix}.description", "Item description is required."));

        if (l.Quantity <= 0)
            errors.Add(new("AE-22", $"{prefix}.quantity", "Quantity must be greater than zero."));

        if (l.UnitPrice < 0)
            errors.Add(new("AE-23", $"{prefix}.unitPrice", "Unit price cannot be negative."));

        if (l.Discount < 0 || l.Discount > l.Quantity * l.UnitPrice)
            errors.Add(new("AE-24", $"{prefix}.discount", "Discount must be between zero and the line gross amount."));

        if (!UnitCodes.Contains(l.UnitCode ?? ""))
            errors.Add(new("AE-25", $"{prefix}.unitCode", "Unit code must be a UN/ECE Rec 20 code such as C62 or HUR."));

        if (l.VatCategory is VatCategory.E or VatCategory.O && string.IsNullOrWhiteSpace(l.ExemptionReason))
            errors.Add(new("AE-26", $"{prefix}.exemptionReason", "Exempt and out-of-scope lines need an exemption reason."));
    }
}
