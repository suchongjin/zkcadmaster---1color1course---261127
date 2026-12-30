#if !STATION_ROADB
using WarpKnittingCAD;

namespace WarpKnittingCAD.Editing
{
    /// <summary>
    /// IStationEditor 的路A′ 实现：薄适配器，不持有算法，一律转调 MainWindow 上既有的沙盒方法
    /// （EnterSandbox / ExitSandbox / SaveSandboxToStation / ConfirmCloseSandboxForNavigation / ExportDraftToBlock）。
    /// 行为与直接调用逐值一致——阶段0 只是把调用方收口到接缝，不改变任何编辑逻辑。
    ///
    /// 编辑态真身（_suspended / _sandboxDirty）仍由 MainWindow 持有（沙盒方法体直接读写它）；
    /// 本适配器仅通过 MainWindow 上的 internal 探针读取，不搬移状态、不重复状态。
    /// 开 STATION_ROADB（路B spike）时本类连同路A′ owned 区一起编译出去，由 RoadBEditor 顶替。
    /// </summary>
    internal sealed class RoadASandboxEditor : IStationEditor
    {
        private readonly MainWindow _owner;

        public RoadASandboxEditor(MainWindow owner)
        {
            _owner = owner;
        }

        public bool IsEditing => _owner.SandboxActive;
        public bool IsDirty => _owner.SandboxDirty;

        public void Enter(string itemId) => _owner.EnterSandbox(itemId);
        public void SaveToSlot(bool exitAfter) => _owner.SaveSandboxToStation(true, exitAfter);
        public void SaveAsNew(bool exitAfter) => _owner.SaveSandboxToStation(false, exitAfter);
        public void ExportToBlock() => _owner.ExportDraftToBlock();
        public void Discard() => _owner.ExitSandbox(false);
        public bool ConfirmCloseForNavigation() => _owner.ConfirmCloseSandboxForNavigation();
        public void MarkDirty() => _owner.MarkSandboxDirty();
    }
}
#endif
