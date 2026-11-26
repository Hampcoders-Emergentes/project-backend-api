using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using MediatR;

namespace Hampcoders.Electrolink.API.IoTDevices.Interfaces.Events;

/// <summary>Published after commit when a device that was offline (or never seen) sends a heartbeat.</summary>
public sealed record DeviceCameOnline(string DeviceId, string StoreId, DateTime AtUtc) : INotification;

/// <summary>Published after commit when an online device stays silent longer than the offline window (US21).</summary>
public sealed record DeviceWentOffline(string DeviceId, string StoreId, DateTime LastSeenAtUtc, DateTime DetectedAtUtc) : INotification;
