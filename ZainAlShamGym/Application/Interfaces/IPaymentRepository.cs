using ZainAlShamGym.Application.DTOs;

namespace ZainAlShamGym.Application.Interfaces;

public interface IPaymentRepository
{
    Task<IReadOnlyList<PaymentDetailDto>> GetByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken ct = default);
    Task<IReadOnlyList<PaymentDetailDto>> GetByMemberIdAsync(int memberId, CancellationToken ct = default);
    Task<RevenueSummaryDto> GetRevenueSummaryAsync(DateTime fromDate, DateTime toDate, CancellationToken ct = default);
}
