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
    [SugarTable("t_jacsidetemplate")]
    [Description("贾卡包边模板表")]
    [Tenant("0")]
    public class JacSideTemplate : DbBase
    {
        [SugarColumn(ColumnName = "SideTempName", IsNullable = true, ColumnDescription = "模板名称")]
        public string SideTempName { get; set; }

        [SugarColumn(ColumnName = "SideStepId", IsNullable = true, ColumnDescription = "步骤Id")]
        public string SideStepId { get; set; }
    }
}
