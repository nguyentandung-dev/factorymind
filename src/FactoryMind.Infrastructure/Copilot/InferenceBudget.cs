using System.Text.Json;
using FactoryMind.Application.Copilot;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace FactoryMind.Infrastructure.Copilot;

// Charge one unit per serialized UTF-8 byte. A conservative proxy, independent of model tokenizers.
public sealed class InferenceBudget
{
    private readonly int inputLimit;
    public int OutputLimit { get; }
    private readonly int totalLimit;
    private readonly ILogger<InferenceBudget> log;

    public InferenceBudget(IConfiguration config, ILogger<InferenceBudget> logger)
    {
        int Limit(string name, int fallback) => config["Copilot:" + name] is not { } raw ? fallback :
            int.TryParse(raw, out var value) && value is >= 1 and <= 1_000_000 ? value :
                throw new InvalidOperationException("Invalid copilot token limit.");
        inputLimit = Limit("MaxInputTokens", 32768);
        OutputLimit = Limit("MaxOutputTokens", 8192);
        totalLimit = Limit("MaxBudgetTokens", 122880);
        log = logger;
    }

    public async Task<T> Run<T>(string version, object input, Func<Task<T>> generate, int attempts = 1)
    {
        var incoming = JsonSerializer.SerializeToUtf8Bytes(input, JsonSerializerOptions.Web).Length;
        var outgoing = 0;
        var outcome = "failed";
        try
        {
            if (incoming > inputLimit || (long)(incoming + OutputLimit) * attempts > totalLimit)
            {
                outcome = "limited";
                throw new InferenceBudgetException();
            }
            var result = await generate();
            outgoing = result is string raw ? System.Text.Encoding.UTF8.GetByteCount(raw) :
                JsonSerializer.SerializeToUtf8Bytes(result, JsonSerializerOptions.Web).Length;
            if (outgoing > OutputLimit)
            {
                outcome = "limited";
                throw new InferenceBudgetException();
            }
            outcome = "completed";
            return result;
        }
        finally
        {
            log.LogInformation("Copilot {Version} {Outcome} input units {Input} output units {Output}",
                version, outcome, incoming, outgoing);
        }
    }
}

internal sealed class BudgetedClient(ILLMClient inner, InferenceBudget budget, int attempts) : ILLMClient
{
    public string Mode => inner.Mode;
    public Task<InferenceResult> GenerateAsync(InferenceRequest request, CancellationToken token) =>
        budget.Run(PromptVersions.Evidence, request, () => inner.GenerateAsync(request, token), attempts);
}
