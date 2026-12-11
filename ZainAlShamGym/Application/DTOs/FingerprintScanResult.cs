namespace ZainAlShamGym.Application.DTOs;

public sealed record FingerprintScanResult(
    bool IsMatched,
    int? MemberId,
    int MatchScore,
    byte[] CapturedTemplate,
    byte[]? FingerprintImage,
    int ImageWidth,
    int ImageHeight,
    DateTime ScannedAt);
