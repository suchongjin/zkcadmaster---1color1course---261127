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
    [SugarTable("t_gradient")]
    [Description("渐变信息表")]
    [Tenant("0")]
    public class Gradient: DbBase
    {
        [SugarColumn(ColumnName = "gradientName", IsNullable = true, ColumnDescription = "渐变模板名称")]
        public string gradientName { get; set; }

        [SugarColumn(ColumnName = "gradientTpye", IsNullable = true, ColumnDescription = "渐变模板类型")]
        public string gradientTpye { get; set; }

        [SugarColumn(ColumnName = "gradientScope", IsNullable = true, ColumnDescription = "模板范围")]
        public string gradientScope { get; set; }

        [SugarColumn(ColumnName = "gradientDirection", IsNullable = true, ColumnDescription = "模板方向")]
        public string gradientDirection { get; set; }

        [SugarColumn(ColumnName = "Density1", IsNullable = true, ColumnDescription = "模板密度1")]
        public int  Density1 { get; set; }

        [SugarColumn(ColumnName = "Density2", IsNullable = true, ColumnDescription = "模板密度2")]
        public int Density2 { get; set; }

        [SugarColumn(ColumnName = "Parameter", IsNullable = true, ColumnDescription = "模板参数")]
        public double Parameter { get; set; }

        [SugarColumn(ColumnName = "PhaseShift", IsNullable = true, ColumnDescription = "模板波纹参数")]
        public double PhaseShift { get; set; }

    }
}
