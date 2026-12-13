using Sarim.Core.Enforcement;
using Sarim.Service.Infrastructure;
using Microsoft.Win32.SafeHandles;

namespace Sarim.Core.Tests.Service;

/// <summary>SEC-009: the image path is verified on, and the kill issued through, one and the same handle.</summary>
public sealed class WindowsProcessControllerTests
{
    private sealed class FakeNativeApi : INativeProcessApi
    {
        public List<string> Calls { get; } = [];
        public List<SafeProcessHandle> Opened { get; } = [];
        public uint? OpenAccess { get; private set; }
        public SafeProcessHandle? QueriedHandle { get; private set; }
        public SafeProcessHandle? TerminatedHandle { get; private set; }
        public uint? ExitCode { get; private set; }
        public bool FailOpen { get; set; }
        public string? ImagePath { get; set; } = @"C:\Games\Steam\steam.exe";

        public SafeProcessHandle Open(int processId, uint desiredAccess)
        {
            Calls.Add("open");
            OpenAccess = desiredAccess;
            var handle = new SafeProcessHandle(FailOpen ? IntPtr.Zero : new IntPtr(0x4000 + processId), ownsHandle: false);
            Opened.Add(handle);
            return handle;
        }

        public string? QueryImagePath(SafeProcessHandle handle)
        {
            Calls.Add("query");
            QueriedHandle = handle;
            Assert.False(handle.IsClosed);
            return ImagePath;
        }

        public bool Terminate(SafeProcessHandle handle, uint exitCode)
        {
            Calls.Add("terminate");
            TerminatedHandle = handle;
            ExitCode = exitCode;
            Assert.False(handle.IsClosed);
            return true;
        }
    }

    private readonly FakeNativeApi _native = new();
    private readonly WindowsProcessController _controller;

    public WindowsProcessControllerTests() => _controller = new WindowsProcessController(_native);

    [Fact]
    public void Verifies_and_terminates_through_the_same_handle_then_closes_it()
    {
        ProcessInfo? verified = null;

        Assert.True(_controller.TryKill(42, p => { verified = p; return true; }));

        Assert.Equal(["open", "query", "terminate"], _native.Calls);
        Assert.Equal(WindowsProcessController.ProcessQueryLimitedInformation | WindowsProcessController.ProcessTerminate, _native.OpenAccess);
        var handle = Assert.Single(_native.Opened);
        Assert.Same(handle, _native.QueriedHandle);
        Assert.Same(handle, _native.TerminatedHandle);
        Assert.True(handle.IsClosed);
        Assert.Equal(new ProcessInfo(42, "steam.exe", @"c:\games\steam\steam.exe"), verified);
    }

    [Fact]
    public void Pid_reused_by_a_process_that_no_longer_matches_is_not_terminated()
    {
        _native.ImagePath = @"C:\Windows\System32\notepad.exe";
        var matcher = new ProcessMatcher(["steam.exe"], []);

        Assert.False(_controller.TryKill(42, matcher.IsBlocked));

        Assert.DoesNotContain("terminate", _native.Calls);
        Assert.True(Assert.Single(_native.Opened).IsClosed);
    }

    [Theory]
    [InlineData(@"C:\Windows\explorer.exe")]
    [InlineData(@"C:\Windows\System32\winlogon.exe")]
    [InlineData(@"C:\Program Files\Sarim\Sarim.Service.exe")]
    public void Protected_image_is_never_terminated_even_if_the_caller_says_yes(string path)
    {
        _native.ImagePath = path;

        Assert.False(_controller.TryKill(42, _ => true));
        Assert.DoesNotContain("terminate", _native.Calls);
    }

    [Fact]
    public void Unreadable_image_path_fails_closed()
    {
        _native.ImagePath = null;

        Assert.False(_controller.TryKill(42, _ => true));
        Assert.DoesNotContain("terminate", _native.Calls);
        Assert.True(Assert.Single(_native.Opened).IsClosed);
    }

    [Fact]
    public void Failed_open_neither_queries_nor_terminates()
    {
        _native.FailOpen = true;

        Assert.False(_controller.TryKill(42, _ => true));
        Assert.Equal(["open"], _native.Calls);
    }
}
