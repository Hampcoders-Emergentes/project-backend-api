using MediatR;

namespace Hampcoders.Electrolink.API.Shared.Application.Events;

/// <summary>
///     In-process event bus over MediatR. Events raised during a unit of work are held until it commits, then published;
///     a handler failure after the commit is logged and never undoes or fails the committed work.
/// </summary>
public interface IDomainEventBus
{
    /// <summary>Queues an event for publication after the current unit of work commits.</summary>
    void Raise(INotification domainEvent);

    /// <summary>Publishes every queued event (including events raised by the handlers themselves).</summary>
    Task PublishPendingAsync(CancellationToken ct = default);

    /// <summary>Drops every queued event: the transaction that raised them was rolled back.</summary>
    void DiscardPending();
}
