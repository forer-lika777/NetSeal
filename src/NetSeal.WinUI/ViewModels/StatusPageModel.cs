using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using NetSeal.Core.Models;
using NetSeal.Core.Services.AppSetting;
using NetSeal.Core.Services.Network;
using NetSeal.Core.Services.Pipe;
using NetSeal.WinUI.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NetSeal.WinUI.ViewModels;

public partial class StatusPageModel : ObservableObject, IRecipient<KeepRefreshingStateMessage>, IRecipient<CredentialsModifiedMessage>
{
    private readonly INetworkSettings settings;
    private readonly IUiDispatcher dispatcher;
    private readonly INetworkStateMonitor coreManager;
    private readonly PipeClient pipeClient;

    private DateTime lastHandled = DateTime.MinValue;
    private readonly TimeSpan cooldown = TimeSpan.FromSeconds(2);
    private readonly Lock locker = new();

    private CancellationTokenSource? connectCts = null;
    private bool initialized = false;

    private CancellationTokenSource? keepRefreshStateCts = null;

    public StatusPageModel(
        INetworkSettings appSettings,
        IUiDispatcher dispatcher,
        INetworkStateMonitor coreManager,
        PipeClient pipeClient)
    {
        this.settings = appSettings;
        this.dispatcher = dispatcher;
        this.coreManager = coreManager;
        this.pipeClient = pipeClient;
        _ = InitializeAsync();
        coreManager.NetworkStateChanged += CoreManager_NetworkStateChanged;
        coreManager.Register();
        StrongReferenceMessenger.Default.Register<KeepRefreshingStateMessage>(this);
        StrongReferenceMessenger.Default.Register<CredentialsModifiedMessage>(this);
    }

    private async void CoreManager_NetworkStateChanged(object? sender, EventArgs e)
    {
        lock (locker)
        {
            var now = DateTime.UtcNow;
            if (now - lastHandled < cooldown)
                return;

            lastHandled = now;
        }

        await UpdateNetworkStateAsync();
    }

    public void Receive(KeepRefreshingStateMessage message)
    {
        if (message.DoKeep)
        {
            if (keepRefreshStateCts is not null)
                return;

            ResetCts(ref keepRefreshStateCts);
            _ = CycleCheckServiceStateAsync();
        }
        else
        {
            CancelCts(ref keepRefreshStateCts);
        }
    }

    public void Receive(CredentialsModifiedMessage message)
    {
        HasRasCredentials = message.HasCredentials;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(
        nameof(ConnectCommand),
        nameof(DisconnectCommand))]
    [NotifyPropertyChangedFor(
        nameof(CanModifySelectedNetworkIndex),
        nameof(CanModifyCredentials),
        nameof(CanModifyAutoConnectOnStartup),
        nameof(CanModifyReconnectOnWake),
        nameof(CanModifyReconnectOnDisconnect))]
    public partial bool ServiceConnected { get; set; } = false;

    async partial void OnServiceConnectedChanged(bool value)
    {
        if (IsLoading)
            return;

        if (value)
            await UpdateNetworkSettingsAsync();
    }

    private async Task CycleCheckServiceStateAsync()
    {
        try
        {
            ResetCts(ref keepRefreshStateCts);

            while (true && (!keepRefreshStateCts?.IsCancellationRequested ?? false))
            {
                using var timeoutCts = new CancellationTokenSource(5000);

                if (keepRefreshStateCts is null)
                    return;

                using var cts = CancellationTokenSource.CreateLinkedTokenSource(timeoutCts.Token, keepRefreshStateCts.Token);
                try
                {
                    await CheckServiceStateAsync(cts.Token);
                }
                catch (OperationCanceledException)
                {
                    
                }

                await Task.Delay(10000, keepRefreshStateCts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
    }

    private async Task CheckServiceStateAsync(CancellationToken ct)
    {
        var message = JsonSerializer.Serialize(new IpcRequest { Cmd = IpcCommands.CheckServiceState }, IpcRequestJsonContext.Default.IpcRequest);
        try
        {
            await PipeClient.SendCommandAsync(message, ct);
            await dispatcher.InvokeAsync(async () =>
            {
                ServiceConnected = true;
            });
        }
        catch (OperationCanceledException)
        {
            await dispatcher.InvokeAsync(() => ShowDisplayMessage($"服务连接超时！无法连接到服务。"));
            await dispatcher.InvokeAsync(() => ServiceConnected = false);
        }
        catch (Exception ex)
        {
            await dispatcher.InvokeAsync(() => ShowDisplayMessage($"服务连接失败！错误信息：{ex}"));
            await dispatcher.InvokeAsync(() => ServiceConnected = false);
            connectCts?.Cancel();
        }
    }

    [ObservableProperty]
    public partial ObservableCollection<NetworkItem> Networks { get; set; } = [];

    [ObservableProperty]
    public partial bool IsEthernetNetworkAdapterConnected { get; set; } = false;

    [ObservableProperty]
    public partial bool IsOtherNetworkAdapterConnected { get; set; } = false;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(
        nameof(ConnectCommand),
        nameof(DisconnectCommand))]
    public partial bool IsPppoeNetworkConnected { get; set; } = false;

    [ObservableProperty]
    public partial bool IsInternetAccess { get; set; } = false;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial bool HasAvailableNetworks { get; set; } = false;

    [ObservableProperty]
    public partial bool IsPppoeConnectionManagedByOutside { get; set; } = false;

    [ObservableProperty]
    public partial bool IsNetworkConnectionManagedByOutside { get; set; } = false;

    [ObservableProperty]
    public partial bool IsNotPppoeNetworkConnection { get; set; } = false;

    [ObservableProperty]
    public partial string ActiveNetworkAdapterNames { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ActiveNetworkNames { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ActivePppoeConnectionEntryName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial NetworkItem? SelectedNetwork { get; set; } = null;

    [ObservableProperty]
    public partial int SelectedNetworkIndex { get; set; } = -1;

    public bool CanModifySelectedNetworkIndex => ServiceConnected && !IsLoading && !IsSavingSelectedNetworkIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanModifySelectedNetworkIndex))]
    public partial bool IsSavingSelectedNetworkIndex { get; set; } = false;

    async partial void OnSelectedNetworkIndexChanged(int oldValue, int newValue)
    {
        if (IsLoading || IsSavingSelectedNetworkIndex)
            return;

        if (newValue < 0)
            return;

        IsSavingSelectedNetworkIndex = true;

        try
        {
            if (SelectedNetwork is not null && Networks[newValue].Id != SelectedNetwork.Id)
            {
                var tcs = new TaskCompletionSource();
                StrongReferenceMessenger.Default.Send<ChangeNetworkConfirmMessage>(new ChangeNetworkConfirmMessage(tcs));

                await tcs.Task.WaitAsync(CancellationToken.None);
            }
        }
        catch (OperationCanceledException)
        {
            SelectedNetworkIndex = oldValue;
            return;
        }
        finally
        {
            IsSavingSelectedNetworkIndex = false;
        }

        SelectedNetwork = Networks[(int)newValue];
        await settings.SelectedNetwork.SetValueAsync(SelectedNetwork);

        OnPropertyChanged(nameof(SelectedNetwork));
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(
        nameof(ConnectCommand),
        nameof(DisconnectCommand))]
    public partial bool IsConnecting { get; set; } = false;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(
        nameof(ConnectCommand),
        nameof(DisconnectCommand))]
    [NotifyPropertyChangedFor(
        nameof(CanModifySelectedNetworkIndex),
        nameof(CanModifyCredentials),
        nameof(CanModifyAutoConnectOnStartup),
        nameof(CanModifyReconnectOnWake),
        nameof(CanModifyReconnectOnDisconnect))]
    public partial bool IsLoading { get; set; } = false;

    [ObservableProperty]
    public partial string DisplayMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool AutoConnectOnStartup { get; set; } = false;

    public bool CanModifyAutoConnectOnStartup => ServiceConnected && !IsLoading && !IsSavingAutoConnectOnStartup;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanModifyAutoConnectOnStartup))]
    public partial bool IsSavingAutoConnectOnStartup { get; set; } = false;

    async partial void OnAutoConnectOnStartupChanged(bool oldValue, bool newValue)
    {
        if (IsLoading || IsSavingAutoConnectOnStartup)
            return;

        IsSavingAutoConnectOnStartup = true;

        try
        {
            var policy = await settings.AutoConnectPolicy.GetValueAsync();
            policy.AutoConnectOnStartup = newValue;
            await settings.AutoConnectPolicy.SaveAsync();
        }
        catch (Exception ex)
        {
            ShowDisplayMessage($"保存设置项时失败：{ex}");
            AutoConnectOnStartup = oldValue;
        }
        finally
        {
            IsSavingAutoConnectOnStartup = false;
        }
    }

    [ObservableProperty]
    public partial bool ReconnectOnWake { get; set; } = false;

    public bool CanModifyReconnectOnWake => ServiceConnected && !IsLoading && !IsSavingReconnectOnWake;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanModifyReconnectOnWake))]
    public partial bool IsSavingReconnectOnWake { get; set; } = false;

    async partial void OnReconnectOnWakeChanged(bool oldValue, bool newValue)
    {
        if (IsLoading || IsSavingReconnectOnWake)
            return;

        IsSavingReconnectOnWake = true;

        try
        {
            var policy = await settings.AutoConnectPolicy.GetValueAsync();
            policy.ReconnectOnWake = newValue;
            await settings.AutoConnectPolicy.SaveAsync();
        }
        catch (Exception ex)
        {
            ShowDisplayMessage($"保存设置项时失败：{ex}");
            ReconnectOnWake = oldValue;
        }
        finally
        {
            IsSavingReconnectOnWake = false;
        }
    }

    [ObservableProperty]
    public partial bool ReconnectOnDisconnect { get; set; } = false;

    public bool CanModifyReconnectOnDisconnect => ServiceConnected && !IsLoading && !IsSavingReconnectOnDisconnect;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanModifyReconnectOnDisconnect))]
    public partial bool IsSavingReconnectOnDisconnect { get; set; } = false;

    async partial void OnReconnectOnDisconnectChanged(bool oldValue, bool newValue)
    {
        if (IsLoading || IsSavingReconnectOnDisconnect)
            return;

        IsSavingReconnectOnDisconnect = true;

        try
        {
            var policy = await settings.AutoConnectPolicy.GetValueAsync();
            policy.ReconnectOnDisconnect = newValue;
            await settings.AutoConnectPolicy.SaveAsync();
        }
        catch (Exception ex)
        {
            ShowDisplayMessage($"保存设置项时失败：{ex}");
            ReconnectOnDisconnect = oldValue;
        }
        finally
        {
            IsSavingReconnectOnDisconnect = false;
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(
        nameof(ConnectCommand),
        nameof(ResetRasConnectionCommand))]
    public partial bool HasRasCredentials { get; set; } = true;

    private async Task InitializeAsync()
    {
        if (initialized)
            return;

        IsLoading = true;

        await UpdateNetworkStateAsync();

        await dispatcher.InvokeAsync(async () =>
        {
            using var cts = new CancellationTokenSource(2000);
            await CheckServiceStateAsync(cts.Token);

            if (ServiceConnected)
            {
                await UpdateNetworkSettingsAsync();
            }
            else
            {
                ShowDisplayMessage("当前服务未连接。");
            }

            IsLoading = false;
            _ = CycleCheckServiceStateAsync();
        });

        initialized = true;
    }

    private async Task UpdateNetworkSettingsAsync()
    {
        try
        {
            var network = await settings.SelectedNetwork.GetValueAsync();

            if (network is not null)
            {
                SelectedNetwork = await settings.SelectedNetwork.GetValueAsync();
                var item = Networks.FirstOrDefault(c => c.Id == SelectedNetwork?.Id);

                if (item is not null)
                    SelectedNetworkIndex = Networks.IndexOf(item);
            }
            else
            {
                ShowDisplayMessage("在网络接口列表中选择要连接的网络。");
            }

            var autoConnect = await settings.AutoConnectPolicy.GetValueAsync();

            // 这三个开关属于服务侧配置，读写都走共享文件
            AutoConnectOnStartup = autoConnect.AutoConnectOnStartup;
            ReconnectOnWake = autoConnect.ReconnectOnWake;
            ReconnectOnDisconnect = autoConnect.ReconnectOnDisconnect;

            HasRasCredentials = await settings.HasRasCredentials.GetValueAsync();
        }
        catch (Exception ex)
        {
            ShowDisplayMessage($"加载配置项时发生错误：{ex}");
        }
    }

    private async Task UpdateNetworkStateAsync()
    {
        await coreManager.ForceRefreshAsync();
        var state = await coreManager.GetNetworkStateAsync();
        List<NetworkItem> ethernetNetworks = state.ActiveEthernetNetworks;

        await dispatcher.InvokeAsync(() =>
        {
            for (int i = Networks.Count - 1; i >= 0; i--)
            {
                if (!ethernetNetworks.Any(c => c.Name == Networks[i].Name))
                    Networks.RemoveAt(i);
            }

            foreach (var network in ethernetNetworks)
            {
                if (!Networks.Any(c => c.Name == network.Name))
                    Networks.Add(network);
            }

            foreach (var network in Networks)
            {
                network.IsSelected = network.Name == SelectedNetwork?.Name;
            }

            HasAvailableNetworks = Networks.Count > 0;

            IsInternetAccess = state.IsInternetAccess;
            ActiveNetworkAdapterNames = state.ActiveNetworkAdapterNames;
            ActiveNetworkNames = state.ActiveNetworkNames;

            IsEthernetNetworkAdapterConnected = state.IsEthernetConnected;
            IsOtherNetworkAdapterConnected = !IsEthernetNetworkAdapterConnected && state.NetworkConnectivityLevel != NetworkConnectivityLevel.None;
            IsNetworkConnectionManagedByOutside = state.IsNetworkConnectionManagedByOutside;

            IsPppoeNetworkConnected = state.IsPppoeNetworkConnected;
            ActivePppoeConnectionEntryName = state.ActivePppoeConnectionEntryName;
            IsPppoeConnectionManagedByOutside = state.IsPppoeConnectionManagedByOutside;
            IsNotPppoeNetworkConnection = state.IsNotPppoeNetworkConnection;

            if (!HasAvailableNetworks)
            {
                ShowDisplayMessage("未找到可用的网络连接。");
                return;
            }
        });
    }

    public bool CanModifyCredentials => ServiceConnected && !IsLoading;

    private bool CanConnect()
    {
        if (!ServiceConnected)
            return false;

        if (IsLoading)
            return false;

        // 以太网未连接
        if (!IsEthernetNetworkAdapterConnected)
            return false;

        // pppoe 宽带连接已连接
        if (IsPppoeNetworkConnected)
            return false;

        // 有可用网络
        if (!HasAvailableNetworks)
            return false;

        if (IsConnecting)
            return false;

        if (!HasRasCredentials)
            return false;

        // 没有匹配的逻辑网络
        if (!Networks.Any(it => it.Id == SelectedNetwork?.Id))
        {
            ShowDisplayMessage("在网络列表中没有找到目标网络连接项。");
            return false;
        }

        return true;
    }

    private bool CanDisconnect()
    {
        if (!ServiceConnected)
            return false;

        if (IsLoading)
            return false;

        // 以太网未连接
        if (!IsEthernetNetworkAdapterConnected)
            return false;

        // pppoe 网络未连接
        if (!IsPppoeNetworkConnected)
            return false;

        if (IsConnecting)
            return true;

        return true;
    }

    [ObservableProperty]
    public partial bool IsConnectingOrDisconnecting { get; set; } = false;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        IsConnecting = true;
        IsConnectingOrDisconnecting = true;

        try
        {
            await ExcuteConnectAsync();
        }
        catch (RasConnectException ex)
        {
            ShowDisplayMessage(ex);
        }
        catch (OperationCanceledException)
        {
            ShowDisplayMessage("连接请求被中断。");
        }
        catch (Exception ex)
        {
            ShowDisplayMessage($"发送连接请求时出现意外错误：{ex}");
        }
        finally
        {
            IsConnecting = false;
            IsConnectingOrDisconnecting = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task DisconnectAsync()
    {
        IsConnectingOrDisconnecting = true;
        if (IsConnecting)
        {
            CancelCts(ref connectCts);
            return;
        }

        try
        {
            await ExcuteDisconnectAsync();
        }
        catch (RasConnectException ex)
        {
            ShowDisplayMessage($"断开连接请求失败: {ex}");
        }
        catch (Exception ex)
        {
            ShowDisplayMessage($"发送连接请求时出现意外错误：{ex}");
        }
        finally
        {
            IsConnecting = false;
            IsConnectingOrDisconnecting = false;
        }
    }

    private bool CanResetConnection()
    {
        if (!ServiceConnected)
            return false;

        if (IsLoading)
            return false;

        if (!HasRasCredentials)
            return false;

        return true;
    }

    [ObservableProperty]
    public partial bool IsResettingRasConnection { get; set; } = false;

    [RelayCommand(CanExecute = nameof(CanResetConnection))]
    private async Task ResetRasConnectionAsync()
    {
        IsResettingRasConnection = true;

        try
        {
            await ExcuteDisconnectAsync();
            await ExcuteConnectAsync();
        }
        catch (Exception ex)
        {
            ShowDisplayMessage($"重置连接时失败：{ex}");
        }
        finally
        {
            IsResettingRasConnection = false;
        }
    }

    private async Task ExcuteConnectAsync()
    {
        ResetCts(ref connectCts);

        string request = JsonSerializer.Serialize(new IpcRequest() { Cmd = IpcCommands.RasConnect }, IpcRequestJsonContext.Default.IpcRequest);
        string raw = await PipeClient.SendCommandAsync(request, connectCts!.Token);

        var response = IpcResponse.ParseResponse(raw);

        if (!response.Success)
            throw new RasConnectException($"连接请求失败: {response.Error}");

        if (SelectedNetwork is not null)
            await settings.SelectedNetwork.SetValueAsync(SelectedNetwork);

        await Task.Delay(500);
    }

    private static async Task ExcuteDisconnectAsync()
    {
        string request = JsonSerializer.Serialize(new IpcRequest() { Cmd = IpcCommands.RasDisconnect }, IpcRequestJsonContext.Default.IpcRequest);
        string raw = await PipeClient.SendCommandAsync(request);

        var response = IpcResponse.ParseResponse(raw);

        if (!response.Success)
            throw new RasConnectException($"断开连接请求失败: {response.Error}");

        await Task.Delay(500);
    }

    private void ShowDisplayMessage(Exception ex)
    {
        Debug.WriteLine(ex);
        DisplayMessage = ex.Message;
    }

    private void ShowDisplayMessage(string message)
    {
        Debug.WriteLine(message);
        DisplayMessage = message;
    }

    private static void ResetCts(ref CancellationTokenSource? cts, CancellationTokenSource? ctsToUse = null)
    {
        cts?.Cancel();
        cts?.Dispose();
        cts = ctsToUse ?? new CancellationTokenSource();
    }

    private static void CancelCts(ref CancellationTokenSource? cts)
    {
        cts?.Cancel();
        cts?.Dispose();
        cts = null;
    }
}

public class RasConnectException : Exception
{
    public RasConnectException() : base() { }
    public RasConnectException(string message) : base(message) { }
}