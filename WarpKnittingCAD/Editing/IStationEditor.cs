namespace WarpKnittingCAD.Editing
{
    /// <summary>
    /// 中转站"出站编辑"的唯一接缝（见 specs/TransferStation-Design.md §11.7）。
    ///
    /// 设计约束（铁律级，改动前必读）：
    /// - 所有调用方（拖拽落画布、横条右键菜单、保存/另存/Ctrl+S、导航脏闸门、A-F 切块、关程序）只依赖本接口，
    ///   其内绝不出现"这是路A′ 还是路B"的判断——分叉只允许落在 StationEditorFactory 一处（编译期 #if STATION_ROADB）。
    /// - 路A′ 实现 = RoadASandboxEditor（模态沙盒，草稿=basicImages[sele] 第 7 块，复用主画布全套工具与 DoStep）。
    /// - 路B 实现 = 独立位图编辑器（编辑期零 colorDatas，模态窗口自带位图快照 undo）。
    ///
    /// 语义映射（与既有路A′ 出口一一对应，行为逐值不变）：
    ///   IsEditing ← _suspended != null；IsDirty ← _sandboxDirty；
    ///   Enter ← EnterSandbox；SaveToSlot/SaveAsNew ← SaveSandboxToStation(writeBack, exitAfter)；
    ///   ExportToBlock ← S3 转入 A-F；Discard ← ExitSandbox(false)；
    ///   ConfirmCloseForNavigation ← ConfirmCloseSandboxForNavigation；MarkDirty ← DoStep 沙盒编辑置脏。
    /// </summary>
    public interface IStationEditor
    {
        /// <summary>当前是否处于出站编辑态（取代散落的 _suspended != null 判定）。</summary>
        bool IsEditing { get; }

        /// <summary>编辑态内是否发生过真实编辑（取代 _sandboxDirty；载入/进入本身不算改）。</summary>
        bool IsDirty { get; }

        /// <summary>出站编辑：进入某条目的编辑态（拖拽落主画布触发）。路A′ = 进模态沙盒。</summary>
        void Enter(string itemId);

        /// <summary>S4 写回原槽。exitAfter=true 存后退出编辑；false 存后留在编辑继续（Ctrl+S/保存按钮用）。</summary>
        void SaveToSlot(bool exitAfter);

        /// <summary>S4 另存为新条目。exitAfter 语义同 SaveToSlot。</summary>
        void SaveAsNew(bool exitAfter);

        /// <summary>S3 转入 A-F（目标块由实现内部弹框选取）。路A′ 需有工程上下文，无工程态须提示式禁用。</summary>
        void ExportToBlock();

        /// <summary>取消/放弃，无损回到 A-F。</summary>
        void Discard();

        /// <summary>导航离开（切块/打开关闭文件/关程序/落盘咽喉）前的脏闸门。返回 false = 用户选"取消"，调用方须中止本次导航。非编辑态直接返回 true。</summary>
        bool ConfirmCloseForNavigation();

        /// <summary>编辑收口点钩子：主画布一次真实编辑落步（DoStep）时通知编辑器置脏（路A′ = 置 _sandboxDirty + 刷标题 *）。</summary>
        void MarkDirty();
    }
}
