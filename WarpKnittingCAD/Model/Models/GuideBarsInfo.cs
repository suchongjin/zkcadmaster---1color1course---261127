using SqlSugar;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using WarpKnittingCAD.Model.Models.BaseModel;

namespace WarpKnittingCAD.Model.Models
{
    [Serializable]
    [SugarTable("t_guidebarsinfo")]
    [Description("梳栉信息表")]
    [Tenant("0")]
    public class GuideBarsInfo : DbBase
    {
        [SugarColumn(ColumnName = "MachineId", IsNullable = true, ColumnDescription = "机型Id")]
        public long MachineId { get; set; }

        //[SugarColumn(ColumnName = "Set", IsNullable = true, ColumnDescription = "配置")]
        //public int Set { get; set; }

        [SugarColumn(ColumnName = "GuideBarName", IsNullable = true, ColumnDescription = "梳栉名")]
        public string GuideBarName { get; set; }

        [SugarColumn(ColumnName = "Usage", IsNullable = true, ColumnDescription = "使用")]
        public int Usage { get; set; }

        [SugarColumn(ColumnName = "Show", IsNullable = true, ColumnDescription = "显示")]
        public int Show { get; set; }

        [SugarColumn(ColumnName = "GuideBarType", IsNullable = true, ColumnDescription = "梳栉类型")]
        public int GuideBarType { get; set; }

        // 机号：机型库属性（不随工程文件读写）。存 int，0=满(Full)、1=半(Half)，默认 0；显示层由 GaugeDisplayConverter 按语言转文案。
        [SugarColumn(ColumnName = "CombGauge", IsNullable = true, ColumnDescription = "机号：0=满(Full)、1=半(Half)，默认满")]
        public int CombGauge { get; set; }

        [SugarColumn(ColumnName = "FromRight", IsNullable = true, ColumnDescription = "右起")]
        public int FromRight { get; set; }

        [SugarColumn(ColumnName = "Status", IsNullable = true, ColumnDescription = "状态")]
        public string Status { get; set; }

        [SugarColumn(ColumnName = "IsOpen", IsNullable = true, ColumnDescription = "开口或闭口线圈")]
        public int IsOpen { get; set; }

        [SugarColumn(ColumnName = "LSL", IsNullable = true, ColumnDescription = "横移线")]
        public int LSL { get; set; }

        [SugarColumn(ColumnName = "MaxSL", IsNullable = true, ColumnDescription = "最大横移")]
        public int MaxSL { get; set; }

        [SugarColumn(ColumnName = "MinSL", IsNullable = true, ColumnDescription = "最小横移")]
        public int MinSL { get; set; }

        [SugarColumn(ColumnName = "AccEL", IsNullable = true, ColumnDescription = "累计横移")]
        public int AccEL { get; set; }

        [SugarColumn(ColumnName = "Max_AccEL", IsNullable = true, ColumnDescription = "最大累计横移")]
        public int Max_AccEL { get; set; }

        [SugarColumn(ColumnName = "Min_AccEL", IsNullable = true, ColumnDescription = "最小累计横移")]
        public int Min_AccEL { get; set; }

        [SugarColumn(ColumnName = "Distance", IsNullable = true, ColumnDescription = "行程")]
        public int Distance { get; set; }

        [SugarColumn(ColumnName = "MinIteration", IsNullable = true, ColumnDescription = "最小循环")]
        public int MinIteration { get; set; }

        [SugarColumn(ColumnName = "CBD", IsNullable = true, ColumnDescription = "链块加倍")]
        public int CBD { get; set; }

        [SugarColumn(ColumnName = "ANB", IsNullable = true, ColumnDescription = "作用针床")]
        public string ANB { get; set; }

        [SugarColumn(ColumnName = "RT", IsNullable = true, ColumnDescription = "RT")]
        public int RT { get; set; }

        [SugarColumn(ColumnName = "MaxFNPitch", IsNullable = true, ColumnDescription = "最大针前移针距离")]
        public int MaxFNPitch { get; set; }

        [SugarColumn(ColumnName = "MinFNPitch", IsNullable = true, ColumnDescription = "最小针前移针距离")]
        public int MinFNPitch { get; set; }

        [SugarColumn(ColumnName = "CombBasicPath", IsNullable = true, ColumnDescription = "基本梳栉链块号，单针床梳栉为四位，双针床梳栉为八位")]
        public string CombBasicPaths { get; set; }

        [SugarColumn(IsIgnore = true, ColumnDescription = "基本梳栉链块号，单针床梳栉为四位，双针床梳栉为八位")]
        public int[] CombBasicPath 
        {
            get
            {
                if (string.IsNullOrWhiteSpace(CombBasicPaths))
                {
                    return new int[0];
                }

                return CombBasicPaths
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries) // 移除空项
                    .Select(s => int.TryParse(s, out int i) ? i : (int?)null)     // 尝试转换，失败则为 null
                    .Where(i => i.HasValue)                                      // 过滤掉转换失败的项
                    .Select(i => i.Value)                                        // 取出 int 值
                    .ToArray();
            }
            set
            {
                // set 访问器与方案一相同
                CombBasicPaths = (value == null || value.Length == 0)
                    ? string.Empty
                    : string.Join(",", value);
            }
        }
    }
}
