using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Application.Interfaces;

public interface IMemberRepository
{
    Task<IReadOnlyList<Member>> GetAllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<MemberFingerprintTemplateDto>> GetActiveTemplatesAsync(CancellationToken ct = default);
    Task<Member?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<Member>> SearchAsync(string? searchTerm, MemberFilterStatus filter, CancellationToken ct = default);
    Task<DashboardKpiDto> GetDashboardKpisAsync(CancellationToken ct = default);

    Task<int> RegisterMemberWithPaymentAsync(
        Member member,
        Payment initialPayment,
        PaymentMethod paymentMethod,
        string? paymentNote,
        CancellationToken ct = default);

    Task RenewSubscriptionAsync(
        int memberId,
        string subscriptionType,
        decimal amount,
        DateTime newStartDate,
        DateTime newExpiryDate,
        PaymentMethod paymentMethod,
        string? paymentNote,
        CancellationToken ct = default);

    Task UpdateInfoAsync(int memberId, string fullName, string phoneNumber, bool isActive, CancellationToken ct = default);
    Task UpdateMemberDetailsAsync(
        int memberId,
        string fullName,
        string phoneNumber,
        string subscriptionType,
        decimal subscriptionPrice,
        DateTime startDate,
        DateTime expiryDate,
        bool isActive,
        CancellationToken ct = default);
    Task UpdateFingerprintTemplateAsync(int memberId, byte[] fingerprintTemplate, CancellationToken ct = default);
    Task DeleteAsync(int memberId, CancellationToken ct = default);
}
