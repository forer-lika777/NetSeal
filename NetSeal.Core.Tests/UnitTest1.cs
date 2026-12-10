using Microsoft.Extensions.Logging;
using Moq;
using NetSeal.Core.Models;
using NetSeal.Core.Services.Network;
using NetSeal.Core.Services.Ras;
using NetSeal.Core.Services.SystemPowerRegister;
using System.Reflection.Metadata;

namespace NetSeal.Core.Tests;

public class UnitTest1
{
    private readonly ITestOutputHelper outputHelper;

    public UnitTest1(ITestOutputHelper outputHelper)
    {
        this.outputHelper = outputHelper;
    }

    [Fact]
    public async Task PowerModeChangeTest()
    {
        var loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.AddXUnit(outputHelper);
            builder.SetMinimumLevel(LogLevel.Debug);
        });

        var logger = loggerFactory.CreateLogger<SystemPowerMonitor>();

        var register = new Mock<IPowerRegister>();

        var monitor = new SystemPowerMonitor(logger, register.Object);

        bool fired = false;
        void handler(object? s, PowerMode e) => fired = true;
        monitor.PowerModeChanged += handler;

        register.Raise(r => r.PowerModeChanged += null, register.Object, PowerMode.ModernStandby);

        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.True(fired);

        await Task.Delay(2000, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PowerModeChangeTest2()
    {
        var loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.AddXUnit(outputHelper);
            builder.SetMinimumLevel(LogLevel.Debug);
        });

        var logger = loggerFactory.CreateLogger<SystemPowerMonitor>();

        var register = new Mock<IPowerRegister>();

        var monitor = new SystemPowerMonitor(logger, register.Object);

        register.Raise(r => r.PowerModeChanged += null, register.Object, PowerMode.ModernStandby);

        await Task.Delay(10000, TestContext.Current.CancellationToken);

        bool fired = false;
        void handler(object? s, PowerMode e) => fired = true;
        monitor.PowerModeChanged += handler;

        register.Raise(r => r.PowerModeChanged += null, register.Object, PowerMode.ResumeFromStandby);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        register.Raise(r => r.PowerModeChanged += null, register.Object, PowerMode.ModernStandby);

        Assert.False(fired);

        await Task.Delay(2000, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RasDialTest()
    {
        var dialer = new RasDialer();

        await dialer.RasConnectAsync(
            @"C:\ProgramData\Microsoft\Network\Connections\Pbk\rasphone.pbk", 
            RasEntryName.NetSealServiceEntryName, "", "", TestContext.Current.CancellationToken);
    }
}
