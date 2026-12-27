using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FactoryMind.Application.Copilot;

namespace FactoryMind.Infrastructure.Copilot;

public sealed class OfflineClassification : IClassificationProvider
{
    private static readonly (string Category, string Keywords)[] Rules =
    [
        ("Safety", "smoke|fire|injury|hazard"),
        ("Electrical", "breaker|fuse|voltage|wiring"),
        ("Controls", "plc|sensor|controller"),
        ("Quality", "defect|contamination|scratch"),
        ("Mechanical", "leak|vibration|bearing|belt|hydraulic|jam")
    ];

    public Task<string?> Generate(ClassificationInput input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        foreach (var rule in Rules)
        {
            var evidence = Regex.Match(input.Description, $@"\b({rule.Keywords})\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!evidence.Success) continue;
            var priority = rule.Category == "Safety" ? "Critical" : input.ProductionStopped ? "High" : "Medium";
            var value = new Classification(rule.Category, priority, evidence.Value);
            return Task.FromResult<string?>(JsonSerializer.Serialize(value, JsonSerializerOptions.Web));
        }
        return Task.FromResult<string?>(null);
    }

    private static readonly JsonSerializerOptions Schema = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 2,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
        AllowDuplicateProperties = false
    };

    public static Classification? Validate(string? json, string description)
    {
        if (json is not { Length: > 0 and <= 1024 }) return null;
        try
        {
            var value = JsonSerializer.Deserialize<Classification>(json, Schema);
            if (value == null || value.Priority is not ("Low" or "Medium" or "High" or "Critical") ||
                value.Category is not ("Mechanical" or "Electrical" or "Controls" or "Safety" or "Quality" or "Other") ||
                string.IsNullOrWhiteSpace(value.Evidence) || value.Evidence.Length > 100 ||
                value.Evidence.Any(char.IsControl) || !description.Contains(value.Evidence, StringComparison.Ordinal))
                return null;
            return value;
        }
        catch (JsonException) { return null; }
    }
}
