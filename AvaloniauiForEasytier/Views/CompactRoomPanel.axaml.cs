using AvaloniauiForEasytier.Services;
using System;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 紧凑布局的房间面板：供简单模式的悬浮窗使用，命令竖向排列；房间逻辑由 <see cref="RoomPanelBase"/> 提供，
/// 入口节点一律取自服务器列表。
/// </summary>
public partial class CompactRoomPanel : RoomPanelBase
{
    /// <summary>初始化设计器使用的紧凑房间面板。</summary>
    public CompactRoomPanel()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 初始化紧凑房间面板。
    /// </summary>
    /// <param name="roomService">房间服务，类型为 RoomService，不可为空，必填。</param>
    /// <param name="serverRepository">服务器地址仓储，类型为 ServerEndpointRepository，不可为空，必填。</param>
    /// <param name="openServers">切换到服务器列表的回调，类型为 Action，可空，非必填。</param>
    public CompactRoomPanel(RoomService roomService, ServerEndpointRepository serverRepository, Action? openServers = null)
        : base(roomService, serverRepository, openServers)
    {
        InitializeComponent();
        Attach(new RoomPanelParts
        {
            CreateRoomButton = CreateRoomButton,
            CreateRoomButtonText = CreateRoomButtonText,
            JoinCodeTextBox = JoinCodeTextBox,
            JoinRoomButton = JoinRoomButton,
            JoinStatusText = JoinStatusText,
            RoomResultRow = RoomResultRow,
            RoomNameText = RoomNameText,
            CopyJoinCodeButton = CopyJoinCodeButton,
            FillJoinCodeButton = FillJoinCodeButton,
            LeaveRoomButton = LeaveRoomButton,
            RoomStatusText = RoomStatusText,
            JoinProgressRow = JoinProgressRow,
            JoinStepsPanel = JoinStepsPanel,
            JoinProgressText = JoinProgressText,
            DefaultHintText = DefaultHintText,
            ServerIndicator = ServerIndicator,
            ServerSummaryText = ServerSummaryText,
            OpenServersButton = OpenServersButton
        });
    }

    /// <summary>
    /// 生成紧凑面板头的入口节点摘要文字。
    /// </summary>
    /// <param name="serverCount">服务器列表中的入口节点数量，类型为 int，取值为零或正整数，必填。</param>
    /// <returns>摘要文字，类型为字符串。</returns>
    protected override string FormatServerSummary(int serverCount)
    {
        return serverCount > 0 ? $"服务器 {serverCount} 个" : "服务器列表为空";
    }

    /// <summary>
    /// 生成紧凑面板底部的默认项与前提说明，比完整布局更简短。
    /// </summary>
    /// <returns>说明文字，类型为字符串。</returns>
    protected override string BuildDefaultHint()
    {
        return $"默认：节点名 {Environment.MachineName} · 自动分配地址 · 只保留一个房间；双方至少需要一个相同的入口节点，对接码只走可信渠道分享。";
    }
}
