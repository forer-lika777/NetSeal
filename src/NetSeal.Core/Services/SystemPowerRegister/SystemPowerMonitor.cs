using Microsoft.Extensions.Logging;
using NetSeal.Core.Models;
using System.ComponentModel;
using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;
using static NetSeal.Core.Services.SystemPowerRegister.NativeMethods;

namespace NetSeal.Core.Services.SystemPowerRegister;

public class SystemPowerMonitor
{
    private readonly ILogger<SystemPowerMonitor> logger;
    private readonly IPowerRegister powerRegister;
    
    private readonly Lock syncLock = new Lock();
    private CancellationTokenSource? debounceCts = null;
    // 服务初始化时系统一定处于非待机状态
    private PowerMode latestMode = PowerMode.ResumeFromStandby;

    private readonly TimeSpan cooldown = TimeSpan.FromSeconds(1);

    public event EventHandler<PowerMode>? PowerModeChanged;

    public SystemPowerMonitor(ILogger<SystemPowerMonitor> logger, IPowerRegister powerRegister)
    {
        this.logger = logger;
        this.powerRegister = powerRegister;
        powerRegister.PowerModeChanged += PowerRegister_PowerModeChanged;
    }

    private void PowerRegister_PowerModeChanged(object? sender, PowerMode e)
    {
        Invoke(e);
    }

    public void Register()
    {
        powerRegister.Register();
    }

    public void UnRegister()
    {
        powerRegister.UnRegister();
    }

    private DateTime lastResumeTime = DateTime.MinValue;

    private void Invoke(PowerMode mode)
    {
        // 阅读项目文档以了解为何需要在此处设计复杂的针对性防抖逻辑
        CancellationToken token;

        lock (syncLock)
        {
            debounceCts?.Cancel();
            debounceCts = null;

            if (mode == latestMode || IsResume(mode) == IsResume(latestMode))
            {
                if (logger.IsEnabled(LogLevel.Debug))
                    logger.LogDebug("触发状态与上一次记录时相同（或他们是同一类型的状态）。此线程已退出。模式：{mode}", mode);

                return;
            }

            if (IsResume(mode) == false && (DateTime.Now - lastResumeTime).TotalSeconds < 5)
            {
                if (logger.IsEnabled(LogLevel.Debug))
                    logger.LogDebug("此睡眠事件自上次恢复以来小于阈值 5 秒，此事件将被忽略。模式：{mode}", mode);

                return;
            }

            if (IsResume(mode))
                lastResumeTime = DateTime.Now;

            debounceCts = new CancellationTokenSource();
            token = debounceCts.Token;
        }

        _ = DebounceAndProcessAsync(mode, token);
    }

    private async Task DebounceAndProcessAsync(PowerMode mode, CancellationToken token)
    {
        if (IsResume(mode))
        {
            try
            {
                if (logger.IsEnabled(LogLevel.Debug))
                    logger.LogDebug("模式为 {mode} 的线程正在等待冷却...", mode);

                await Task.Delay(cooldown, token);
            }
            catch (OperationCanceledException)
            {
                if (logger.IsEnabled(LogLevel.Debug))
                    logger.LogDebug("冷却期间内收到了新的变更事件。此线程已退出。模式：{mode}", mode);

                return;
            }
        }
        else
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("系统即将睡眠，立即触发事件。模式：{mode}", mode);
        }

        lock (syncLock)
            latestMode = mode;

        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("触发模式为 {mode} 的变更事件", mode);

        try
        {
            PowerModeChanged?.Invoke(null, mode);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "触发 PowerModeChanged 事件时出错。");
        }
    }

    private static bool IsResume(PowerMode mode)
    {
        if (mode == PowerMode.ResumeFromStandby || mode == PowerMode.ResumeFromSuspend)
            return true;

        if (mode == PowerMode.Suspend || mode == PowerMode.ModernStandby)
            return false;

        return false;
    }
}
