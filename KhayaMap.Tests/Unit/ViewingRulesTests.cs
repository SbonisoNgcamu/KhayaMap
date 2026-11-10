using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Shared.Contracts.Requests;
using Xunit;

namespace KhayaMap.Tests.Unit;

public sealed class ViewingRulesTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 6, 0, 0, TimeSpan.Zero);
    [Theory]
    [InlineData(8, 0, 15)]
    [InlineData(10, 0, 120)]
    [InlineData(17, 45, 15)]
    public void Valid_windows_use_South_African_time_even_when_supplied_in_UTC(int hour, int minute, int duration)
    {
        var start = new DateTimeOffset(2027, 1, 2, hour, minute, 0, TimeSpan.FromHours(2));
        ViewingRules.ValidateWindow(start.ToUniversalTime(), start.AddMinutes(duration).ToUniversalTime(), Now);
    }
    [Theory]
    [InlineData(7, 30, 30)]
    [InlineData(17, 45, 30)]
    [InlineData(10, 0, 14)]
    [InlineData(10, 0, 121)]
    [InlineData(23, 30, 60)]
    public void Invalid_hours_durations_and_cross_midnight_windows_are_rejected(int hour, int minute, int duration)
    {
        var start = new DateTimeOffset(2027,1,2,hour,minute,0,TimeSpan.FromHours(2));
        Assert.Equal(400,Assert.Throws<OperationException>(()=>ViewingRules.ValidateWindow(start,start.AddMinutes(duration),Now)).StatusCode);
    }
    [Fact]
    public void Past_and_overly_distant_windows_are_rejected()
    {
        Assert.Throws<OperationException>(()=>ViewingRules.ValidateWindow(Now.AddMinutes(-1),Now.AddHours(1),Now));
        var start=Now.AddDays(91).AddHours(2);
        Assert.Throws<OperationException>(()=>ViewingRules.ValidateWindow(start,start.AddMinutes(30),Now));
    }
    [Theory]
    [InlineData(ViewingStatus.Pending, ViewingDecision.Confirm, true, ViewingStatus.Confirmed)]
    [InlineData(ViewingStatus.Pending, ViewingDecision.Decline, true, ViewingStatus.Declined)]
    [InlineData(ViewingStatus.Pending, ViewingDecision.Cancel, false, ViewingStatus.Cancelled)]
    [InlineData(ViewingStatus.Confirmed, ViewingDecision.Cancel, false, ViewingStatus.Cancelled)]
    public void Supported_transitions_are_explicit(ViewingStatus status,ViewingDecision decision,bool landlord,ViewingStatus expected)
        => Assert.Equal(expected,ViewingRules.ValidateDecision(Viewing(status),landlord,decision,Now));
    [Fact]
    public void Completion_requires_confirmed_end_and_terminal_states_cannot_be_reopened()
    {
        var v=Viewing(ViewingStatus.Confirmed);
        Assert.Throws<OperationException>(()=>ViewingRules.ValidateDecision(v,true,ViewingDecision.Complete,Now));
        Assert.Equal(ViewingStatus.Completed,ViewingRules.ValidateDecision(v,true,ViewingDecision.Complete,v.ConfirmedEndTime!.Value));
        foreach(var status in new[]{ViewingStatus.Completed,ViewingStatus.Declined,ViewingStatus.Cancelled,ViewingStatus.Expired})
            Assert.Throws<OperationException>(()=>ViewingRules.ValidateDecision(Viewing(status),true,ViewingDecision.Confirm,Now));
        Assert.Equal(403,Assert.Throws<OperationException>(()=>ViewingRules.ValidateDecision(Viewing(ViewingStatus.Pending),false,ViewingDecision.Confirm,Now)).StatusCode);
    }
    private static ViewingRequest Viewing(ViewingStatus status) => new() { Status=status,PreferredStartTime=Now.AddDays(1).AddHours(2),PreferredEndTime=Now.AddDays(1).AddHours(3),
        ConfirmedStartTime=status==ViewingStatus.Confirmed?Now.AddDays(1).AddHours(2):null,ConfirmedEndTime=status==ViewingStatus.Confirmed?Now.AddDays(1).AddHours(3):null };
}
