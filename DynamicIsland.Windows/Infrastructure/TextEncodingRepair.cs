using System.Buffers;
using System.Text;

namespace DynamicIsland.Windows.Infrastructure;

internal static class TextEncodingRepair
{
    private static readonly Encoding Windows1252;

    static TextEncodingRepair()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Windows1252 = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }

    public static string RepairUtf8ReadAsWindows1252(string value)
    {
        if (string.IsNullOrEmpty(value)) return value;

        StringBuilder? repaired = null;
        Span<byte> bytes = stackalloc byte[4];
        Span<char> chars = stackalloc char[2];
        var copiedThrough = 0;
        for (var index = 0; index < value.Length; index++)
        {
            // Windows-1252 maps these possible UTF-8 lead bytes directly to Unicode.
            var length = value[index] switch
            {
                >= '\u00C2' and <= '\u00DF' => 2,
                >= '\u00E0' and <= '\u00EF' => 3,
                >= '\u00F0' and <= '\u00F4' => 4,
                _ => 0
            };
            if (length == 0 || length > value.Length - index || value[index + 1] < '\u0080') continue;
            try { Windows1252.GetBytes(value.AsSpan(index, length), bytes); }
            catch (EncoderFallbackException) { continue; }
            if (Rune.DecodeFromUtf8(bytes[..length], out var decoded, out var consumed) != OperationStatus.Done ||
                consumed != length) continue;

            repaired ??= new StringBuilder(value.Length);
            repaired.Append(value, copiedThrough, index - copiedThrough);
            repaired.Append(chars[..decoded.EncodeToUtf16(chars)]);
            copiedThrough = index + length;
            index = copiedThrough - 1;
        }
        return repaired is null ? value : repaired.Append(value, copiedThrough, value.Length - copiedThrough).ToString();
    }
}
