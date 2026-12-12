using FocusGuard.Core.Enforcement;

namespace FocusGuard.Core.Tests.Enforcement;

public class SystemEnvironmentGuardTests
{
    [Fact]
    public void Debug_build_disables_strict_enforcement_but_keeps_basic_blocking()
    {
        var guard = new SystemEnvironmentGuard(isDebugBuild: true, devBypassFlagExists: () => false);

        Assert.False(guard.IsStrictEnforcementAllowed());
        Assert.True(guard.IsBasicEnforcementAllowed());
    }

    [Fact]
    public void Release_build_without_flag_allows_all_enforcement()
    {
        var guard = new SystemEnvironmentGuard(isDebugBuild: false, devBypassFlagExists: () => false);

        Assert.True(guard.IsStrictEnforcementAllowed());
        Assert.True(guard.IsBasicEnforcementAllowed());
    }

    [Fact]
    public void Dev_bypass_flag_disables_all_enforcement_even_in_release()
    {
        var guard = new SystemEnvironmentGuard(isDebugBuild: false, devBypassFlagExists: () => true);

        Assert.False(guard.IsStrictEnforcementAllowed());
        Assert.False(guard.IsBasicEnforcementAllowed());
        Assert.True(guard.IsDevBypassActive);
    }

    [Fact]
    public void Flag_is_checked_on_every_call()
    {
        var flag = false;
        var guard = new SystemEnvironmentGuard(isDebugBuild: false, devBypassFlagExists: () => flag);

        Assert.True(guard.IsStrictEnforcementAllowed());
        flag = true;
        Assert.False(guard.IsStrictEnforcementAllowed());
    }
}
