using System.ComponentModel.DataAnnotations;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Copilot;
using FactoryMind.Application.Identity;
using FactoryMind.Application.Incidents.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Copilot;

internal sealed class IncidentAssistance(FactoryMindDbContext db, IAccounts accounts, IIncidents incidents,
    IWorkOrders orders, IClassificationProvider provider, InferenceBudget budget) : IIncidentAssistance
{
    private async Task<IncidentDetails> Source(IncidentScope scope, Guid id)
    {
        if ((await accounts.FactoriesAsync(scope.Actor, scope.Factory, "Supervisor")).Length == 0)
        {
            if ((await accounts.FactoriesAsync(scope.Actor, scope.Factory)).Length == 0) throw new KeyNotFoundException();
            throw new AccessDeniedException();
        }
        return await incidents.Get(scope, id);
    }

    private async Task LockSource(IncidentScope scope, Guid id, Guid version, CancellationToken token)
    {
        var locked = await db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "Incident"
            WHERE "Id"={id} AND "FactoryId"={scope.Factory} AND "Version"={version} FOR UPDATE
            """).ToArrayAsync(token);
        if (locked.Length != 1) throw new ConflictException();
    }

    public async Task<AssistanceInfo> History(IncidentScope scope, Guid incident, CancellationToken token)
    {
        await Source(scope, incident);
        var suggestions = await db.Set<IncidentSuggestion>()
            .Where(s => s.FactoryId == scope.Factory && s.IncidentId == incident)
            .OrderByDescending(s => s.GeneratedAt)
            .Select(s => new SuggestionInfo(s.Id, s.Version, s.Category, s.Priority, s.Evidence, s.PromptVersion,
                s.GeneratedBy, s.GeneratedAt, s.Decision, s.ReviewedBy, s.ReviewedAt, s.Reason,
                s.FinalCategory, s.FinalPriority)).ToArrayAsync(token);
        var reports = await db.Set<HandoverReport>().Where(r => r.FactoryId == scope.Factory && r.IncidentId == incident)
            .OrderByDescending(r => r.ConfirmedAt).Select(r => new HandoverInfo(r.Id, r.Title, r.Body,
                r.SourceCode, r.Version, r.PromptVersion, r.ConfirmedBy, r.ConfirmedAt)).ToArrayAsync(token);
        return new(suggestions, reports);
    }

    public async Task<Guid?> Suggest(IncidentScope scope, Guid incident, CancellationToken token)
    {
        var source = await Source(scope, incident);
        if (source.Report.Status != "REPORTED") throw new ConflictException();
        var input = new ClassificationInput(source.Report.Description, source.Report.ProductionStopped,
            PromptVersions.Classification);
        string? output;
        try
        {
            output = await budget.Run(input.PromptVersion, input, () => provider.Generate(input, token));
        }
        catch (Exception error) when (error is not InferenceBudgetException)
        {
            token.ThrowIfCancellationRequested();
            throw new InferenceUnavailableException();
        }
        var value = OfflineClassification.Validate(output, input.Description);
        if (value == null) return null;

        await using var tx = await db.Database.BeginTransactionAsync(token);
        await LockSource(scope, incident, source.Version, token);
        var suggestion = new IncidentSuggestion
        {
            FactoryId = scope.Factory, IncidentId = incident, AssetId = source.Report.AssetId,
            Version = source.Version, Category = value.Category, Priority = value.Priority, Evidence = value.Evidence,
            PromptVersion = input.PromptVersion, GeneratedBy = scope.Actor
        };
        db.Record(scope.Actor, scope.Factory, "Suggestion", suggestion.Id, "GENERATE");
        db.Add(suggestion);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return suggestion.Id;
    }

    public async Task Review(IncidentScope scope, Guid incident, Guid suggestion, ReviewSuggestion review,
        CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var source = await Source(scope, incident);
        if (source.Report.Status != "REPORTED" || source.Version != review.Version) throw new ConflictException();
        await LockSource(scope, incident, review.Version, token);
        var item = await db.Set<IncidentSuggestion>().SingleOrDefaultAsync(s => s.Id == suggestion &&
            s.IncidentId == incident && s.FactoryId == scope.Factory, token) ?? throw new KeyNotFoundException();
        if (item.Version != review.Version || item.Decision != "Pending") throw new ConflictException();
        if (review.Decision is not ("Accepted" or "Edited" or "Rejected") ||
            string.IsNullOrWhiteSpace(review.Reason) || review.Reason.Length > 2000 || review.Reason.Contains('\0'))
            throw new ValidationException();
        db.Record(scope.Actor, scope.Factory, "Suggestion", item.Id, review.Decision);
        item.Decision = review.Decision;
        item.ReviewedBy = scope.Actor;
        item.ReviewedAt = DateTimeOffset.UtcNow;
        item.Reason = review.Reason.Trim();
        if (review.Decision == "Rejected")
        {
            if (review.Category != null || review.Priority != null || review.SlaTarget != null)
                throw new ValidationException();
            await db.SaveChangesAsync(token);
        }
        else
        {
            var changed = review.Category != item.Category || review.Priority != item.Priority;
            if (changed != (review.Decision == "Edited") ||
                review.Category == null || review.Priority == null || review.SlaTarget == null)
                throw new ValidationException();
            item.FinalCategory = review.Category;
            item.FinalPriority = review.Priority;
            // The incident module validates enums, future SLA and lifecycle and saves the review atomically.
            await incidents.Triage(scope, incident, new(review.Version, review.Category, review.Priority,
                item.Reason, review.SlaTarget));
        }
        await tx.CommitAsync(token);
    }

    public async Task<BusinessDraft> Preview(IncidentScope scope, Guid incident, string kind, CancellationToken token)
    {
        var source = await Source(scope, incident);
        var report = source.Report;
        if (report.Status is not ("TRIAGED" or "LINKED_TO_WORK_ORDER") || source.Category == null ||
            report.Priority == null || source.Notes == null || source.SlaTarget == null) throw new ConflictException();
        var prompt = kind switch
        {
            "handover" => PromptVersions.Handover,
            "work-order" => PromptVersions.WorkOrder,
            _ => throw new ValidationException()
        };
        var facts = new { report.Code, report.AssetCode, report.DetectedAt, report.Status, report.ProductionStopped,
            report.Priority, source.Category, source.Notes, source.SlaTarget, source.Version };
        return await budget.Run(prompt, facts, () =>
        {
            token.ThrowIfCancellationRequested();
            var label = kind == "handover" ? "Shift handover" : "Corrective work";
            var title = $"{label} · {report.AssetCode} · {source.Category}";
            var body = $"AI-generated draft (offline) · {prompt}\nSource: {report.Code} · {source.Version:D}\n" +
                $"Asset: {report.AssetCode} · {source.Category} · {report.Priority}\n" +
                $"SLA: {source.SlaTarget:O}\n" +
                (kind == "handover" ? $"Status: {report.Status}\nDetected: {report.DetectedAt:O}\n" +
                    $"Production stopped at report: {(report.ProductionStopped ? "Yes" : "No")}\n" : "") +
                $"Supervisor triage notes:\n{source.Notes}";
            return Task.FromResult(new BusinessDraft(kind, title, body, report.Priority, incident,
                report.Code, source.Version, prompt));
        });
    }

    public async Task<Guid> Confirm(IncidentScope scope, Guid incident, string kind, ConfirmDraft input,
        CancellationToken token)
    {
        // Never trust draft text or source fields posted back by a client.
        var draft = await Preview(scope, incident, kind, token);
        if (!input.Confirmed) throw new ValidationException();
        if (draft.Version != input.Version || draft.PromptVersion != input.PromptVersion) throw new ConflictException();
        var source = await Source(scope, incident);
        if (kind == "work-order")
        {
            if (string.IsNullOrWhiteSpace(input.DueAt)) throw new ValidationException();
            // The standard transaction locks and links this tracked incident using its concurrency token.
            var result = await orders.Create(new(scope.Actor, scope.Factory), $"copilot:{incident:N}:{input.Version:N}",
                new(source.Report.AssetId, draft.Title, draft.Body, draft.Priority, input.DueAt, incident), aiConfirmed: true);
            return result.Order.Id;
        }
        if (input.DueAt != null) throw new ValidationException();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await LockSource(scope, incident, input.Version, token);
        var report = new HandoverReport
        {
            FactoryId = scope.Factory, AssetId = source.Report.AssetId, IncidentId = incident,
            SourceCode = draft.SourceCode, Version = draft.Version, PromptVersion = draft.PromptVersion,
            Title = draft.Title, Body = draft.Body, ConfirmedBy = scope.Actor
        };
        db.Record(scope.Actor, scope.Factory, "Handover", report.Id, "CONFIRM");
        db.Add(report);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return report.Id;
    }
}
