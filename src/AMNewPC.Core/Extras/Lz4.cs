using System.Buffers.Binary;

namespace AMNewPC.Core.Extras;

/// <summary>
/// Unpacks Firefox's bookmark backups (.jsonlz4 files), which are LZ4-squashed JSON with a short header.
/// Written here rather than taken from a package because it's small and only ever reads.
/// </summary>
public static class Lz4
{
    private static readonly byte[] MozillaMagic = "mozLz40\0"u8.ToArray();

    /// <summary>Unpacks a whole .jsonlz4 file.</summary>
    /// <exception cref="InvalidDataException">The file isn't one Firefox made, or it's damaged.</exception>
    public static byte[] UnpackMozilla(ReadOnlySpan<byte> file)
    {
        if (file.Length < 12 || !file[..8].SequenceEqual(MozillaMagic))
        {
            throw new InvalidDataException("Not a Firefox .jsonlz4 file.");
        }

        var size = BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(8, 4));
        if (size > 256 * 1024 * 1024)
        {
            throw new InvalidDataException("The file says it unpacks to more than 256 MB, which no bookmarks file does.");
        }

        return UnpackBlock(file[12..], (int)size);
    }

    /// <summary>Unpacks one LZ4 block whose unpacked size is known.</summary>
    public static byte[] UnpackBlock(ReadOnlySpan<byte> source, int size)
    {
        var output = new byte[size];
        var s = 0;
        var d = 0;
        try
        {
            while (s < source.Length)
            {
                int token = source[s++];
                var literals = ReadLength(source, ref s, token >> 4);
                source.Slice(s, literals).CopyTo(output.AsSpan(d, literals));
                s += literals;
                d += literals;

                // The last part of a block is literals only.
                if (s >= source.Length)
                {
                    break;
                }

                var offset = source[s] | (source[s + 1] << 8);
                s += 2;
                if (offset == 0 || offset > d)
                {
                    throw new InvalidDataException("The file points back to data that isn't there.");
                }

                var match = ReadLength(source, ref s, token & 0x0F) + 4;
                if (d + match > size)
                {
                    throw new InvalidDataException("The file unpacks to more than it says.");
                }

                // One byte at a time, because a match can overlap the bytes it's copying.
                for (var i = 0; i < match; i++, d++)
                {
                    output[d] = output[d - offset];
                }
            }
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException or ArgumentException)
        {
            throw new InvalidDataException("The file is damaged.", ex);
        }

        if (d != size)
        {
            throw new InvalidDataException("The file unpacks to a different size than it says.");
        }

        return output;
    }

    private static int ReadLength(ReadOnlySpan<byte> source, ref int s, int length)
    {
        if (length != 15)
        {
            return length;
        }

        byte next;
        do
        {
            next = source[s++];
            length += next;
        }
        while (next == 255);
        return length;
    }
}
