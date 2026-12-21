using System.Collections.Concurrent;

namespace ZeLynk.Session;

/// <summary>File d'envoi d'une connexion : les messages de contrôle, l'audio et les réponses passent avant la vidéo.
/// Si le réseau n'absorbe plus le débit, les images en attente sont abandonnées jusqu'à la prochaine image clé
/// (pas d'accumulation de retard) et l'événement Congested est levé pour adapter le débit.</summary>
public sealed class Sender
{
    readonly Stream _s;
    readonly ConcurrentQueue<byte[]> _hi = new();
    readonly ConcurrentQueue<byte[]> _video = new();
    readonly SemaphoreSlim _signal = new(0);
    int _videoQueued;
    volatile bool _dropping;
    public int MaxVideoQueue { get; set; } = 4;
    public long BytesSent, VideoFrames, Dropped;
    public event Action? Congested;
    public event Action<Exception>? Error;

    public Sender(Stream s) { _s = s; }

    public void Send(byte[] frame) { _hi.Enqueue(frame); _signal.Release(); }

    public void SendVideo(byte[] frame, bool key)
    {
        if (_dropping)
        {
            if (!key) { Interlocked.Increment(ref Dropped); return; }
            _dropping = false;
        }
        if (Volatile.Read(ref _videoQueued) >= MaxVideoQueue)
        {
            while (_video.TryDequeue(out _)) { Interlocked.Decrement(ref _videoQueued); Interlocked.Increment(ref Dropped); }
            if (!key)
            {
                _dropping = true;
                Interlocked.Increment(ref Dropped);
                Congested?.Invoke();
                return;
            }
        }
        _video.Enqueue(frame);
        Interlocked.Increment(ref _videoQueued);
        _signal.Release();
    }

    /// <summary>Vide la file vidéo (changement de flux) : la prochaine image envoyée sera une image clé.</summary>
    public void ResetVideo()
    {
        while (_video.TryDequeue(out _)) Interlocked.Decrement(ref _videoQueued);
        _dropping = false;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await _signal.WaitAsync(ct).ConfigureAwait(false);
                byte[]? f;
                if (_hi.TryDequeue(out f)) { }
                else if (_video.TryDequeue(out f)) { Interlocked.Decrement(ref _videoQueued); Interlocked.Increment(ref VideoFrames); }
                else continue;
                await _s.WriteAsync(f, ct).ConfigureAwait(false);
                Interlocked.Add(ref BytesSent, f.Length);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Error?.Invoke(ex); }
    }
}
