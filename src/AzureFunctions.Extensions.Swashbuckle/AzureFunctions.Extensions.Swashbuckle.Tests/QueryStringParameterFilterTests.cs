// Copyright (c) Vitaly Bibikov. All rights reserved.
// Licensed under the MIT License.

using System.Reflection;
using System.Text.Json;
using AzureFunctions.Extensions.Swashbuckle.Attribute;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AzureFunctions.Extensions.Swashbuckle.Tests;

public class QueryStringFilterTestModel
{
    public string Field { get; set; } = string.Empty;
}

// Functions scanned by FunctionApiDescriptionProvider to exercise [QueryStringParameter] schema generation.
public class QueryStringParameterFilterTestEndpoints
{
    [Function("QueryStringUntyped")]
    [QueryStringParameter("search", "No type and no example")]
    public IActionResult Untyped(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "querystring/untyped")] HttpRequestData req)
        => null!;

    [Function("QueryStringDoubleExample")]
    [QueryStringParameter("price", "Double example", 9.99)]
    public IActionResult DoubleExample(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "querystring/double")] HttpRequestData req)
        => null!;

    [Function("QueryStringComplexType")]
    [QueryStringParameter("filter", "Complex type", DataType = typeof(QueryStringFilterTestModel))]
    public IActionResult ComplexType(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "querystring/complex")] HttpRequestData req)
        => null!;
}

public class QueryStringParameterFilterTests
{
    private static async Task<JsonElement> GetDocument()
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddMvcCore();
        services.AddSwashBuckle(
            options => options.ConfigureSwaggerGen = gen =>
                gen.ResolveConflictingActions(descriptions => descriptions.First()),
            Assembly.GetExecutingAssembly());

        var client = services.BuildServiceProvider().GetRequiredService<ISwashBuckleClient>();
        using var stream = await client.GetSwaggerJsonDocumentAsync("https://localhost");
        using var document = await JsonDocument.ParseAsync(stream);
        return document.RootElement.Clone();
    }

    private static JsonElement QueryParameter(JsonElement document, string path, string name)
    {
        var parameters = document.GetProperty("paths").GetProperty(path).GetProperty("get")
            .GetProperty("parameters").EnumerateArray()
            .Where(p => p.GetProperty("name").GetString() == name)
            .ToArray();

        parameters.Should().ContainSingle($"'{path}' should document query parameter '{name}'");
        parameters[0].GetProperty("in").GetString().Should().Be("query");
        return parameters[0];
    }

    [Fact]
    public void Constructor_WithNameAndDescription_DefaultsDataTypeToString()
    {
        new QueryStringParameterAttribute("search", "Search text").DataType.Should().Be(typeof(string));
    }

    [Fact]
    public void Constructor_WithDoubleExample_SetsDataTypeToDouble()
    {
        new QueryStringParameterAttribute("price", "Price", 9.99).DataType.Should().Be(typeof(double));
    }

    [Fact]
    public async Task UntypedParameter_IsDocumentedAsString()
    {
        var document = await GetDocument();

        QueryParameter(document, "/querystring/untyped", "search")
            .GetProperty("schema").GetProperty("type").GetString().Should().Be("string");
    }

    [Fact]
    public async Task DoubleExampleParameter_IsDocumentedAsNumber()
    {
        var document = await GetDocument();

        var schema = QueryParameter(document, "/querystring/double", "price").GetProperty("schema");
        schema.GetProperty("type").GetString().Should().Be("number");
        schema.GetProperty("format").GetString().Should().Be("double");
    }

    [Fact]
    public async Task ComplexTypeParameter_ReferencesASchemaThatExists()
    {
        var document = await GetDocument();

        var reference = QueryParameter(document, "/querystring/complex", "filter")
            .GetProperty("schema").GetProperty("$ref").GetString();

        reference.Should().Be("#/components/schemas/QueryStringFilterTestModel");
        document.GetProperty("components").GetProperty("schemas")
            .TryGetProperty("QueryStringFilterTestModel", out _)
            .Should().BeTrue("the referenced schema must be included in the document");
    }
}
