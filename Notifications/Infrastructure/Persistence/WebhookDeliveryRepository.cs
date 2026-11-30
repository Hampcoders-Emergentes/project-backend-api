using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Persistence;

public sealed class WebhookDeliveryRepository(ElectroLinkDbContext context) : IWebhookDeliveryRepository
{
    public void Add(WebhookDelivery delivery) => context.Set<WebhookDelivery>().Add(delivery);

    public Task<List<WebhookDelivery>> Due(DateTime nowUtc, int take, CancellationToken ct) => context.Set<WebhookDelivery>()
        .Where(d => d.Status == WebhookDelivery.Pending && d.NextAttemptAtUtc <= nowUtc)
        .OrderBy(d => d.NextAttemptAtUtc).Take(take).ToListAsync(ct);

    public Task<List<WebhookDelivery>> ForSubject(string subjectId, CancellationToken ct) => context.Set<WebhookDelivery>().AsNoTracking()
        .Where(d => d.SubjectId == subjectId).OrderBy(d => d.CreatedAtUtc).ToListAsync(ct);

    public Task Save(CancellationToken ct) => context.SaveChangesAsync(ct);
}
