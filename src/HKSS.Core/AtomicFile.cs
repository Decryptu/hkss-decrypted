using System;
using System.IO;
using System.Threading;

namespace HKSS.Core;

/// <summary>
/// Replaces a file in one step, so a reader never sees half of it. The launcher, the other game or a
/// virus scanner may hold the file open for a moment, so a refused write is tried again briefly.
/// </summary>
internal static class AtomicFile
{
    internal const int RetryAttempts = 5;
    internal const int RetryDelayMs = 20;

    internal static void WriteAllText(string path, string text)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = path + ".new";
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.WriteAllText(temp, text);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return;
            }
            catch (Exception e) when (IsTransient(e) && attempt < RetryAttempts)
            {
                Thread.Sleep(RetryDelayMs);
            }
            catch
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                throw;
            }
        }
    }

    internal static bool IsTransient(Exception e) => e is IOException || e is UnauthorizedAccessException;
}
