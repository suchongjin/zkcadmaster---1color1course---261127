using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using WarpKnittingCAD.Model.Models;

namespace WarpKnittingCAD.Util
{
    /// <summary>
    /// 中转站（素材暂存）的统一读写入口。持久层固定为
    ///   %AppData%\WarpKnittingCAD\TransferStation\
    /// 与运行目录、AssemblyVersion、当前工程彻底解耦（照搬 UiPreferenceStore 的持久层风格）。
    ///
    /// 落盘结构：
    ///   index.json      —— List&lt;TransferStationItem&gt; 元数据（顺序、名称、来源工程名等），原子写。
    ///   {Id}.zks        —— 该条的"图档位图"blob（由 MainWindow 侧用 CompressJson 产出的压缩字符串），UTF-8 文本。
    ///   {Id}.png        —— 该条的缩略图，仅用于槽位显示与"复制到剪贴板"。
    ///
    /// 本类只搬运字符串/字节，绝不解析图档位图内容（编解码职责留在 MainWindow，用其现成的
    /// StepData / BasicImageFromByteData / CompressJson）。所有 IO 异常静默降级，不影响运行期。
    ///
    /// 上限策略：槽位数由用户自定义（<see cref="Capacity"/>，范围 1~99，默认 24），落盘在 index.json 包络的 capacity 字段；
    /// 不设单条体积与目录总容量上限；满槽时由调用方决定"替换某个已占用槽"（OverwriteSlot），本类不做任何自动/FIFO 淘汰。
    ///
    /// 【Order 即显示格号，允许空洞】Order 是“从左到右第几格”的 0 基持久化语义，不再要求连续：
    /// 拖到第 N 格落位（<see cref="InsertAt"/>）与删除中间某格（<see cref="Remove"/>）都会留下真空槽，
    /// 这样“格号”对用户才是稳定的（删一格不会让右边整排左移）。因此任何“列表下标==格号”的紧凑假设都不成立，
    /// 显示层（TransferStationPanel.Refresh）按 Order 摆格、存储层按 Order 找空格。旧数据的 Order 本就连续，无需迁移。
    /// </summary>
    public static class TransferStationStore
    {
        /// <summary>槽位数量允许的最小值（硬下限）。</summary>
        public const int MinCapacity = 1;
        /// <summary>槽位数量允许的最大值（横条 + 横向滚动，再大观感变差）。</summary>
        public const int MaxCapacity = 99;

        private const string FolderName = "TransferStation";
        private const string AppFolderName = "WarpKnittingCAD";
        private const string IndexFileName = "index.json";
        private const string BlobExt = ".zks";
        private const string ThumbExt = ".png";

        private static List<TransferStationItem> _cache;
        private static int _capacity;                       // 落 index.json 包络；EnsureLoaded 前无意义（未设定落成=条目数）
        private static bool _loaded;                       // index.json 是否已解析进 _cache/_capacity

        // ===== 多实例并发防护 =====
        // 同一 Windows 用户可开多个 ZKCAD，共享这同一份 %AppData%\...\TransferStation 目录。
        // 一把会话级命名互斥把“读盘→改→原子写”整段临界区串行化：消除整表覆盖丢更新、固定 .tmp 撞名、幽灵空槽。
        // 用 Local\（会话命名空间）而非 Global\：普通用户建 Global 需 SeCreateGlobalPrivilege，未提权会抛 UnauthorizedAccess；
        // 而多开本就同用户同会话同 AppData，Local 足够覆盖真实并发场景。
        private const string LockName = @"Local\WarpKnittingCAD.TransferStation.Index";
        private const int LockWaitMs = 2000;
        private static readonly Mutex IndexMutex = new Mutex(false, LockName);

        private static string RootDir
        {
            get
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(appData, AppFolderName, FolderName);
            }
        }

        private static string IndexPath => Path.Combine(RootDir, IndexFileName);

        private static string BlobPath(string id) => Path.Combine(RootDir, id + BlobExt);
        private static string ThumbPathOf(string id) => Path.Combine(RootDir, id + ThumbExt);

        /// <summary>当前条目数（读缓存，不触发 IO）。注意：有空洞时它不等于“已占用的格数”，格位相关判断请用下面两个成员。</summary>
        public static int Count => Load().Count;

        /// <summary>最右一个被占用槽的 1 基格号（= 最大 Order + 1；空站为 0）。缩减容量时以它为准，不能只看条目数。</summary>
        public static int RightmostUsedSlotOneBased
        {
            get
            {
                EnsureLoaded();
                return RequiredSlotsOf(_cache);
            }
        }

        /// <summary>第一个空格的 1 基格号（“存入当前块”/“另存为新条目”落在哪一格，名称里的槽号取它）。</summary>
        public static int NextFreeSlotOneBased
        {
            get
            {
                EnsureLoaded();
                return FirstFreeSlotOf(_cache) + 1;
            }
        }

        /// <summary>当前槽位上限（用户可自定义，未设置时为默认 24）。</summary>
        public static int Capacity
        {
            get
            {
                EnsureLoaded();
                return _capacity;
            }
        }

        /// <summary>是否已满（达硬上限 MaxCapacity，入站不再可追加）。</summary>
        public static bool IsFull => Load().Count >= MaxCapacity;

        /// <summary>某条缩略图 PNG 的绝对路径（供面板加载显示）。</summary>
        public static string GetThumbPath(string id) => string.IsNullOrEmpty(id) ? null : ThumbPathOf(id);

        /// <summary>
        /// 读取全部条目元数据，按 Order 升序。进程内缓存优先；文件缺失/解析失败回退空列表。
        /// 返回的即缓存本身，调用方增删后需经本类方法维护，勿在外部随意改集合结构。
        /// </summary>
        public static List<TransferStationItem> Load()
        {
            EnsureLoaded();
            // 始终返回按 Order 排序的新副本：既保护缓存不被外部就地增删污染，
            // 又让面板每次 Refresh 拿到新的集合引用以触发 ItemsControl 重绘
            // （List<T> 非可观察集合，若复用同一引用，运行期新增项不会刷新显示）。
            // 元素仍与缓存共享引用，故改字段后 SaveIndex(Load()) 能正确持久化。
            return _cache.OrderBy(i => i.Order).ToList();
        }

        /// <summary>首次访问时把 index.json 解析进 _cache/_capacity，每进程仅一次。</summary>
        private static void EnsureLoaded()
        {
            if (_loaded) return;
            ReadIndexFile(out var items, out var cap);
            _cache = items ?? new List<TransferStationItem>();
            // 未设定→不留空槽，可见槽数=最右已占用格号（旧数据 Order 连续，此值恒等于条目数，与历史行为一致）
            _capacity = (cap >= MinCapacity && cap <= MaxCapacity) ? cap : RequiredSlotsOf(_cache);
            _loaded = true;
        }

        /// <summary>
        /// 设置槽位上限：钳位到 [MinCapacity, MaxCapacity]；若目标值小于“最右已占用格号”则拒绝（返回 false、不改动任何数据，
        /// 调用方应提示用户先清理靠右的条目），绝不自动删条目。空洞会让“条目数”小于格跨度，故判据不能用 Count。
        /// 成功则更新内存并落盘 index.json 包络，返回 true。
        /// </summary>
        public static bool SetCapacity(int value)
        {
            return RunExclusive(() =>
            {
                var list = FreshList();
                int v = Math.Max(MinCapacity, Math.Min(MaxCapacity, value));
                if (v < RequiredSlotsOf(list)) return false;   // 缩容会藏掉已占用的格子 → 拒绝，零丢数据
                _capacity = v;
                SaveIndex(list);
                return true;
            });
        }

        /// <summary>末尾"+"：可见槽位上限 +1（露出一个空槽）；已达 MaxCapacity 封顶则返回 false、不改动。</summary>
        public static bool IncrementCapacity()
        {
            return RunExclusive(() =>
            {
                var list = FreshList();
                if (_capacity >= MaxCapacity) return false;
                _capacity++;
                SaveIndex(list);
                return true;
            });
        }

        /// <summary>读取某条的图档位图 blob（压缩字符串）；文件缺失/异常返回 null。</summary>
        public static string GetBlob(string id)
        {
            try
            {
                var p = BlobPath(id);
                if (File.Exists(p)) return File.ReadAllText(p, Encoding.UTF8);
            }
            catch
            {
                // 忽略读取异常，交由调用方按 null 处理
            }
            return null;
        }

        /// <summary>
        /// 新增一条到“第一个空格”（从左往右数第一个未被占用的格号，无空洞时就是末尾）。满槽返回 null（调用方应改走
        /// <see cref="OverwriteSlot"/> 让用户确认替换）。成功则写 blob/PNG 文件并更新索引，返回新条目。
        /// 名称里的槽号由调用方取 <see cref="NextFreeSlotOneBased"/>，与本方法的落点同一口径（不能用 Count+1，有空洞会错位）。
        /// <paramref name="contentHash"/> 可选：调用方已经算好指纹时直接带上（批量存入就是如此，避开事后回读 blob）；
        /// 不传则留空串，等 MainWindow 的一次性扫描补齐。
        /// </summary>
        public static TransferStationItem Add(string blob, byte[] pngBytes, string displayName, string sourceProjectName, string contentHash = null)
        {
            return RunExclusive(() =>
            {
                var list = FreshList();
                if (list.Count >= MaxCapacity) return null;   // 入站可一直追加到硬上限 99，不再受“可见空槽数”限制

                int at = FirstFreeSlotOf(list);               // 第一个空格：无空洞时等价于旧的“末尾追加”
                var item = new TransferStationItem
                {
                    Id = Guid.NewGuid().ToString("N"),
                    DisplayName = displayName ?? "",
                    SourceProjectName = sourceProjectName ?? "",
                    CreatedAt = DateTime.Now,
                    Order = at,
                    ContentHash = contentHash ?? "",
                };

                WriteBlob(item.Id, blob);
                WritePng(item.Id, pngBytes);

                list.Add(item);
                if (at + 1 > _capacity) _capacity = at + 1;   // 新条目所在格必须可见，否则用户看不到刚存的东西
                SaveIndex(list);
                return item;
            });
        }

        /// <summary>
        /// 把新条目落到用户指定的显示槽位（1 基，与横条从左到右看到的格号一致）：直接占住那一格，
        /// **不动其它条目、不紧凑**——目标格与末尾之间若没有条目，中间就是真空槽（这正是“拖到第 N 格就进第 N 格”）。
        /// 目标格已被占用、或格号超出硬上限 → 返回 null（调用方对已占用格应改走 <see cref="OverwriteSlot"/> 先弹确认）。
        /// </summary>
        public static TransferStationItem InsertAt(int displaySlotOneBased, string blob, byte[] pngBytes, string displayName, string sourceProjectName)
        {
            return RunExclusive(() =>
            {
                var ordered = FreshList();                       // 磁盘写入时本已按 Order 排序（SaveIndex 写前 OrderBy），不需再排
                int at = displaySlotOneBased - 1;
                if (at < 0 || at >= MaxCapacity) return null;                     // 格号越界
                if (ordered.Any(i => i.Order == at)) return null;                 // 目标格已有内容：绝不静默顶掉

                var item = new TransferStationItem
                {
                    Id = Guid.NewGuid().ToString("N"),
                    DisplayName = displayName ?? "",
                    SourceProjectName = sourceProjectName ?? "",
                    CreatedAt = DateTime.Now,
                    Order = at,                             // 就是那一格；不动其它条目，所以左边可以出现空洞
                };

                WriteBlob(item.Id, blob);
                WritePng(item.Id, pngBytes);

                ordered.Add(item);
                if (at + 1 > _capacity) _capacity = at + 1;   // 拖到靠右的空格时自动把格子扩到那一格
                SaveIndex(ordered);
                return item;
            });
        }

        /// <summary>
        /// 用新内容覆盖一个已占用槽（保持该槽 Id 与 Order 不变，仅替换 blob/PNG 并刷新名称/时间）。
        /// 这是"满槽拖入 → 用户确认替换该槽"的落点。条目不存在返回 false。
        /// </summary>
        public static bool OverwriteSlot(string id, string blob, byte[] pngBytes, string displayName, string sourceProjectName)
        {
            return RunExclusive(() =>
            {
                var list = FreshList();
                var item = list.FirstOrDefault(i => i.Id == id);
                if (item == null) return false;

                WriteBlob(id, blob);
                WritePng(id, pngBytes);
                if (displayName != null) item.DisplayName = displayName;
                if (sourceProjectName != null) item.SourceProjectName = sourceProjectName;
                item.CreatedAt = DateTime.Now;
                item.ContentHash = "";   // 内容已换，旧指纹必须作废：不然批量存入会拿旧哈希误判“这张已存过”而静默漏存
                SaveIndex(list);
                return true;
            });
        }

        /// <summary>
        /// 写回某条的图档位图与缩略图（沙盒“写回槽位”用）；不改变名称/顺序/时间。条目不存在返回 false。
        /// 内容换了就要清指纹并落盘索引（原先只写文件、不碰 index.json，指纹字段诞生后这条路必须多写一次，
        /// 否则旧哈希会让批量存入误判“已存过”而静默漏存）。
        /// </summary>
        public static bool UpdateBlob(string id, string blob, byte[] pngBytes)
        {
            return RunExclusive(() =>
            {
                var list = FreshList();
                var item = list.FirstOrDefault(i => i.Id == id);
                if (item == null) return false;
                WriteBlob(id, blob);
                WritePng(id, pngBytes);
                if (!string.IsNullOrEmpty(item.ContentHash))   // 本就无指纹的条目不必白跑一次索引落盘
                {
                    item.ContentHash = "";
                    SaveIndex(list);
                }
                return true;
            });
        }

        /// <summary>重命名某条。</summary>
        public static bool Rename(string id, string newName)
        {
            return RunExclusive(() =>
            {
                var list = FreshList();
                var item = list.FirstOrDefault(i => i.Id == id);
                if (item == null) return false;
                item.DisplayName = newName ?? "";
                SaveIndex(list);
                return true;
            });
        }

        /// <summary>
        /// 批量回写内容指纹（供 MainWindow 的一次性“旧条目建指纹”扫描使用）：只改已登记在索引里的 Id，
        /// 整批只落一次 index.json；库里没有的 Id 直接忽略（扫描期间条目可能被用户删掉）。
        /// 本类依旧不解析图档位图内容，哈希由调用方算好后递进来。
        /// </summary>
        public static void SetContentHashes(Dictionary<string, string> hashById)
        {
            if (hashById == null || hashById.Count == 0) return;
            RunExclusive(() =>
            {
                var list = FreshList();
                bool changed = false;
                foreach (var it in list)
                {
                    if (hashById.TryGetValue(it.Id, out var h) && it.ContentHash != h) { it.ContentHash = h ?? ""; changed = true; }
                }
                if (changed) SaveIndex(list);
                return changed;
            });
        }

        // 旧自动命名「贾卡N-块M W×H」——捕获末尾尺寸段 W×H，其余（贾卡/块信息）丢弃。仅严格整名匹配才迁移，
        // 用户自定义改名与已是新格式者不匹配、原样保留；改后新名以“中转站-”开头不再匹配本式，天然幂等。
        private static readonly Regex LegacyAutoNameRegex =
            new Regex(@"^贾卡\d+-块\d+\s+(\d+×\d+)$", RegexOptions.Compiled);
        private static bool _namesMigrated = false;   // 每进程至多执行一次

        /// <summary>
        /// 一次性把历史遗留的旧自动命名「贾卡N-块M W×H」重写为新命名「中转站-槽位号-W×H」（去掉贾卡/块信息，保留尺寸）。
        /// 由面板装载时调用；进程内幂等，仅在有实际变更时落盘；异常静默不影响运行期。
        /// </summary>
        public static void MigrateLegacyNames()
        {
            if (_namesMigrated) return;
            _namesMigrated = true;
            try
            {
                RunExclusive(() =>
                {
                    var list = FreshList();                 // 已按 Order 升序
                    bool changed = false;
                    for (int k = 0; k < list.Count; k++)
                    {
                        var it = list[k];
                        var m = LegacyAutoNameRegex.Match(it.DisplayName ?? "");
                        if (!m.Success) continue;
                        it.DisplayName = string.Format("中转站-{0}-{1}", it.Order + 1, m.Groups[1].Value);   // 槽位号取它自己占的格（不能用列表下标，有空洞会错位）
                        changed = true;
                    }
                    if (changed) SaveIndex(list);
                    return changed;
                });
            }
            catch
            {
                // 静默：迁移失败不影响使用
            }
        }

        /// <summary>
        /// 删除某条：连同其 blob/PNG 文件一并删除。**不重排 Order**——那一格变回真空槽，右侧条目不左移，
        /// 这样“第 5 格”在删掉第 3 格后仍是原来那张图（与 InsertAt 的“格号稳定”同一套语义）。
        /// </summary>
        public static bool Remove(string id)
        {
            return RunExclusive(() =>
            {
                var list = FreshList();
                var item = list.FirstOrDefault(i => i.Id == id);
                if (item == null) return false;

                list.Remove(item);
                DeleteFileSafe(BlobPath(id));
                DeleteFileSafe(ThumbPathOf(id));
                SaveIndex(list);
                return true;
            });
        }

        /// <summary>清空整个中转站（删所有条目与其文件）。</summary>
        public static void ClearAll()
        {
            RunExclusive(() =>
            {
                var list = FreshList();
                foreach (var id in list.Select(i => i.Id).ToList())
                {
                    DeleteFileSafe(BlobPath(id));
                    DeleteFileSafe(ThumbPathOf(id));
                }
                list.Clear();
                SaveIndex(list);
                return true;
            });
        }

        /// <summary>
        /// 把 fromId 这条移动到 toIndex 位置（0 基，基于当前 Order 升序视图），随后重排 Order。
        /// 【注意】本方法会把 Order 压成连续的，因而会抹掉空洞；在“格号稳定”语义下不得用于拖拽落位，
        /// 目前全仓无调用点（槽位间调序未接入），保留待将来明确调序是否该跨空洞。
        /// </summary>
        public static void Move(string fromId, int toIndex)
        {
            RunExclusive(() =>
            {
                var ordered = FreshList().OrderBy(i => i.Order).ToList(); // 磁盘写入已排序，这里再排一次保险
                int from = ordered.FindIndex(i => i.Id == fromId);
                if (from < 0) return false;
                toIndex = Math.Max(0, Math.Min(toIndex, ordered.Count - 1));
                if (from == toIndex) return false;

                var moved = ordered[from];
                ordered.RemoveAt(from);
                ordered.Insert(toIndex, moved);
                for (int k = 0; k < ordered.Count; k++) ordered[k].Order = k;
                SaveIndex(ordered);
                return true;
            });
        }

        #region 内部：索引与文件

        /// <summary>把一段“读盘-改-落盘”整体放进跨进程互斥里执行。等待超时仍照常执行（唯一 .tmp + 原子 Replace 保证文件不撕裂，
        /// 只是那一瞬的并发窗口没能完全关死），绝不因抢锁失败而丢本会话的改动或抛到调用方。</summary>
        private static T RunExclusive<T>(Func<T> action)
        {
            bool acquired = false;
            try
            {
                try { acquired = IndexMutex.WaitOne(LockWaitMs); }
                catch (AbandonedMutexException) { acquired = true; }   // 上一持有者进程崩溃致互斥被放弃：所有权已转移到我，正常继续
                return action();
            }
            finally
            {
                if (acquired) { try { IndexMutex.ReleaseMutex(); } catch { } }
            }
        }

        /// <summary>临界区内专用：绕过进程缓存，直接从磁盘 index.json 读最新条目与容量（并把容量同步进 _capacity）。
        /// 多开时另一实例刚提交的增删因此在同一把锁内被看到，后续“在本列表上改再整体写回”就不会覆盖掉别人的改动。</summary>
        private static List<TransferStationItem> FreshList()
        {
            ReadIndexFile(out var items, out var cap);
            var list = items ?? new List<TransferStationItem>();
            _capacity = (cap >= MinCapacity && cap <= MaxCapacity) ? cap : RequiredSlotsOf(list);
            return list;
        }

        /// <summary>强制从磁盘重载进程缓存（面板每次 Refresh 前调用）：让第二个实例也能看到其它实例新存/删的条目，
        /// 而不是停留在本进程启动那一刻的快照。只读不写。</summary>
        public static void ReloadFromDisk()
        {
            RunExclusive<bool>(() =>
            {
                _cache = FreshList();     // FreshList 已顺带刷新 _capacity
                _loaded = true;
                return true;
            });
        }

        /// <summary>最右已占用格号（1 基）= 最大 Order + 1；空列表 0。Order 连续时恒等于条目数。</summary>
        private static int RequiredSlotsOf(List<TransferStationItem> list)
        {
            if (list == null || list.Count == 0) return 0;
            int max = 0;
            foreach (var it in list) if (it.Order > max) max = it.Order;
            return max + 1;
        }

        /// <summary>第一个未被占用的 0 基格号。空洞存在时它可能小于条目数，这正是“存入当前块”该落的位置。</summary>
        private static int FirstFreeSlotOf(List<TransferStationItem> list)
        {
            var used = new HashSet<int>((list ?? new List<TransferStationItem>()).Where(i => i.Order >= 0).Select(i => i.Order));
            int n = 0;
            while (used.Contains(n)) n++;
            return n;
        }

        // index.json 包络结构：{ capacity, items:[…] }。软件未发布，旧裸数组仅作开发期兼容读取，不再写出。
        private sealed class IndexFile
        {
            public int capacity { get; set; }
            public List<TransferStationItem> items { get; set; }
        }

        /// <summary>解析 index.json，同时取回条目列表与容量。兼容两代格式：包络对象 { capacity, items } 与旧裸数组 […]。</summary>
        private static void ReadIndexFile(out List<TransferStationItem> items, out int capacity)
        {
            items = null;
            capacity = 0;   // 0 = 未设定哨兵；由 EnsureLoaded 落成“可见槽=最右已占用格号”的干净默认
            try
            {
                if (!File.Exists(IndexPath)) return;
                var json = File.ReadAllText(IndexPath, Encoding.UTF8);
                var head = json.TrimStart('\ufeff', ' ', '\t', '\r', '\n');
                if (head.StartsWith("{"))
                {
                    var wrapper = JsonSerializer.Deserialize<IndexFile>(json);
                    if (wrapper != null)
                    {
                        capacity = wrapper.capacity;
                        items = (wrapper.items ?? new List<TransferStationItem>())
                            .Where(i => i != null && !string.IsNullOrEmpty(i.Id)).ToList();
                    }
                }
                else
                {
                    var list = JsonSerializer.Deserialize<List<TransferStationItem>>(json);
                    if (list != null)
                        items = list.Where(i => i != null && !string.IsNullOrEmpty(i.Id)).ToList();
                }
            }
            catch
            {
                // 解析失败回退空列表/默认容量（不覆盖磁盘，等下次成功写入再修正）
                items = null;
            }
        }

        private static void SaveIndex(List<TransferStationItem> list)
        {
            _cache = list ?? new List<TransferStationItem>();
            _loaded = true;
            try
            {
                Directory.CreateDirectory(RootDir);
                var options = new JsonSerializerOptions { WriteIndented = true };
                var wrapper = new IndexFile
                {
                    capacity = _capacity,
                    items = _cache.OrderBy(i => i.Order).ToList(),
                };
                string json = JsonSerializer.Serialize(wrapper, options);

                // 原子写：先写“本进程本次唯一”的临时文件，再替换目标。唯一名 = 基名 + GUID：
                // 多开时两实例若共用固定 .tmp，会互相截断/覆盖对方临时内容，且先替换方把 tmp 移走后对方 Replace 抛异常静默丢盘。
                var tmp = IndexPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(tmp, json, new UTF8Encoding(true));
                    if (File.Exists(IndexPath))
                        File.Replace(tmp, IndexPath, null);
                    else
                        File.Move(tmp, IndexPath);
                }
                catch
                {
                    // 替换失败（极少：目标被占用等）：清掉自己的临时文件免残留，索引维持上一份完整内容（与旧行为一致：写盘失败不影响本会话）
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
            }
            catch
            {
                // 忽略写入异常，不影响本次运行期使用（缓存已在内存更新）
            }
        }

        private static void WriteBlob(string id, string blob)
        {
            try
            {
                Directory.CreateDirectory(RootDir);
                File.WriteAllText(BlobPath(id), blob ?? "", new UTF8Encoding(false));
            }
            catch
            {
                // 静默
            }
        }

        private static void WritePng(string id, byte[] pngBytes)
        {
            if (pngBytes == null) return;
            try
            {
                Directory.CreateDirectory(RootDir);
                File.WriteAllBytes(ThumbPathOf(id), pngBytes);
            }
            catch
            {
                // 静默
            }
        }

        private static void DeleteFileSafe(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // 静默
            }
        }

        #endregion
    }
}
