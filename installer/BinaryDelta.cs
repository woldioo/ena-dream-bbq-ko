using System;
using System.IO;
using System.Text;

static class BinaryDelta
{
    public const uint Magic = 0x31444B45;

    // Positive lengths copy from the local source, negative lengths introduce bytes,
    // and zero terminates the stream. All integers are little-endian.
    public static void Apply(Stream source, Stream delta, Stream output, long expectedLength)
    {
        using (var reader = new BinaryReader(delta, Encoding.UTF8, true))
        {
            if (reader.ReadUInt32() != Magic) throw new InvalidDataException("Unknown delta format.");
            var buffer = new byte[65536];
            long remaining = expectedLength, copied = 0;
            for (int command = reader.ReadInt32(); command != 0; command = reader.ReadInt32())
            {
                long count = Math.Abs((long)command);
                if (count > remaining) throw new InvalidDataException("Delta exceeds the expected output length.");
                if (command > 0)
                {
                    int offset = reader.ReadInt32();
                    if (offset < 0 || (long)offset + count > source.Length)
                        throw new InvalidDataException("Delta references a range outside the source file.");
                    source.Position = offset;
                    Copy(source, output, count, buffer);
                    copied += count;
                }
                else
                {
                    Copy(delta, output, count, buffer);
                }
                remaining -= count;
            }
            if (remaining != 0 || copied == 0 || delta.ReadByte() != -1)
                throw new InvalidDataException("Incomplete or invalid delta.");
        }
    }

    static void Copy(Stream input, Stream output, long count, byte[] buffer)
    {
        while (count > 0)
        {
            int read = input.Read(buffer, 0, (int)Math.Min(count, buffer.Length));
            if (read == 0) throw new EndOfStreamException();
            output.Write(buffer, 0, read);
            count -= read;
        }
    }
}
