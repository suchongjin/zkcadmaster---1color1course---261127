using SqlSugar;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using WarpKnittingCAD.Model.Models.BaseModel;

namespace WarpKnittingCAD.Model.Models
{
    [Serializable]
    [SugarTable("t_machinedata")]
    [Description("机型信息表")]
    [Tenant("0")]
    public class MachineData : DbBase
    {

        [SugarColumn(ColumnName = "MachineName", IsNullable = true, ColumnDescription = "机型名称")]
        public string MachineName { get; set; }

        /// <summary>
        /// 是否出厂模板机型（名单真源见 Global_TemplateMachine）。非数据库列，只给界面与拦截逻辑绑定：
        /// 机型参数页据此把模板行的机型名设为只读、并拒删该行与其梳栉，判据不散落进界面代码。
        /// 必须标 IsIgnore：否则 SqlSugar 会把它当列参与 Insertable/Updateable 映射（同款先例见 GuideBarsInfo.CombBasicPath）。
        /// </summary>
        [SugarColumn(IsIgnore = true)]
        public bool IsTemplate => Global_TemplateMachine.IsTemplate(MachineName);

        [SugarColumn(ColumnName = "Usage", IsNullable = true, ColumnDescription = "使用")]
        public int Usage { get; set; }

        [SugarColumn(ColumnName = "Config", IsNullable = true, ColumnDescription = "梳栉配置")]
        public int Config { get; set; }

        [SugarColumn(ColumnName = "NeedleBedNum", IsNullable = true, ColumnDescription = "针床数")]
        public int NeedleBedNum { get; set; }

        [SugarColumn(ColumnName = "GuideBarNum", IsNullable = true, ColumnDescription = "梳栉数")]
        public int GuideBarNum { get; set; }

        [SugarColumn(ColumnName = "JacBarNum", IsNullable = true, ColumnDescription = "贾卡梳")]
        public int JacBarNum { get; set; }

        [SugarColumn(ColumnName = "GndBarNum", IsNullable = true, ColumnDescription = "地梳")]
        public int GndBarNum { get; set; }

        [SugarColumn(ColumnName = "PtnBarNum", IsNullable = true, ColumnDescription = "花梳")]
        public int PtnBarNum { get; set; }

        [SugarColumn(ColumnName = "FBarNum", IsNullable = true, ColumnDescription = "衬经  Laying-in Bar")]
        public int FBarNum { get; set; }


        [SugarColumn(ColumnName = "EL", IsNullable = true, ColumnDescription = "电子横移")]
        public int EL { get; set; }

        #region 导航
        [Navigate(NavigateType.OneToMany, nameof(GuideBarsInfo.MachineId))]
        public List<GuideBarsInfo> GuideBars { get; set; }//注意禁止手动赋值

        #endregion
    }
}
