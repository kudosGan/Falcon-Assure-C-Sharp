using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;

namespace Falcon.Data;

/// <summary>A refusal with the HTTP status and message the API should answer with.</summary>
public sealed class ApiException(int status, string detail) : Exception(detail)
{
    public int Status { get; } = status;
}

/// <summary>Evidence files. Swap for an object-store class with the same three methods to move to the cloud.</summary>
public sealed class Storage(AppSettings settings)
{
    private string Resolve(string key)
    {
        var root = Path.GetFullPath(settings.UploadDir);
        var path = Path.GetFullPath(Path.Combine(root, key));
        return path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? path
            : throw new ApiException(400, "Bad storage key");
    }

    public async Task<string> SaveAsync(int orgId, byte[] data)
    {
        var key = $"{orgId}/{Guid.NewGuid():N}";
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, data);
        return key;
    }

    public Task<byte[]> LoadAsync(string key) => File.ReadAllBytesAsync(Resolve(key));

    public void Delete(string key)
    {
        var path = Resolve(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}

/// <summary>Upload checks, text extraction and saving a file as evidence. Nothing uploaded is ever run.</summary>
public sealed partial class EvidenceFiles(AppSettings settings, Storage storage)
{
    // extension -> content type and the bytes the file must start with (none for plain text)
    private static readonly Dictionary<string, (string Type, byte[]? Magic)> Allowed = new()
    {
        [".pdf"] = ("application/pdf", "%PDF"u8.ToArray()),
        [".png"] = ("image/png", [0x89, (byte)'P', (byte)'N', (byte)'G']),
        [".jpg"] = ("image/jpeg", [0xff, 0xd8, 0xff]),
        [".jpeg"] = ("image/jpeg", [0xff, 0xd8, 0xff]),
        [".docx"] = ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", "PK"u8.ToArray()),
        [".xlsx"] = ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "PK"u8.ToArray()),
        [".txt"] = ("text/plain", null),
        [".md"] = ("text/markdown", null),
        [".csv"] = ("text/csv", null),
    };

    [GeneratedRegex(@"[^\w .()-]")]
    private static partial Regex Unsafe();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    public (string Name, string ContentType) Check(string filename, byte[] data)
    {
        var leaf = filename[(filename.LastIndexOfAny(['/', '\\']) + 1)..];
        var name = Unsafe().Replace(leaf, "_");
        name = name.Length > 150 ? name[^150..] : name;
        if (!Allowed.TryGetValue(Path.GetExtension(name).ToLowerInvariant(), out var kind))
        {
            throw new ApiException(415,
                $"File type not allowed. Use: {string.Join(", ", Allowed.Keys.Order(StringComparer.Ordinal))}");
        }
        if (data.Length == 0)
        {
            throw new ApiException(400, "The file is empty");
        }
        if (data.Length > settings.MaxUploadMb * 1024 * 1024)
        {
            throw new ApiException(413, $"File is larger than {settings.MaxUploadMb} MB");
        }
        if (kind.Magic is null ? data.Contains((byte)0) : !data.AsSpan().StartsWith(kind.Magic))
        {
            throw new ApiException(415, "File content does not match its extension");
        }
        return (name, kind.Type);
    }

    /// <summary>Best effort. Page markers let AI reviews cite where something was found.</summary>
    public static string ExtractText(string name, byte[] data, int limit = 100_000)
    {
        try
        {
            var text = Path.GetExtension(name).ToLowerInvariant() switch
            {
                ".txt" or ".md" or ".csv" => Encoding.UTF8.GetString(data),
                ".pdf" => PdfText(data),
                ".docx" => DocxText(data),
                _ => "",
            };
            text = text.Replace("\0", "");
            return text.Length > limit ? text[..limit] : text;
        }
        catch (Exception) // a damaged file is still valid evidence, just not searchable
        {
            return "";
        }
    }

    private static string PdfText(byte[] data)
    {
        using var pdf = PdfDocument.Open(data);
        return string.Join("\n", pdf.GetPages().Take(100).Select(p => $"[page {p.Number}]\n{p.Text}"));
    }

    private static string DocxText(byte[] data)
    {
        using var zip = new ZipArchive(new MemoryStream(data));
        var entry = zip.GetEntry("word/document.xml");
        if (entry is null || entry.Length > 20_000_000) // zip-bomb guard
        {
            return "";
        }
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return Tags().Replace(reader.ReadToEnd().Replace("</w:p>", "\n"), "");
    }

    public async Task<Evidence> StoreAsync(FalconDbContext db, int orgId, Assessment assessment, string filename,
        byte[] data, int userId)
    {
        var (name, contentType) = Check(filename, data);
        var row = new Evidence
        {
            OrgId = orgId,
            AssessmentId = assessment.Id,
            Filename = name,
            ContentType = contentType,
            Size = data.Length,
            Sha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data)),
            StorageKey = await storage.SaveAsync(orgId, data),
            TextContent = ExtractText(name, data),
            UploadedBy = userId,
        };
        db.Evidence.Add(row);
        await db.SaveChangesAsync();
        await Search.IndexAsync(db, orgId, "evidence", row.Id, name,
            row.TextContent.Length > 0 ? row.TextContent : name, assessment.SystemId);
        return row;
    }
}
