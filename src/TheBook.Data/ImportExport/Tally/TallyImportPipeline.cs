using System.Diagnostics;
using System.Threading.Channels;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Bounded producer/consumer bridge between the streaming XML reader and a
/// voucher-batch consumer. The producer parses on a worker thread and writes
/// bounded batches; back-pressure from a slow database writer pauses parsing,
/// keeping memory flat regardless of XML file size.
/// </summary>
internal static class TallyImportPipeline
{
    public const int DefaultBatchSize = 2000;
    private const int ChannelCapacity = 4;

    public static async Task<string?> ProcessTransactionsAsync(
        Stream xml,
        int batchSize,
        Func<IReadOnlyList<TallyVoucherRecord>, CancellationToken, Task> consumeBatch,
        TallyImportProgressTracker tracker,
        TallyImportPhase phase,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ArgumentNullException.ThrowIfNull(consumeBatch);
        ArgumentNullException.ThrowIfNull(tracker);

        var totalBytes = xml.CanSeek ? xml.Length : 0;
        tracker.SetTotalBytes(totalBytes);
        tracker.SetPhase(phase);

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var channel = Channel.CreateBounded<IReadOnlyList<TallyVoucherRecord>>(
            new BoundedChannelOptions(ChannelCapacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleWriter = true,
                SingleReader = true,
            });

        string? companyName = null;
        var producer = Task.Run(() =>
        {
            try
            {
                var scanned = 0;
                using var counting = new CountingReadStream(xml, bytes => tracker.UpdateScan(scanned, bytes));
                var batch = new List<TallyVoucherRecord>(batchSize);
                companyName = TallyXmlReader.StreamTransactions(counting, linked.Token, voucher =>
                {
                    batch.Add(voucher);
                    scanned++;
                    tracker.UpdateScan(scanned, counting.BytesRead);
                    if (batch.Count < batchSize)
                    {
                        return;
                    }

                    var toSend = batch;
                    batch = new List<TallyVoucherRecord>(batchSize);
                    channel.Writer.WriteAsync(toSend, linked.Token).AsTask().GetAwaiter().GetResult();
                });

                if (batch.Count > 0)
                {
                    channel.Writer.WriteAsync(batch, linked.Token).AsTask().GetAwaiter().GetResult();
                }

                tracker.UpdateScan(scanned, counting.BytesRead, force: true);
                channel.Writer.TryComplete();
            }
            catch (Exception exception)
            {
                channel.Writer.TryComplete(exception);
            }
        }, CancellationToken.None);

        try
        {
            await foreach (var batch in channel.Reader.ReadAllAsync(linked.Token).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await consumeBatch(batch, linked.Token).ConfigureAwait(false);
            }

            await producer.ConfigureAwait(false);
            tracker.Complete();
            cancellationToken.ThrowIfCancellationRequested();
            return companyName;
        }
        catch
        {
            linked.Cancel();
            try
            {
                await producer.ConfigureAwait(false);
            }
            catch
            {
                // The producer reports its failure through the channel; keep the
                // original consumer/cancellation exception.
            }

            throw;
        }
    }
}

/// <summary>Counts bytes read from the wrapped stream for throttled progress.</summary>
internal sealed class CountingReadStream : Stream
{
    private readonly Stream _inner;
    private readonly Action<long> _onRead;
    private long _bytesRead;

    public CountingReadStream(Stream inner, Action<long> onRead)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(onRead);
        _inner = inner;
        _onRead = onRead;
    }

    public long BytesRead => Interlocked.Read(ref _bytesRead);

    public override bool CanRead => _inner.CanRead;
    public override bool CanSeek => _inner.CanSeek;
    public override bool CanWrite => false;
    public override long Length => _inner.Length;

    public override long Position
    {
        get => _inner.Position;
        set => _inner.Position = value;
    }

    public override void Flush() => _inner.Flush();

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = _inner.Read(buffer, offset, count);
        Track(read);
        return read;
    }

    public override int Read(Span<byte> buffer)
    {
        var read = _inner.Read(buffer);
        Track(read);
        return read;
    }

    public override int ReadByte()
    {
        var value = _inner.ReadByte();
        if (value >= 0)
        {
            Track(1);
        }

        return value;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadInternalAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        ReadInternalAsync(buffer, cancellationToken);

    private async ValueTask<int> ReadInternalAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        Track(read);
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Track(int read)
    {
        if (read > 0)
        {
            var bytes = Interlocked.Add(ref _bytesRead, read);
            _onRead(bytes);
        }
    }
}

/// <summary>
/// Throttles progress reports to at most one per ~180 ms so a 300 MB import
/// never floods the WinUI dispatcher queue. Callers run on worker threads;
/// <see cref="IProgress{T}"/> marshals only the throttled snapshots to the UI.
/// </summary>
internal sealed class TallyImportProgressTracker(IProgress<TallyImportProgress>? progress)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(180);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _gate = new();
    private TallyImportPhase _phase = TallyImportPhase.ScanningTransactions;
    private long _totalBytes;
    private long _bytesProcessed;
    private int _vouchersScanned;
    private int _vouchersWritten;
    private long _lastReportMilliseconds = -1000;

    public TallyImportProgressTracker() : this(null)
    {
    }

    public void SetPhase(TallyImportPhase phase)
    {
        lock (_gate)
        {
            _phase = phase;
        }
    }

    public void SetTotalBytes(long totalBytes)
    {
        lock (_gate)
        {
            _totalBytes = totalBytes;
        }
    }

    public void UpdateScan(int vouchersScanned, long bytesProcessed, bool force = false)
    {
        lock (_gate)
        {
            _vouchersScanned = vouchersScanned;
            _bytesProcessed = bytesProcessed;
            TryEmitLocked(force);
        }
    }

    public void ReportWritten(int vouchersWritten = -1)
    {
        lock (_gate)
        {
            if (vouchersWritten >= 0)
            {
                _vouchersWritten = vouchersWritten;
            }
            else
            {
                _vouchersWritten++;
            }

            TryEmitLocked(false);
        }
    }

    public void Complete()
    {
        lock (_gate)
        {
            TryEmitLocked(true);
        }
    }

    private void TryEmitLocked(bool force)
    {
        if (progress is null)
        {
            return;
        }

        var now = _clock.ElapsedMilliseconds;
        if (!force && now - _lastReportMilliseconds < Interval.TotalMilliseconds)
        {
            return;
        }

        _lastReportMilliseconds = now;
        progress.Report(new TallyImportProgress(
            _phase, _bytesProcessed, _totalBytes, _vouchersScanned, _vouchersWritten));
    }
}
