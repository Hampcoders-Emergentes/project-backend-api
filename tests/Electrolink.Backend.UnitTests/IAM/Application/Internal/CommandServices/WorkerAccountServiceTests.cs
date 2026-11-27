using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.IAM.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IAM.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.Extensions.Logging.Abstractions;

namespace Electrolink.Backend.UnitTests.IAM.Application.Internal.CommandServices;

public class WorkerCredentialTests
{
    [Theory]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("1234567a")]
    public void NormalizeDni_NotEightDigits_ThrowsArgumentException(string dni)
    {
        // Arrange
        var act = () => WorkerCredential.NormalizeDni(dni);

        // Act
        var exception = Record.Exception(act);

        // Assert
        Assert.IsType<ArgumentException>(exception);
    }

    [Theory]
    [InlineData("123")]
    [InlineData("1111")]
    [InlineData("1234")]
    [InlineData("9876")]
    [InlineData("12a4")]
    public void ValidatePin_WeakOrMalformed_ThrowsArgumentException(string pin)
    {
        // Arrange
        var act = () => WorkerCredential.ValidatePin(pin);

        // Act
        var exception = Record.Exception(act);

        // Assert
        Assert.IsType<ArgumentException>(exception);
    }

    [Fact]
    public void ValidatePin_FourMixedDigits_Accepts()
    {
        // Arrange
        var act = () => WorkerCredential.ValidatePin("4821");

        // Act
        var exception = Record.Exception(act);

        // Assert
        Assert.Null(exception);
    }
}

public class WorkerPinSignInTests
{
    private static User Worker() => User.ProvisionWorker("45678912", "Luis Rojas", Ids.Store, "pin-hash", HashedPassword.FromHash("unusable"),
        Ids.Actor, DateTime.UtcNow);

    [Fact]
    public void CompletePinSignIn_FifthWrongPin_LocksAccount()
    {
        // Arrange
        var worker = Worker();
        var now = DateTime.UtcNow;
        for (var i = 0; i < WorkerCredential.MaxFailedAttempts - 1; i++) worker.CompletePinSignIn(false, now);

        // Act
        Action act = () => worker.CompletePinSignIn(false, now);

        // Assert
        Assert.Throws<WorkerAccountLockedException>(act);
    }

    [Fact]
    public void CompletePinSignIn_CorrectPinWhileLocked_StillRejected()
    {
        // Arrange
        var worker = Worker();
        var now = DateTime.UtcNow;
        for (var i = 0; i < WorkerCredential.MaxFailedAttempts; i++) Record.Exception(() => { worker.CompletePinSignIn(false, now); });

        // Act
        Action act = () => worker.CompletePinSignIn(true, now.AddMinutes(1));

        // Assert
        Assert.Throws<WorkerAccountLockedException>(act);
    }

    [Fact]
    public void CompletePinSignIn_AfterLockoutExpires_AcceptsCorrectPin()
    {
        // Arrange
        var worker = Worker();
        var now = DateTime.UtcNow;
        for (var i = 0; i < WorkerCredential.MaxFailedAttempts; i++) Record.Exception(() => { worker.CompletePinSignIn(false, now); });

        // Act
        var accepted = worker.CompletePinSignIn(true, now + WorkerCredential.LockoutDuration + TimeSpan.FromSeconds(1));

        // Assert
        Assert.True(accepted);
    }

    [Fact]
    public void ProvisionWorker_Always_HasWorkerRoleAndStore()
    {
        // Arrange / Act
        var worker = Worker();

        // Assert
        Assert.Equal((AccessRole.Worker, Ids.Store), (worker.Role, worker.Worker!.StoreId));
    }
}

public class WorkerAccountServiceTests
{
    private readonly Fake<IUserRepository> _users = new();
    private readonly Fake<IHashingService> _hashing = new();
    private readonly Fake<ITokenService> _tokens = new();
    private readonly Fake<IStoreAccessFacade> _stores = new();

    public WorkerAccountServiceTests()
    {
        _hashing.On(nameof(IHashingService.HashPassword), a => "hash:" + a[0]);
        _hashing.On(nameof(IHashingService.VerifyPassword), a => "hash:" + a[0] == (string)a[1]!);
        _tokens.Returns(nameof(ITokenService.GenerateToken), "jwt").Returns(nameof(ITokenService.GenerateRefreshTokenValue), "refresh")
            .Returns(nameof(ITokenService.HashRefreshToken), "refresh-hash").Returns(nameof(ITokenService.RefreshTokenLifetime), TimeSpan.FromDays(14));
        _stores.Returns(nameof(IStoreAccessFacade.CanManage), true);
    }

    private WorkerAccountService CreateSut() => new(_users.Object, new Fake<IRefreshTokenRepository>().Object, _tokens.Object, _hashing.Object,
        new Fake<IUnitOfWork>().Object, new ExternalStoreAccessService(_stores.Object), NullLogger<WorkerAccountService>.Instance);

    private User GivenWorker(string pin = "4821")
    {
        var worker = User.ProvisionWorker("45678912", "Luis Rojas", Ids.Store, "hash:" + pin, HashedPassword.FromHash("x"), Ids.Actor, DateTime.UtcNow);
        _users.Returns(nameof(IUserRepository.FindWorkerByDniAsync), worker);
        return worker;
    }

    [Fact]
    public async Task Provision_ForForeignStore_ThrowsHierarchyNotFound()
    {
        // Arrange
        _stores.Returns(nameof(IStoreAccessFacade.CanManage), false);
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(new ProvisionWorkerCommand(Ids.Actor, Ids.Store, "45678912", "Luis Rojas", "4821"), CancellationToken.None);

        // Assert
        await Assert.ThrowsAsync<HierarchyNotFoundException>(act);
    }

    [Fact]
    public async Task Provision_DuplicateDni_ThrowsAndKeepsOriginal()
    {
        // Arrange
        GivenWorker();
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(new ProvisionWorkerCommand(Ids.Actor, Ids.Store, "45678912", "Other Name", "4821"), CancellationToken.None);

        // Assert
        await Assert.ThrowsAsync<WorkerAlreadyRegisteredException>(act);
        Assert.Empty(_users.CallsTo(nameof(IUserRepository.AddAsync)));
    }

    [Fact]
    public async Task Provision_Valid_StoresBcryptHashNotPin()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        await sut.Handle(new ProvisionWorkerCommand(Ids.Actor, Ids.Store, "45678912", "Luis Rojas", "4821"), CancellationToken.None);

        // Assert
        var added = _users.CallsTo(nameof(IUserRepository.AddAsync)).Single().Arg<User>();
        Assert.Equal("hash:4821", added.Worker!.PinHash);
    }

    [Fact]
    public async Task SignIn_UnknownDni_ThrowsInvalidCredentials()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(new WorkerSignInCommand("45678912", "4821"));

        // Assert
        await Assert.ThrowsAsync<InvalidCredentialsException>(act);
    }

    [Fact]
    public async Task SignIn_WrongPin_ThrowsInvalidCredentialsAndCountsFailure()
    {
        // Arrange
        var worker = GivenWorker();
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(new WorkerSignInCommand("45678912", "1357"));

        // Assert
        await Assert.ThrowsAsync<InvalidCredentialsException>(act);
        Assert.Equal(1, worker.Worker!.FailedPinAttempts);
    }

    [Fact]
    public async Task SignIn_CorrectPin_ReturnsTokenForWorker()
    {
        // Arrange
        var worker = GivenWorker();
        var sut = CreateSut();

        // Act
        var session = await sut.Handle(new WorkerSignInCommand("45678912", "4821"));

        // Assert
        Assert.Equal(("jwt", worker.Id), (session.Token, session.Worker.Id));
    }

    [Fact]
    public async Task SignIn_SuspendedWorkerWithCorrectPin_ThrowsInactiveAccount()
    {
        // Arrange
        GivenWorker().Suspend("left the company");
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(new WorkerSignInCommand("45678912", "4821"));

        // Assert
        await Assert.ThrowsAsync<InactiveAccountException>(act);
    }
}
