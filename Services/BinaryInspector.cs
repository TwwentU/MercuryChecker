using System.Diagnostics;
using System.Text;

namespace PcChecker.Services;

public static class BinaryInspector
{
    private const long MaxScanSize = 48L * 1024 * 1024;
    private const int ReadLimit = 6 * 1024 * 1024;
    private const int MinStringLength = 5;

    public static bool IsSigned(string filePath)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new BinaryReader(stream);

            if (stream.Length < 0x40)
            {
                return false;
            }

            stream.Position = 0;

            if (reader.ReadUInt16() != 0x5A4D)
            {
                return false;
            }

            stream.Position = 0x3C;
            var peOffset = reader.ReadInt32();

            if (peOffset <= 0 || peOffset > stream.Length - 24)
            {
                return false;
            }

            stream.Position = peOffset;

            if (reader.ReadUInt32() != 0x00004550)
            {
                return false;
            }

            stream.Position = peOffset + 4 + 16;
            var sizeOfOptionalHeader = reader.ReadUInt16();
            stream.Position = peOffset + 4 + 20;
            var magic = reader.ReadUInt16();

            if (magic != 0x10B && magic != 0x20B)
            {
                return false;
            }

            var dataDirectoryOffset = magic == 0x20B ? 112 : 96;
            var securityEntryOffset = peOffset + 4 + 20 + dataDirectoryOffset + (4 * 8);

            if (dataDirectoryOffset + 40 > sizeOfOptionalHeader)
            {
                return false;
            }

            if (securityEntryOffset < 0 || securityEntryOffset + 8 > stream.Length)
            {
                return false;
            }

            stream.Position = securityEntryOffset;
            reader.ReadUInt32();
            var signatureSize = reader.ReadUInt32();

            return signatureSize > 0;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static FileVersionInfo? TryReadVersion(string filePath)
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(filePath);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public static ContentSuspicion InspectStrings(string filePath)
    {
        byte[] data;
        int length;

        try
        {
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length <= 0 || info.Length > MaxScanSize)
            {
                return ContentSuspicion.Empty;
            }

            data = new byte[ReadLimit];

            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            length = stream.Read(data, 0, data.Length);
        }
        catch (IOException)
        {
            return ContentSuspicion.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            return ContentSuspicion.Empty;
        }

        if (length <= 0)
        {
            return ContentSuspicion.Empty;
        }

        var text = new StringBuilder(length / 3);
        AppendAsciiStrings(data, length, text);
        text.Append('\n');
        AppendUnicodeStrings(data, length, text);

        return SuspicionRules.InspectText(text.ToString());
    }

    private static void AppendAsciiStrings(byte[] data, int length, StringBuilder builder)
    {
        var start = -1;

        for (var index = 0; index < length; index++)
        {
            var value = data[index];

            if (value is >= 0x20 and <= 0x7E)
            {
                if (start < 0)
                {
                    start = index;
                }

                continue;
            }

            if (start >= 0 && index - start >= MinStringLength)
            {
                builder.Append(Encoding.ASCII.GetString(data, start, index - start)).Append('\n');
            }

            start = -1;
        }

        if (start >= 0 && length - start >= MinStringLength)
        {
            builder.Append(Encoding.ASCII.GetString(data, start, length - start)).Append('\n');
        }
    }

    private static void AppendUnicodeStrings(byte[] data, int length, StringBuilder builder)
    {
        var start = -1;
        var count = 0;

        for (var index = 0; index + 1 < length; index += 2)
        {
            var low = data[index];
            var high = data[index + 1];

            if (high == 0 && low is >= 0x20 and <= 0x7E)
            {
                if (start < 0)
                {
                    start = index;
                    count = 0;
                }

                count++;
                continue;
            }

            if (start >= 0 && count >= MinStringLength)
            {
                builder.Append(Encoding.Unicode.GetString(data, start, count * 2)).Append('\n');
            }

            start = -1;
            count = 0;
        }

        if (start >= 0 && count >= MinStringLength)
        {
            builder.Append(Encoding.Unicode.GetString(data, start, count * 2)).Append('\n');
        }
    }
}
