using System;
using System.Collections.Generic;
using System.Linq;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 校验 EasyTier 入口节点地址（peer uri）的格式；服务器地址簿和网络配置保存时共用。
/// </summary>
public static class PeerAddressValidator
{
    /// <summary>EasyTier 连接器支持输入的协议名，与 EasyTier TunnelScheme 的协议保持一致；顺序同时用于提示文字。</summary>
    private static readonly string[] SupportedSchemes =
    {
        "tcp", "udp", "ws", "wss", "wg", "quic", "faketcp", "ring", "txt", "http", "https", "srv"
    };

    /// <summary>
    /// 校验入口节点地址格式并返回失败原因。
    /// </summary>
    /// <param name="address">入口节点地址，类型为字符串，取值为任意文本，可为空，非必填。</param>
    /// <returns>校验失败原因，类型为字符串可空值；格式正确时返回 null。</returns>
    public static string? Validate(string? address)
    {
        var trimmed = (address ?? string.Empty).Trim();

        // 空地址按格式错误处理，是否允许留空由调用方决定。
        if (trimmed.Length == 0)
        {
            return "节点地址不能为空";
        }

        // 地址内部不能含有空白，避免把多个地址或多余空格写入配置。
        if (trimmed.Any(char.IsWhiteSpace))
        {
            return "节点地址不能包含空白字符";
        }

        // 必须是带协议的绝对地址，例如 tcp://public.easytier.cn:11010。
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return "节点地址格式不正确，应类似 tcp://public.easytier.cn:11010";
        }

        // 协议必须是 EasyTier 连接器支持的协议。
        if (!SupportedSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase))
        {
            return $"不支持的协议“{uri.Scheme}”，可用协议：{string.Join("、", SupportedSchemes)}";
        }

        // 必须带有主机名或 IP 地址。
        if (string.IsNullOrEmpty(uri.Host))
        {
            return "节点地址缺少主机名";
        }

        // 显式端口必须在 1 到 65535 之间；未写端口时由 EasyTier 使用协议默认端口。
        if (uri.Port is > 0 and <= 65535 || uri.Port == -1)
        {
            return null;
        }

        return "节点地址端口应在 1 到 65535 之间";
    }
}
