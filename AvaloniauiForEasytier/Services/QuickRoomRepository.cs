using FreeSql;
using System;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 读写快速开始面板当前唯一保留的房间；全库仅一行，主键固定为一。
/// </summary>
public sealed class QuickRoomRepository
{
    private readonly IFreeSql _database;

    /// <summary>
    /// 初始化房间仓储。
    /// </summary>
    /// <param name="database">应用数据库连接，类型为 IFreeSql，不可为空，必填。</param>
    public QuickRoomRepository(IFreeSql database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
    }

    /// <summary>
    /// 读取当前保留的房间。
    /// </summary>
    /// <returns>房间，类型为 QuickRoom 可空值；没有房间时返回 null。</returns>
    public QuickRoom? Get()
    {
        return _database.Select<QuickRoom>()
            .Where(room => room.Id == QuickRoom.SingletonId)
            .First();
    }

    /// <summary>
    /// 保存当前房间；行不存在时插入，否则整行覆盖。
    /// </summary>
    /// <param name="room">待保存的房间，类型为 QuickRoom，不可为空，必填。</param>
    /// <returns>保存后的房间，类型为 QuickRoom。</returns>
    public QuickRoom Save(QuickRoom room)
    {
        ArgumentNullException.ThrowIfNull(room);
        room.Id = QuickRoom.SingletonId;

        // 更新影响行数为零说明房间行缺失，转为插入。
        var affected = _database.Update<QuickRoom>()
            .SetSource(room)
            .ExecuteAffrows();
        if (affected == 0)
        {
            _database.Insert(room).ExecuteAffrows();
        }

        return room;
    }

    /// <summary>
    /// 删除当前房间行；退出房间时调用。
    /// </summary>
    /// <returns>受影响行数，类型为 int；没有房间时为零。</returns>
    public int Clear()
    {
        return _database.Delete<QuickRoom>()
            .Where(room => room.Id == QuickRoom.SingletonId)
            .ExecuteAffrows();
    }
}
