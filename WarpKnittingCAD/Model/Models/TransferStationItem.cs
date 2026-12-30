using System;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace WarpKnittingCAD.Model.Models
{
    /// <summary>
    /// 中转站（素材暂存）的一条记录。落盘形态只承载"元数据"，重数据（图档位图 blob、缩略图 PNG）
    /// 由 <see cref="Util.TransferStationStore"/> 以 Id 派生的独立文件存放，本对象不内联它们。
    ///
    /// 设计边界（见 specs/TransferStation-Design.md）：
    /// - 中转站是旁路存储，不占 seleJacIndex 轴、不进 .zkp、不进 A~F 的 undo 流；
    /// - 每条只存"图档位图"（jacByteDatas + jacSize），不存 express/comb/offsets/targets；
    /// - 全局共享一份（跨项目），SourceProjectName 仅展示用、不参与隔离。
    /// </summary>
    [Serializable]
    public class TransferStationItem
    {
        /// <summary>稳定标识，同时是 blob/缩略图的文件名主干（{Id}.zks / {Id}.png）。</summary>
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        /// <summary>显示名（可重命名）。</summary>
        public string DisplayName { get; set; } = "";

        /// <summary>槽位顺序，0 基。列表按此升序展示。</summary>
        public int Order { get; set; }

        /// <summary>创建时间，用于展示与（未来的）排序参考。</summary>
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        /// <summary>来源工程名，仅展示，不参与隔离。</summary>
        public string SourceProjectName { get; set; } = "";

        /// <summary>
        /// 内容指纹：该条图档位图里那份 BGRA 字节（<see cref="Util.TransferStationStore"/> 收到的 blob 解出来就是它，
        /// 即 ForceOpaqueBgra 之后、压缩之前那份）的 SHA-256 十六进制。只用于“同一张图不重复入库”的判重，不参与隔离与显示。
        /// 老条目、以及不经批量入口写入的条目可能为空串，由 MainWindow 的一次性扫描从 {Id}.zks 反解补齐
        /// （已离线实测：blob 反解出的字节与入站时那份逐字节相同，两条路径算出的哈希必然同值）。
        /// 任何替换条目内容的操作都必须清掉它，否则会拿旧指纹误判“已存过”而静默漏存。
        /// </summary>
        public string ContentHash { get; set; } = "";

        /// <summary>
        /// 运行时缩略图，供面板绑定显示；不落盘（落盘的是 {Id}.png）。
        /// JsonIgnore 保证它不进 index.json。
        /// </summary>
        [JsonIgnore]
        public ImageSource Thumb { get; set; }

        /// <summary>
        /// 仅用于面板展示的空槽占位判据：Id 为空即视为空槽位（拖拽/键盘/写回等处理器一律以 Id 空作早退）。
        /// JsonIgnore 保证不落盘。
        /// </summary>
        [JsonIgnore]
        public bool IsEmpty => string.IsNullOrEmpty(Id);
    }
}
