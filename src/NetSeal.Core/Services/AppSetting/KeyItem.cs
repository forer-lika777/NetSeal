using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace NetSeal.Core.Services.AppSetting;

/// <summary>
/// 用于存储和读取配置项的键值对容器。
/// 接受直接存储基础类型，也接受支持 JSON 序列化的自定义类型。
/// 接受的的基础类型：bool, string, int, uint, long, ulong, float, double, char, DateTime, TimeSpan, Guid, byte[].
/// </summary>
/// <typeparam name="T">存储的值的类型。</typeparam>
public class KeyItem<T> : KeyItemBase<T>, IKeyItem<T>
{
    public KeyItem(ISettingsStore settingsStore, string name, T defaultValue, JsonSerializerContext? context = null) : base(settingsStore, name, defaultValue, context)
    {
        value = defaultValue;
    }

    public async Task<T> GetValueAsync(CancellationToken ct = default)
    {
        string? raw = await settingsStore.GetAsync(Name, ct);

        if (raw is null)
        {
            Debug.WriteLine($"设置 '{Name}' 不存在，使用默认值。");
            return this.value;
        }

        T? loaded = GetTypedValue(raw);

        if (loaded is null)
        {
            Debug.WriteLine($"加载设置项 '{Name}' 时失败。");
            return this.value;
        }

        value = loaded;

        return loaded;
    }

    public async Task SetValueAsync(T value, CancellationToken ct = default)
    {
        if (EqualityComparer<T>.Default.Equals(this.value, value))
            return;

        string? raw = GetStringValue(value)
            ?? throw new NullReferenceException($"无法在未设置配置项的值的情况下进行配置保存操作（配置项 {Name} 的初始值为 null）。");

        await settingsStore.SetAsync(Name, raw, ct);
        this.value = value;
    }

    public async Task SaveAsync(CancellationToken ct = default)
    {
        string? raw = GetStringValue(value)
            ?? throw new NullReferenceException($"无法在未设置配置项的值的情况下进行配置保存操作（配置项 {Name} 的初始值为 null）。");

        await settingsStore.SetAsync(Name, raw, ct);
    }
}