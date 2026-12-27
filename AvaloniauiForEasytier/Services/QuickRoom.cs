using FreeSql.DataAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 表示快速开始面板中当前唯一保留的房间；全库仅一行，主键固定为一。
/// 网络名与密码均为随机生成并保存在此，实例名称由网络名推导；房间不写入网络配置表。
/// </summary>
[Table(Name = "QuickRoom")]
public sealed class QuickRoom
{
    /// <summary>房间行的固定主键值。</summary>
    public const long SingletonId = 1;

    /// <summary>房间行的固定主键；全库仅一行，不使用自增。</summary>
    [Column(IsPrimary = true, IsIdentity = false)]
    public long Id { get; set; } = SingletonId;

    /// <summary>虚拟网络名称，对接码第二段，6 位大写字母或数字。</summary>
    [Column(DbType = "TEXT", IsNullable = false)]
    public string NetworkName { get; set; } = string.Empty;

    /// <summary>认证密钥，对接码第三段，6 位大写字母或数字。</summary>
    [Column(DbType = "TEXT", IsNullable = false)]
    public string Password { get; set; } = string.Empty;

    /// <summary>是否为本机创建的房间；加入他人房间时为 false。</summary>
    [Column(IsNullable = false)]
    public bool IsOwner { get; set; }

    /// <summary>创建或加入房间的时间。</summary>
    [Column(IsNullable = false)]
    public DateTime JoinedAt { get; set; }

    /// <summary>获取由网络名推导的 EasyTier 实例名称。</summary>
    [Column(IsIgnore = true)]
    public string InstanceName => JoinCode.InstanceNamePrefix + NetworkName;

    /// <summary>获取完整对接码，例如 AVAET-K7Q29X-M3PQ7D-T。</summary>
    [Column(IsIgnore = true)]
    public string JoinCodeText => JoinCode.Format(NetworkName, Password);

    /// <summary>获取用于面板显示的房间名称，即网络名。</summary>
    [Column(IsIgnore = true)]
    public string DisplayText => NetworkName;

    /// <summary>
    /// 生成 EasyTier FFI 可以解析的 TOML 配置；入口节点和节点名称由调用方按当前环境提供。
    /// </summary>
    /// <param name="hostname">本机节点名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="peerUris">入口节点地址，类型为 IReadOnlyList&lt;string&gt;，取值为已校验的节点地址，不可为空，必填。</param>
    /// <returns>完整 TOML 配置，类型为字符串。</returns>
    public string BuildTomlConfiguration(string hostname, IReadOnlyList<string> peerUris)
    {
        ArgumentNullException.ThrowIfNull(peerUris);
        var builder = new StringBuilder();

        // 实例名称必须唯一，便于停止实例时按名称定位。
        builder.AppendLine($"instance_name = {QuoteToml(InstanceName)}");

        // 房间固定由网络自动分配虚拟地址。
        builder.AppendLine("dhcp = true");

        // 未配置监听地址时不主动暴露端口，房间通过入口节点建立连接。
        builder.AppendLine("listeners = []");

        builder.AppendLine($"network_identity = {{ network_name = {QuoteToml(NetworkName)}, network_secret = {QuoteToml(Password)} }}");

        // 节点名称用于在房间成员列表中辨识本机。
        if (!string.IsNullOrWhiteSpace(hostname))
        {
            builder.AppendLine($"hostname = {QuoteToml(hostname.Trim())}");
        }

        // 入口节点键名为 peer，每项是含 uri 字段的内联表。
        if (peerUris.Count > 0)
        {
            builder.AppendLine($"peer = [{string.Join(", ", peerUris.Select(peer => $"{{ uri = {QuoteToml(peer)} }}"))}]");
        }

        return builder.ToString();
    }

    /// <summary>
    /// 对 TOML 基本字符串进行转义并添加双引号。
    /// </summary>
    /// <param name="value">待转义文本，类型为字符串，取值为任意文本，不可为空，必填。</param>
    /// <returns>带 TOML 双引号的文本，类型为字符串。</returns>
    private static string QuoteToml(string value)
    {
        return $"\"{value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }
}
