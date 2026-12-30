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
    [SugarTable("t_warping")]
    [Description("整经信息表")]
    [Tenant("0")]
    public class Warping : DbBase
    {
        [SugarColumn(ColumnName = "GuideBar", IsNullable = true, ColumnDescription = "梳栉")]
        public string GuideBar { get; set; }

        [SugarColumn(ColumnName = "HealdCount", IsNullable = true, ColumnDescription = "头纹数")]
        public int HealdCount { get; set; }

        [SugarColumn(ColumnName = "BeamCount", IsNullable = true, ColumnDescription = "盘头数")]
        public int BeamCount { get; set; }

        [SugarColumn(ColumnName = "RawMateriaAndYarnArrangement", IsNullable = true, ColumnDescription = "原料和排纱方式")]
        public string RawMateriaAndYarnArrangement { get; set; }

        [SugarColumn(ColumnName = "WarpingSpeed", IsNullable = true, ColumnDescription = "整经速度")]
        public int WarpingSpeed { get; set; }

        [SugarColumn(ColumnName = "WarpingLength", IsNullable = true, ColumnDescription = "整经长度")]
        public int WarpingLength { get; set; }

        [SugarColumn(ColumnName = "WarpingRevolutions", IsNullable = true, ColumnDescription = "整经转数")]
        public int WarpingRevolutions { get; set; }

        [SugarColumn(ColumnName = "WarpingTension", IsNullable = true, ColumnDescription = "整经张力")]
        public int WarpingTension { get; set; }

        [SugarColumn(ColumnName = "DrawRatio", IsNullable = true, ColumnDescription = "牵伸比")]
        public int DrawRatio { get; set; }

        [SugarColumn(ColumnName = "DentingMethod", IsNullable = true, ColumnDescription = "穿筘方式")]
        public string DentingMethod { get; set; }

        [SugarColumn(ColumnName = "MachineModel", IsNullable = true, ColumnDescription = "设备型号")]
        public string MachineModel { get; set; }
    }
}
