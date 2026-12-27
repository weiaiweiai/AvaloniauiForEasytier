namespace AvaloniauiForEasytier;

/// <summary>
/// 控制台的界面模式：简单模式只能通过房间连接，复杂模式提供完整的多网络配置与管理功能。
/// </summary>
public enum UiMode
{
    /// <summary>简单模式：只能通过房间对接码创建或加入网络，不提供网络配置页。</summary>
    Simple,

    /// <summary>复杂模式：完整的网络配置、服务器列表、房间与日志管理。</summary>
    Complex
}
