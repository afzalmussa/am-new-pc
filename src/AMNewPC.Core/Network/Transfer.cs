using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Configuration;
using AMNewPC.Core.Devices;
using AMNewPC.Core.Files;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Programs;

namespace AMNewPC.Core.Network;

/// <summary>A file the old PC couldn't read, with the reason in everyday words.</summary>
public sealed class RemoteFileException(string reason) : IOException(reason)
{
    public string Reason { get; } = reason;
}

/// <param name="Index">Its number in the offer. The new PC asks for files by number, and only offered files are ever sent.</param>
public sealed record OfferFile(int Index, string FullPath, string RelativePath, long Size, DateTime LastWriteUtc);

public sealed record OfferFolder(SourceFolder Folder, IReadOnlyList<OfferFile> Files, IReadOnlyList<SkippedItem> Skipped);

/// <summary>What the old PC will send: the same as a backup to a drive, without the files themselves.</summary>
public sealed record TransferOffer
{
    public required string AppVersion { get; init; }

    public required string PcName { get; init; }

    public required string UserName { get; init; }

    public required DateTimeOffset When { get; init; }

    public required IReadOnlyList<OfferFolder> Folders { get; init; }

    public required IReadOnlyList<InstalledProgram> Programs { get; init; }

    public IReadOnlyList<SavedPrinter>? Printers { get; init; }

    public IReadOnlyList<string>? BluetoothDevices { get; init; }

    public IReadOnlyList<string>? WingetPackages { get; init; }

    public long TotalBytes => Folders.Sum(f => f.Files.Sum(x => x.Size));

    public int FileCount => Folders.Sum(f => f.Files.Count);

    public static TransferOffer From(BackupRequest request)
    {
        var index = 0;
        return new TransferOffer
        {
            AppVersion = AppInfo.Version,
            PcName = request.PcName,
            UserName = request.UserName,
            When = request.When,
            Folders = request.Folders.Select(scan => new OfferFolder(
                scan.Folder,
                scan.Files.Select(f => new OfferFile(index++, f.FullPath, f.RelativePath, f.Size, f.LastWriteUtc)).ToList(),
                scan.Skipped)).ToList(),
            Programs = request.Programs,
            Printers = request.Printers,
            BluetoothDevices = request.BluetoothDevices,
            WingetPackages = request.WingetPackages,
        };
    }

    /// <summary>The backup the new PC makes from this offer, into a folder of its own.</summary>
    public BackupRequest ToRequest(BackupDrive drive) => new(
        drive,
        Folders.Select(f => new FolderScan(f.Folder, f.Files.Select(x => new ScannedFile(x.FullPath, x.RelativePath, x.Size, x.LastWriteUtc)).ToList(), f.Skipped)).ToList(),
        Programs,
        PcName,
        UserName,
        When,
        AppPath: null,
        Printers,
        BluetoothDevices,
        WingetPackages);

    public string ToJson() => JsonSerializer.Serialize(this, BackupManifest.JsonOptions);

    public static TransferOffer? FromJson(string json) => JsonSerializer.Deserialize<TransferOffer>(json, BackupManifest.JsonOptions);
}

/// <summary>How the new PC got on, sent back to the old PC at the end.</summary>
public sealed record TransferDone(BackupOutcome Outcome, int FilesCopied, int FilesChecked, long BytesCopied, IReadOnlyList<FileProblem> Problems)
{
    public string ToJson() => JsonSerializer.Serialize(this, BackupManifest.JsonOptions);

    public static TransferDone? FromJson(string json) => JsonSerializer.Deserialize<TransferDone>(json, BackupManifest.JsonOptions);
}

/// <summary>How a send from the old PC ended.</summary>
/// <param name="Result">What the new PC reported, or null if it never got that far.</param>
/// <param name="Refused">The new PC's reason for not taking it, such as not enough space.</param>
public sealed record SendResult(BackupResult? Result, string? Refused, bool ConnectionLost);

/// <summary>Both PCs say the codes match before anything else happens.</summary>
public static class Confirmation
{
    /// <summary>Tells the other PC the person here said yes, then waits for the other person.</summary>
    /// <returns>Null if they said yes too, or their reason for not going ahead.</returns>
    public static string? Exchange(SecureChannel channel)
    {
        channel.Send(MessageType.Confirmed);
        var (type, payload) = channel.Receive();
        return type switch
        {
            MessageType.Confirmed => null,
            MessageType.Refused => Encoding.UTF8.GetString(payload),
            _ => throw new ConnectionLostException("The other PC sent something unexpected."),
        };
    }
}

/// <summary>
/// The old PC's side. It sends the offer, then answers the new PC's requests one file at a time. It only
/// ever sends files it offered, asked for by number, so the new PC can't ask for anything else on this PC.
/// Files are only read, never changed.
/// </summary>
public sealed class OldPcSender(SecureChannel channel, IAppLog log)
{
    private const int ChunkSize = 512 * 1024;

    public SendResult Send(BackupRequest request, IProgress<BackupProgress>? progress, CancellationToken stop)
    {
        var offer = TransferOffer.From(request);
        var files = offer.Folders.SelectMany(f => f.Files).ToDictionary(f => f.Index);
        log.Info($"Sending {files.Count} files ({offer.TotalBytes} bytes) over the home network.");
        try
        {
            channel.Send(MessageType.Offer, offer.ToJson());
            while (true)
            {
                var (type, payload) = channel.Receive();
                switch (type)
                {
                    case MessageType.GetFile when payload.Length == 4:
                        var index = BinaryPrimitives.ReadInt32BigEndian(payload);
                        if (!files.TryGetValue(index, out var file))
                        {
                            log.Warning($"The new PC asked for file {index}, which wasn't offered.");
                            throw new ConnectionLostException("The new PC asked for something that wasn't offered.");
                        }

                        if (stop.IsCancellationRequested)
                        {
                            channel.Send(MessageType.Stop);
                            break;
                        }

                        SendFile(file, stop);
                        break;

                    case MessageType.Progress:
                        if (JsonSerializer.Deserialize<BackupProgress>(payload, BackupManifest.JsonOptions) is { } p)
                        {
                            progress?.Report(p);
                        }

                        break;

                    case MessageType.Done:
                        var done = TransferDone.FromJson(Encoding.UTF8.GetString(payload))
                                   ?? throw new ConnectionLostException("The new PC's last message was damaged.");
                        log.Info($"The new PC finished: {done.Outcome}, {done.FilesChecked} files checked.");
                        return new SendResult(new BackupResult(done.Outcome, "", done.FilesCopied, done.FilesChecked, done.BytesCopied, done.Problems, false), null, false);

                    case MessageType.Refused:
                        var reason = Encoding.UTF8.GetString(payload);
                        log.Info($"The new PC didn't take the files: {reason}");
                        return new SendResult(null, reason, false);

                    default:
                        throw new ConnectionLostException($"The new PC sent something unexpected ({type}).");
                }
            }
        }
        catch (ConnectionLostException ex)
        {
            log.Error("The connection to the new PC was lost.", ex);
            return new SendResult(null, null, true);
        }
    }

    private void SendFile(OfferFile file, CancellationToken stop)
    {
        Stream input;
        try
        {
            input = SafeCopy.OpenForReading(file.FullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Couldn't read {file.FullPath} to send it: {ex.Message}");
            channel.Send(MessageType.FileEnd, BackupWriter.ReasonFor(ex));
            return;
        }

        using (input)
        {
            var buffer = new byte[ChunkSize];
            try
            {
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    channel.Send(MessageType.FileChunk, buffer.AsSpan(0, read));
                    if (stop.IsCancellationRequested)
                    {
                        // Finish the message cleanly. The new PC throws the half-sent file away.
                        channel.Send(MessageType.FileEnd, BackupText.ProblemCouldNotCopy);
                        return;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException and not ConnectionLostException or UnauthorizedAccessException)
            {
                log.Warning($"Couldn't finish reading {file.FullPath}: {ex.Message}");
                channel.Send(MessageType.FileEnd, BackupWriter.ReasonFor(ex));
                return;
            }
        }

        channel.Send(MessageType.FileEnd);
    }
}

/// <summary>
/// The new PC's side. It makes a normal backup in a folder of its own, using the same copying and checking
/// as a backup to a drive, except each file is fetched from the old PC. The Unpack tab then finds it like any
/// backup.
/// </summary>
public sealed class NewPcReceiver(SecureChannel channel, IAppLog log)
{
    /// <summary>Waits for the old PC's offer.</summary>
    public TransferOffer ReceiveOffer()
    {
        var (type, payload) = channel.Receive();
        if (type != MessageType.Offer)
        {
            throw new ConnectionLostException("The old PC sent something unexpected.");
        }

        return TransferOffer.FromJson(Encoding.UTF8.GetString(payload)) ?? throw new ConnectionLostException("The old PC's list of files was damaged.");
    }

    public void Refuse(string reason) => channel.Send(MessageType.Refused, reason);

    public async Task<BackupResult> ReceiveAsync(TransferOffer offer, BackupDrive drive, IProgress<BackupProgress>? progress, CancellationToken cancellationToken)
    {
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in offer.Folders.SelectMany(f => f.Files))
        {
            index.TryAdd(file.FullPath, file.Index);
        }

        var lastSent = DateTime.MinValue;
        var lastStage = (BackupStage)(-1);
        var both = new ActionProgress<BackupProgress>(p =>
        {
            progress?.Report(p);
            // Tell the old PC now and then, so its screen moves too, and on every change of stage.
            var now = DateTime.UtcNow;
            if (p.Stage != lastStage || now - lastSent > TimeSpan.FromMilliseconds(300))
            {
                lastSent = now;
                lastStage = p.Stage;
                try
                {
                    channel.Send(MessageType.Progress, JsonSerializer.SerializeToUtf8Bytes(p, BackupManifest.JsonOptions));
                }
                catch (ConnectionLostException)
                {
                    // Noticed on the next file.
                }
            }
        });

        var writer = new BackupWriter(log, dryRun: false, openSource: path =>
        {
            if (!index.TryGetValue(path, out var number))
            {
                throw new FileNotFoundException("Not in the old PC's list.", path);
            }

            var request = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(request, number);
            channel.Send(MessageType.GetFile, request);
            return new RemoteFileStream(channel);
        });

        var result = await writer.RunAsync(offer.ToRequest(drive), both, cancellationToken);
        try
        {
            channel.Send(MessageType.Done, new TransferDone(result.Outcome, result.FilesCopied, result.FilesChecked, result.BytesCopied, result.Problems).ToJson());
        }
        catch (ConnectionLostException ex)
        {
            log.Warning($"Couldn't tell the old PC the transfer had finished: {ex.Message}");
        }

        return result;
    }
}

/// <summary>Reports straight away on the calling thread, unlike <see cref="Progress{T}"/>.</summary>
internal sealed class ActionProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}

/// <summary>One file arriving from the old PC, read like any other file.</summary>
internal sealed class RemoteFileStream(SecureChannel channel) : Stream
{
    private byte[] _chunk = [];
    private int _offset;
    private bool _ended;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count)
    {
        while (_offset >= _chunk.Length)
        {
            if (_ended)
            {
                return 0;
            }

            Next();
        }

        var n = Math.Min(count, _chunk.Length - _offset);
        Array.Copy(_chunk, _offset, buffer, offset, n);
        _offset += n;
        return n;
    }

    private void Next()
    {
        var (type, payload) = channel.Receive();
        switch (type)
        {
            case MessageType.FileChunk:
                _chunk = payload;
                _offset = 0;
                break;
            case MessageType.FileEnd:
                _ended = true;
                _chunk = [];
                _offset = 0;
                if (payload.Length > 0)
                {
                    throw new RemoteFileException(Encoding.UTF8.GetString(payload));
                }

                break;
            case MessageType.Stop:
                _ended = true;
                throw new OperationCanceledException("The old PC stopped sending.");
            default:
                throw new ConnectionLostException($"The old PC sent something unexpected ({type}).");
        }
    }

    protected override void Dispose(bool disposing)
    {
        // If copying stopped part way, read the rest of this file so the next one starts in the right place.
        try
        {
            while (!_ended)
            {
                Next();
            }
        }
        catch (Exception ex) when (ex is RemoteFileException or OperationCanceledException or ConnectionLostException)
        {
        }

        base.Dispose(disposing);
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
