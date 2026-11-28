using Hampcoders.Electrolink.API.Shared.Application.Events;
using MediatR;

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Events;

public sealed class DomainEventBus(IPublisher publisher, ILogger<DomainEventBus> logger) : IDomainEventBus
{
    private readonly List<INotification> _pending = [];

    public void Raise(INotification domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _pending.Add(domainEvent);
    }

    public void DiscardPending() => _pending.Clear();

    public async Task PublishPendingAsync(CancellationToken ct = default)
    {
        while (_pending.Count > 0)
        {
            var batch = _pending.ToArray();
            _pending.Clear();
            foreach (var domainEvent in batch)
            {
                try
                {
                    await publisher.Publish(domainEvent, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "[Events] A handler of {Event} failed after commit", domainEvent.GetType().Name);
                }
            }
        }
    }
}
