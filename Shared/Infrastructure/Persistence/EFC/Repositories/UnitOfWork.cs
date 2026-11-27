using Hampcoders.Electrolink.API.Shared.Application.Events;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Repositories;

/// <summary>
///     Commits the tracked changes, then hands the domain events of the saved aggregates to the
///     <see cref="IDomainEventBus"/>, which publishes them once the data is durable.
/// </summary>
public class UnitOfWork(ElectroLinkDbContext context, IDomainEventBus events) : IUnitOfWork
{
    /// <inheritdoc />
    public async Task CompleteAsync()
    {
        var aggregates = context.ChangeTracker.Entries<BaseAggregateRoot>()
            .Select(e => e.Entity).Where(a => a.DomainEvents.Count > 0).ToList();
        await context.SaveChangesAsync();
        foreach (var aggregate in aggregates)
        {
            foreach (var domainEvent in aggregate.DomainEvents) events.Raise(domainEvent);
            aggregate.ClearDomainEvents();
        }
        // Inside an explicit transaction the data is not durable yet; the owner of the transaction publishes.
        if (context.Database.CurrentTransaction == null) await events.PublishPendingAsync();
    }
}
