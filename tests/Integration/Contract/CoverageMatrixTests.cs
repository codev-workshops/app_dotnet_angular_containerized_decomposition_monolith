using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using QuickApp.IntegrationTests.Fixtures;

namespace QuickApp.IntegrationTests.Contract;

[Collection(ComposeStackCollection.Name)]
[Trait("Category", "Integration")]
public class CoverageMatrixTests(ComposeStackFixture stack)
{
    private static readonly (string Endpoint, string Outcome)[] RequiredMatrixCells =
    [
        ("POST /orders", "Success"),
        ("POST /orders", "400"),
        ("POST /orders", "500/timeout"),

        ("GET /orders/{id}", "Success"),
        ("GET /orders/{id}", "404"),
        ("GET /orders/{id}", "500/timeout"),

        ("GET /orders", "Success"),
        ("GET /orders", "500/timeout"),

        ("PUT /orders/{id}/status", "Success"),
        ("PUT /orders/{id}/status", "400"),
        ("PUT /orders/{id}/status", "404"),
        ("PUT /orders/{id}/status", "500/timeout"),
    ];

    private static readonly string[] RequiredFailureModes =
    [
        "Timeout",
        "NetworkError",
        "MalformedResponse",
        "ServerError"
    ];

    [Fact]
    public async Task AllOrderServiceOpenApiRoutes_MustHaveContractTests()
    {
        using var response = await stack.OrderServiceClient.GetAsync("/swagger/v1/swagger.json");
        response.EnsureSuccessStatusCode();

        var swaggerJson = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(swaggerJson);

        var discoveredRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = doc.RootElement.GetProperty("paths");
        foreach (var pathProp in paths.EnumerateObject())
        {
            var routePath = pathProp.Name;
            foreach (var methodProp in pathProp.Value.EnumerateObject())
            {
                var httpMethod = methodProp.Name.ToUpperInvariant();
                if (httpMethod is "GET" or "POST" or "PUT" or "PATCH" or "DELETE")
                {
                    discoveredRoutes.Add($"{httpMethod} {routePath}");
                }
            }
        }

        discoveredRoutes.Should().NotBeEmpty("Order service OpenAPI document must expose at least one route");

        var testedEndpoints = GetTraitValues("Endpoint");

        var uncoveredRoutes = discoveredRoutes
            .Where(route => !testedEndpoints.Contains(route))
            .OrderBy(r => r)
            .ToList();

        uncoveredRoutes.Should().BeEmpty(
            $"every Order service route in OpenAPI must have a contract test with [Trait(\"Endpoint\", ...)]. Missing: {string.Join(", ", uncoveredRoutes)}");
    }

    [Fact]
    public void RequiredEndpointOutcomeMatrix_MustBeCompletelyCovered()
    {
        var coveredCells = GetEndpointOutcomePairs();

        var missingCells = RequiredMatrixCells
            .Where(cell => !coveredCells.Contains(cell))
            .Select(cell => $"{cell.Endpoint} -> {cell.Outcome}")
            .ToList();

        missingCells.Should().BeEmpty(
            $"all required endpoint x outcome matrix cells must be covered by tagged tests. Missing: {string.Join("; ", missingCells)}");
    }

    [Fact]
    public void AllKnownFailureModes_MustHaveAtLeastOneTest()
    {
        var testedFailureModes = GetTraitValues("FailureMode");

        var missingModes = RequiredFailureModes
            .Where(mode => !testedFailureModes.Contains(mode))
            .ToList();

        missingModes.Should().BeEmpty(
            $"every known failure mode must have at least one test tagged [Trait(\"FailureMode\", ...)]. Missing: {string.Join(", ", missingModes)}");
    }

    private static IEnumerable<MethodInfo> GetTestMethods() =>
        typeof(CoverageMatrixTests).Assembly
            .GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Where(m => m.GetCustomAttributes<FactAttribute>(inherit: true).Any());

    private static HashSet<string> GetTraitValues(string traitName)
    {
        var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var method in GetTestMethods())
        {
            foreach (var trait in GetTraits(method))
            {
                if (string.Equals(trait.Key, traitName, StringComparison.OrdinalIgnoreCase))
                {
                    values.Add(trait.Value);
                }
            }
        }

        return values;
    }

    private static HashSet<(string Endpoint, string Outcome)> GetEndpointOutcomePairs()
    {
        var pairs = new HashSet<(string, string)>();

        foreach (var method in GetTestMethods())
        {
            var traits = GetTraits(method).ToList();
            var endpoints = traits
                .Where(t => string.Equals(t.Key, "Endpoint", StringComparison.OrdinalIgnoreCase))
                .Select(t => t.Value)
                .ToList();
            var outcomes = traits
                .Where(t => string.Equals(t.Key, "Outcome", StringComparison.OrdinalIgnoreCase))
                .Select(t => t.Value)
                .ToList();

            foreach (var endpoint in endpoints)
            {
                foreach (var outcome in outcomes)
                {
                    pairs.Add((endpoint, outcome));
                }
            }
        }

        return pairs;
    }

    private static IEnumerable<KeyValuePair<string, string>> GetTraits(MethodInfo method)
    {
        foreach (var data in method.GetCustomAttributesData())
        {
            if (data.AttributeType == typeof(TraitAttribute) && data.ConstructorArguments.Count == 2)
            {
                var key = data.ConstructorArguments[0].Value?.ToString();
                var value = data.ConstructorArguments[1].Value?.ToString();
                if (!string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(value))
                {
                    yield return new KeyValuePair<string, string>(key, value);
                }
            }
        }
    }
}
