namespace ZainAlShamGym.Application.DTOs;

public sealed record RevenueSummaryDto(
    decimal TodayRevenue,
    decimal MonthRevenue,
    decimal FilteredPeriodRevenue,
    decimal CashRevenue,
    decimal ElectronicRevenue,
    int TransactionCount);
