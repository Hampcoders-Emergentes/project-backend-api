using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Queries;
using Hampcoders.Electrolink.API.IAM.Domain.Services;

namespace Hampcoders.Electrolink.API.IAM.Interfaces.ACL.Services;

public class IamContextFacade(IUserQueryService userQueryService, Domain.Repositories.IUserRepository? users = null) : IIamContextFacade
{
    public async Task<(string Dni, string FullName)?> StoreWorker(string storeId, string workerId)
    {
        if (users == null || string.IsNullOrWhiteSpace(workerId) || workerId.Length > 64) return null;
        var user = await users.FindByIdAsync(Shared.Domain.Model.ValueObjects.UserId.From(workerId));
        return user?.Worker is { } w && w.StoreId == storeId ? (w.Dni, w.FullName) : null;
    }

    public async Task<string> FetchUserIdByEmail(string email)
    {
        var getUserByEmailQuery = new GetUserByEmailQuery(email);
        var result = await userQueryService.Handle(getUserByEmailQuery);
        return result?.Id.Value ?? string.Empty;
    }

    public async Task<string> FetchEmailByUserId(string userId)
    {
        var getUserByIdQuery = new GetUserByIdQuery(userId);
        var result = await userQueryService.Handle(getUserByIdQuery);
        return result?.Email.Value ?? string.Empty;
    }
    
    public async Task<bool> UserExistsAsync(string userId) {
        var getUserByIdQuery = new GetUserByIdQuery(userId);
        var user = await userQueryService.Handle(getUserByIdQuery);
        return user != null;
    }

    public async Task<string?> GetUserAccessRoleAsync(string userId)
    {
        var getUserByIdQuery = new GetUserByIdQuery(userId);
        var user = await userQueryService.Handle(getUserByIdQuery);
        return user?.Role.ToString();
    }
}