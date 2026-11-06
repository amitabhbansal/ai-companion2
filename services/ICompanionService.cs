public interface ICompanionService
{
    Task<CompanionResponse> CreateAsync(
        CreateCompanionRequest request,
        string userId);

    Task<List<CompanionResponse>> GetAllAsync(string userId);

    Task<CompanionResponse> UpdateAsync(
    Guid companionId,
    CreateCompanionRequest request,
    string userId);

    Task DeleteAsync(Guid companionId, string userId);
}