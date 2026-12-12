using System.Collections.Concurrent;
using System.Text.Json.Serialization;
using UaeEInvoice.Api;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddSingleton<InvoiceStore>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

var api = app.MapGroup("/api/invoices");

api.MapGet("/sample", () => Results.Ok(SampleData.Invoice()));

api.MapPost("/validate", (InvoiceRequest request) =>
{
    var result = InvoiceValidator.Validate(request);
    var totals = result.IsValid ? InvoiceCalculator.Calculate(request) : null;
    return Results.Ok(new { valid = result.IsValid, errors = result.Errors, totals });
});

api.MapPost("/xml", (InvoiceRequest request) =>
{
    var result = InvoiceValidator.Validate(request);
    if (!result.IsValid)
        return Results.BadRequest(new { valid = false, errors = result.Errors });

    var xml = PintAeXmlBuilder.Build(request, InvoiceCalculator.Calculate(request));
    return Results.Text(xml.Declaration + Environment.NewLine + xml, "application/xml");
});

api.MapPost("", (InvoiceRequest request, InvoiceStore store) =>
{
    var result = InvoiceValidator.Validate(request);
    if (!result.IsValid)
        return Results.BadRequest(new { valid = false, errors = result.Errors });

    var issued = store.TryIssue(request);
    if (issued is null)
        return Results.Conflict(new
        {
            error = "duplicate",
            message = $"Invoice number {request.Number} was already issued by seller {request.Seller.Trn}."
        });

    return Results.Created($"/api/invoices/{issued.Uuid}", new
    {
        issued.Uuid,
        issued.Number,
        issued.Totals.PayableAmount,
        issued.Totals.TaxAmount
    });
});

api.MapGet("/{uuid:guid}", (Guid uuid, InvoiceStore store) =>
    store.Get(uuid) is { } inv ? Results.Ok(inv) : Results.NotFound());

api.MapGet("/{uuid:guid}/xml", (Guid uuid, InvoiceStore store) =>
{
    if (store.Get(uuid) is not { } inv) return Results.NotFound();
    var xml = PintAeXmlBuilder.Build(inv.Request with { Uuid = inv.Uuid }, inv.Totals);
    return Results.Text(xml.Declaration + Environment.NewLine + xml, "application/xml");
});

app.Run();

public sealed record IssuedInvoice(Guid Uuid, string Number, InvoiceRequest Request, InvoiceTotals Totals, DateTimeOffset IssuedAt);

/// <summary>
/// In-memory store. An invoice number can be issued only once per seller TRN,
/// so a retried request cannot create a duplicate invoice.
/// </summary>
public sealed class InvoiceStore
{
    private readonly ConcurrentDictionary<string, IssuedInvoice> _byNumber = new();
    private readonly ConcurrentDictionary<Guid, IssuedInvoice> _byUuid = new();

    public IssuedInvoice? TryIssue(InvoiceRequest request)
    {
        var key = $"{request.Seller.Trn}:{request.Kind}:{request.Number}";
        var uuid = request.Uuid ?? Guid.NewGuid();
        var invoice = new IssuedInvoice(uuid, request.Number, request, InvoiceCalculator.Calculate(request), DateTimeOffset.UtcNow);

        if (!_byNumber.TryAdd(key, invoice)) return null;
        _byUuid[uuid] = invoice;
        return invoice;
    }

    public IssuedInvoice? Get(Guid uuid) => _byUuid.TryGetValue(uuid, out var inv) ? inv : null;
}

public static class SampleData
{
    public static InvoiceRequest Invoice() => new(
        Number: "INV-2027-0001",
        IssueDate: new DateOnly(2027, 1, 15),
        DueDate: new DateOnly(2027, 2, 14),
        Seller: new Party("Desert Code Solutions LLC", "100123456700003",
            new Address("Sheikh Zayed Road, Office 1204", "Dubai", "Dubai"), "billing@example.ae"),
        Buyer: new Party("Gulf Retail Trading LLC", "100987654300003",
            new Address("Corniche Street, Building 7", "Abu Dhabi", "Abu Dhabi")),
        Lines: new List<InvoiceLineRequest>
        {
            new("Software development services", 40m, "HUR", 250m),
            new("Cloud hosting (monthly)", 1m, "MON", 1200m, Discount: 200m),
            new("Export consulting to non-resident client", 5m, "HUR", 300m, VatCategory.Z)
        },
        BuyerReference: "PO-7781");
}

public partial class Program;
