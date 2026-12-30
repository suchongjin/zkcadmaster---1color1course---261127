using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace WarpKnittingCAD.Util
{
    /// <summary>
    /// 「机型参数配置」左栏机型列表的本机自定义顺序（需求：红框内机型记录可自定义排序）。
    ///
    /// 刻意不落数据库：顺序只是这台机器的查看习惯，不是机型数据本身。若要存库就得给 t_machine 新增一列，
    /// 而 ProgramInitHelper.SelfHealEntityTypes 清单里并没有 MachineData（那里注释写明"实体日后加字段，
    /// 本清单刻意跳过已存在的表，所以老库不会自动被补列"），于是所有老库一查机型就会 Unknown column——
    /// 与 2026-11-05 客户机 JB13 缺列是同一类事故。为"列表好看"付这个代价不划算，因此改存本机文件。
    ///
    /// 文件位置沿用本项目既有偏好的约定：%AppData%\WarpKnittingCAD\MachineOrder.json（与版本号解耦，
    /// 重新编译不会丢）。内容只记机型 Id 的先后序列——用 Id 不用机型名，因为机型名允许修改（改名后
    /// 按名的顺序会整体失配），而 Id 是自增主键、稳定。
    /// 读失败/文件不存在一律返回空表，调用方据此退回数据库原始顺序，绝不影响机型列表本身。
    /// </summary>
    public static class MachineOrderStore
    {
        private const string FileName = "MachineOrder.json";
        private const string AppFolderName = "WarpKnittingCAD";

        /// <summary>
        /// 进程内缓存：一个会话里每次重建机型列表都要取顺序，不必每次都碰磁盘。
        /// SaveIds 会同步覆盖它，所以"机型参数页拖完顺序 → 新建文件页/主窗选机型"立刻就是新顺序，
        /// 不依赖文件系统缓存；代价是外部手改这个 json 需重启才生效（可接受）。
        /// </summary>
        private static List<long> _cache;

        /// <summary>
        /// 用户数据目录下的持久文件路径（%AppData%\WarpKnittingCAD\MachineOrder.json），读写的唯一目标。
        /// </summary>
        private static string ConfigFilePath
        {
            get
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(root, AppFolderName, FileName);
            }
        }

        /// <summary>
        /// 读出本机记录的机型顺序；文件不存在或解析失败返回空表（= 不启用自定义顺序）。
        /// </summary>
        public static List<long> LoadIds()
        {
            if (_cache != null) return new List<long>(_cache);   //给副本，防调用方改动污染缓存
            string path = ConfigFilePath;
            try
            {
                if (File.Exists(path))
                {
                    var ids = JsonSerializer.Deserialize<List<long>>(File.ReadAllText(path));
                    _cache = ids ?? new List<long>();
                }
                else
                {
                    _cache = new List<long>();   //文件不存在是确定结论，同样缓存
                }
            }
            catch (Exception ex)
            {
                // 顺序是纯显示偏好，读坏了只退回默认顺序，绝不能连累机型列表与后面的保存流程。
                // 这里刻意不写缓存：万一只是这次被占用，下次还能读到。
                Serilog.Log.Warning(ex, "MachineOrderStore.LoadIds 失败，本次按默认顺序显示");
                return new List<long>();
            }
            return new List<long>(_cache);
        }

        /// <summary>
        /// 按本机记录的顺序重排一份机型列表（返回新列表，不改入参）。
        /// 清单里没有的项——新加的、或别的机器上建的——排到末尾并按 Id 升序兜底，保证顺序稳定；
        /// 没有顺序记录时原样返回，即彻底不启用自定义排序。
        ///
        /// 泛型 + id 选择器：不把 Model 类型引进本类。所有“展示机型列表”的地方都应走这一个入口
        /// （机型参数页、主窗 GetMachine、新建文件页），否则几套排序各自为政，顺序口径一漂移就对不上。
        /// </summary>
        public static List<T> SortBySavedOrder<T>(IEnumerable<T> items, Func<T, long> idSelector)
        {
            var list = items == null ? new List<T>() : new List<T>(items);
            if (idSelector == null || list.Count == 0) return list;

            var orderIds = LoadIds();
            if (orderIds.Count == 0) return list;

            var rank = new Dictionary<long, int>();
            for (int i = 0; i < orderIds.Count; i++) rank[orderIds[i]] = i;
            return list
                .OrderBy(x =>
                {
                    long id = idSelector(x);
                    return rank.ContainsKey(id) ? rank[id] : int.MaxValue;
                })
                .ThenBy(idSelector)
                .ToList();
        }

        /// <summary>
        /// 整表覆盖写：传入当前列表的可见顺序（拖拽后的结果），一次写完。
        /// </summary>
        public static void SaveIds(IEnumerable<long> ids)
        {
            string path = ConfigFilePath;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var list = ids == null ? new List<long>() : new List<long>(ids);
                File.WriteAllText(path, JsonSerializer.Serialize(list));
                _cache = list;   //拖完立即生效，其它窗口下次取列表就是新顺序
            }
            catch (Exception ex)
            {
                // 写失败只影响"下次打开还记不记得"，本次会话内的顺序依然有效
                Serilog.Log.Warning(ex, "MachineOrderStore.SaveIds 失败，本次顺序仅在当前会话生效");
            }
        }
    }
}