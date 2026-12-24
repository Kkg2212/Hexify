using System.IO.Compression;
using PKHeX.Core;

namespace Hexify.Services;

/// <summary>Verify a complete sibling file before replacing the destination, including for ZIP exports.</summary>
internal static class SaveWriter
{
    // Compare against the original contents without storing a second copy.
    public static byte[] Fingerprint(string path)
    {
        using var file = File.OpenRead(path);
        return System.Security.Cryptography.SHA256.HashData(file);
    }

    /// <summary>Returns the fingerprint of the file that was written.</summary>
    public static byte[] Write(string path, byte[] data, string? source, byte[]? expected)
    {
        var destination = new FileInfo(path);
        if (destination.LinkTarget is not null)
            destination = destination.ResolveLinkTarget(true) as FileInfo ?? throw new IOException("The save link is broken.");
        var temp = Path.Combine(destination.DirectoryName!, $".hexify-{Guid.NewGuid():N}.tmp");
        // The contents decide, not the name: a renamed archive must never be replaced by a bare save.
        // An archive that is already there keeps its other files; a new one starts from the archive the save came from.
        var replacesArchive = IsArchive(destination.FullName);
        var isZip = replacesArchive || IsZip(path);
        var template = replacesArchive ? destination.FullName : IsArchive(source) || IsZip(source) ? source : null;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                if (isZip)
                    WriteArchive(output, data, template);
                else
                    output.Write(data);
                output.Flush(flushToDisk: true);
            }

            if (isZip)
            {
                using var archive = ZipFile.OpenRead(temp);
                var entry = FindSave(archive);
                if (entry.Length != data.Length)
                    throw new IOException("The saved ZIP entry has an unexpected size.");
                using var stream = entry.Open();
                Verify(stream, data);
            }
            else
            {
                using var stream = File.OpenRead(temp);
                Verify(stream, data);
            }

            if (expected is not null)
            {
                if (!expected.AsSpan().SequenceEqual(Fingerprint(destination.FullName)))
                    throw new IOException("Another program changed this file during export. Save a separate copy.");
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(temp, File.GetUnixFileMode(destination.FullName));
            }
            var written = Fingerprint(temp);
            File.Move(temp, destination.FullName, overwrite: expected is not null);
            return written;
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    // Read back every byte without allocating a second save-sized buffer.
    private static void Verify(Stream stream, ReadOnlySpan<byte> data)
    {
        Span<byte> buffer = stackalloc byte[8192];
        while (!data.IsEmpty)
        {
            var chunk = buffer[..Math.Min(buffer.Length, data.Length)];
            stream.ReadExactly(chunk);
            if (!chunk.SequenceEqual(data[..chunk.Length]))
                throw new IOException("The file on disk doesn't match what was written.");
            data = data[chunk.Length..];
        }
        if (stream.ReadByte() != -1)
            throw new IOException("The saved file has unexpected trailing data.");
    }

    private static bool IsZip(string? path) => string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the file is a ZIP archive, whatever it is called.</summary>
    internal static bool IsArchive(string? path)
    {
        if (!File.Exists(path))
            return false;
        using var file = File.OpenRead(path);
        Span<byte> start = stackalloc byte[4];
        // A normal archive, an empty one, or the first part of a split one.
        return file.ReadAtLeast(start, 4, throwOnEndOfStream: false) == 4 && start is [(byte)'P', (byte)'K', 3, 4] or [(byte)'P', (byte)'K', 5, 6] or [(byte)'P', (byte)'K', 7, 8];
    }

    private static void WriteArchive(Stream output, byte[] data, string? template)
    {
        bool update = template is not null;
        if (update)
        {
            using var input = File.OpenRead(template!);
            input.CopyTo(output);
            output.Position = 0;
        }
        using var archive = new ZipArchive(output, update ? ZipArchiveMode.Update : ZipArchiveMode.Create, leaveOpen: true);
        var entry = update ? FindSave(archive) : archive.CreateEntry("main");
        using var stream = entry.Open();
        if (update)
            stream.SetLength(0);
        stream.Write(data);
    }

    private static ZipArchiveEntry FindSave(ZipArchive archive)
    {
        // Follow PKHeX's single-entry convention and reject ambiguous multi-save archives.
        var entries = archive.Entries;
        if (entries.Count == 1 && entries[0].Name.Length != 0 && SaveUtil.IsSizeValid(entries[0].Length))
            return entries[0];
        var matches = entries.Where(e => (e.Name.Equals("main", StringComparison.OrdinalIgnoreCase) ||
            e.Name.Equals("SaveData.bin", StringComparison.OrdinalIgnoreCase) ||
            e.Name.Equals("bankdata.bin", StringComparison.OrdinalIgnoreCase)) && SaveUtil.IsSizeValid(e.Length)).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidDataException("Could not identify a single save inside this ZIP archive.");
    }
}
