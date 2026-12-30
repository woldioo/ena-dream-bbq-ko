using System;
using System.Collections.Generic;
using System.IO;

static class BuildDelta
{
    const ulong HashBase = 257;

    static int Main(string[] args)
    {
        AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
        AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        try
        {
            var source = ReadBasis(LongPath(args[0]));
            var target = File.ReadAllBytes(LongPath(args[1]));
            using (var stream = File.Create(LongPath(args[2])))
            using (var writer = new BinaryWriter(stream))
            {
                var copied = WriteDelta(source, target, writer);
                if (copied == 0) throw new InvalidDataException("The delta must reuse data from the source file.");
                Console.WriteLine("{0}: {1:N0} copied, {2:N0} literal bytes", Path.GetFileName(args[1]), copied, target.Length - copied);
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    static string LongPath(string path)
    {
        if (path.Length < 240 || path.StartsWith(@"\\?\")) return path;
        if (path.StartsWith(@"\\")) return @"\\?\UNC\" + path.Substring(2);
        return @"\\?\" + path;
    }

    static byte[] ReadBasis(string path)
    {
        if (!path.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)) return File.ReadAllBytes(path);
        using (var input = File.OpenRead(path))
        using (var decoded = UnityBundle.Decode(input)) return decoded.ToArray();
    }

    static ulong HashBlock(byte[] bytes, int start, int blockSize)
    {
        ulong hash = 0;
        for (int i = 0; i < blockSize; i++) hash = unchecked(hash * HashBase + bytes[start + i]);
        return hash;
    }

    static int Match(byte[] source, int start, byte[] target, int position)
    {
        int length = 0;
        int limit = Math.Min(source.Length - start, target.Length - position);
        while (length < limit && source[start + length] == target[position + length]) length++;
        return length;
    }

    static int WriteDelta(byte[] source, byte[] target, BinaryWriter writer)
    {
        int blockSize = source.Length > 8 * 1024 * 1024 ? 32 : 12;
        int stride = blockSize / 2;
        var blocks = new Dictionary<ulong, int>();
        for (int i = 0; i <= source.Length - blockSize; i += stride)
        {
            ulong hash = HashBlock(source, i, blockSize);
            if (!blocks.ContainsKey(hash)) blocks.Add(hash, i);
        }
        ulong leadingWeight = 1;
        for (int i = 1; i < blockSize; i++) leadingWeight = unchecked(leadingWeight * HashBase);

        writer.Write(BinaryDelta.Magic);
        int literalStart = 0, copied = 0, position = 0, previousShift = 0;
        ulong targetHash = target.Length >= blockSize ? HashBlock(target, 0, blockSize) : 0;
        while (position <= target.Length - blockSize)
        {
            int start = position + previousShift;
            int length = start >= 0 && start <= source.Length - blockSize
                ? Match(source, start, target, position) : 0;
            if (length < blockSize && blocks.TryGetValue(targetHash, out start))
                length = Match(source, start, target, position);

            if (length >= blockSize)
            {
                while (position > literalStart && start > 0 && target[position - 1] == source[start - 1])
                {
                    position--;
                    start--;
                    length++;
                }
                WriteLiteral(writer, target, literalStart, position - literalStart);
                writer.Write(length);
                writer.Write(start);
                copied += length;
                previousShift = start - position;
                position += length;
                literalStart = position;
                if (position <= target.Length - blockSize) targetHash = HashBlock(target, position, blockSize);
                continue;
            }

            if (position < target.Length - blockSize)
                targetHash = unchecked((targetHash - target[position] * leadingWeight) * HashBase + target[position + blockSize]);
            position++;
        }
        WriteLiteral(writer, target, literalStart, target.Length - literalStart);
        writer.Write(0);
        return copied;
    }

    static void WriteLiteral(BinaryWriter writer, byte[] target, int offset, int count)
    {
        if (count == 0) return;
        writer.Write(-count);
        writer.Write(target, offset, count);
    }
}
