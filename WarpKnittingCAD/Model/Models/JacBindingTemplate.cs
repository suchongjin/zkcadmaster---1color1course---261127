using SqlSugar;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using WarpKnittingCAD.Model.Models.BaseModel;

namespace WarpKnittingCAD.Model.Models
{
    [Serializable]
    [SugarTable("t_jacbindingtemplate")]
    [Description("贾卡包边步骤表")]
    [Tenant("0")]
    public class JacBindingTemplate : DbBase
    {
        [SugarColumn(ColumnName = "JacBindingName", IsNullable = true, ColumnDescription = "步骤名称")]
        public string JacBindingName { get; set; }
        //预设
        [SugarColumn(ColumnName = "LeftUP", IsNullable = true, ColumnDescription = "预设左上")]
        public string LeftUP { get; set; }

        [SugarColumn(ColumnName = "UpMid", IsNullable = true, ColumnDescription = "预设上中")]
        public string UpMid { get; set; }

        [SugarColumn(ColumnName = "RightUP", IsNullable = true, ColumnDescription = "预设右上")]
        public string RightUP { get; set; }

        [SugarColumn(ColumnName = "LeftMid", IsNullable = true, ColumnDescription = "预设左中")]
        public string LeftMid { get; set; }

        [SugarColumn(ColumnName = "MidColor", IsNullable = true, ColumnDescription = "预设中心")]
        public string MidColor { get; set; }

        [SugarColumn(ColumnName = "RightMid", IsNullable = true, ColumnDescription = "预设右中")]
        public string RightMid { get; set; }

        [SugarColumn(ColumnName = "LeftDown", IsNullable = true, ColumnDescription = "预设左下")]
        public string LeftDown { get; set; }

        [SugarColumn(ColumnName = "DownMid", IsNullable = true, ColumnDescription = "预设下中")]
        public string DownMid { get; set; }

        [SugarColumn(ColumnName = "RightDown", IsNullable = true, ColumnDescription = "预设右下")]
        public string RightDown { get; set; }

        //结果
        [SugarColumn(ColumnName = "ReLeftUP", IsNullable = true, ColumnDescription = "结果左上")]
        public string ReLeftUP { get; set; }

        [SugarColumn(ColumnName = "ReUpMid", IsNullable = true, ColumnDescription = "结果上中")]
        public string ReUpMid { get; set; }

        [SugarColumn(ColumnName = "ReRightUP", IsNullable = true, ColumnDescription = "结果右上")]
        public string ReRightUP { get; set; }

        [SugarColumn(ColumnName = "ReLeftMid", IsNullable = true, ColumnDescription = "结果左中")]
        public string ReLeftMid { get; set; }

        [SugarColumn(ColumnName = "ReMidColor", IsNullable = true, ColumnDescription = "结果中心")]
        public string ReMidColor { get; set; }

        [SugarColumn(ColumnName = "ReRightMid", IsNullable = true, ColumnDescription = "结果右中")]
        public string ReRightMid { get; set; }

        [SugarColumn(ColumnName = "ReLeftDown", IsNullable = true, ColumnDescription = "结果左下")]
        public string ReLeftDown { get; set; }

        [SugarColumn(ColumnName = "ReDownMid", IsNullable = true, ColumnDescription = "结果下中")]
        public string ReDownMid { get; set; }

        [SugarColumn(ColumnName = "ReRightDown", IsNullable = true, ColumnDescription = "结果右下")]
        public string ReRightDown { get; set; }

        [SugarColumn(ColumnName = "NeedleNum", IsNullable = true, ColumnDescription = "包边针数(已弃用,兼容旧数据)")]
        public string NeedleNum { get; set; }

        // 新增：二维网格参数
        [SugarColumn(ColumnName = "GridX", IsNullable = true, ColumnDescription = "网格列数(3~9)", DefaultValue = "3")]
        public string GridX { get; set; } = "3";      // ★ 默认 1 → 3，与 ClampGrid 一致

        [SugarColumn(ColumnName = "GridY", IsNullable = true, ColumnDescription = "网格行数(3~9)", DefaultValue = "3")]
        public string GridY { get; set; } = "3";      // ★ 默认 1 → 3

        [SugarColumn(ColumnName = "ConditionGridJson", ColumnDataType = "TEXT", IsNullable = true,
                     ColumnDescription = "条件网格JSON，键格式\"dx,dy\"")]
        public string ConditionGridJson { get; set; }

        [SugarColumn(ColumnName = "ResultGridJson", ColumnDataType = "TEXT", IsNullable = true,
                     ColumnDescription = "结果网格JSON，键格式\"dx,dy\"")]
        public string ResultGridJson { get; set; }
    }
}
