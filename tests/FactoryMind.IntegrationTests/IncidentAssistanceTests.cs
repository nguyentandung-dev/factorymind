using System.Net.Http.Json;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Copilot;
using FactoryMind.Application.Incidents.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static System.Net.HttpStatusCode;

namespace FactoryMind.IntegrationTests;

public partial class AdministrationTests
{
    [Theory]
    [InlineData("Accepted", "Mechanical", "High")]
    [InlineData("Edited", "Safety", "Critical")]
    [InlineData("Rejected", null, null)]
    public async Task IncidentAssistantSeparatesAndAuditsSupervisorDecisions(string decision, string? category, string? priority)
    {
        using var op = await Client("Operator");
        using var supervisor = await Client("Supervisor");
        using var manager = await Client("Manager");
        using var other = await Client("Other");
        var incident = await Submit(op, await Machine("ai-" + decision));
        var path = $"{Incidents}/{incident.Report.Id}";
        var root = path + "/assistance";
        var generate = root + "/suggestions";
        Assert.Equal(Forbidden, (await op.PostAsync(generate, null)).StatusCode);
        Assert.Equal(NotFound, (await other.GetAsync(root)).StatusCode);
        var response = await supervisor.PostAsync(generate, null);
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        var initial = Assert.Single((await supervisor.GetFromJsonAsync<AssistanceInfo>(root))!.Suggestions);
        Assert.Equal("Mechanical", initial.Category);
        Assert.Equal("High", initial.Priority);
        Assert.Equal("Pending", initial.Decision);
        Assert.Equal(Conflict, (await supervisor.PostAsync(generate, null)).StatusCode);
        var before = (await supervisor.GetFromJsonAsync<IncidentDetails>(path))!;
        Assert.Null(before.Category);
        Assert.Null(before.Report.Priority);
        Assert.Equal(incident.Version, before.Version);
        var review = $"{generate}/{initial.Id}/review";
        var input = new ReviewSuggestion(before.Version, decision, "Supervisor check", category, priority,
            category == null ? null : Review(before.Version).SlaTarget);
        foreach (var user in new[] { op, manager })
            Assert.Equal(Forbidden, (await user.PostAsJsonAsync(review, input)).StatusCode);
        Assert.Equal(NotFound, (await other.PostAsJsonAsync(review, input)).StatusCode);
        Assert.Equal(Conflict, (await supervisor.PostAsJsonAsync(review, input with { Version = Guid.NewGuid() })).StatusCode);
        Assert.Equal(BadRequest, (await supervisor.PostAsJsonAsync(review, input with { Priority = "Invalid" })).StatusCode);
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(review, input)).StatusCode);
        Assert.Equal(Conflict, (await supervisor.PostAsJsonAsync(review, input)).StatusCode);
        var final = (await supervisor.GetFromJsonAsync<IncidentDetails>(path))!;
        Assert.Equal(category, final.Category);
        Assert.Equal(priority, final.Report.Priority);
        Assert.Equal(decision == "Rejected" ? "REPORTED" : "TRIAGED", final.Report.Status);
        using var admin = await Client();
        var entries = await admin.GetStringAsync($"{AuditLog}?entity=Suggestion&entityId={initial.Id}&action={decision}");
        Assert.Contains(decision, entries);
        Assert.DoesNotContain("Supervisor check", entries);
        Assert.DoesNotContain("evidence", entries);
        var audit = Assert.Single((await supervisor.GetFromJsonAsync<AssistanceInfo>(root))!.Suggestions);
        Assert.Equal(initial.Category, audit.Category);
        Assert.Equal(initial.Priority, audit.Priority);
        Assert.Equal(category, audit.FinalCategory);
        Assert.Equal(priority, audit.FinalPriority);
        Assert.Equal(decision, audit.Decision);
        Assert.Equal(initial.GeneratedBy, audit.ReviewedBy);
        Assert.NotNull(audit.ReviewedAt);
        Assert.Equal(input.Reason, audit.Reason);
        if (decision == "Rejected")
            Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(path + "/triage", Review(before.Version))).StatusCode);
    }

    private sealed class BadClassification(string? output) : IClassificationProvider
    {
        public Task<string?> Generate(ClassificationInput input, CancellationToken token) =>
            output == "fail" ? throw new IOException("Private provider diagnostic") : Task.FromResult(output);
    }

    [Fact]
    public async Task IncidentAssistantAbstainsOnInvalidSchemaAndPermitsManualTriageAfterFailure()
    {
        using var op = await Client("Operator");
        using var supervisor = await Client("Supervisor");
        var incident = await Submit(op, await Machine("ai-invalid"));
        var path = $"{Incidents}/{incident.Report.Id}";
        foreach (var output in new string?[] { null, "{bad", "{}", "fail",
            """{"category":"Mechanical","priority":"Urgent","evidence":"leak"}""",
            """{"category":"Mechanical","priority":"High","evidence":"missing"}""",
            """{"category":"Mechanical","priority":"High","evidence":"leak","assign":true}""",
            """{"category":"Other","category":"Mechanical","priority":"High","evidence":"leak"}""" })
        {
            await using var invalid = fixture.Host.WithWebHostBuilder(b =>
                b.ConfigureTestServices(s => s.AddSingleton<IClassificationProvider>(new BadClassification(output))));
            using var user = invalid.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost") });
            user.DefaultRequestHeaders.Authorization = supervisor.DefaultRequestHeaders.Authorization;
            var result = await user.PostAsync(path + "/assistance/suggestions", null);
            Assert.Equal(output == "fail" ? ServiceUnavailable : NoContent, result.StatusCode);
            Assert.DoesNotContain("diagnostic", await result.Content.ReadAsStringAsync());
        }
        Assert.Empty((await supervisor.GetFromJsonAsync<AssistanceInfo>(path + "/assistance"))!.Suggestions);
        Assert.Equal(incident.Version, (await supervisor.GetFromJsonAsync<IncidentDetails>(path))!.Version);
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(path + "/triage", Review(incident.Version))).StatusCode);
    }

    [Fact]
    public async Task IncidentAssistantDraftsAreReadOnlyUntilExplicitConfirmation()
    {
        using var op = await Client("Operator");
        using var supervisor = await Client("Supervisor");
        using var other = await Client("Other");
        var asset = await Machine("ai-drafts");
        var incident = await Submit(op, asset);
        var path = $"{Incidents}/{incident.Report.Id}";
        var root = path + "/assistance";
        var handover = root + "/drafts/handover";
        var work = root + "/drafts/work-order";
        Assert.Equal(Conflict, (await supervisor.PostAsync(work, null)).StatusCode);
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(path + "/triage", Review(incident.Version))).StatusCode);
        var triaged = (await supervisor.GetFromJsonAsync<IncidentDetails>(path))!;
        foreach (var endpoint in new[] { handover, work })
        {
            Assert.Equal(Forbidden, (await op.PostAsync(endpoint, null)).StatusCode);
            Assert.Equal(NotFound, (await other.PostAsync(endpoint, null)).StatusCode);
            var draft = (await (await supervisor.PostAsync(endpoint, null)).Content.ReadFromJsonAsync<BusinessDraft>())!;
            Assert.Equal(incident.Report.Id, draft.SourceId);
            Assert.Contains("AI-generated draft", draft.Body);
            Assert.Contains(incident.Report.Code, draft.Body);
            Assert.Contains(triaged.Notes!, draft.Body);
            var confirm = new ConfirmDraft(draft.Version, draft.PromptVersion, false);
            Assert.Equal(BadRequest, (await supervisor.PostAsJsonAsync(endpoint + "/confirm", confirm)).StatusCode);
            Assert.Equal(Forbidden, (await op.PostAsJsonAsync(endpoint + "/confirm", confirm with { Confirmed = true })).StatusCode);
            Assert.Equal(Conflict, (await supervisor.PostAsJsonAsync(endpoint + "/confirm",
                confirm with { Confirmed = true, Version = incident.Version })).StatusCode);
        }
        Assert.Empty((await supervisor.GetFromJsonAsync<AssistanceInfo>(root))!.Handovers);
        Assert.Equal(triaged.Version, (await supervisor.GetFromJsonAsync<IncidentDetails>(path))!.Version);
        var save = new ConfirmDraft(triaged.Version, PromptVersions.Handover, true);
        var report = await Create(supervisor, handover + "/confirm", save);
        Assert.Equal(report, Assert.Single((await supervisor.GetFromJsonAsync<AssistanceInfo>(root))!.Handovers).Id);
        Assert.Equal(Conflict, (await supervisor.PostAsJsonAsync(handover + "/confirm", save)).StatusCode);
        var assetPath = $"{Sites}/{fixture.A}/assets/{asset}";
        var before = await supervisor.GetFromJsonAsync<AssetInfo>(assetPath);
        var saveOrder = new ConfirmDraft(triaged.Version, PromptVersions.WorkOrder, true, Corrective(asset).DueAt);
        var id = await Create(supervisor, work + "/confirm", saveOrder);
        var order = (await supervisor.GetFromJsonAsync<OrderDetails>($"{Orders}/{id}"))!;
        Assert.Equal("DRAFT", order.Order.Status);
        Assert.Null(order.Order.TechnicianId);
        Assert.Equal(incident.Report.Id, order.Order.IncidentId);
        Assert.Contains("AI-generated draft", order.Order.Description);
        Assert.Equal("CREATE", Assert.Single(order.History).Action);
        Assert.Equal(before!.Version, (await supervisor.GetFromJsonAsync<AssetInfo>(assetPath))!.Version);
        Assert.Equal(Conflict, (await supervisor.PostAsJsonAsync(work + "/confirm", saveOrder)).StatusCode);
    }
}
