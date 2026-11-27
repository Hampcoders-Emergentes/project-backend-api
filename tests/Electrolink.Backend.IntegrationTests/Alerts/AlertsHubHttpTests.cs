using System.Net;
using System.Text.Json;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Alerts;

/// <summary>Workers receive the store's realtime alerts on /hubs/alerts, scoped to the store of their account.</summary>
[Collection(ApiCollection.Name)]
public sealed class AlertsHubHttpTests(ElectroLinkApiFactory factory)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Worker_can_negotiate_the_hub()
    {
        var (_, workerDni, _) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, workerDni);

        using var request = Authorized(HttpMethod.Post, "/hubs/alerts/negotiate?negotiateVersion=1", worker.Token);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Worker_receives_ReceiveAlert_for_a_critical_leakage_in_its_store_without_joining()
    {
        var (manager, workerDni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, workerDni);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);

        await using var connection = Connect(worker.Token);
        var received = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>("ReceiveAlert", alert => received.TrySetResult(alert));
        await connection.StartAsync();

        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-2), 0.75f);

        var alert = await received.Task.WaitAsync(Wait);
        Assert.Equal(equipment.EquipmentId, alert.GetProperty("equipmentId").GetString());
        Assert.True(alert.GetProperty("isCriticalLeakage").GetBoolean());
    }

    [Fact]
    public async Task Worker_JoinStore_accepts_its_own_store_and_rejects_any_other()
    {
        var (_, workerDni, storeId) = await ManagerWithWorkerAsync(_client);
        var (_, _, otherStoreId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, workerDni);

        await using var connection = Connect(worker.Token);
        await connection.StartAsync();

        await connection.InvokeAsync("JoinStore", storeId);
        var error = await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync("JoinStore", otherStoreId));
        Assert.Contains("Store not found", error.Message);
    }

    [Fact]
    public async Task Worker_does_not_receive_alerts_of_another_store()
    {
        var (_, workerDni, _) = await ManagerWithWorkerAsync(_client);
        var (otherManager, _, otherStoreId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, workerDni);
        var otherEquipment = await MonitoredEquipmentAsync(_client, otherManager.Token, otherStoreId);

        // The other store's manager is connected too, to know when the alert has been pushed.
        await using var managerConnection = Connect(otherManager.Token);
        var managerReceived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        managerConnection.On<JsonElement>("ReceiveAlert", _ => managerReceived.TrySetResult());
        await managerConnection.StartAsync();
        await managerConnection.InvokeAsync("JoinStore", otherStoreId);

        await using var workerConnection = Connect(worker.Token);
        var workerReceived = false;
        workerConnection.On<JsonElement>("ReceiveAlert", _ => workerReceived = true);
        await workerConnection.StartAsync();

        await SendReadingAsync(_client, otherEquipment, DateTime.UtcNow.AddSeconds(-2), 0.75f);

        await managerReceived.Task.WaitAsync(Wait);
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.False(workerReceived);
    }

    [Fact]
    public async Task Manager_still_joins_only_owned_stores()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var (_, _, otherStoreId) = await ManagerWithWorkerAsync(_client);

        await using var connection = Connect(manager.Token);
        await connection.StartAsync();

        await connection.InvokeAsync("JoinStore", storeId);
        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync("JoinStore", otherStoreId));
    }

    private HubConnection Connect(string token) => new HubConnectionBuilder()
        .WithUrl(new Uri(factory.Server.BaseAddress, "hubs/alerts"), options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
            options.AccessTokenProvider = () => Task.FromResult<string?>(token);
        })
        .Build();
}
