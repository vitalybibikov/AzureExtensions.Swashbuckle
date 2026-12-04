// Copyright (c) Vitaly Bibikov. All rights reserved.
// Licensed under the MIT License.

using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AzureFunctions.Extensions.Swashbuckle.Tests;

public class BindingSourceTestModel
{
    public string Name { get; set; } = string.Empty;
}

public interface IBindingSourceTestService
{
}

// Functions scanned by FunctionApiDescriptionProvider to exercise ASP.NET Core binding-source attributes.
public class BindingSourceTestEndpoints
{
    [Function("BindingFromQuery")]
    public IActionResult FromQuery(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "binding/query")] HttpRequest req,
        [FromQuery] string search,
        [FromQuery(Name = "page-size")] int pageSize)
        => null!;

    [Function("BindingFromHeader")]
    public IActionResult FromHeader(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "binding/header")] HttpRequest req,
        [FromHeader(Name = "X-Tenant-Id")] string tenantId)
        => null!;

    [Function("BindingFromRoute")]
    public IActionResult FromRoute(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "binding/route/{id}")] HttpRequest req,
        [FromRoute] string id)
        => null!;

    [Function("BindingFromBody")]
    public IActionResult FromBody(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "binding/body")] HttpRequest req,
        [FromBody] BindingSourceTestModel model)
        => null!;

    [Function("BindingFromServices")]
    public IActionResult FromServices(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "binding/services")] HttpRequest req,
        [FromServices] IBindingSourceTestService service)
        => null!;

    [Function("BindingMixed")]
    public IActionResult Mixed(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "binding/mixed/{id}")] HttpRequest req,
        string id,
        [FromQuery] bool dryRun,
        BindingSourceTestModel model)
        => null!;
}

public class BindingSourceAttributeTests
{
    private static async Task<JsonElement> GetOperation(string path, string method)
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

        document.RootElement.GetProperty("paths").TryGetProperty(path, out var pathItem)
            .Should().BeTrue($"the spec should contain path '{path}'");
        return pathItem.GetProperty(method).Clone();
    }

    private static JsonElement[] Parameters(JsonElement operation)
        => operation.TryGetProperty("parameters", out var parameters)
            ? parameters.EnumerateArray().ToArray()
            : Array.Empty<JsonElement>();

    private static JsonElement SingleParameter(JsonElement operation, string name)
    {
        var matches = Parameters(operation).Where(p => p.GetProperty("name").GetString() == name).ToArray();
        matches.Should().ContainSingle($"exactly one parameter named '{name}' should be documented");
        return matches[0];
    }

    [Fact]
    public async Task FromQuery_IsDocumentedAsQueryParameter_NotBody()
    {
        var operation = await GetOperation("/binding/query", "get");

        SingleParameter(operation, "search").GetProperty("in").GetString().Should().Be("query");
        operation.TryGetProperty("requestBody", out _).Should().BeFalse("[FromQuery] values are not a request body");
    }

    [Fact]
    public async Task FromQuery_WithName_UsesTheBoundName()
    {
        var operation = await GetOperation("/binding/query", "get");

        var parameter = SingleParameter(operation, "page-size");
        parameter.GetProperty("in").GetString().Should().Be("query");
        parameter.GetProperty("schema").GetProperty("type").GetString().Should().Be("integer");
        Parameters(operation).Should().NotContain(p => p.GetProperty("name").GetString() == "pageSize");
    }

    [Fact]
    public async Task FromHeader_IsDocumentedAsHeaderParameter()
    {
        var operation = await GetOperation("/binding/header", "get");

        SingleParameter(operation, "X-Tenant-Id").GetProperty("in").GetString().Should().Be("header");
        operation.TryGetProperty("requestBody", out _).Should().BeFalse();
    }

    [Fact]
    public async Task FromRoute_IsDocumentedAsRequiredPathParameter()
    {
        var operation = await GetOperation("/binding/route/{id}", "get");

        var parameter = SingleParameter(operation, "id");
        parameter.GetProperty("in").GetString().Should().Be("path");
        parameter.GetProperty("required").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task FromBody_IsDocumentedAsRequestBody()
    {
        var operation = await GetOperation("/binding/body", "post");

        operation.GetProperty("requestBody").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("$ref").GetString()
            .Should().EndWith("/BindingSourceTestModel");
        Parameters(operation).Should().BeEmpty();
    }

    [Fact]
    public async Task FromServices_IsExcluded()
    {
        var operation = await GetOperation("/binding/services", "get");

        Parameters(operation).Should().BeEmpty();
        operation.TryGetProperty("requestBody", out _).Should().BeFalse("[FromServices] values come from DI");
    }

    [Fact]
    public async Task MixedParameters_EachUseTheirOwnSource()
    {
        var operation = await GetOperation("/binding/mixed/{id}", "put");

        SingleParameter(operation, "id").GetProperty("in").GetString().Should().Be("path");
        SingleParameter(operation, "dryRun").GetProperty("in").GetString().Should().Be("query");
        operation.GetProperty("requestBody").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("$ref").GetString()
            .Should().EndWith("/BindingSourceTestModel");
    }
}
