using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Events;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;

namespace Electrolink.Backend.UnitTests.Shared.Infrastructure.Events;

public class DomainEventBusTests
{
    private sealed record Happened(int N) : INotification;

    private readonly Fake<IPublisher> _publisher = new();

    private DomainEventBus CreateSut() => new(_publisher.Object, NullLogger<DomainEventBus>.Instance);

    [Fact]
    public void Raise_BeforeCommit_PublishesNothing()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        sut.Raise(new Happened(1));

        // Assert
        Assert.Empty(_publisher.Calls);
    }

    [Fact]
    public async Task PublishPendingAsync_AfterRaise_PublishesInOrder()
    {
        // Arrange
        var sut = CreateSut();
        sut.Raise(new Happened(1));
        sut.Raise(new Happened(2));

        // Act
        await sut.PublishPendingAsync();

        // Assert
        Assert.Equal([1, 2], _publisher.Calls.Select(c => ((Happened)c.Args[0]!).N));
    }

    [Fact]
    public async Task PublishPendingAsync_WhenHandlerFails_ContinuesWithNextEvent()
    {
        // Arrange
        _publisher.On(nameof(IPublisher.Publish), args => ((Happened)args[0]!).N == 1
            ? Task.FromException(new InvalidOperationException("handler")) : Task.CompletedTask);
        var sut = CreateSut();
        sut.Raise(new Happened(1));
        sut.Raise(new Happened(2));

        // Act
        await sut.PublishPendingAsync();

        // Assert
        Assert.Equal(2, _publisher.CallCount(nameof(IPublisher.Publish)));
    }
}
