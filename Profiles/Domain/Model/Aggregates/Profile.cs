using Hampcoders.Electrolink.API.Profiles.Domain.Model.Events;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Domain.Services;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;

public partial class Profile : BaseAggregateRoot, ICompletable
{
    // ── Identity ──────────────────────────────────────────
    public ProfileId ProfileId { get; protected set; }
    public UserId UserId { get; private set; }

    // ── States ────────────────────────────────────────────
    public EProfileStatus Status { get; private set; }

    // ── Personal Data ─────
    public PersonalData? PersonalData { get; private set; }
    
    // ── Profile Picture ──
    public ProfilePhoto? Photo { get; private set; }

    private Profile()
    {
    }

    // ── Factory Method ────────────────────────────────────
    public static Profile Create(UserId userId)
    {
        var profile = new Profile
        {
            ProfileId = ProfileId.NewProfileId(),
            UserId = userId,
            Status = EProfileStatus.Incomplete,
            PersonalData = null,
        };

        profile.RaiseDomainEvent(new ProfileCreatedAsIncompleteEvent(
            profile.ProfileId, profile.UserId));

        return profile;
    }

    // ── Completion ────────────────────────────────────────
    /// <summary>Completes an incomplete profile with the person's data (store managers and kitchen workers alike).</summary>
    public async Task Complete(PersonalData personalData, IProfileUniquenessChecker uniquenessChecker)
    {
        ArgumentNullException.ThrowIfNull(personalData);
        EnsureStatus(EProfileStatus.Incomplete);
        await uniquenessChecker.EnsureDniIsUniqueAsync(personalData.Dni, ProfileId);
        PersonalData = personalData;
        Status = EProfileStatus.Active;

        RaiseDomainEvent(new ProfileCompletedEvent(ProfileId.Value, UserId.Value, DateTime.UtcNow));
    }

    // ── Photo Management ──────────────────────────────────
    public void UpdateProfilePhoto(ProfilePhoto newPhoto)
    {
        if (newPhoto is null)
            throw new ArgumentNullException(nameof(newPhoto));

        Photo = newPhoto;
        RaiseDomainEvent(new ProfilePhotoUpdatedEvent(ProfileId, newPhoto.PublicUrl, newPhoto.ProviderId));
    }

    public string? RemoveProfilePhoto()
    {
        if (Photo is null)
            return null;

        var oldProviderId = Photo.ProviderId;
        Photo = null;
        RaiseDomainEvent(new ProfilePhotoRemovedEvent(ProfileId, oldProviderId));
        return oldProviderId;
    }

    // ── Personal Data Updates ─────────────────────────────
    public void UpdatePersonalData(string? firstName, string? lastName, PhoneNumber? phone, Address? address)
    {
        EnsureStatus(EProfileStatus.Active);
        PersonalData = PersonalData!.Update(firstName, lastName, phone, address);
        RaiseDomainEvent(new ProfilePersonalDataUpdatedEvent(
            ProfileId,
            firstName,
            lastName,
            phone?.Value));
    }

    // ── State Transitions (ICompletable) ──────────────────
    public void Deactivate()
    {
        EnsureStatus(EProfileStatus.Active);
        
        Status = EProfileStatus.Deactivated;
        RaiseDomainEvent(new ProfileDeactivatedEvent(ProfileId, UserId));
    }
    
    public void Reactivate()
    {
        EnsureStatus(EProfileStatus.Deactivated);
        Status = EProfileStatus.Active;
        RaiseDomainEvent(new ProfileReactivatedEvent(ProfileId, UserId));
    }
    
    /// <summary>A successful payment lifts the suspension a failed payment caused. No-op for any other status.</summary>
    /// <returns>True when the profile went back to Active.</returns>
    public bool RestoreAfterPayment()
    {
        if (Status != EProfileStatus.Suspended) return false;
        Status = EProfileStatus.Active;
        RaiseDomainEvent(new ProfileReactivatedEvent(ProfileId, UserId));
        return true;
    }

    public void Suspend()
    {
        EnsureStatus(EProfileStatus.Active);
        
        Status = EProfileStatus.Suspended;
        RaiseDomainEvent(new ProfileSuspendedEvent(ProfileId, UserId));
    }
    
    // ── Helper Methods for State Validation ────────────────
    private void EnsureStatus(EProfileStatus expected)
    {
        if (Status != expected)
            throw new InvalidProfileStatusException(ProfileId, expected, Status);
    }

}
