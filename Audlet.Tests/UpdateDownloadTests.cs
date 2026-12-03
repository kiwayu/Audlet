using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Audlet.Data;

namespace Audlet.Tests;

// Fetching an update installer, from a server on this machine that stands in for GitHub.
public class UpdateDownloadTests : IDisposable
{
    private static readonly byte[] Installer = Enumerable.Range(0, 200_000).Select(i => (byte)i).ToArray();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-update-" + Guid.NewGuid().ToString("N"));
    private readonly Server _server = new(Installer);

    public void Dispose()
    {
        _server.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private UpdateInfo Release(bool withChecksum = true) =>
        new(new Version(9, 9, 9), "https://github.com/kiwayu/Audlet/releases/tag/v9.9.9", _server.Url + "Audlet-Setup-9.9.9.exe", Installer.Length,
            withChecksum ? _server.Url + "Audlet-Setup-9.9.9.exe.sha256" : null);

    [Fact]
    public async Task AReleaseWithoutAChecksumIsNotDownloaded()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => UpdateChecker.DownloadInstallerAsync(Release(withChecksum: false), _dir));

        Assert.Equal(0, _server.Requests);
    }

    // In the data folder, which only this user can write, under a name no one can know ahead of the download.
    [Fact]
    public async Task EachInstallerIsSavedUnderANewNameInTheDataFolder()
    {
        var first = await UpdateChecker.DownloadInstallerAsync(Release(), _dir);
        var second = await UpdateChecker.DownloadInstallerAsync(Release(), _dir);

        Assert.Equal(UpdateChecker.DownloadFolder(_dir), Path.GetDirectoryName(first));
        Assert.NotEqual(first, second);
        Assert.NotEqual("Audlet-Setup-9.9.9.exe", Path.GetFileName(first));
        Assert.EndsWith(".exe", first);
        Assert.Equal(Installer, File.ReadAllBytes(first));
    }

    [Fact]
    public async Task InstallersFromAnEarlierRunAreDeletedAtStart()
    {
        await UpdateChecker.DownloadInstallerAsync(Release(), _dir);

        UpdateChecker.DeleteDownloads(_dir);

        Assert.False(Directory.Exists(UpdateChecker.DownloadFolder(_dir)));
    }

    [Fact(Timeout = 10_000)]
    public async Task ADownloadThatStopsIsGivenUpAndLeavesNoFile()
    {
        _server.StallAfter = 1000;

        await Assert.ThrowsAsync<TimeoutException>(() => UpdateChecker.DownloadInstallerAsync(Release(), _dir, stall: TimeSpan.FromMilliseconds(300)));

        Assert.Empty(Directory.GetFiles(UpdateChecker.DownloadFolder(_dir)));
    }

    // Answers every request with the installer, or its checksum for a path ending in .sha256. After StallAfter bytes of
    // the installer it sends nothing more and keeps the connection open, as a dropped network does.
    private sealed class Server : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly byte[] _installer;
        private int _requests;

        public Server(byte[] installer)
        {
            _installer = installer;
            _listener.Start();
            _ = Serve();
        }

        public string Url => "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port + "/";
        public int Requests => _requests;
        public int? StallAfter { get; set; }

        private async Task Serve()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(_stop.Token); } catch (Exception) { return; }
                _ = Task.Run(async () =>
                {
                    using var c = client;
                    var stream = c.GetStream();
                    var reader = new StreamReader(stream, Encoding.ASCII);
                    var path = (await reader.ReadLineAsync())!.Split(' ')[1];
                    while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
                    Interlocked.Increment(ref _requests);
                    var body = path.EndsWith(".sha256") ? Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(_installer)) + "  Audlet-Setup-9.9.9.exe\n") : _installer;
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n"));
                    var sent = body.Length == _installer.Length && StallAfter is { } n ? n : body.Length;
                    await stream.WriteAsync(body.AsMemory(0, sent));
                    await stream.FlushAsync();
                    if (sent < body.Length) try { await Task.Delay(Timeout.Infinite, _stop.Token); } catch (OperationCanceledException) { }
                });
            }
        }

        public void Dispose() { _stop.Cancel(); _listener.Stop(); }
    }
}
