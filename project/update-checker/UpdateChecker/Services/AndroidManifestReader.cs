using System.Buffers.Binary;
using System.IO.Compression;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace UpdateChecker.Services;

public static class AndroidManifestReader
{
    private const ushort StringPool = 0x0001;
    private const ushort ResourceMap = 0x0180;
    private const ushort StartElement = 0x0102;
    private const uint VersionCodeAttribute = 0x0101021B;
    private const uint VersionNameAttribute = 0x0101021C;

    public static AndroidManifestInfo Read(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var entry = archive.GetEntry("AndroidManifest.xml") ?? archive.GetEntry("base/manifest/AndroidManifest.xml")
            ?? throw new InvalidDataException("AndroidManifest.xml wurde im Paket nicht gefunden.");
        if (entry.Length > 8 * 1024 * 1024) throw new InvalidDataException("Das Android-Manifest ist ungewöhnlich groß.");
        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        if (bytes.Length >= 2 && U16(bytes, 0) == 0x0003) return ParseBinaryXml(bytes);

        // AAB-Protobuf ohne vollständigen Decoder nicht anhand zufälliger Bytes erraten.
        // Lesbare XML-Test-/Entwicklungsmanifeste werden sicher ohne externe Entitäten gelesen.
        if (Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF', ' ', '\r', '\n', '\t').StartsWith('<'))
        {
            using var xml = System.Xml.XmlReader.Create(new MemoryStream(bytes), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null });
            var manifest = System.Xml.Linq.XDocument.Load(xml).Root;
            System.Xml.Linq.XNamespace android = "http://schemas.android.com/apk/res/android";
            return new AndroidManifestInfo((string?)manifest?.Attribute("package"), (string?)manifest?.Attribute(android + "versionName"), (string?)manifest?.Attribute(android + "versionCode"));
        }
        return new AndroidManifestInfo(null, null, null);
    }

    private static AndroidManifestInfo ParseBinaryXml(byte[] data)
    {
        if (data.Length < 8) throw new InvalidDataException("Das Android-Manifest ist unvollständig.");
        var strings = new List<string>();
        var resourceIds = new List<uint>();
        string? package = null, version = null, build = null;
        var offset = 8;
        while (offset + 8 <= data.Length)
        {
            var type = U16(data, offset);
            var headerSize = U16(data, offset + 2);
            var chunkSize = U32(data, offset + 4);
            if (headerSize < 8 || chunkSize < headerSize || chunkSize > data.Length - offset)
                throw new InvalidDataException("Das Android-Manifest enthält einen ungültigen Block.");

            if (type == StringPool) strings = ReadStringPool(data, offset, headerSize);
            else if (type == ResourceMap)
            {
                for (var position = offset + headerSize; position + 4 <= offset + chunkSize; position += 4)
                    resourceIds.Add(U32(data, position));
            }
            else if (type == StartElement)
            {
                var body = offset + headerSize;
                if (body + 20 > offset + chunkSize) throw new InvalidDataException("Das Android-Manifest enthält einen ungültigen XML-Block.");
                var nameIndex = U32(data, body + 4);
                var tagName = At(strings, nameIndex);
                if (tagName == "manifest")
                {
                    var attributeStart = U16(data, body + 8);
                    var attributeSize = U16(data, body + 10);
                    var attributeCount = U16(data, body + 12);
                    if (attributeSize < 20) throw new InvalidDataException("Das Android-Manifest enthält ungültige Attribute.");
                    var attributes = body + attributeStart;
                    for (var i = 0; i < attributeCount; i++)
                    {
                        var attr = attributes + i * attributeSize;
                        if (attr + 20 > offset + chunkSize) break;
                        var namespaceIndex = U32(data, attr);
                        var attrNameIndex = U32(data, attr + 4);
                        var rawIndex = U32(data, attr + 8);
                        var dataType = data[attr + 15];
                        var valueIndex = U32(data, attr + 16);
                        var attrName = At(strings, attrNameIndex);
                        var resourceId = attrNameIndex < resourceIds.Count ? resourceIds[(int)attrNameIndex] : 0;
                        var value = rawIndex != uint.MaxValue ? At(strings, rawIndex) : dataType switch
                        {
                            0x03 => At(strings, valueIndex),
                            0x10 or 0x11 => valueIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            _ => null
                        };
                        if (attrName == "package" && namespaceIndex == uint.MaxValue) package = value;
                        else if (attrName == "versionName" || resourceId == VersionNameAttribute) version = value;
                        else if (attrName == "versionCode" || resourceId == VersionCodeAttribute) build = value;
                    }
                    break;
                }
            }
            offset += (int)chunkSize;
        }
        return new AndroidManifestInfo(package, version, build);
    }

    private static List<string> ReadStringPool(byte[] data, int offset, ushort headerSize)
    {
        if (offset + 28 > data.Length) throw new InvalidDataException("Der Android-String-Pool ist unvollständig.");
        var count = U32(data, offset + 8);
        var flags = U32(data, offset + 16);
        var stringsStart = U32(data, offset + 20);
        if (count > 100_000) throw new InvalidDataException("Der Android-String-Pool enthält zu viele Einträge.");
        var utf8 = (flags & 0x0100) != 0;
        var offsetsAt = offset + headerSize;
        var stringsAt = offset + (int)stringsStart;
        var result = new List<string>((int)count);
        for (var i = 0; i < count; i++)
        {
            var offsetPosition = offsetsAt + (int)i * 4;
            if (offsetPosition + 4 > data.Length) { result.Add(""); continue; }
            var position = stringsAt + (int)U32(data, offsetPosition);
            try
            {
                if (utf8)
                {
                    position += DecodeLength8(data, position, out _);
                    var prefix = DecodeLength8(data, position, out var byteLength);
                    position += prefix;
                    if (position + byteLength > data.Length) throw new InvalidDataException();
                    result.Add(Encoding.UTF8.GetString(data, position, byteLength));
                }
                else
                {
                    var prefix = DecodeLength16(data, position, out var charLength);
                    position += prefix;
                    var byteLength = checked((int)charLength * 2);
                    if (position + byteLength > data.Length) throw new InvalidDataException();
                    result.Add(Encoding.Unicode.GetString(data, position, byteLength));
                }
            }
            catch { result.Add(""); }
        }
        return result;
    }

    private static int DecodeLength8(byte[] data, int position, out int value)
    {
        var start = position;
        if (position >= data.Length) throw new InvalidDataException();
        value = data[position++];
        if ((value & 0x80) != 0)
        {
            if (position >= data.Length) throw new InvalidDataException();
            value = ((value & 0x7F) << 8) | data[position++];
        }
        return position - start;
    }

    private static int DecodeLength16(byte[] data, int position, out int value)
    {
        value = U16(data, position);
        if ((value & 0x8000) == 0) return 2;
        value = ((value & 0x7FFF) << 16) | U16(data, position + 2);
        return 4;
    }

    private static ushort U16(byte[] data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset, 2));
    private static uint U32(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
    private static string? At(IReadOnlyList<string> strings, uint index) => index < strings.Count ? strings[(int)index] : null;
}

public sealed record AndroidManifestInfo(string? Package, string? Version, string? Build);
