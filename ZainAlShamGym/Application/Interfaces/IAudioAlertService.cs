namespace ZainAlShamGym.Application.Interfaces;

public interface IAudioAlertService : IDisposable
{
    bool IsMuted { get; set; }

    Task PlaySuccessAsync(CancellationToken ct = default);
    Task PlayErrorAsync(CancellationToken ct = default);
    Task PlayTapAsync(CancellationToken ct = default);
}
