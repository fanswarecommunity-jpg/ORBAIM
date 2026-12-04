using System.Security.Cryptography;
using System.Text;

namespace ORBAIM.Configuration.Import;

public sealed record ImportedConfigFile(
    string FileName,
    byte[] RawBytes,
    string DetectedEncoding,
    string RawText,
    string Sha256Hash,
    long ByteLength);

public static class ConfigFileImporter
{
    /// <summary>
    /// Strictly read-only import. Reads raw bytes, detects encoding, preserves original content untouched.
    /// Never executes or evaluates imported files.
    /// </summary>
    public static ImportedConfigFile ImportFromFile(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        return ImportFromBytes(Path.GetFileName(path), bytes);
    }

    public static ImportedConfigFile ImportFromBytes(string fileName, byte[] rawBytes)
    {
        var (encodingName, text) = DetectEncodingAndDecode(rawBytes);
        string hash = Convert.ToHexString(SHA256.HashData(rawBytes));
        return new ImportedConfigFile(fileName, rawBytes, encodingName, text, hash, rawBytes.Length);
    }

    public static ImportedConfigFile ImportFromText(string fileName, string rawText)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(rawText);
        return ImportFromBytes(fileName, bytes);
    }

    private static (string EncodingName, string Text) DetectEncodingAndDecode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return ("UTF-8 (BOM)", Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return ("UTF-16 LE", Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2));
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return ("UTF-16 BE", Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2));

        try
        {
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            string decoded = strictUtf8.GetString(bytes);
            bool asciiOnly = bytes.All(b => b < 0x80);
            return (asciiOnly ? "ASCII / UTF-8" : "UTF-8", decoded);
        }
        catch (DecoderFallbackException)
        {
            return ("Latin-1 / Binary-Safe", Encoding.Latin1.GetString(bytes));
        }
    }
}
