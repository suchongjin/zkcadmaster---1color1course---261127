using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Serilog;
using System.Windows.Media;

namespace WarpKnittingCAD.Util
{
    /// <summary>
    /// 组织覆盖配置文件的单条记录：一个“色号 → 已确定组织”的落盘形态。
    /// 字段与 PatternWindow.ConfirmedPatternEntry 一一对应，只做可序列化的形态转换：
    ///   Color  → “#AARRGGBB” 字符串（不用色号，避免依赖标准色板口径，也保得住非标准色与 Alpha）；
    ///   Color[,] → Rows/Cols + 行主序 Cells（与 TileBlockOnto 的 block[y % rows, x % cols] 取样口径同构）；
    ///   BitArray → base64（BitArray.CopyTo 的逆运算，配 MaskW/MaskH 还原，长度按 8 对齐向上取整无害）。
    /// </summary>
    internal class CoverConfigEntryDto
    {
        public string Color { get; set; }               //目标色号（覆盖层的归属色）
        public string Name { get; set; }                //组织名称，可为空串
        public int Rows { get; set; }
        public int Cols { get; set; }
        public List<string> Cells { get; set; } = new List<string>();
        public int MaskW { get; set; }                  //锚点掩码所对应的整幅尺寸；0＝没有掩码
        public int MaskH { get; set; }
        public string Mask { get; set; }                //base64，可空
    }

    /// <summary>
    /// 组织覆盖配置文件（用户裁决：只导“当前这一块”，导入时整块替换）。
    /// Jac/Blk/MachineName 仅作溯源提示用，不参与导入归位——导入目标永远是“当前正在看的那一块”，
    /// 这样同尺寸的两块之间可以互相套用配置（本功能最有用的用法）。
    /// </summary>
    internal class CoverConfigFileDto
    {
        public int Version { get; set; } = CoverConfigStore.CurrentVersion;
        public int Jac { get; set; }                    //导出时的贾卡索引 seleJacIndex
        public int Blk { get; set; }                    //导出时的分块索引 currentJacStyleIndex（-1＝扩展视图）
        public string MachineName { get; set; } = "";   //导出时的机型名，仅提示
        public List<CoverConfigEntryDto> Entries { get; set; } = new List<CoverConfigEntryDto>();
    }

    /// <summary>组织覆盖配置的序列化与文件搬运（不含 UI、不含数据库判定）。</summary>
    internal static class CoverConfigStore
    {
        /// <summary>当前文件格式版本；将来结构变更需递增并在 Load 里做兼容。</summary>
        public const int CurrentVersion = 1;

        #region Color / BitArray 编解码
        /// <summary>Color → “#AARRGGBB”。Alpha 一并写入，透明单元自然是 #00000000。</summary>
        public static string ToHex(Color c)
        {
            var sb = new StringBuilder(9);
            sb.Append('#');
            sb.Append(c.A.ToString("X2")).Append(c.R.ToString("X2"))
              .Append(c.G.ToString("X2")).Append(c.B.ToString("X2"));
            return sb.ToString();
        }

        /// <summary>严格解析“#AARRGGBB”（也接受不带 # 的 8 位）。形态不合即返回 false，绝不抛、不臆造颜色。</summary>
        public static bool TryFromHex(string hex, out Color color)
        {
            color = Colors.Transparent;
            if (string.IsNullOrEmpty(hex)) return false;
            string s = hex.Trim();
            if (s.Length == 9 && s[0] == '#') s = s.Substring(1);
            if (s.Length != 8) return false;
            try
            {
                byte a = Convert.ToByte(s.Substring(0, 2), 16);
                byte r = Convert.ToByte(s.Substring(2, 2), 16);
                byte g = Convert.ToByte(s.Substring(4, 2), 16);
                byte b = Convert.ToByte(s.Substring(6, 2), 16);
                color = Color.FromArgb(a, r, g, b);
                return true;
            }
            catch
            {
                return false;         //非十六进制字符：按“形态不合”处理，由调用方计入跳过
            }
        }

        /// <summary>BitArray → base64。用 CopyTo 保证与还原端 BitArray(byte[]) 完全互逆（字节内低位优先）。</summary>
        private static string MaskToBase64(BitArray mask)
        {
            if (mask == null || mask.Count == 0) return null;
            byte[] bytes = new byte[(mask.Count + 7) / 8];
            mask.CopyTo(bytes, 0);
            return Convert.ToBase64String(bytes);
        }

        /// <summary>base64 → BitArray。还原后长度按 8 对齐（≥ MaskW*MaskH），TileBlockOnto 只索引到 w*h-1，安全。</summary>
        private static BitArray MaskFromBase64(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                return new BitArray(Convert.FromBase64String(text));
            }
            catch (FormatException)
            {
                return null;          //掩码坏掉只当“没有掩码”，退回纯像素判色，不影响组织本体导入
            }
        }
        #endregion

        #region 表 ⇄ DTO
        /// <summary>把某一块的分片（色号 → 已确定组织）打包成配置文件模型。</summary>
        public static CoverConfigFileDto Build(int jac, int blk, string machineName,
                                               Dictionary<Color, PatternWindow.ConfirmedPatternEntry> scope)
        {
            var dto = new CoverConfigFileDto
            {
                Version = CurrentVersion,
                Jac = jac,
                Blk = blk,
                MachineName = machineName ?? ""
            };
            if (scope == null) return dto;
            foreach (var kv in scope)
            {
                var e = kv.Value;
                if (e?.Block == null) continue;                 //没有网格组织的残条目不落盘
                int rows = e.Block.GetLength(0), cols = e.Block.GetLength(1);
                var entry = new CoverConfigEntryDto
                {
                    Color = ToHex(kv.Key),
                    Name = e.Name ?? "",
                    Rows = rows,
                    Cols = cols,
                    MaskW = e.MaskW,
                    MaskH = e.MaskH,
                    Mask = MaskToBase64(e.Mask)
                };
                //行主序展开：与 GenerateInitialBlock 的 i*cols+j 同口径，往返一致
                for (int i = 0; i < rows; i++)
                    for (int j = 0; j < cols; j++)
                        entry.Cells.Add(ToHex(e.Block[i, j]));
                dto.Entries.Add(entry);
            }
            return dto;
        }

        /// <summary>
        /// 把配置文件写进目标分片，返回实际导入条数；skipped 为被跳过条数（色号不在当前图像里 / 形态不合）。
        /// 三条硬规则来自用户裁决：
        ///   1) 整块替换——先 Clear(target)，文件里没有的色号一律作废；
        ///   2) 色号必须在“当前块实际存在的颜色”集合内，否则跳过并计数（不留可能突然冒出来的幽灵覆盖层）；
        ///   3) 掩码只在尺寸与当前整幅一致时才有意义，这里原样带上，由 TileBlockOnto 的尺寸守卫自行判定失效。
        /// target 是引用传入（MainWindow.CurrentCoverScope() 的结果），Clear/写入直接作用在主窗口的分片上。
        /// </summary>
        public static int Apply(CoverConfigFileDto dto,
                                Dictionary<Color, PatternWindow.ConfirmedPatternEntry> target,
                                HashSet<Color> availableColors, out int skipped)
        {
            skipped = 0;
            if (target == null) return 0;
            target.Clear();                                             //整块替换
            if (dto?.Entries == null) return 0;
            foreach (var entry in dto.Entries)
            {
                if (entry == null) { skipped++; continue; }
                if (!TryFromHex(entry.Color, out Color color)) { skipped++; continue; }   //色号形态坏
                if (availableColors != null && !availableColors.Contains(color)) { skipped++; continue; }
                int rows = entry.Rows, cols = entry.Cols;
                if (rows < 1 || cols < 1 || entry.Cells == null || entry.Cells.Count < rows * cols)
                {
                    skipped++;                                          //网格不完整，宁可整条跳过也不补半张表
                    continue;
                }
                var block = new Color[rows, cols];
                bool bad = false;
                for (int i = 0; i < rows && !bad; i++)
                    for (int j = 0; j < cols; j++)
                    {
                        if (!TryFromHex(entry.Cells[i * cols + j], out Color cell)) { bad = true; break; }
                        block[i, j] = cell;
                    }
                if (bad) { skipped++; continue; }

                var bitMask = MaskFromBase64(entry.Mask);
                target[color] = new PatternWindow.ConfirmedPatternEntry
                {
                    Block = block,
                    Name = entry.Name ?? "",
                    Mask = bitMask,
                    MaskW = bitMask == null ? 0 : entry.MaskW,
                    MaskH = bitMask == null ? 0 : entry.MaskH
                };
            }
            return target.Count;
        }
        #endregion

        #region 文件读写
        /// <summary>写盘。失败只返回 false 并记日志——绝不能让一次导出失败打断面板操作。</summary>
        public static bool Save(string path, CoverConfigFileDto dto)
        {
            try
            {
                string json = JsonConvert.SerializeObject(dto, Formatting.Indented);
                File.WriteAllText(path, json, new UTF8Encoding(false));   //无 BOM，便于跨工具读
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "CoverConfig export failed: {Path}", path);
                return false;
            }
        }

        /// <summary>读盘。解析不出配置文件模型即返回 null，由调用方提示“文件无效”。</summary>
        public static CoverConfigFileDto Load(string path)
        {
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                return JsonConvert.DeserializeObject<CoverConfigFileDto>(json);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "CoverConfig import failed: {Path}", path);
                return null;
            }
        }
        #endregion
    }
}
