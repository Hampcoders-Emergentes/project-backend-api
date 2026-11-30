namespace Hampcoders.Electrolink.API.IAM.Interfaces.ACL;

public interface IIamContextFacade
{
    Task<string> FetchUserIdByEmail(string email);
    Task<string> FetchEmailByUserId(string userId);
    Task<bool> UserExistsAsync(string userId);
    Task<string?> GetUserAccessRoleAsync(string userId);
    /// <summary>Worker account of the store as (DNI, full name), or null when it does not exist or belongs to another store.</summary>
    Task<(string Dni, string FullName)?> StoreWorker(string storeId, string workerId) => Task.FromResult<(string, string)?>(null);
}