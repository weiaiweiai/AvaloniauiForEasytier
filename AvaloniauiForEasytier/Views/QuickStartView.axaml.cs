using AvaloniauiForEasytier.Services;
using System;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 快速开始面板：嵌入复杂模式首页的一行式房间面板；房间相关逻辑由 <see cref="RoomPanelBase"/> 提供，
/// 入口节点一律取自服务器列表。
/// </summary>
public partial class QuickStartView : RoomPanelBase
{
    /// <summary>初始化设计器使用的快速开始面板。</summary>
    public QuickStartView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 初始化快速开始面板。
    /// </summary>
    /// <param name="roomService">房间服务，类型为 RoomService，不可为空，必填。</param>
    /// <param name="serverRepository">服务器地址仓储，类型为 ServerEndpointRepository，不可为空，必填。</param>
    /// <param name="openServers">切换到服务器列表页的回调，类型为 Action，可空，非必填。</param>
    public QuickStartView(RoomService roomService, ServerEndpointRepository serverRepository, Action? openServers = null)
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
}
