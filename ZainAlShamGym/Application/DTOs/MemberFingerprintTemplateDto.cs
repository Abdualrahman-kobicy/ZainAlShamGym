namespace ZainAlShamGym.Application.DTOs;

public sealed record MemberFingerprintTemplateDto(
    int MemberId,
    string FullName,
    byte[] FingerprintTemplate);
