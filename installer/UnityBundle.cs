using System;
using System.IO;

// The supported Steam build stores the Yarn UnityFS blocks using LZ4.
// Expose decoded blocks to the delta so unchanged data is read from the game.
static class UnityBundle
{
    public static MemoryStream Decode(Stream input)
    {
        using (var reader = new BinaryReader(input, System.Text.Encoding.ASCII, true))
        {
            if (new string(reader.ReadChars(8)) != "UnityFS\0" || ReadInt32(reader) != 8)
                throw new InvalidDataException("Unsupported UnityFS header.");
            SkipString(reader);
            SkipString(reader);
            if (ReadInt32(reader) != 0 || ReadInt32(reader) != input.Length)
                throw new InvalidDataException("Invalid UnityFS length.");
            int storedInfo = ReadInt32(reader);
            int rawInfo = ReadInt32(reader);
            int flags = ReadInt32(reader);
            if ((flags & ~63) != 0x240) throw new InvalidDataException("Unsupported UnityFS flags.");
            Align(input);
            var info = ReadBlock(reader, storedInfo, rawInfo, flags);
            Align(input);

            using (var blocks = new BinaryReader(new MemoryStream(info, false)))
            using (var decoded = new MemoryStream())
            {
                blocks.BaseStream.Position = 16;
                int count = ReadInt32(blocks);
                if (count < 1 || count > (info.Length - 20) / 10)
                    throw new InvalidDataException("Invalid UnityFS block count.");
                for (int i = 0; i < count; i++)
                {
                    int raw = ReadInt32(blocks);
                    int stored = ReadInt32(blocks);
                    int compression = blocks.ReadByte() << 8 | blocks.ReadByte();
                    var block = ReadBlock(reader, stored, raw, compression);
                    decoded.Write(block, 0, block.Length);
                }
                if (input.Position != input.Length) throw new InvalidDataException("Unexpected UnityFS trailing data.");
                return new MemoryStream(decoded.ToArray(), false);
            }
        }
    }

    static byte[] ReadBlock(BinaryReader reader, int stored, int raw, int flags)
    {
        if (stored < 0 || stored > reader.BaseStream.Length - reader.BaseStream.Position || raw < 0 || raw > 16 * 1024 * 1024)
            throw new InvalidDataException("Invalid UnityFS block length.");
        var source = reader.ReadBytes(stored);
        int compression = flags & 63;
        if (compression == 0 && stored == raw) return source;
        if (compression != 2 && compression != 3) throw new InvalidDataException("Unsupported UnityFS compression.");

        var result = new byte[raw];
        int read = 0, written = 0;
        while (read < source.Length)
        {
            int token = source[read++];
            int literals = ExtendedLength(source, ref read, token >> 4);
            if (literals > source.Length - read || literals > result.Length - written)
                throw new InvalidDataException("Invalid LZ4 literal range.");
            Buffer.BlockCopy(source, read, result, written, literals);
            read += literals;
            written += literals;
            if (read == source.Length) break;

            if (source.Length - read < 2) throw new InvalidDataException("Missing LZ4 match offset.");
            int offset = source[read] | source[read + 1] << 8;
            read += 2;
            int match = ExtendedLength(source, ref read, token & 15) + 4;
            if (offset == 0 || offset > written || match > result.Length - written)
                throw new InvalidDataException("Invalid LZ4 match range.");
            for (int i = 0; i < match; i++)
            {
                result[written] = result[written - offset];
                written++;
            }
        }
        if (written != result.Length) throw new InvalidDataException("Incomplete LZ4 block.");
        return result;
    }

    static int ExtendedLength(byte[] source, ref int read, int length)
    {
        if (length != 15) return length;
        int extra;
        do
        {
            if (read == source.Length) throw new InvalidDataException("Incomplete LZ4 length.");
            extra = source[read++];
            length = checked(length + extra);
        } while (extra == 255);
        return length;
    }

    static int ReadInt32(BinaryReader reader)
    {
        return reader.ReadByte() << 24 | reader.ReadByte() << 16 | reader.ReadByte() << 8 | reader.ReadByte();
    }

    static void SkipString(BinaryReader reader)
    {
        while (reader.ReadByte() != 0) { }
    }

    static void Align(Stream stream) { stream.Position = (stream.Position + 15) & ~15L; }
}
