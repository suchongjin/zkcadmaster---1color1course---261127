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
    [SugarTable("t_maincoverbutton")]
    [Description("主窗口组织覆盖按钮表")]
    [Tenant("0")]
    public class MainCoverButton : DbBase
    {
        [SugarColumn(ColumnName = "CoverId", IsNullable = true, ColumnDescription = "覆盖组织Id")]
        public long CoverId { get; set; }

        [SugarColumn(ColumnName = "CoverButtonNum", IsNullable = true, ColumnDescription = "覆盖按钮号")]
        public int CoverButtonNum { get; set; }

        #region 导航
        [Navigate(NavigateType.OneToOne,nameof(CoverId), nameof(PatternDataInfo.Id))]
        public PatternDataInfo patternDataInfo { get; set; }//注意禁止手动赋值

        #endregion
    }
}
