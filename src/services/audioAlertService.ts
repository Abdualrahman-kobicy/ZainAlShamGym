// Web Audio API synthesizer matching AudioAlertService.cs tones (Success C5->E5->G5, Error 310Hz->220Hz, Tap 880Hz)

interface ToneNote {
  freq: number;
  durationMs: number;
  gain: number;
}

class AudioAlertService {
  private ctx: AudioContext | null = null;
  public isMuted = false;

  private getContext(): AudioContext | null {
    if (typeof window === 'undefined') return null;
    const AudioCtx = window.AudioContext || (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
    if (!AudioCtx) return null;
    if (!this.ctx) {
      this.ctx = new AudioCtx();
    }
    if (this.ctx.state === 'suspended') {
      void this.ctx.resume().catch(() => {});
    }
    return this.ctx;
  }

  private playSequence(notes: ToneNote[], gapMs: number): void {
    if (this.isMuted) return;
    const ctx = this.getContext();
    if (!ctx) return;

    let startTime = ctx.currentTime + 0.01;
    for (const note of notes) {
      const osc = ctx.createOscillator();
      const gainNode = ctx.createGain();
      osc.type = 'sine';
      osc.frequency.setValueAtTime(note.freq, startTime);

      const durSec = note.durationMs / 1000;
      gainNode.gain.setValueAtTime(0.0001, startTime);
      gainNode.gain.linearRampToValueAtTime(note.gain, startTime + 0.012);
      gainNode.gain.setValueAtTime(note.gain, Math.max(startTime + 0.015, startTime + durSec - 0.045));
      gainNode.gain.linearRampToValueAtTime(0.0001, startTime + durSec);

      osc.connect(gainNode);
      gainNode.connect(ctx.destination);

      osc.start(startTime);
      osc.stop(startTime + durSec + 0.01);

      startTime += durSec + gapMs / 1000;
    }
  }

  public playSuccess(): void {
    this.playSequence(
      [
        { freq: 523.25, durationMs: 110, gain: 0.25 },
        { freq: 659.25, durationMs: 110, gain: 0.28 },
        { freq: 783.99, durationMs: 220, gain: 0.32 },
      ],
      15
    );
  }

  public playError(): void {
    this.playSequence(
      [
        { freq: 310.0, durationMs: 170, gain: 0.32 },
        { freq: 220.0, durationMs: 260, gain: 0.35 },
      ],
      55
    );
  }

  public playTap(): void {
    this.playSequence([{ freq: 880.0, durationMs: 70, gain: 0.2 }], 0);
  }
}

export const audioAlertService = new AudioAlertService();
