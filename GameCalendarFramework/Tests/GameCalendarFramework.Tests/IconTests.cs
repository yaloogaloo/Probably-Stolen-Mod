using System.Buffers.Binary;
using System.IO.Compression;
using static GameCalendarFramework.Tests.TestRunner;

namespace GameCalendarFramework.Tests;

internal static class IconTests
{
    public static void Run(string sourceFolder, string packageFolder)
    {
        const string icon = "Textures/Items/calendar.png";
        byte[] file = File.ReadAllBytes(Path.Combine(sourceFolder, icon));
        True(file.SequenceEqual(File.ReadAllBytes(Path.Combine(packageFolder, icon))));
        True(file.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));

        using var idat = new MemoryStream();
        for (int offset = 8; offset < file.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(offset, 4));
            var type = file.AsSpan(offset + 4, 4);
            var chunk = file.AsSpan(offset + 8, length);
            if (type.SequenceEqual("IHDR"u8))
            {
                Equal(16, BinaryPrimitives.ReadInt32BigEndian(chunk[..4]));
                Equal(16, BinaryPrimitives.ReadInt32BigEndian(chunk.Slice(4, 4)));
                Equal((8, 6, 0), ((int)chunk[8], (int)chunk[9], (int)chunk[12]));
            }
            if (type.SequenceEqual("IDAT"u8))
                idat.Write(chunk);
            offset += length + 12;
        }

        idat.Position = 0;
        using var zlib = new ZLibStream(idat, CompressionMode.Decompress);
        byte[] previous = new byte[64];
        byte[] row = new byte[64];
        var colors = new HashSet<uint>();
        for (int y = 0; y < 16; y++)
        {
            int filter = zlib.ReadByte();
            zlib.ReadExactly(row);
            for (int x = 0; x < row.Length; x++)
            {
                int left = x >= 4 ? row[x - 4] : 0;
                int up = previous[x];
                int corner = x >= 4 ? previous[x - 4] : 0;
                row[x] = unchecked((byte)(row[x] + (filter switch
                {
                    0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Paeth(left, up, corner),
                    _ => throw new InvalidDataException("Unknown PNG filter.")
                })));
            }

            if (y is 0 or 15)
            {
                Equal((byte)0, row[3]);
                Equal((byte)0, row[63]);
            }
            if (y is 7 or 8)
                Equal((byte)255, row[8 * 4 + 3]);

            for (int x = 0; x < 16; x++)
                colors.Add(BinaryPrimitives.ReadUInt32BigEndian(row.AsSpan(x * 4, 4)));
            (row, previous) = (previous, row);
        }

        Equal(-1, zlib.ReadByte());
        uint[] palette = { 0, 0x292234ff, 0x8abfbbff, 0x5f6868ff, 0x853737ff, 0x9c3738ff,
            0xd6d2b7ff, 0xc4c4b0ff, 0xa8aea5ff, 0x373541ff };
        True(colors.SetEquals(palette));
    }

    private static int Paeth(int a, int b, int c)
    {
        int pa = Math.Abs(b - c);
        int pb = Math.Abs(a - c);
        int pc = Math.Abs(a + b - 2 * c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
