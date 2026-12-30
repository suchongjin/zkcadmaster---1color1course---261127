using System;
using System.Collections.Generic;
using System.IO;

namespace WarpKnittingCAD.Util
{
    /// <summary>
    /// .zkp 的 ColorDatas（<see cref="List{T}"/>[]，T=int[]）无损紧凑编解码。
    /// 目的：把「逐色号写成十进制整数 + Indented 每行一个数」的 59MB JSON 文本，压成单个 base64 字符串。
    /// 字节布局：magic(0xCD) + formatVersion(1) + barCount + 每把[ nullFlag | (rowCount + 每行[ nullFlag | (cellCount + RLE) ]) ]。
    /// RLE 用 (value, runLength) 交替；value 走 zigzag varint（覆盖任意有符号 int，不预设色号范围），runLength 走无符号 varint。
    /// 整块 byte[] 由调用方转 base64 落进 JSON 单个字符串 token。编解码确定性：同一数据恒得同一字节流。
    /// </summary>
    public static class ColorDatasCodec
    {
        private const byte Magic = 0xCD;
        private const byte FormatVersion = 1;

        public static byte[] Encode(List<int[]>[] data)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(Magic);
                bw.Write(FormatVersion);

                int barCount = data?.Length ?? 0;
                WriteVarInt(bw, (uint)barCount);
                for (int b = 0; b < barCount; b++)
                {
                    List<int[]> rows = data[b];
                    if (rows == null) { bw.Write((byte)0); continue; }   // 该把槽为 null
                    bw.Write((byte)1);
                    WriteVarInt(bw, (uint)rows.Count);
                    foreach (int[] row in rows)
                    {
                        if (row == null) { bw.Write((byte)0); continue; }  // 空行(null) 与 长度0行 分开保留
                        bw.Write((byte)1);
                        WriteVarInt(bw, (uint)row.Length);
                        int i = 0;
                        while (i < row.Length)
                        {
                            int val = row[i];
                            int run = 1;
                            while (i + run < row.Length && row[i + run] == val) run++;
                            WriteZigZagVarInt(bw, val);
                            WriteVarInt(bw, (uint)run);
                            i += run;
                        }
                    }
                }
                bw.Flush();
                return ms.ToArray();
            }
        }

        public static List<int[]>[] Decode(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 2)
                throw new InvalidDataException("ColorDatas 解码：字节流过短");

            using (var ms = new MemoryStream(bytes))
            using (var br = new BinaryReader(ms))
            {
                if (br.ReadByte() != Magic)
                    throw new InvalidDataException("ColorDatas 解码：magic 不符");
                byte ver = br.ReadByte();
                if (ver != FormatVersion)
                    throw new InvalidDataException("ColorDatas 解码：不支持的格式版本 " + ver);

                int barCount = (int)ReadVarInt(br);
                var data = new List<int[]>[barCount];
                for (int b = 0; b < barCount; b++)
                {
                    if (br.ReadByte() == 0) { data[b] = null; continue; }
                    int rowCount = (int)ReadVarInt(br);
                    var rows = new List<int[]>(rowCount);
                    for (int r = 0; r < rowCount; r++)
                    {
                        if (br.ReadByte() == 0) { rows.Add(null); continue; }
                        int cellCount = (int)ReadVarInt(br);
                        var row = new int[cellCount];
                        int filled = 0;
                        while (filled < cellCount)
                        {
                            int val = ReadZigZagVarInt(br);
                            int run = (int)ReadVarInt(br);
                            if (run <= 0 || filled + run > cellCount)
                                throw new InvalidDataException("ColorDatas 解码：RLE 游标长度越界");
                            for (int k = 0; k < run; k++) row[filled++] = val;
                        }
                        rows.Add(row);
                    }
                    data[b] = rows;
                }
                return data;
            }
        }

        // 无符号 LEB128
        private static void WriteVarInt(BinaryWriter bw, uint value)
        {
            do
            {
                byte b = (byte)(value & 0x7F);
                value >>= 7;
                if (value != 0) b |= 0x80;
                bw.Write(b);
            } while (value != 0);
        }

        private static uint ReadVarInt(BinaryReader br)
        {
            uint result = 0;
            int shift = 0;
            while (true)
            {
                byte b = br.ReadByte();
                result |= (uint)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
                if (shift > 28) throw new InvalidDataException("ColorDatas 解码：varint 越界");
            }
            return result;
        }

        // zigzag：有符号 int ↔ 无符号 uint
        private static void WriteZigZagVarInt(BinaryWriter bw, int value)
        {
            uint zz = (uint)((value << 1) ^ (value >> 31));
            WriteVarInt(bw, zz);
        }

        private static int ReadZigZagVarInt(BinaryReader br)
        {
            uint zz = ReadVarInt(br);
            return (int)((zz >> 1) ^ (uint)(-(zz & 1)));
        }
    }
}
