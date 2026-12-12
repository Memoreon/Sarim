using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using FocusGuard.Core.Desktop;

namespace FocusGuard.UI.Services;

/// <summary>The work areas (screen minus taskbar) of every connected monitor, in WPF device-independent units.</summary>
public static unsafe partial class ScreenAreas
{
    private const uint MonitorInfoPrimary = 1;

    [ThreadStatic] private static double PrimaryPixelWidth;

    /// <summary>
    /// Lists the monitors' work areas, primary first. Falls back to the primary work area if enumeration fails.
    /// Win32 reports pixels; the scale to DIPs is the primary monitor's pixel width over WPF's width for it.
    /// </summary>
    public static IReadOnlyList<ScreenRect> GetWorkAreas()
    {
        var areas = new List<ScreenRect>();
        var handle = GCHandle.Alloc(areas);
        try
        {
            EnumDisplayMonitors(nint.Zero, null, &OnMonitor, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        var dpiScale = PrimaryPixelWidth / SystemParameters.PrimaryScreenWidth;
        if (areas.Count == 0 || !(dpiScale > 0) || double.IsInfinity(dpiScale))
        {
            var work = SystemParameters.WorkArea;
            return [new ScreenRect(work.Left, work.Top, work.Width, work.Height)];
        }
        return areas.Select(a => new ScreenRect(a.Left / dpiScale, a.Top / dpiScale, a.Width / dpiScale, a.Height / dpiScale)).ToList();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnMonitor(nint monitor, nint hdc, Rect* clip, nint data)
    {
        var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
        if (GetMonitorInfoW(monitor, &info) != 0 && GCHandle.FromIntPtr(data).Target is List<ScreenRect> areas)
        {
            var w = info.Work;
            var area = new ScreenRect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top);
            // Keep the primary monitor first: it is the fallback when a saved position fits nowhere.
            if ((info.Flags & MonitorInfoPrimary) != 0)
            {
                areas.Insert(0, area);
                PrimaryPixelWidth = info.Monitor.Right - info.Monitor.Left;
            }
            else
            {
                areas.Add(area);
            }
        }
        return 1; // continue enumeration
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [LibraryImport("user32.dll")]
    private static partial int EnumDisplayMonitors(nint hdc, Rect* clip, delegate* unmanaged[Stdcall]<nint, nint, Rect*, nint, int> callback, nint data);

    [LibraryImport("user32.dll")]
    private static partial int GetMonitorInfoW(nint monitor, MonitorInfo* info);
}
