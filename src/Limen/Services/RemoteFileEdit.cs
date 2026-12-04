using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

namespace Limen;

// ShellExecute can reuse an editor or return a short-lived launcher. Track the
// document as well as the process, including editors that save by renaming.
internal sealed class RemoteFileEdit : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private Process? _editor;
    private int _changed;
    private int _exited;
    private byte[] _reviewed;
    private byte[] _uploaded;
    public string LocalPath { get; }
    public string RemotePath { get; }
    public string Fingerprint { get; }
    public bool RetryOnReturn { get; set; }

    private RemoteFileEdit(string localPath, string remotePath, string fingerprint, byte[] original)
    {
        LocalPath = localPath;
        RemotePath = remotePath;
        Fingerprint = fingerprint;
        _uploaded = _reviewed = original;
        _watcher = new FileSystemWatcher(Path.GetDirectoryName(localPath)!, Path.GetFileName(localPath));
        _watcher.Changed += Changed;
        _watcher.Created += Changed;
        _watcher.Renamed += Changed;
        _watcher.Error += (_, _) => Interlocked.Exchange(ref _changed, 1);
        _watcher.EnableRaisingEvents = true;
    }

    private void Changed(object sender, FileSystemEventArgs e) => Interlocked.Exchange(ref _changed, 1);

    public static async Task<RemoteFileEdit> CreateAsync(string localPath, string remotePath, string fingerprint)
    {
        using var file = File.OpenRead(localPath);
        var original = await SHA256.HashDataAsync(file);
        return new RemoteFileEdit(localPath, remotePath, fingerprint, original);
    }

    public void Track(Process? editor)
    {
        _editor = editor;
        if (editor is null) return;
        editor.Exited += (_, _) => Interlocked.Exchange(ref _exited, 1);
        editor.EnableRaisingEvents = true;
    }

    public bool TakeReviewRequest(bool active, bool force)
    {
        var exited = Interlocked.Exchange(ref _exited, 0) != 0;
        if (!active && !force && !exited) return false;
        return Interlocked.Exchange(ref _changed, 0) != 0 || force || exited;
    }

    public async Task<bool> ReviewAsync(Func<bool> confirm, Func<Stream, Task<bool>> upload)
    {
        FileStream OpenCopy() => File.OpenRead(TransferPaths.LocalChild(
            Path.GetDirectoryName(LocalPath)!, Path.GetFileName(LocalPath)));
        byte[] current;
        using (var stream = OpenCopy()) current = await SHA256.HashDataAsync(stream);
        if (_reviewed.AsSpan().SequenceEqual(current)) return true;
        if (!_uploaded.AsSpan().SequenceEqual(current) && confirm())
        {
            // The editor can save again while the confirmation dialog is open.
            // Only commit the version reviewed, from the same open file handle.
            using var file = OpenCopy();
            var confirmed = await SHA256.HashDataAsync(file);
            if (!current.AsSpan().SequenceEqual(confirmed))
            {
                Interlocked.Exchange(ref _changed, 1);
                return false;
            }
            file.Position = 0;
            if (!await upload(file)) return false;
            _uploaded = current;
        }
        _reviewed = current;
        return true;
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _editor?.Dispose();
    }
}
