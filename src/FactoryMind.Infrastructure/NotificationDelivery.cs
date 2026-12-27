using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure;

// Reconcile committed facts. A new scope on every tick also recovers from ambiguous commits.
public sealed class NotificationDelivery(FactoryMindDbContext db)
{
    public Task<int> Deliver(CancellationToken token) => db.Database.ExecuteSqlRawAsync("""
        WITH events(recipient, factory, key, kind, entity, occurred) AS (
            SELECT h."TechnicianId", w."FactoryId", 'assignment:' || h."Id", 'Work assigned', w."Id", h."At"
            FROM "WorkOrderHistory" h JOIN "WorkOrder" w ON w."Id" = h."WorkOrderId"
            WHERE h."Action" IN ('ASSIGN','REASSIGN') AND h."TechnicianId" IS NOT NULL
            UNION ALL
            SELECT coalesce(w."TechnicianId", w."CreatorId"), w."FactoryId", 'late:' || w."Id",
                'Work overdue', w."Id", w."DueAt"
            FROM "WorkOrder" w WHERE w."DueAt" < now() AND w."Status" NOT IN ('COMPLETED','CLOSED')
            UNION ALL
            SELECT d."Actor", a."Factory", 'ingestion:' || a."Id", 'Ingestion ' || lower(a."Action"),
                a."EntityId", a."At"
            FROM "AuditEntry" a JOIN "DocumentAudit" d ON d."VersionId" = a."EntityId"
            WHERE a."Entity" = 'Ingestion' AND a."Action" IN ('READY','FAILED')
                AND d."Action" IN ('Uploaded','Approved')
        )
        INSERT INTO "Notice" ("Recipient","Factory","EventKey","Kind","EntityId","At","Read")
        SELECT recipient, factory, key, kind, entity, occurred, false FROM events
        WHERE NOT EXISTS (SELECT FROM "Notice" n WHERE n."Recipient" = recipient AND n."EventKey" = key)
        ORDER BY occurred, key, recipient LIMIT 500
        ON CONFLICT ("Recipient","EventKey") DO NOTHING
        """, token);
}
