using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace AMNewPC.Core.Network;

/// <summary>The connection was lost, or the other PC sent something that isn't from AM New PC.</summary>
public sealed class ConnectionLostException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>
/// An encrypted link between the old PC and the new PC over the home network.
///
/// Each side makes a new key pair for every transfer and they agree a shared key (elliptic-curve
/// Diffie-Hellman, P-256). Nothing is set up in advance and no password is sent. To make sure nobody
/// else on the network is sitting in the middle, both screens show a six-digit code worked out from
/// both keys, and the person checks they match before anything is sent. The old PC commits to its key
/// before it sees the new PC's, so someone in the middle can't search for keys that make the codes match.
/// Every message after that is encrypted and checked with AES-GCM, with a separate key each way.
/// </summary>
public sealed class SecureChannel : IDisposable
{
    public const int MaxPayload = 1024 * 1024;

    private static readonly byte[] Magic = "AMNEWPC1"u8.ToArray();
    private static readonly byte[] Info = "AM New PC home network transfer v1"u8.ToArray();

    private readonly Stream _stream;
    private readonly AesGcm _send;
    private readonly AesGcm _receive;
    private readonly object _sendLock = new();
    private ulong _sendCounter;
    private ulong _receiveCounter;

    private SecureChannel(Stream stream, byte[] sendKey, byte[] receiveKey, string code)
    {
        _stream = stream;
        _send = new AesGcm(sendKey, 16);
        _receive = new AesGcm(receiveKey, 16);
        Code = code;
    }

    /// <summary>The six-digit code to check on both screens, such as "482 913".</summary>
    public string Code { get; }

    /// <summary>The old PC's side: it connected to the new PC.</summary>
    public static SecureChannel Connect(Stream stream)
    {
        try
        {
            using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var mine = key.PublicKey.ExportSubjectPublicKeyInfo();
            var commitment = SHA256.HashData(mine);
            WriteBlock(stream, [.. Magic, .. commitment]);
            var theirs = ReadBlock(stream, 512);
            WriteBlock(stream, mine);
            return Finish(stream, key, theirs, commitment, theirs, mine, isOldPc: true);
        }
        catch (Exception ex) when (ex is CryptographicException or EndOfStreamException or ArgumentException)
        {
            throw new ConnectionLostException("The other PC didn't answer like AM New PC.", ex);
        }
    }

    /// <summary>The new PC's side: the old PC connected to it.</summary>
    public static SecureChannel Accept(Stream stream)
    {
        try
        {
            var hello = ReadBlock(stream, Magic.Length + 32);
            if (hello.Length != Magic.Length + 32 || !hello.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            {
                throw new ConnectionLostException("Something that isn't AM New PC tried to connect.");
            }

            var commitment = hello[Magic.Length..];
            using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var mine = key.PublicKey.ExportSubjectPublicKeyInfo();
            WriteBlock(stream, mine);
            var theirs = ReadBlock(stream, 512);
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(theirs), commitment))
            {
                throw new ConnectionLostException("The old PC's key didn't match what it promised.");
            }

            return Finish(stream, key, theirs, commitment, mine, theirs, isOldPc: false);
        }
        catch (Exception ex) when (ex is CryptographicException or EndOfStreamException or ArgumentException)
        {
            throw new ConnectionLostException("The other PC didn't answer like AM New PC.", ex);
        }
    }

    private static SecureChannel Finish(Stream stream, ECDiffieHellman key, byte[] theirPublic, byte[] commitment, byte[] newPcPublic, byte[] oldPcPublic, bool isOldPc)
    {
        using var other = ECDiffieHellman.Create();
        other.ImportSubjectPublicKeyInfo(theirPublic, out _);
        var shared = key.DeriveRawSecretAgreement(other.PublicKey);
        var transcript = SHA256.HashData([.. Magic, .. commitment, .. newPcPublic, .. oldPcPublic]);
        var keys = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32 + 32 + 8, transcript, Info);
        CryptographicOperations.ZeroMemory(shared);
        var oldToNew = keys[..32];
        var newToOld = keys[32..64];
        var code = (BinaryPrimitives.ReadUInt64BigEndian(keys.AsSpan(64, 8)) % 1_000_000).ToString("000000", System.Globalization.CultureInfo.InvariantCulture);
        return isOldPc
            ? new SecureChannel(stream, oldToNew, newToOld, $"{code[..3]} {code[3..]}")
            : new SecureChannel(stream, newToOld, oldToNew, $"{code[..3]} {code[3..]}");
    }

    /// <summary>Sends one message. Safe to call from more than one thread.</summary>
    public void Send(MessageType type, ReadOnlySpan<byte> payload)
    {
        if (payload.Length > MaxPayload)
        {
            throw new ArgumentException("Message too long.", nameof(payload));
        }

        lock (_sendLock)
        {
            var plain = new byte[payload.Length + 1];
            plain[0] = (byte)type;
            payload.CopyTo(plain.AsSpan(1));
            var cipher = new byte[plain.Length];
            var tag = new byte[16];
            _send.Encrypt(Nonce(_sendCounter++), plain, cipher, tag);
            var header = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(header, cipher.Length + 16);
            try
            {
                _stream.Write(header);
                _stream.Write(cipher);
                _stream.Write(tag);
                _stream.Flush();
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                throw new ConnectionLostException("The connection to the other PC was lost.", ex);
            }
        }
    }

    public void Send(MessageType type, string text) => Send(type, Encoding.UTF8.GetBytes(text));

    public void Send(MessageType type) => Send(type, ReadOnlySpan<byte>.Empty);

    /// <summary>Waits for the next message. Only one thread may receive.</summary>
    public (MessageType Type, byte[] Payload) Receive()
    {
        try
        {
            var header = ReadExactly(_stream, 4);
            var length = BinaryPrimitives.ReadInt32BigEndian(header);
            if (length < 17 || length > MaxPayload + 17)
            {
                throw new ConnectionLostException("The other PC sent a message of the wrong size.");
            }

            var frame = ReadExactly(_stream, length);
            var plain = new byte[length - 16];
            _receive.Decrypt(Nonce(_receiveCounter++), frame.AsSpan(0, length - 16), frame.AsSpan(length - 16), plain);
            return ((MessageType)plain[0], plain[1..]);
        }
        catch (Exception ex) when (ex is IOException and not ConnectionLostException or ObjectDisposedException or EndOfStreamException)
        {
            throw new ConnectionLostException("The connection to the other PC was lost.", ex);
        }
        catch (AuthenticationTagMismatchException ex)
        {
            throw new ConnectionLostException("A message from the other PC didn't check out, so the transfer was stopped.", ex);
        }
    }

    public void Dispose()
    {
        _send.Dispose();
        _receive.Dispose();
        _stream.Dispose();
    }

    private static byte[] Nonce(ulong counter)
    {
        var nonce = new byte[12];
        BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(4), counter);
        return nonce;
    }

    private static void WriteBlock(Stream stream, byte[] data)
    {
        var header = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(header, checked((ushort)data.Length));
        stream.Write(header);
        stream.Write(data);
        stream.Flush();
    }

    private static byte[] ReadBlock(Stream stream, int max)
    {
        var length = BinaryPrimitives.ReadUInt16BigEndian(ReadExactly(stream, 2));
        if (length == 0 || length > max)
        {
            throw new ConnectionLostException("The other PC didn't answer like AM New PC.");
        }

        return ReadExactly(stream, length);
    }

    private static byte[] ReadExactly(Stream stream, int count)
    {
        var buffer = new byte[count];
        stream.ReadExactly(buffer);
        return buffer;
    }
}

public enum MessageType : byte
{
    /// <summary>The person on this PC said the codes match.</summary>
    Confirmed = 1,

    /// <summary>Old PC to new PC: what will be sent (JSON).</summary>
    Offer = 2,

    /// <summary>New PC to old PC: send file number n (4 bytes).</summary>
    GetFile = 3,

    /// <summary>Old PC to new PC: part of the file being sent.</summary>
    FileChunk = 4,

    /// <summary>Old PC to new PC: the end of the file. Empty if it was read, or the reason it couldn't be.</summary>
    FileEnd = 5,

    /// <summary>New PC to old PC: how far it has got (JSON).</summary>
    Progress = 6,

    /// <summary>New PC to old PC: it's finished (JSON).</summary>
    Done = 7,

    /// <summary>Either way: won't go ahead, with the reason.</summary>
    Refused = 8,

    /// <summary>Old PC to new PC, in place of a file: the person stopped sending.</summary>
    Stop = 9,
}
