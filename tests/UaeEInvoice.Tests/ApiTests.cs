using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc.Testing;
using UaeEInvoice.Api;

namespace UaeEInvoice.Tests;

public class ApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _client;

    public ApiTests(WebApplicationFactory<Program> factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Health_returns_ok()
    {
        var res = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Sample_round_trips_through_validate()
    {
        var sample = await _client.GetFromJsonAsync<InvoiceRequest>("/api/invoices/sample", Json);
        var res = await _client.PostAsJsonAsync("/api/invoices/validate", sample, Json);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();

        Assert.True(body.GetProperty("valid").GetBoolean());
        Assert.Equal(13050m, body.GetProperty("totals").GetProperty("payableAmount").GetDecimal());
    }

    [Fact]
    public async Task Xml_endpoint_returns_pint_ae_invoice()
    {
        var res = await _client.PostAsJsonAsync("/api/invoices/xml", SampleData.Invoice(), Json);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("application/xml", res.Content.Headers.ContentType!.MediaType);

        var doc = XDocument.Parse(await res.Content.ReadAsStringAsync());
        Assert.Equal("urn:peppol:pint:billing-1@ae-1",
            doc.Root!.Element(PintAeXmlBuilder.Cbc + "CustomizationID")!.Value);
    }

    [Fact]
    public async Task Xml_endpoint_rejects_invalid_invoice_with_rule_codes()
    {
        var bad = SampleData.Invoice() with { Seller = SampleData.Invoice().Seller with { Trn = "123" } };
        var res = await _client.PostAsJsonAsync("/api/invoices/xml", bad, Json);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains(body.GetProperty("errors").EnumerateArray(), e => e.GetProperty("rule").GetString() == "AE-11");
    }

    [Fact]
    public async Task Issuing_the_same_number_twice_returns_conflict()
    {
        var req = SampleData.Invoice() with { Number = "INV-DUP-" + Guid.NewGuid().ToString("N")[..6] };

        var first = await _client.PostAsJsonAsync("/api/invoices", req, Json);
        var second = await _client.PostAsJsonAsync("/api/invoices", req, Json);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Issued_invoice_can_be_downloaded_as_xml()
    {
        var req = SampleData.Invoice() with { Number = "INV-GET-" + Guid.NewGuid().ToString("N")[..6] };
        var created = await _client.PostAsJsonAsync("/api/invoices", req, Json);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        var uuid = body.GetProperty("uuid").GetGuid();

        var xml = await _client.GetStringAsync($"/api/invoices/{uuid}/xml");
        var doc = XDocument.Parse(xml);

        Assert.Equal(uuid.ToString(), doc.Root!.Element(PintAeXmlBuilder.Cbc + "UUID")!.Value);
        Assert.Equal(req.Number, doc.Root!.Element(PintAeXmlBuilder.Cbc + "ID")!.Value);
    }
}
