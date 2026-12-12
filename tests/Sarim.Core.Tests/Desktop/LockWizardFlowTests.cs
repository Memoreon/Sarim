using Sarim.Core.Desktop;

namespace Sarim.Core.Tests.Desktop;

public class LockWizardFlowTests
{
    private const int Target = LockWizardFlow.TargetStep;
    private const int Kind = LockWizardFlow.KindStep;
    private const int Details = LockWizardFlow.DetailsStep;
    private const int Review = LockWizardFlow.ReviewStep;

    [Fact]
    public void General_flow_visits_every_step_in_order()
    {
        Assert.Equal(Kind, LockWizardFlow.Next(Target, kindPreselected: false));
        Assert.Equal(Details, LockWizardFlow.Next(Kind, kindPreselected: false));
        Assert.Equal(Review, LockWizardFlow.Next(Details, kindPreselected: false));
    }

    [Fact]
    public void Preselected_kind_skips_the_kind_step_forwards()
    {
        Assert.Equal(Details, LockWizardFlow.Next(Target, kindPreselected: true));
        Assert.Equal(Review, LockWizardFlow.Next(Details, kindPreselected: true));
    }

    [Fact]
    public void Preselected_kind_skips_the_kind_step_backwards()
    {
        Assert.Equal(Details, LockWizardFlow.Previous(Review, kindPreselected: true));
        Assert.Equal(Target, LockWizardFlow.Previous(Details, kindPreselected: true));
    }

    [Fact]
    public void General_flow_goes_back_one_step_at_a_time()
    {
        Assert.Equal(Details, LockWizardFlow.Previous(Review, kindPreselected: false));
        Assert.Equal(Kind, LockWizardFlow.Previous(Details, kindPreselected: false));
        Assert.Equal(Target, LockWizardFlow.Previous(Kind, kindPreselected: false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Navigation_stays_within_the_first_and_last_step(bool preselected)
    {
        Assert.Equal(Review, LockWizardFlow.Next(Review, preselected));
        Assert.Equal(Target, LockWizardFlow.Previous(Target, preselected));
    }

    [Fact]
    public void Step_count_drops_to_three_when_the_kind_is_preselected()
    {
        Assert.Equal(4, LockWizardFlow.VisibleStepCount(kindPreselected: false));
        Assert.Equal(3, LockWizardFlow.VisibleStepCount(kindPreselected: true));
    }

    [Theory]
    [InlineData(Target, false, 1)]
    [InlineData(Kind, false, 2)]
    [InlineData(Details, false, 3)]
    [InlineData(Review, false, 4)]
    [InlineData(Target, true, 1)]
    [InlineData(Details, true, 2)]
    [InlineData(Review, true, 3)]
    public void Display_number_counts_only_visible_steps(int step, bool preselected, int expected)
    {
        Assert.Equal(expected, LockWizardFlow.DisplayNumber(step, preselected));
    }
}
