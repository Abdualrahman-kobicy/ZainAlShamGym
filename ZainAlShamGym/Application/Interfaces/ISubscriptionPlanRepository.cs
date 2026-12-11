using ZainAlShamGym.Domain.Entities;

namespace ZainAlShamGym.Application.Interfaces;

public interface ISubscriptionPlanRepository
{
    Task<IReadOnlyList<SubscriptionPlan>> GetAllAsync(bool activeOnly = false, CancellationToken ct = default);
    Task<SubscriptionPlan?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<int> CreateAsync(SubscriptionPlan plan, CancellationToken ct = default);
    Task UpdateAsync(SubscriptionPlan plan, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);
}
