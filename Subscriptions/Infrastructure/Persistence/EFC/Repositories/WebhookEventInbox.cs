using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Entities;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Hampcoders.Electrolink.API.Subscriptions.Infrastructure.Persistence.EFC.Repositories;

public class WebhookEventInbox(ElectroLinkDbContext context) : IWebhookEventInbox
{
    public async Task<bool> ProcessOnceAsync(string eventId, string eventType, Func<Task> handler)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();

        // A concurrent delivery of the same event blocks here until the first one commits (0 rows) or rolls back (1 row).
        var inserted = await context.Database.ExecuteSqlRawAsync(InsertSql(), eventId, eventType, DateTime.UtcNow);

        if (inserted == 0)
            return false;

        await handler();

        await transaction.CommitAsync();
        return true;
    }

    /// <summary>Table and column names come from the EF model (schema and naming convention), never from input.</summary>
    private string InsertSql()
    {
        var entity = context.Model.FindEntityType(typeof(ProcessedWebhookEvent))!;
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        string Column(string property) => "\"" + entity.FindProperty(property)!.GetColumnName(table) + "\"";
        var eventIdColumn = Column(nameof(ProcessedWebhookEvent.EventId));
        return $"INSERT INTO \"{entity.GetSchema()}\".\"{entity.GetTableName()}\" ({eventIdColumn}, " +
               $"{Column(nameof(ProcessedWebhookEvent.EventType))}, {Column(nameof(ProcessedWebhookEvent.ReceivedAt))}) " +
               $"VALUES ({{0}}, {{1}}, {{2}}) ON CONFLICT ({eventIdColumn}) DO NOTHING";
    }
}
