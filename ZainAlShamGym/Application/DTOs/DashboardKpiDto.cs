namespace ZainAlShamGym.Application.DTOs;

public sealed record DashboardKpiDto(
    int TodayCheckInsCount,
    int ActiveMembersCount,
    int ExpiredMembersCount,
    int ExpiringSoonCount);
