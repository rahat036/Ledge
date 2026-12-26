using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Ledge.Core;

/// <summary>One file inside a package on nuget.org, and what it has to look like.</summary>
public sealed record PackageFile(string Package, string Version, string Entry, long Size, string Sha256)
{
    public string Name => Entry[(Entry.LastIndexOf('/') + 1)..];
    public Uri Url => new($"https://api.nuget.org/v3-flatcontainer/{Package}/{Version}/{Package}.{Version}.nupkg");
}

/// <summary>A file on a server that is read piece by piece, so only the parts that are needed travel.</summary>
public sealed class RangeStream : Stream
{
    private const int Piece = 1 << 20;
    private readonly HttpClient _http;
    private readonly Uri _url;
    private readonly CancellationToken _cancel;
    private byte[] _held = [];
    private long _heldFrom;

    private RangeStream(HttpClient http, Uri url, long length, CancellationToken cancel) => (_http, _url, Length, _cancel) = (http, url, length, cancel);

    public static async Task<RangeStream> OpenAsync(HttpClient http, Uri url, CancellationToken cancel)
    {
        using var answer = await SendAsync(http, url, 0, 0, cancel).ConfigureAwait(false);
        return new RangeStream(http, url, answer.Content.Headers.ContentRange?.Length ?? throw new HttpRequestException("The server does not say how long the file is"), cancel);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient http, Uri url, long from, long to, CancellationToken cancel)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, url) { Headers = { Range = new RangeHeaderValue(from, to) } };
        var answer = await http.SendAsync(ask, cancel).ConfigureAwait(false);
        if (answer.StatusCode == HttpStatusCode.PartialContent) return answer;
        var code = answer.StatusCode;
        answer.Dispose();
        throw new HttpRequestException($"The server answered {(int)code} instead of a part of the file", null, code);
    }

    public override long Length { get; }
    public override long Position { get; set; }
    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;

    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count), _cancel).AsTask().GetAwaiter().GetResult();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (Position >= Length || buffer.Length == 0) return 0;
        if (Position < _heldFrom || Position >= _heldFrom + _held.Length)
        {
            using var answer = await SendAsync(_http, _url, Position, Math.Min(Length, Position + Piece) - 1, _cancel).ConfigureAwait(false);
            (_held, _heldFrom) = (await answer.Content.ReadAsByteArrayAsync(_cancel).ConfigureAwait(false), Position);
            if (_held.Length == 0) throw new EndOfStreamException();
        }
        var at = (int)(Position - _heldFrom);
        var count = Math.Min(buffer.Length, _held.Length - at);
        _held.AsMemory(at, count).CopyTo(buffer);
        Position += count;
        return count;
    }

    public override long Seek(long offset, SeekOrigin origin)
        => Position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => Position + offset, _ => Length + offset };

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

public static class PackageFiles
{
    /// <summary>
    /// Brings the files into a folder. Each has to have exactly the size and the SHA-256 that are written down
    /// here; anything else is thrown away. Files that are there already are kept.
    /// </summary>
    public static async Task FetchAsync(HttpClient http, IReadOnlyList<PackageFile> files, string folder, Action<double> progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(folder);
        double all = files.Sum(f => f.Size);
        long done = 0;
        foreach (var package in files.GroupBy(f => f.Url))
        {
            var missing = package.Where(f => !IsRight(f, folder)).ToList();
            done += package.Except(missing).Sum(f => f.Size);
            progress(done / all);
            if (missing.Count == 0) continue;

            await using var remote = await RangeStream.OpenAsync(http, package.Key, cancel).ConfigureAwait(false);
            using var zip = new ZipArchive(remote, ZipArchiveMode.Read);
            foreach (var file in missing)
            {
                var entry = zip.GetEntry(file.Entry);
                if (entry is null || entry.Length != file.Size) throw new InvalidDataException($"{file.Name} is not what was expected");
                var path = Path.Combine(folder, file.Name);
                var coming = path + ".part";
                await using (var from = entry.Open())
                await using (var to = new FileStream(coming, FileMode.Create, FileAccess.Write))
                {
                    var buffer = new byte[1 << 17];
                    int count;
                    while ((count = await from.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
                    {
                        await to.WriteAsync(buffer.AsMemory(0, count), cancel).ConfigureAwait(false);
                        done += count;
                        progress(done / all);
                    }
                }
                if (!Matches(file, coming))
                {
                    File.Delete(coming);
                    throw new InvalidDataException($"{file.Name} is not what was expected");
                }
                File.Move(coming, path, true);
            }
        }
    }

    public static bool AreThere(IReadOnlyList<PackageFile> files, string folder) => files.All(f => new FileInfo(Path.Combine(folder, f.Name)) is { Exists: true } info && info.Length == f.Size);

    public static bool IsRight(PackageFile file, string folder) => Matches(file, Path.Combine(folder, file.Name));

    private static bool Matches(PackageFile file, string path)
    {
        if (new FileInfo(path) is not { Exists: true } info || info.Length != file.Size) return false;
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream)) == file.Sha256;
    }
}
