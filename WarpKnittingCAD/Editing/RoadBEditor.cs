#if STATION_ROADB
using Newtonsoft.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.windows;

namespace WarpKnittingCAD.Editing
{
    /// <summary>
    /// IStationEditor 的路B 实现（spike，见 spec §11.7 阶段1）：开 STATION_ROADB 时 StationEditorFactory 返回本类。
    /// 与路A′ 的本质区别——编辑期零 colorDatas：<see cref="Enter"/> 把中转站条目解码成一张 <see cref="WriteableBitmap"/>，
    /// 交给模态 <see cref="StationBitmapEditorWindow"/> 就地做像素编辑；三出口（写回/另存/取消）由该窗自身承担。
    ///
    /// 因用 ShowDialog 模态承载，编辑期主窗口不可导航，故主窗口侧的脏闸门/落盘守卫/视图屏蔽在路B 期间均不可达——
    /// 下面这些接缝成员仅为满足接口、提供安全兜底，实际不在编辑期被触发。
    /// </summary>
    internal sealed class RoadBEditor : IStationEditor
    {
        private readonly MainWindow _owner;
        private bool _editing;               // 模态窗打开期间为 true（防御性：禁止重入 Enter）

        public RoadBEditor(MainWindow owner)
        {
            _owner = owner;
        }

        public bool IsEditing => _editing;

        // 主窗口 Ctrl+S/保存按钮在模态期不可达；脏态由编辑器窗口自身跟踪。恒 false 以保主窗口逻辑不误触发。
        public bool IsDirty => false;

        public void Enter(string itemId)
        {
            try
            {
                if (_editing) return;
                if (string.IsNullOrEmpty(itemId)) return;

                // 入站单高直解（与路A′ EnterSandbox 同口径，无需 ×2）：GetBlob→DecompressJson→StepData→WriteArrayToBitmap(jacByteDatas[0][0])
                string blob = TransferStationStore.GetBlob(itemId);
                if (string.IsNullOrEmpty(blob)) { MessageBox.Show("槽位数据缺失。", "中转站"); return; }
                MainWindow.StepData item = JsonConvert.DeserializeObject<MainWindow.StepData>(MainWindow.DecompressJson(blob));
                if (item == null || item.jacByteDatas == null || item.jacByteDatas.Length == 0
                    || item.jacByteDatas[0] == null || item.jacByteDatas[0].Count == 0
                    || item.jacSize == null || item.jacSize.Count == 0 || item.jacByteDatas[0][0] == null)
                { MessageBox.Show("槽位数据无效。", "中转站"); return; }

                int w = item.jacSize[0].ptnWidth, h = item.jacSize[0].ptnHeight;
                if (w <= 0 || h <= 0) { MessageBox.Show("槽位尺寸无效。", "中转站"); return; }

                var bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
                ImageProcessing.WriteArrayToBitmap(bmp, item.jacByteDatas[0][0]);

                _editing = true;
                try
                {
                    var win = new StationBitmapEditorWindow(_owner, itemId, bmp) { Owner = _owner };
                    win.ShowDialog();   // 模态：编辑期主窗口不可导航
                }
                finally { _editing = false; }
            }
            catch (System.Exception ex) { Serilog.Log.Error(ex, "RoadBEditor.Enter"); }
        }

        // —— 以下接缝成员在路B 模态期均不可达，仅作接口完整性的安全兜底 ——
        public void SaveToSlot(bool exitAfter) { }
        public void SaveAsNew(bool exitAfter) { }
        public void ExportToBlock() => MessageBox.Show("路B spike 阶段：转入 A-F 将于阶段2 实现。", "中转站");
        public void Discard() { }
        public bool ConfirmCloseForNavigation() => true;   // 模态窗使主窗口导航不可达，闸门直接放行
        public void MarkDirty() { }
    }
}
#endif
