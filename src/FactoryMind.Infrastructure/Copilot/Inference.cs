using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FactoryMind.Application.Copilot;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FactoryMind.Infrastructure.Copilot;

internal static class Inference
{
    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddLogging();
        services.AddSingleton(sp => new InferenceBudget(configuration,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<InferenceBudget>>()));
        services.AddSingleton<IClassificationProvider, OfflineClassification>();
        var mode = configuration["Copilot:Mode"] ?? "Offline";
        if (mode == "Offline")
        {
            services.AddSingleton<ILLMClient>(sp => new BudgetedClient(new OfflineClient(),
                sp.GetRequiredService<InferenceBudget>(), 1));
            return;
        }
        if (mode != "Local" ||
            !Uri.TryCreate(configuration["Copilot:Endpoint"], UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme is not ("http" or "https") || endpoint.Host is not ("127.0.0.1" or "[::1]") ||
            endpoint.Port <= 0 || endpoint.UserInfo.Length + endpoint.Query.Length + endpoint.Fragment.Length != 0 ||
            !int.TryParse(configuration["Copilot:TimeoutSeconds"] ?? "10", out var seconds) || seconds is < 1 or > 60 ||
            !int.TryParse(configuration["Copilot:Retries"] ?? "2", out var retries) || retries is < 0 or > 2)
            throw new InvalidOperationException("Invalid local copilot configuration.");
        services.AddSingleton(new LocalLimits(TimeSpan.FromSeconds(seconds), retries));
        services.AddTransient<ILLMClient>(sp => new BudgetedClient(sp.GetRequiredService<LocalClient>(),
            sp.GetRequiredService<InferenceBudget>(), 1 + retries));
        services.AddHttpClient<LocalClient>((sp, http) =>
        {
            http.BaseAddress = endpoint;
            http.Timeout = Timeout.InfiniteTimeSpan;
            http.MaxResponseContentBufferSize = Math.Min(8192, sp.GetRequiredService<InferenceBudget>().OutputLimit);
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            UseProxy = false, AllowAutoRedirect = false, UseCookies = false,
            MaxConnectionsPerServer = 4, MaxResponseHeadersLength = 16
        }).RemoveAllLoggers();
    }

    private sealed class OfflineClient : ILLMClient
    {
        public string Mode => "Offline";
        public Task<InferenceResult> GenerateAsync(InferenceRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new InferenceResult(request.UntrustedEvidence.Take(1).Select(e => e.ChunkId).ToArray()));
        }
    }
}

public sealed record LocalLimits(TimeSpan Timeout, int Retries);

public sealed class LocalClient(HttpClient http, LocalLimits limits) : ILLMClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 4
    };

    public string Mode => "Local";

    public async Task<InferenceResult> GenerateAsync(InferenceRequest request, CancellationToken token)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
        budget.CancelAfter(limits.Timeout);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                budget.Token.ThrowIfCancellationRequested();
                var delay = TimeSpan.FromMilliseconds(150 * (1 << attempt));
                try
                {
                    using var response = await http.PostAsJsonAsync("", request, budget.Token);
                    if (response.IsSuccessStatusCode)
                        return await response.Content.ReadFromJsonAsync<InferenceResult>(Json, budget.Token)
                            ?? throw new InferenceUnavailableException();
                    if (attempt >= limits.Retries || response.StatusCode is not
                        (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway
                        or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout or HttpStatusCode.InternalServerError))
                        throw new InferenceUnavailableException();
                    var retry = response.Headers.RetryAfter;
                    var backoff = retry?.Delta ?? retry?.Date - DateTimeOffset.UtcNow;
                    if (backoff > limits.Timeout) throw new InferenceUnavailableException();
                    if (backoff > delay) delay = backoff.Value;
                }
                catch (HttpRequestException ex) when (attempt < limits.Retries &&
                    ex.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.ResponseEnded) { }
                await Task.Delay(delay, budget.Token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException
            or NotSupportedException or FormatException)
        {
            throw new InferenceUnavailableException();
        }
    }
}
