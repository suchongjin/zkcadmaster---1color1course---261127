using SqlSugar;
using System;
using System.ComponentModel;
using WarpKnittingCAD.Model.Models.BaseModel;

namespace WarpKnittingCAD.Model.Models
{
    /// <summary>
    /// 组织覆盖模板表：保存某一块“色号 → 组织库Id”的清单。
    /// 模板本体只引用 t_patterndatainfo 的主键、不复制组织内容——组织必须先入库，
    /// 因此保存模板前未入库的新组织会先被提示保存至组织库（PatternWindow.ExportCoverConfig_Click）。
    /// Jac/Blk/MachineName 仅作溯源提示，与 CoverConfigFileDto 的口径一致。
    /// </summary>
    [Serializable]
    [SugarTable("t_covertemplate")]
    [Description("组织覆盖模板表")]
    [Tenant("0")]
    public class CoverTemplate : DbBase
    {
        //Length=255：显式声明列宽契约(varchar(255) 按字符计)，与 PatternWindow 保存前的名称预校验同口径。
        [SugarColumn(ColumnName = "TemplateName", IsNullable = true, Length = 255, ColumnDescription = "模板名称")]
        public string TemplateName { get; set; }

        [SugarColumn(ColumnName = "JacIndex", IsNullable = true, ColumnDescription = "保存时的贾卡索引seleJacIndex")]
        public int JacIndex { get; set; }

        [SugarColumn(ColumnName = "BlkIndex", IsNullable = true, ColumnDescription = "保存时的分块索引currentJacStyleIndex(-1=扩展视图)")]
        public int BlkIndex { get; set; }

        [SugarColumn(ColumnName = "MachineName", IsNullable = true, ColumnDescription = "保存时的机型名(仅溯源)")]
        public string MachineName { get; set; }

        [SugarColumn(ColumnName = "EntriesJson", ColumnDataType = "text", IsNullable = true,
                     ColumnDescription = "覆盖条目JSON：色号(#AARRGGBB)→组织库Id")]
        public string EntriesJson { get; set; }
    }

    /// <summary>
    /// EntriesJson 的单条记录：一个“色号 → 组织库Id”的落库形态。
    /// 非 DbBase、不会被 CreatTable 反射注册成表，仅参与 JSON 序列化；
    /// Color 用“#AARRGGBB”字符串（与 CoverConfigStore.ToHex 口径一致，保得住非标准色与 Alpha）。
    /// </summary>
    [Serializable]
    public class CoverTemplateEntry
    {
        public string Color { get; set; }           //目标色号（覆盖层的归属色）
        public long PatternId { get; set; }         //组织在 t_patterndatainfo 的主键 Id
        public string PatternName { get; set; }     //组织名称，仅作展示/排查用，还原以 PatternId 为准
    }
}
