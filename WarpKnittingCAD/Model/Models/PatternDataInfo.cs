using SqlSugar;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WarpKnittingCAD.Model.Models.BaseModel
{
    [Serializable]
    [SugarTable("t_patterndatainfo")]
    [Description("组织覆盖图案信息表")]
    [Tenant("0")]
    public class PatternDataInfo : DbBase
    {
        [SugarColumn(ColumnName = "PatternName", IsNullable = true, ColumnDescription = "组织覆盖模板名称")]
        public string PatternName { get; set; }

        [SugarColumn(ColumnName = "PatternSize", IsNullable = true, ColumnDescription = "组织覆盖模板尺寸")]
        public string PatternSize { get; set; }

        //mediumtext(16MB)：原 text 仅 65535 字节，连 200×200 都存不下；升级后支持编辑上限 500×500
        //(250000 单元按最坏 3 字节/格约 750KB)绰绰有余。CodeFirst 启动时自动 MODIFY COLUMN，text→mediumtext 无损。
        [SugarColumn(ColumnName = "PatternInfo", ColumnDataType ="mediumtext", IsNullable = true, ColumnDescription = "组织覆盖图案信息")]
        public string PatternInfo { get; set; }

        [SugarColumn(ColumnName = "PatternType", IsNullable = true, ColumnDescription = "组织覆盖图案类别")]
        public string PatternType { get; set; }
    }
}
