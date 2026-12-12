using Microsoft.Win32;

namespace FocusGuard.Core.Time;

public sealed class SystemClock : ISystemClock
{
    private static readonly Lazy<string> CachedBootId = new(ReadBootId);

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public long UptimeMs => Environment.TickCount64;
    public string BootId => CachedBootId.Value;

    /// <summary>
    /// Windows increments <c>PrefetchParameters\BootId</c> on every boot. If it cannot be read,
    /// fall back to the boot time derived at process start (rounded to absorb jitter).
    /// </summary>
    private static string ReadBootId()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters");
            if (key?.GetValue("BootId") is int id)
                return $"win-{id}";
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // fall through
        }

        var bootTime = DateTimeOffset.UtcNow.AddMilliseconds(-Environment.TickCount64);
        var rounded = bootTime.ToUnixTimeSeconds() / 60;
        return $"boot-{rounded}";
    }
}
