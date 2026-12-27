using System;
using System.IO;

namespace ClaudeUsageTaskbar.Helpers;

/// <summary>
/// Append-only text log that rotates to "{name}.old.log" once it passes
/// <see cref="MaxBytes"/>, so it can never grow without bound.
/// </summary>
public class RotatingLog
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly string _oldPath;

    public long MaxBytes { get; }

    public RotatingLog(string path, long maxBytes)
    {
        _path = path;
        _oldPath = Path.ChangeExtension(path, ".old" + Path.GetExtension(path));
        MaxBytes = maxBytes;
    }

    public void Write(string message)
    {
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                RotateIfNeeded();
                File.AppendAllText(_path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}\n");
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }

    private void RotateIfNeeded()
    {
        var info = new FileInfo(_path);
        if (!info.Exists || info.Length < MaxBytes) return;

        if (info.Length <= MaxBytes * 2)
        {
            File.Move(_path, _oldPath, overwrite: true);
            return;
        }

        // Versions before 1.2 never rotated, so the log can be enormous (90+ MB).
        // Keep only its tail so the rotated copy is bounded as well.
        using (var source = new FileStream(_path, FileMode.Open, FileAccess.Read))
        using (var target = new FileStream(_oldPath, FileMode.Create, FileAccess.Write))
        {
            source.Seek(-MaxBytes, SeekOrigin.End);
            source.CopyTo(target);
        }
        File.Delete(_path);
    }
}

/// <summary>Application-wide debug log at %APPDATA%\claude-usage-taskbar\debug.log.</summary>
public static class AppLog
{
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "claude-usage-taskbar");

    private static readonly RotatingLog Log = new(Path.Combine(DataDirectory, "debug.log"), 1_000_000);

    public static void Write(string message) => Log.Write(message);

    public static void Write(string category, string message) => Log.Write($"[{category}] {message}");
}
