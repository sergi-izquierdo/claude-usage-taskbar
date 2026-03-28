using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.Services;

public class SessionManager
{
    private readonly string _filePath;
    private StoredSession? _cached;

    public SessionManager(string? dataDir = null)
    {
        var dir = dataDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "claude-usage-taskbar");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "session.dat");
    }

    public bool HasSession => Load() != null;

    public StoredSession? Load()
    {
        if (_cached != null)
            return _cached;

        try
        {
            if (!File.Exists(_filePath))
                return null;

            var encrypted = File.ReadAllBytes(_filePath);
            var decrypted = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            var json = Encoding.UTF8.GetString(decrypted);
            _cached = JsonSerializer.Deserialize<StoredSession>(json);
            return _cached;
        }
        catch
        {
            return null;
        }
    }

    public void Save(StoredSession session)
    {
        session.SavedAt = DateTimeOffset.UtcNow;
        var json = JsonSerializer.Serialize(session);
        var bytes = Encoding.UTF8.GetBytes(json);
        var encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);

        var tmp = _filePath + ".tmp";
        File.WriteAllBytes(tmp, encrypted);
        File.Move(tmp, _filePath, overwrite: true);
        _cached = session;
    }

    public void Clear()
    {
        _cached = null;
        if (File.Exists(_filePath))
            File.Delete(_filePath);
    }
}
