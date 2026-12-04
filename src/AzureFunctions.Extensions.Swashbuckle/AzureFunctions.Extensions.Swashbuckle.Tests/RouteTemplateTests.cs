// Copyright (c) Vitaly Bibikov. All rights reserved.
// Licensed under the MIT License.

using AzureFunctions.Extensions.Swashbuckle.SwashBuckle.Providers;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Xunit;

namespace AzureFunctions.Extensions.Swashbuckle.Tests;

// Functions scanned by FunctionApiDescriptionProvider to exercise route template handling.
public class RouteTemplateTestEndpoints
{
    [Function("RouteMultipleConstraintsWithArguments")]
    public IActionResult MultipleConstraintsWithArguments(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "routes/{a:length(1,5)}/{b:length(2)}")] HttpRequestData req,
        string a,
        string b)
        => null!;

    [Function("RouteLiteralColon")]
    public IActionResult LiteralColon(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "routes/{id}:archive")] HttpRequestData req,
        string id)
        => null!;

    [Function("RouteOptionalWithConstraint")]
    public IActionResult OptionalWithConstraint(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "routes/optional/{page:int?}")] HttpRequestData req,
        int page)
        => null!;
}

public class RouteTemplateTests
{
    [Theory]
    [InlineData("items/{id}", "items/{id}")]
    [InlineData("products/{id:int}", "products/{id}")]
    [InlineData("orders/{id:int:min(1)}", "orders/{id}")]
    [InlineData("c/{a:length(1,5)}/{b:length(2)}", "c/{a}/{b}")]
    [InlineData("c/{a:range(1,10)}/x/{b:minlength(3)}", "c/{a}/x/{b}")]
    [InlineData("ssn/{ssn:regex(^\\d{{3}}-\\d{{2}}$)}", "ssn/{ssn}")]
    [InlineData("orders/{id:int?}", "orders/{id?}")]
    [InlineData("orders/{id?}", "orders/{id?}")]
    [InlineData("pages/{page=1}", "pages/{page}")]
    [InlineData("files/{*path}", "files/{path}")]
    [InlineData("files/{**path}", "files/{path}")]
    [InlineData("items:batch", "items:batch")]
    [InlineData("items/{id}:archive", "items/{id}:archive")]
    [InlineData("", "")]
    public void NormalizeRouteTemplate_RemovesConstraintsOnlyInsideParameters(string template, string expected)
    {
        FunctionApiDescriptionProvider.NormalizeRouteTemplate(template).Should().Be(expected);
    }

    [Fact]
    public void ConstraintsWithArguments_KeepEveryParameter()
    {
        var provider = FunctionApiDescriptionProviderTests.CreateProvider();

        var description = FindDescription(provider, "routes/{a}/{b}");

        description.Should().NotBeNull("both segments must survive constraint stripping");
        description!.ParameterDescriptions.Where(p => p.Source == BindingSource.Path)
            .Select(p => p.Name).Should().BeEquivalentTo("a", "b");
    }

    [Fact]
    public void LiteralColonOutsideParameters_IsKept()
    {
        var provider = FunctionApiDescriptionProviderTests.CreateProvider();

        FindDescription(provider, "routes/{id}:archive").Should().NotBeNull();
    }

    [Fact]
    public void OptionalParameterWithConstraint_GeneratesTwoRoutes()
    {
        var provider = FunctionApiDescriptionProviderTests.CreateProvider();

        FindDescription(provider, "routes/optional").Should().NotBeNull(
            "an optional trailing parameter should also produce a route without it");
        FindDescription(provider, "routes/optional/{page}").Should().NotBeNull();
    }

    private static Microsoft.AspNetCore.Mvc.ApiExplorer.ApiDescription? FindDescription(
        FunctionApiDescriptionProvider provider, string route)
        => provider.ApiDescriptionGroups.Items
            .SelectMany(g => g.Items)
            .FirstOrDefault(d => d.RelativePath == route);
}
