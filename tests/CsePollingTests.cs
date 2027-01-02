namespace EquityFlow.Tests;

public class CsePollingTests
{
    [Theory]
    [InlineData(6,3,25,300)]
    [InlineData(6,3,30,60)]
    [InlineData(6,10,29,60)]
    [InlineData(6,10,30,3600)]
    [InlineData(11,6,0,3600)]
    [InlineData(12,6,0,3600)]
    public void RefreshBudgetUsesColomboTime(int day,int hour,int minute,int interval)
    {
        var utc = new DateTimeOffset(2025,1,day,hour,minute,0,TimeSpan.Zero);
        Assert.Equal(interval, CsePolling.NextSeconds(utc));
        Assert.Equal(interval, CsePolling.NextSeconds(utc.ToOffset(TimeSpan.FromHours(-6))));
    }
}
