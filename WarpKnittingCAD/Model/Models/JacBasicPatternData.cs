using SqlSugar;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using WarpKnittingCAD.Model.Models.BaseModel;

namespace WarpKnittingCAD.Model.Models
{
    [Serializable]
    [SugarTable("t_jacbasicpatterninfo")]
    [Description("基本组织表")]
    [Tenant("0")]
    public class JacBasicPatternData:DbBase
    {
        [SugarColumn(ColumnName = "TemplateName", IsNullable = true, ColumnDescription = "模板名称")]
        public string TemplateName { get; set; }

        [SugarColumn(ColumnName = "MachineName", IsNullable = true, ColumnDescription = "机型名称")]
        public string MachineName { get; set; }

        [SugarColumn(ColumnName = "PatternModel",IsNullable = true, ColumnDescription = "工艺模板")]
        public int PatternModel { get; set; }

        [SugarColumn(ColumnName = "SelectedLayoutType", IsNullable = true, ColumnDescription = "意匠信息")]
        public int SelectedLayoutType { get; set; }

        [SugarColumn(ColumnName = "RowCourse", ColumnDescription = "意匠横列数")]
        public int RowCourse { get; set; }

        [SugarColumn(ColumnName = "JB11", IsNullable = true, ColumnDescription = "贾卡1.1")]
        public string JB11 { get; set; }

        [SugarColumn(ColumnName = "JB12", IsNullable = true, ColumnDescription = "贾卡1.2")]
        public string JB12 { get; set; }

        [SugarColumn(ColumnName = "JB21", IsNullable = true, ColumnDescription = "贾卡2.1")]
        public string JB21 { get; set; }

        [SugarColumn(ColumnName = "JB22", IsNullable = true, ColumnDescription = "贾卡2.2")]
        public string JB22 { get; set; }

        [SugarColumn(ColumnName = "JB31", IsNullable = true, ColumnDescription = "贾卡3.1")]
        public string JB31 { get; set; }

        [SugarColumn(ColumnName = "JB32", IsNullable = true, ColumnDescription = "贾卡3.2")]
        public string JB32 { get; set; }

        [SugarColumn(ColumnName = "JB13", IsNullable = true, ColumnDescription = "贾卡1.3")]
        public string JB13 { get; set; }

        [SugarColumn(ColumnName = "JB23", IsNullable = true, ColumnDescription = "贾卡2.3")]
        public string JB23 { get; set; }
        [SugarColumn(ColumnName = "JB33", IsNullable = true, ColumnDescription = "贾卡3.3")]
        public string JB33 { get; set; }

        [SugarColumn(ColumnName = "Version", IsNullable = true, ColumnDescription = "版本号")]
        public string Version { get; set; }

        [SugarColumn(ColumnName = "CrossPull", IsNullable = true, ColumnDescription = "对拉勾选")]
        public string CrossPull { get; set; }

        #region 导航
        [Navigate(NavigateType.OneToMany, nameof(OrgCodeConfigData.JacBasicPatternId), nameof(Id))]
        public List<OrgCodeConfigData> OrgCode { get; set; }//注意禁止手动赋值
        #endregion
    }
}
